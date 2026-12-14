namespace MetalesAlfa.PV.Dominio.Comun;

/// <summary>Reglas de redondeo únicas para todo el sistema (como en Comercial: al centavo, mitad hacia arriba).</summary>
public static class Dinero
{
    public const int DecimalesImporte = 2;
    /// <summary>6 decimales como la v3: se venden fracciones de pieza (13.4 kg de una hoja de 467.2 kg = 0.028682 pz).</summary>
    public const int DecimalesCantidad = 6;
    public const int DecimalesPrecio = 4;

    public static decimal Importe(decimal valor) => Math.Round(valor, DecimalesImporte, MidpointRounding.AwayFromZero);
    public static decimal Cantidad(decimal valor) => Math.Round(valor, DecimalesCantidad, MidpointRounding.AwayFromZero);
    public static decimal Precio(decimal valor) => Math.Round(valor, DecimalesPrecio, MidpointRounding.AwayFromZero);

    /// <summary>Trunca hacia abajo (para no pasarse de un tope).</summary>
    public static decimal TruncarCantidad(decimal valor)
    {
        var factor = (decimal)Math.Pow(10, DecimalesCantidad);
        return Math.Floor(valor * factor) / factor;
    }
}
