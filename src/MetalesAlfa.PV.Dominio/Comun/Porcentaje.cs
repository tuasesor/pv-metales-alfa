namespace MetalesAlfa.PV.Dominio.Comun;

/// <summary>
/// Porcentaje guardado SIEMPRE como fracción (0.16 = 16 %).
/// Corrige el hallazgo H2: en la v3 se mezclaban 0.16 y 16 según la pantalla.
/// </summary>
public readonly record struct Porcentaje
{
    public decimal Fraccion { get; }

    private Porcentaje(decimal fraccion) => Fraccion = fraccion;

    public static Porcentaje Cero => new(0m);

    /// <summary>Desde lo que captura el usuario: 16 → 16 %.</summary>
    public static Porcentaje DesdePuntos(decimal puntos) => DesdeFraccion(puntos / 100m);

    public static Porcentaje DesdeFraccion(decimal fraccion)
    {
        if (fraccion < 0m || fraccion > 1m)
            throw new ArgumentOutOfRangeException(nameof(fraccion), fraccion, "El porcentaje debe estar entre 0 y 100.");
        return new Porcentaje(fraccion);
    }

    public decimal Puntos => Fraccion * 100m;

    public decimal Aplicar(decimal valor) => valor * Fraccion;

    public override string ToString() => $"{Puntos:0.##} %";
}
