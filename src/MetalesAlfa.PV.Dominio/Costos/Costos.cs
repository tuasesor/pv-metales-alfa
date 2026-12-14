using MetalesAlfa.PV.Dominio.Comun;

namespace MetalesAlfa.PV.Dominio.Costos;

public enum OrigenCosto : byte { CopiaComercial = 0, Excel = 1, Manual = 2 }

/// <summary>Un renglón del catálogo de costos propio: costo por PIEZA ENTERA vigente desde una fecha.</summary>
public sealed record FilaCosto
{
    public FilaCosto(string codigoProducto, string nombre, DateOnly vigenteDesde, decimal costo)
    {
        if (string.IsNullOrWhiteSpace(codigoProducto)) throw new ReglaNegocioException("Falta el código del producto.");
        if (costo < 0m) throw new ReglaNegocioException($"{codigoProducto}: el costo no puede ser negativo.");
        CodigoProducto = codigoProducto.Trim().ToUpperInvariant();
        Nombre = (nombre ?? "").Trim();
        VigenteDesde = vigenteDesde;
        Costo = Math.Round(costo, 6, MidpointRounding.AwayFromZero);
    }

    public string CodigoProducto { get; }
    public string Nombre { get; }
    public DateOnly VigenteDesde { get; }
    public decimal Costo { get; }
}

public sealed record ErrorImportacion(int Renglon, string Mensaje);

public sealed record ResultadoLecturaCostos(IReadOnlyList<FilaCosto> Filas, IReadOnlyList<ErrorImportacion> Errores)
{
    public bool HayErrores => Errores.Count > 0;
}

public static class ReglasCostos
{
    /// <summary>
    /// Costo que se usa para el descuento máximo: el más reciente con vigencia ≤ fecha.
    /// Antes de la fecha de inicio configurada, o si el costo es 0, no hay costo (el supervisor ve «sin costo»).
    /// </summary>
    public static decimal? Vigente(IEnumerable<FilaCosto> historial, DateOnly fecha, DateOnly? considerarDesde)
    {
        if (considerarDesde is null || fecha < considerarDesde) return null;
        var c = historial.Where(h => h.VigenteDesde <= fecha).OrderByDescending(h => h.VigenteDesde).FirstOrDefault();
        return c is { Costo: > 0m } ? c.Costo : null;
    }
}
