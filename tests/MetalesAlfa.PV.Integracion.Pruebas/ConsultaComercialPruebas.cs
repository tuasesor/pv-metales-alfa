using Dapper;
using MetalesAlfa.PV.Datos.Comercial;
using Microsoft.Data.SqlClient;

namespace MetalesAlfa.PV.Integracion.Pruebas;

/// <summary>
/// Valida sintaxis y mapeo de las consultas a Comercial contra un esquema MÍNIMO de imitación
/// (solo las columnas que usa el POS, con los tipos de Comercial). La validación final es
/// sql\90_Verificar_Comercial.sql en el servidor real.
/// </summary>
public class ConsultaComercialPruebas(BaseDePruebas bd) : IClassFixture<BaseDePruebas>
{
    private async Task<ConsultaComercialSql> PrepararAsync()
    {
        await using (var m = new SqlConnection(bd.Maestra))
            await m.ExecuteAsync($"IF DB_ID('{bd.Nombre}_COM') IS NULL CREATE DATABASE [{bd.Nombre}_COM];");
        await using var cn = new SqlConnection(bd.ComercialFalsa);
        await cn.ExecuteAsync("""
            IF OBJECT_ID('admClientes') IS NULL BEGIN
            CREATE TABLE admClientes (CIDCLIENTEPROVEEDOR int, CCODIGOCLIENTE varchar(30), CRAZONSOCIAL varchar(60), CRFC varchar(20),
                CLISTAPRECIOCLIENTE int, CLIMITECREDITOCLIENTE float, CESTATUS int, CTIPOCLIENTE int);
            CREATE TABLE admDomicilios (CIDDIRECCION int, CIDCATALOGO int, CTIPOCATALOGO int, CTIPODIRECCION int, CNOMBRECALLE varchar(60),
                CNUMEROEXTERIOR varchar(30), CNUMEROINTERIOR varchar(30), CCOLONIA varchar(60), CCODIGOPOSTAL varchar(6), CMUNICIPIO varchar(60),
                CCIUDAD varchar(60), CESTADO varchar(60), CPAIS varchar(60), CTELEFONO1 varchar(15));
            CREATE TABLE admProductos (CIDPRODUCTO int, CCODIGOPRODUCTO varchar(30), CNOMBREPRODUCTO varchar(60), CTIPOPRODUCTO int,
                CPRECIO1 float, CPRECIO2 float, CPRECIO3 float, CPRECIO4 float, CPRECIO5 float, CPRECIO6 float, CPRECIO7 float,
                CPRECIO8 float, CPRECIO9 float, CPRECIO10 float, CIMPUESTO1 float, CIDUNIDADBASE int, CSTATUSPRODUCTO int,
                CIMPORTEEXTRA1 float, CIMPORTEEXTRA2 float);
            CREATE TABLE admUnidadesMedidaPeso (CIDUNIDAD int, CDESPLIEGUE varchar(3));
            CREATE TABLE admAlmacenes (CIDALMACEN int, CCODIGOALMACEN varchar(30));
            CREATE TABLE admCostosHistoricos (CIDCOSTOH int, CIDPRODUCTO int, CIDALMACEN int, CFECHACOSTOH datetime, CCOSTOH float);
            CREATE TABLE admConceptos (CIDCONCEPTODOCUMENTO int, CCODIGOCONCEPTO varchar(30));
            CREATE TABLE admDocumentos (CIDDOCUMENTO int, CIDCONCEPTODOCUMENTO int, CSERIEDOCUMENTO varchar(11), CFOLIO float,
                CREFERENCIA varchar(20), CCANCELADO int, CAFECTADO int, CNATURALEZA int, CPENDIENTE float, CIDCLIENTEPROVEEDOR int);
            INSERT admClientes VALUES (7, 'CL0458', 'ESTRUCTURAS DEL PACIFICO', 'EHP150312AB7', 2, 80000, 1, 1);
            INSERT admDomicilios VALUES (1, 7, 1, 0, 'AV EJERCITO MEXICANO', '1520', '', 'PALOS PRIETOS', '82010', 'MAZATLAN', 'MAZATLAN', 'SINALOA', 'MEXICO', '669');
            INSERT admDomicilios VALUES (2, 7, 1, 1, 'AV DEL MAR', '1820', '', 'TELLERIA', '82017', 'MAZATLAN', 'MAZATLAN', 'SINALOA', 'MEXICO', '');
            INSERT admUnidadesMedidaPeso VALUES (1, 'P31');
            INSERT admAlmacenes VALUES (1, '1');
            INSERT admProductos VALUES (10, 'PL5204', 'Placa 1/4" 5x20 (153x6.1mt 467.2)', 1, 9660.29, 9950.10, 0,0,0,0,0,0,0,0, 16, 1, 1, 467.20, 6.10);
            INSERT admCostosHistoricos VALUES (1, 10, 1, '2025-01-01', 7000), (2, 10, 1, '2025-09-11', 7613.2313);
            INSERT admConceptos VALUES (21, '821');
            INSERT admDocumentos VALUES (500, 21, 'RCR', 1022, 'PV4-1045', 0, 1, 0, 50000, 7), (501, 21, 'RCR', 1023, 'X', 0, 1, 0, 21350, 7),
                                        (502, 21, 'RCR', 1024, 'Y', 1, 1, 0, 9999, 7);
            END
            """);
        return new ConsultaComercialSql(() => new SqlConnection(bd.ComercialFalsa));
    }

    [ConSqlFact]
    public async Task Cliente_producto_credito_y_direcciones()
    {
        var q = await PrepararAsync();
        var c = (await q.ClienteAsync("cl0458"))!;
        Assert.Equal((7, "82010", 2, 80000m), (c.IdCliente, c.CodigoPostal, c.ListaPrecios, c.LimiteCredito));
        Assert.Single(await q.BuscarClientesAsync("pacifico"));

        var p = (await q.ProductoAsync("pl5204", 1))!;
        Assert.Equal((9660.29m, 7613.2313m, 16m, "P31", false), (p.Precio, p.CostoComercial, p.TasaIvaPuntos, p.Unidad, p.EsServicio));
        Assert.Equal((467.20m, 6.10m), (p.KilosPorPieza, p.MetrosPorPieza));
        var costos = await q.CostosActualesAsync();
        Assert.Equal(7613.2313m, costos.Single(c => c.Codigo == "PL5204").Costo);

        var credito = await q.CreditoAsync(7);
        Assert.Equal(71350m, credito.Saldo);       // el cancelado no cuenta
        Assert.Equal(8650m, credito.Disponible);

        var dirs = await q.DireccionesClienteAsync(7);
        Assert.Equal(2, dirs.Count);
        Assert.Equal("AV DEL MAR", dirs.Single(d => d.TipoDireccion == 1).Direccion.Calle);

        var doc = (await q.DocumentoPorReferenciaAsync("821", "PV4-1045"))!;
        Assert.Equal((500, "RCR", 1022m, false), (doc.IdDocumento, doc.Serie, doc.Folio, doc.Cancelado));
        Assert.Null(await q.DocumentoPorReferenciaAsync("821", "PV4-9999"));
    }
}
