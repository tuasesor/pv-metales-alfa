using MetalesAlfa.PV.Dominio.Comun;
using MetalesAlfa.PV.Dominio.Documentos;

namespace MetalesAlfa.PV.Dominio.Remisiones;

/// <summary>Renglón a repartir. El precio es por unidad YA con descuento e IVA (el tope es con IVA).</summary>
public sealed record LineaParticion(
    string Codigo,
    string Descripcion,
    string Unidad,
    decimal Cantidad,
    decimal PrecioUnitarioConIva,
    bool SePuedePartir,
    Partida? Origen = null)
{
    public static LineaParticion Desde(Partida p) =>
        new(p.Codigo, p.Descripcion, p.Unidad, p.Cantidad, p.PrecioUnitarioFinal, p.SePuedePartir, p);
}

public sealed record ParteRemision(LineaParticion Linea, decimal Cantidad, bool EsParcial)
{
    public decimal Importe => Dinero.Importe(Cantidad * Linea.PrecioUnitarioConIva);
}

public sealed class RemisionSimulada(int numero, decimal tope)
{
    private readonly List<ParteRemision> _partes = [];
    public int Numero { get; } = numero;
    public IReadOnlyList<ParteRemision> Partes => _partes;
    public decimal Total => _partes.Sum(p => p.Importe);
    public decimal Disponible => tope - Total;
    public bool ExcedeTope => Total > tope;

    internal void Agregar(LineaParticion linea, decimal cantidad, bool parcial)
    {
        var i = _partes.FindIndex(p => ReferenceEquals(p.Linea, linea));
        if (i >= 0) _partes[i] = _partes[i] with { Cantidad = _partes[i].Cantidad + cantidad, EsParcial = _partes[i].EsParcial || parcial };
        else _partes.Add(new ParteRemision(linea, cantidad, parcial));
    }
}

public sealed record SugerenciaParticion(LineaParticion Linea, string Mensaje);

public sealed record SimulacionParticion(
    decimal Tope,
    IReadOnlyList<RemisionSimulada> Remisiones,
    IReadOnlyList<SugerenciaParticion> Sugerencias)
{
    public decimal Total => Remisiones.Sum(r => r.Total);
    public bool HayExcedidas => Remisiones.Any(r => r.ExcedeTope);
}

/// <summary>
/// Reparte un documento en remisiones con tope (por omisión $2,000 con IVA). Reglas (decisión C2):
/// 1. Las piezas enteras se acomodan primero, de mayor a menor (first-fit decreasing), sin pasar el tope.
/// 2. Solo los productos con «Se puede partir» (catálogo de calibres: placa y lámina) se fraccionan para rellenar.
/// 3. Un producto entero con precio unitario mayor al tope NO se parte solo: se sugiere y el usuario decide.
/// </summary>
public sealed class ParticionadorRemisiones(decimal tope = ParticionadorRemisiones.TopePorOmision)
{
    public const decimal TopePorOmision = 2000m;
    public decimal Tope { get; } = tope > 0m ? tope : throw new ArgumentOutOfRangeException(nameof(tope));

    public SimulacionParticion Simular(IEnumerable<LineaParticion> lineas, ISet<string>? aceptadosParaPartir = null)
    {
        aceptadosParaPartir ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var todas = lineas.Where(l => l.Cantidad > 0m).ToList();
        var remisiones = new List<RemisionSimulada>();
        var sugerencias = new List<SugerenciaParticion>();
        var grandes = new List<(LineaParticion linea, decimal cantidad)>();
        var bloques = new List<(LineaParticion linea, decimal cantidad, decimal importe)>();
        var divisibles = new List<LineaParticion>();

        foreach (var l in todas)
        {
            var aceptada = aceptadosParaPartir.Contains(l.Codigo);
            if (l.SePuedePartir || aceptada) { divisibles.Add(l); continue; }

            if (l.PrecioUnitarioConIva > Tope)
            {
                sugerencias.Add(new SugerenciaParticion(l,
                    $"{l.Codigo}: una unidad cuesta {l.PrecioUnitarioConIva:C2} y pasa el tope de {Tope:C2}. Se sugiere partirlo."));
                var enteras = Math.Floor(l.Cantidad);
                for (var u = 0; u < enteras; u++) grandes.Add((l, 1m));
                if (l.Cantidad - enteras > 0m) grandes.Add((l, l.Cantidad - enteras));
                continue;
            }

            // Cada unidad es un bloque; un sobrante fraccionario (p. ej. 2.5 m) es un bloque más.
            var n = Math.Floor(l.Cantidad);
            for (var u = 0; u < n; u++) bloques.Add((l, 1m, l.PrecioUnitarioConIva));
            var resto = l.Cantidad - n;
            if (resto > 0m) bloques.Add((l, resto, resto * l.PrecioUnitarioConIva));
        }

        // 1. Enteros, de mayor a menor, en la primera remisión donde quepan.
        foreach (var b in bloques.OrderByDescending(b => b.importe))
        {
            var destino = remisiones.FirstOrDefault(r => r.Total + Dinero.Importe(b.importe) <= Tope);
            if (destino is null) remisiones.Add(destino = new RemisionSimulada(remisiones.Count + 1, Tope));
            destino.Agregar(b.linea, b.cantidad, false);
        }

        // 2. Divisibles: rellenan el hueco de cada remisión, en el orden del documento.
        foreach (var l in divisibles)
        {
            var restante = l.Cantidad;
            var i = 0;
            while (restante > 0m)
            {
                if (i == remisiones.Count) remisiones.Add(new RemisionSimulada(remisiones.Count + 1, Tope));
                var r = remisiones[i++];
                var cabe = l.PrecioUnitarioConIva <= 0m ? restante : Dinero.TruncarCantidad(r.Disponible / l.PrecioUnitarioConIva);
                if (cabe <= 0m) continue;
                var poner = Math.Min(cabe, restante);
                r.Agregar(l, poner, poner < l.Cantidad);
                restante -= poner;
            }
        }

        // 3. Enteros más caros que el tope: cada unidad en su propia remisión (quedará marcada como excedida).
        foreach (var g in grandes)
        {
            var r = new RemisionSimulada(remisiones.Count + 1, Tope);
            r.Agregar(g.linea, g.cantidad, false);
            remisiones.Add(r);
        }

        return new SimulacionParticion(Tope, remisiones, sugerencias);
    }

    public SimulacionParticion Simular(Documento documento, ISet<string>? aceptadosParaPartir = null) =>
        Simular(documento.Partidas.Select(LineaParticion.Desde), aceptadosParaPartir);
}
