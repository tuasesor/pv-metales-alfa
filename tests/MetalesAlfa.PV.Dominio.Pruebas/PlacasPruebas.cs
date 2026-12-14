using MetalesAlfa.PV.Dominio.Comun;
using MetalesAlfa.PV.Dominio.Placas;

namespace MetalesAlfa.PV.Dominio.Pruebas;

public class PlacasPruebas
{
    private static readonly Calibre UnCuarto = new(4, "1/4\"", "PL5204", "SC04", 0.20m);
    private static readonly Material Acero = Material.Acero(Porcentaje.Cero);

    [Fact]
    public void Placa_4x8_un_cuarto_dos_piezas_igual_que_la_v3()
    {
        var r = CalculadoraPlacas.Calcular(Acero, UnCuarto, FormaPieza.Rectangular, 1.22m, 2.44m, 2);
        Assert.Equal(297.68m, r.Kilos);
        Assert.True(r.CobraCorte);
        Assert.Equal(7.32m, r.CantidadCorte);
        Assert.Equal("2 Pz Placa 1/4\" x 1.22 m x 2.44 m = 297.68 kg", r.Descripcion);
    }

    [Fact]
    public void Factor_editable_por_material()
    {
        var acero1246 = Acero with { FactorKgM2Por16 = 12.46m };
        var r = CalculadoraPlacas.Calcular(acero1246, UnCuarto, FormaPieza.Rectangular, 1m, 1m, 1);
        Assert.Equal(49.84m, r.Kilos);
    }

    [Fact]
    public void Merma_se_suma_al_peso()
    {
        var r = CalculadoraPlacas.Calcular(Material.Acero(Porcentaje.DesdePuntos(3)), UnCuarto, FormaPieza.Rectangular, 1m, 1m, 1);
        Assert.Equal(51.50m, r.Kilos);
    }

    [Fact]
    public void Pieza_chica_no_cobra_corte()
    {
        var r = CalculadoraPlacas.Calcular(Acero, UnCuarto, FormaPieza.Rectangular, 0.20m, 0.15m, 3);
        Assert.False(r.CobraCorte);
        Assert.Equal(0m, r.CantidadCorte);
    }

    [Fact]
    public void Rueda_usa_diametro_y_circunferencia()
    {
        var r = CalculadoraPlacas.Calcular(Acero, UnCuarto, FormaPieza.Circular, 0.5m, 0m, 2);
        Assert.Equal(25m, r.Kilos);                 // 0.5 × 0.5 × 4 × 12.5 × 2
        Assert.Equal(3.1416m, r.CantidadCorte);     // 0.5 × 3.1416 × 2
    }

    [Theory]
    [InlineData(4, 0, 1.219)]
    [InlineData(8, 0, 2.438)]
    [InlineData(0, 6, 0.152)]
    public void Pies_y_pulgadas_a_metros(int pies, decimal pulgadas, decimal metros) =>
        Assert.Equal(metros, Medida.DesdePiesPulgadas(pies, pulgadas));

    [Fact]
    public void Medidas_invalidas_fallan() =>
        Assert.Throws<ReglaNegocioException>(() => CalculadoraPlacas.Calcular(Acero, UnCuarto, FormaPieza.Rectangular, 0m, 1m, 1));
}

public class PiezasYCostosPruebas
{
    [Fact]
    public void Kilos_a_fraccion_de_pieza_con_6_decimales()
    {
        // PL5204: 467.20 kg por hoja; precio por hoja 9,660.29
        var pz = MetalesAlfa.PV.Dominio.Placas.ConversionPiezas.PiezasDesdeKilos(297.68m, 467.20m);
        Assert.Equal(0.637158m, pz);
        Assert.Equal(6155.13m, MetalesAlfa.PV.Dominio.Comun.Dinero.Importe(pz * 9660.29m));
        Assert.Equal(0.028682m, MetalesAlfa.PV.Dominio.Placas.ConversionPiezas.PiezasDesdeKilos(13.4m, 467.20m));
        Assert.Throws<MetalesAlfa.PV.Dominio.Comun.ReglaNegocioException>(() =>
            MetalesAlfa.PV.Dominio.Placas.ConversionPiezas.PiezasDesdeKilos(10m, 0m));
    }

    [Fact]
    public void Costo_vigente_respeta_fecha_de_inicio_y_historial()
    {
        var h = new[]
        {
            new MetalesAlfa.PV.Dominio.Costos.FilaCosto("pl5204", "", new DateOnly(2027, 1, 1), 7613.2313m),
            new MetalesAlfa.PV.Dominio.Costos.FilaCosto("PL5204", "", new DateOnly(2027, 3, 1), 8100m),
        };
        var V = MetalesAlfa.PV.Dominio.Costos.ReglasCostos.Vigente;
        Assert.Equal("PL5204", h[0].CodigoProducto);
        Assert.Null(V(h, new DateOnly(2027, 2, 1), null));
        Assert.Null(V(h, new DateOnly(2026, 12, 31), new DateOnly(2027, 1, 1)));
        Assert.Equal(7613.2313m, V(h, new DateOnly(2027, 2, 1), new DateOnly(2027, 1, 1)));
        Assert.Equal(8100m, V(h, new DateOnly(2027, 3, 1), new DateOnly(2027, 1, 1)));
    }
}

public class CapturaCantidadPruebas
{
    private static readonly decimal Kg = 467.20m, M = 6.10m;

    [Fact]
    public void Campos_segun_factores_del_producto()
    {
        Assert.Equal((true, true), MetalesAlfa.PV.Dominio.Placas.ConversionPiezas.CamposCaptura(Kg, M));   // placa: kg y metros
        Assert.Equal((false, true), MetalesAlfa.PV.Dominio.Placas.ConversionPiezas.CamposCaptura(0, M));   // solo metros: omite kg
        Assert.Equal((false, false), MetalesAlfa.PV.Dominio.Placas.ConversionPiezas.CamposCaptura(0, 0));  // candado: no se detiene
    }

    [Fact]
    public void Recalcula_desde_cualquier_campo()
    {
        var R = MetalesAlfa.PV.Dominio.Placas.ConversionPiezas.Recalcular;
        Assert.Equal((0.637158m, 297.68m, 3.887m), R(MetalesAlfa.PV.Dominio.Placas.CampoCantidad.Kilos, 297.68m, Kg, M));
        Assert.Equal((0.5m, 233.60m, 3.05m), R(MetalesAlfa.PV.Dominio.Placas.CampoCantidad.Metros, 3.05m, Kg, M));
        Assert.Equal((2m, 0m, 0m), R(MetalesAlfa.PV.Dominio.Placas.CampoCantidad.Piezas, 2m, 0m, 0m));
    }
}
