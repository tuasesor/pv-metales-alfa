using MetalesAlfa.PV.Dominio.Autorizacion;
using MetalesAlfa.PV.Dominio.Comun;
using MetalesAlfa.PV.Dominio.Documentos;
using MetalesAlfa.PV.Dominio.Domicilios;
using MetalesAlfa.PV.Dominio.Impuestos;

namespace MetalesAlfa.PV.Dominio.Pruebas;

public class AutorizacionYDomiciliosPruebas
{
    private static readonly Porcentaje Iva16 = Porcentaje.DesdePuntos(16);

    [Fact]
    public void Descuento_maximo_es_hasta_el_costo()
    {
        var p = new Partida("PL5204", "Placa", 1m, 28.50m, Iva16) { CostoUnitario = 23.10m };
        Assert.Equal(18.95m, Math.Round(AnalisisDescuento.DescuentoMaximo(p)!.Value.Puntos, 2));
        Assert.False(AnalisisDescuento.QuedaBajoCosto(p, Porcentaje.DesdePuntos(18)));
        Assert.True(AnalisisDescuento.QuedaBajoCosto(p, Porcentaje.DesdePuntos(19)));
    }

    [Fact]
    public void Servicio_sin_costo_no_tiene_maximo()
    {
        var p = new Partida("SC04", "Corte", 7.32m, 35m, Iva16) { EsServicio = true };
        Assert.Null(AnalisisDescuento.DescuentoMaximo(p));
        Assert.Null(AnalisisDescuento.Analizar(p).MargenPorcentaje);
    }

    [Fact]
    public void Credito_excedido()
    {
        var c = new CreditoCliente(80000m, 71350m);
        Assert.Equal(8650m, c.Disponible);
        Assert.False(c.Alcanza(21634.20m));
        Assert.Equal(12984.20m, c.Excedente(21634.20m));
        Assert.Equal(92984.20m, c.LimiteNecesario(21634.20m));
    }

    [Theory]
    [InlineData(OrigenIva.Fijo, 16)]
    [InlineData(OrigenIva.Cliente, 8)]
    [InlineData(OrigenIva.Producto, 16)] // el producto no trae dato → fija
    public void Origen_del_iva(OrigenIva origen, decimal esperado)
    {
        var r = new ResolutorIva(origen, Iva16);
        Assert.Equal(esperado, r.Resolver(ivaEmpresa: 16m, ivaCliente: 8m, ivaProducto: null).Puntos);
    }

    [Fact]
    public void Misma_direccion_escrita_distinto_tiene_la_misma_llave()
    {
        var a = new Direccion("Av del Mar", "#1820", "", "Tellería", "82017", "Mazatlán", "Mazatlán", "Sinaloa");
        var b = new Direccion("AVENIDA DEL MAR", "1820", "", "TELLERIA", "82017", "MAZATLAN", "MAZATLAN", "SINALOA");
        Assert.Equal(a.Llave, b.Llave);
        Assert.NotEqual(a.Llave, (b with { NumeroInterior = "2" }).Llave);
    }

    [Fact]
    public void Filtro_en_vivo_por_calle_o_telefono()
    {
        var d = new Direccion("AV. DEL MAR", "1820", "", "TELLERÍA", "82017", "MAZATLÁN", "MAZATLÁN", "SINALOA");
        Assert.True(NormalizadorDireccion.Coincide(d, "6691010101", "del mar tel"));
        Assert.True(NormalizadorDireccion.Coincide(d, "6691010101", "669101"));
        Assert.False(NormalizadorDireccion.Coincide(d, "6691010101", "tacuba"));
    }

    [Fact]
    public void Liga_de_google_maps()
    {
        var d = new Direccion("TACUBA", "74", "A", "LOMAS DEL PEDREGAL", "82050", "MAZATLÁN", "MAZATLÁN", "SINALOA");
        Assert.StartsWith("https://www.google.com/maps/search/?api=1&query=TACUBA%2074", d.LigaGoogleMaps);
    }

    [Fact]
    public void Referencias_de_entrega_maximo_60()
    {
        Assert.Equal(60, DatosEnvio.Crear("x", "1", new string('A', 60), 1m).Referencias.Length);
        Assert.Throws<ReglaNegocioException>(() => DatosEnvio.Crear("x", "1", new string('A', 61), 1m));
    }
}
