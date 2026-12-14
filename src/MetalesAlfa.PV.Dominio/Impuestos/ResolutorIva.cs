using MetalesAlfa.PV.Dominio.Comun;

namespace MetalesAlfa.PV.Dominio.Impuestos;

/// <summary>De dónde sale la tasa de IVA (configuración general, decisión C1).</summary>
public enum OrigenIva { Fijo = 0, Empresa = 1, Cliente = 2, Producto = 3 }

public sealed class ResolutorIva(OrigenIva origen, Porcentaje tasaFija)
{
    public static ResolutorIva PorOmision => new(OrigenIva.Fijo, Porcentaje.DesdePuntos(16m));

    public OrigenIva Origen { get; } = origen;
    public Porcentaje TasaFija { get; } = tasaFija;

    /// <summary>Tasas en puntos tal como vienen de Comercial (16 = 16 %). Si la fuente no trae dato, se usa la fija.</summary>
    public Porcentaje Resolver(decimal? ivaEmpresa = null, decimal? ivaCliente = null, decimal? ivaProducto = null)
    {
        var valor = Origen switch
        {
            OrigenIva.Empresa => ivaEmpresa,
            OrigenIva.Cliente => ivaCliente,
            OrigenIva.Producto => ivaProducto,
            _ => null
        };
        return valor is > 0m ? Porcentaje.DesdePuntos(valor.Value) : TasaFija;
    }
}
