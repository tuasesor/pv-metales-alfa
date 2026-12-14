using MetalesAlfa.PV.Dominio.Comun;
using MetalesAlfa.PV.Dominio.Documentos;

namespace MetalesAlfa.PV.Dominio.Autorizacion;

public sealed record RenglonAnalisis(
    Partida Partida,
    Porcentaje? DescuentoMaximo,
    decimal PrecioNeto,
    decimal? MargenPorcentaje,
    bool BajoCosto);

/// <summary>Descuento máximo = hasta el costo del producto (tipo de costo de Comercial, casi siempre promedio).</summary>
public static class AnalisisDescuento
{
    public static Porcentaje? DescuentoMaximo(Partida p)
    {
        if (p.CostoUnitario is not { } costo || p.PrecioUnitario <= 0m) return null;
        var max = 1m - costo / p.PrecioUnitario;
        return Porcentaje.DesdeFraccion(Math.Round(Math.Clamp(max, 0m, 1m), 6));
    }

    public static bool QuedaBajoCosto(Partida p, Porcentaje descuento) =>
        p.CostoUnitario is { } costo && p.PrecioUnitario * (1m - descuento.Fraccion) < costo;

    public static RenglonAnalisis Analizar(Partida p)
    {
        var neto = Dinero.Precio(p.PrecioUnitario * (1m - p.Descuento.Fraccion));
        decimal? margen = p.CostoUnitario is { } c && neto > 0m ? Math.Round((neto - c) / neto * 100m, 2) : null;
        return new RenglonAnalisis(p, DescuentoMaximo(p), neto, margen, QuedaBajoCosto(p, p.Descuento));
    }

    public static IReadOnlyList<RenglonAnalisis> Analizar(Documento d) => d.Partidas.Select(Analizar).ToList();

    /// <summary>Botón «Aplicar máximo sin pérdida»: el menor entre lo solicitado y el máximo por costo.</summary>
    public static Porcentaje MaximoSinPerdida(Partida p)
    {
        var max = DescuentoMaximo(p);
        if (max is null) return p.DescuentoSolicitado;
        return p.DescuentoSolicitado.Fraccion <= max.Value.Fraccion ? p.DescuentoSolicitado : max.Value;
    }
}

/// <summary>Crédito leído de Comercial. El aumento de límite se aplica por SDK, nunca por SQL directo.</summary>
public sealed record CreditoCliente(decimal Limite, decimal Saldo)
{
    public decimal Disponible => Limite - Saldo;
    public bool Alcanza(decimal total) => total <= Disponible;
    public decimal Excedente(decimal total) => Math.Max(0m, total - Disponible);
    /// <summary>Límite mínimo para que el documento pase.</summary>
    public decimal LimiteNecesario(decimal total) => Saldo + total;
}
