using MetalesAlfa.PV.Dominio.Comun;

namespace MetalesAlfa.PV.Dominio.Placas;

/// <summary>Material con factor editable en kg/m² por cada 1/16" de espesor (acero = 12.5 por omisión).</summary>
public sealed record Material(string Clave, string Nombre, decimal FactorKgM2Por16, Porcentaje Merma)
{
    public const decimal FactorAceroPorOmision = 12.5m;
    public static Material Acero(Porcentaje merma) => new("ACERO", "Acero al carbón A36", FactorAceroPorOmision, merma);
}

/// <summary>Calibre (antes Calibres.xml). Dieciseisavos = id del XML (4 = 1/4").</summary>
public sealed record Calibre(
    int Dieciseisavos,
    string Texto,
    string CodigoProducto,
    string CodigoServicio,
    decimal MedidaMinimaCorte,
    bool SePuedePartir = true)
{
    public string CodigoProductoNormalizado => CodigoProducto.Trim().ToUpperInvariant();
    public string CodigoServicioNormalizado => CodigoServicio.Trim().ToUpperInvariant();
}

public enum FormaPieza { Rectangular = 0, Circular = 1 }

/// <summary>Fórmulas de metros de corte. Las dos primeras son las de la v3 (frmCalculoPiezas.CalcularCantidad).</summary>
public enum FormulaCorte
{
    /// <summary>(L1 + L2) × piezas.</summary>
    LargoMasAncho = 0,
    /// <summary>Diámetro × 3.1416 × piezas.</summary>
    Circunferencia = 1,
    /// <summary>Se cobra por pieza.</summary>
    PorPieza = 2
}

public static class Medida
{
    /// <summary>Pies y pulgadas a metros, a 3 decimales como la v3.</summary>
    public static decimal DesdePiesPulgadas(int pies, decimal pulgadas) =>
        Math.Round((pies * 12m + pulgadas) * 0.0254m, 3, MidpointRounding.AwayFromZero);
}

public sealed record ResultadoPlaca(decimal Kilos, bool CobraCorte, decimal CantidadCorte, string Descripcion);

public static class CalculadoraPlacas
{
    public const decimal Pi = 3.1416m;

    /// <summary>
    /// kg = L1 × L2 × espesor(1/16") × factor × (1 + merma) × piezas (redondeo a 2, igual que la v3).
    /// En pieza circular L2 = L1 (diámetro), igual que la v3.
    /// El corte se cobra si alguna medida pasa la medida mínima del calibre.
    /// </summary>
    public static ResultadoPlaca Calcular(Material material, Calibre calibre, FormaPieza forma,
        decimal largo1, decimal largo2, int piezas, FormulaCorte? formula = null)
    {
        if (piezas <= 0) throw new ReglaNegocioException("Las piezas deben ser mayores a cero.");
        if (largo1 <= 0m || (forma == FormaPieza.Rectangular && largo2 <= 0m))
            throw new ReglaNegocioException("Las medidas deben ser mayores a cero.");
        if (forma == FormaPieza.Circular) largo2 = largo1;

        var kilos = Dinero.Importe(largo1 * largo2 * calibre.Dieciseisavos * material.FactorKgM2Por16
                                   * (1m + material.Merma.Fraccion) * piezas);

        var cobraCorte = largo1 > calibre.MedidaMinimaCorte || largo2 > calibre.MedidaMinimaCorte;
        var f = formula ?? (forma == FormaPieza.Circular ? FormulaCorte.Circunferencia : FormulaCorte.LargoMasAncho);
        var corte = !cobraCorte ? 0m : Dinero.Cantidad(f switch
        {
            FormulaCorte.Circunferencia => largo1 * Pi * piezas,
            FormulaCorte.PorPieza => piezas,
            _ => (largo1 + largo2) * piezas
        });

        var desc = forma == FormaPieza.Circular
            ? $"{piezas} Pz Rueda {calibre.Texto} x {largo1:0.###} m = {kilos:N2} kg"
            : $"{piezas} Pz Placa {calibre.Texto} x {largo1:0.###} m x {largo2:0.###} m = {kilos:N2} kg";
        return new ResultadoPlaca(kilos, cobraCorte, corte, desc);
    }
}

/// <summary>
/// En Comercial la placa (y los perfiles) tienen precio y costo POR PIEZA ENTERA.
/// CIMPORTEEXTRA1 = kg por pieza, CIMPORTEEXTRA2 = metros por pieza. Se vende la fracción:
/// piezas = kg ÷ kg por pieza (redondeo a 6, igual que agregaMovtoExterno de la v3).
/// </summary>
public static class ConversionPiezas
{
    public static decimal PiezasDesdeKilos(decimal kilos, decimal kilosPorPieza)
    {
        if (kilosPorPieza <= 0m) throw new ReglaNegocioException("El producto no tiene kilos por pieza (Importe extra 1) en Comercial.");
        return Math.Round(kilos / kilosPorPieza, Dinero.DecimalesCantidad, MidpointRounding.AwayFromZero);
    }

    public static decimal PiezasDesdeMetros(decimal metros, decimal metrosPorPieza)
    {
        if (metrosPorPieza <= 0m) throw new ReglaNegocioException("El producto no tiene metros por pieza (Importe extra 2) en Comercial.");
        return Math.Round(metros / metrosPorPieza, Dinero.DecimalesCantidad, MidpointRounding.AwayFromZero);
    }
}
