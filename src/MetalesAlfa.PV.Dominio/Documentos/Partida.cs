using MetalesAlfa.PV.Dominio.Comun;

namespace MetalesAlfa.PV.Dominio.Documentos;

/// <summary>Un renglón del documento. Precios SIN IVA, como los maneja Comercial.</summary>
public sealed class Partida
{
    public Partida(string codigo, string descripcion, decimal cantidad, decimal precioUnitario, Porcentaje tasaIva)
    {
        if (string.IsNullOrWhiteSpace(codigo)) throw new ReglaNegocioException("La partida necesita un código.");
        if (cantidad <= 0m) throw new ReglaNegocioException($"La cantidad de {codigo} debe ser mayor a cero.");
        if (precioUnitario < 0m) throw new ReglaNegocioException($"El precio de {codigo} no puede ser negativo.");
        Codigo = codigo.Trim().ToUpperInvariant();
        Descripcion = descripcion.Trim();
        Cantidad = Dinero.Cantidad(cantidad);
        PrecioUnitario = Dinero.Precio(precioUnitario);
        TasaIva = tasaIva;
    }

    public string Codigo { get; }
    public string Descripcion { get; }
    public string Unidad { get; init; } = "PZ";
    public decimal Cantidad { get; private set; }
    public decimal PrecioUnitario { get; private set; }
    public Porcentaje TasaIva { get; }

    /// <summary>Descuento que pidió la caja (queda como historial aunque el supervisor autorice otro).</summary>
    public Porcentaje DescuentoSolicitado { get; private set; } = Porcentaje.Cero;
    /// <summary>Descuento vigente: solo lo cambia un supervisor o administrador.</summary>
    public Porcentaje Descuento { get; private set; } = Porcentaje.Cero;

    /// <summary>Costo unitario de Comercial (según el tipo de costo del producto). Null en servicios.</summary>
    public decimal? CostoUnitario { get; init; }
    public bool EsServicio { get; init; }
    /// <summary>Viene del catálogo de calibres: se puede partir al dividir remisiones.</summary>
    public bool SePuedePartir { get; init; }
    public decimal Kilos { get; init; }
    public decimal Metros { get; init; }
    /// <summary>Texto extra (p. ej. "2 Pz Placa 1/4\" x 1.22 x 2.44 = 297.68 kg").</summary>
    public string? Referencia { get; init; }

    public decimal Importe => Dinero.Importe(Cantidad * PrecioUnitario);
    public decimal MontoDescuento => Dinero.Importe(Descuento.Aplicar(Importe));
    public decimal Subtotal => Importe - MontoDescuento;
    public decimal Iva => Dinero.Importe(TasaIva.Aplicar(Subtotal));
    public decimal Total => Subtotal + Iva;

    /// <summary>Precio unitario ya con descuento e IVA (lo que paga el cliente por unidad).</summary>
    public decimal PrecioUnitarioFinal => PrecioUnitario * (1m - Descuento.Fraccion) * (1m + TasaIva.Fraccion);

    public void CambiarCantidad(decimal cantidad)
    {
        if (cantidad <= 0m) throw new ReglaNegocioException($"La cantidad de {Codigo} debe ser mayor a cero.");
        Cantidad = Dinero.Cantidad(cantidad);
    }

    internal void CambiarPrecio(decimal precio)
    {
        if (precio < 0m) throw new ReglaNegocioException($"El precio de {Codigo} no puede ser negativo.");
        PrecioUnitario = Dinero.Precio(precio);
    }

    /// <summary>Solo para la capa de datos al leer de la base.</summary>
    public void RestaurarDescuentos(Porcentaje solicitado, Porcentaje vigente)
    {
        DescuentoSolicitado = solicitado;
        Descuento = vigente;
    }

    internal void SolicitarDescuento(Porcentaje descuento) => DescuentoSolicitado = descuento;
    internal void AplicarDescuento(Porcentaje descuento) => Descuento = descuento;
}
