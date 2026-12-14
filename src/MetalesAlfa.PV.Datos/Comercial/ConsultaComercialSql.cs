using Dapper;
using MetalesAlfa.PV.Dominio.Autorizacion;
using MetalesAlfa.PV.Dominio.Domicilios;
using MetalesAlfa.PV.Dominio.Puertos;
using Microsoft.Data.SqlClient;

namespace MetalesAlfa.PV.Datos.Comercial;

/// <summary>
/// Lecturas a la empresa de Comercial. SOLO SELECT: toda escritura va por SDK (corrige H6).
/// Las columnas marcadas «VERIFICAR» se validan con sql\90_Verificar_Comercial.sql en el servidor real.
/// </summary>
public sealed class ConsultaComercialSql(Func<SqlConnection> conexionComercial, string codigoAlmacen = "1") : IConsultaComercial
{
    private const string SelectCliente = """
        SELECT c.CIDCLIENTEPROVEEDOR AS IdCliente, c.CCODIGOCLIENTE AS Codigo, c.CRAZONSOCIAL AS RazonSocial, c.CRFC AS Rfc,
               ISNULL(d.CCODIGOPOSTAL, '') AS CodigoPostal, c.CLISTAPRECIOCLIENTE AS ListaPrecios,
               CAST(c.CLIMITECREDITOCLIENTE AS decimal(18,2)) AS LimiteCredito,
               CAST(CASE WHEN c.CLIMITECREDITOCLIENTE > 0 THEN 1 ELSE 0 END AS bit) AS PermiteCredito
        FROM admClientes c
        OUTER APPLY (SELECT TOP 1 CCODIGOPOSTAL FROM admDomicilios
                     WHERE CTIPOCATALOGO = 1 AND CTIPODIRECCION = 0 AND CIDCATALOGO = c.CIDCLIENTEPROVEEDOR
                     ORDER BY CIDDIRECCION DESC) d
        WHERE c.CESTATUS = 1 AND c.CTIPOCLIENTE IN (1, 2)
        """;

    public async Task<ClienteComercial?> ClienteAsync(string codigo, CancellationToken ct = default)
    {
        await using var cn = conexionComercial();
        return await cn.QuerySingleOrDefaultAsync<ClienteComercial>(SelectCliente + " AND c.CCODIGOCLIENTE = @codigo;", new { codigo = codigo.Trim().ToUpperInvariant() });
    }

    public async Task<IReadOnlyList<ClienteComercial>> BuscarClientesAsync(string texto, int maximo = 50, CancellationToken ct = default)
    {
        await using var cn = conexionComercial();
        var like = $"%{texto.Trim()}%";
        return (await cn.QueryAsync<ClienteComercial>(
            $"SELECT TOP (@maximo) * FROM ({SelectCliente} AND (c.CCODIGOCLIENTE LIKE @like OR c.CRAZONSOCIAL LIKE @like OR c.CRFC LIKE @like)) x ORDER BY RazonSocial;",
            new { maximo, like })).ToList();
    }

    public async Task<ProductoComercial?> ProductoAsync(string codigo, int listaPrecios, CancellationToken ct = default)
    {
        if (listaPrecios is < 1 or > 10) throw new ArgumentOutOfRangeException(nameof(listaPrecios));
        await using var cn = conexionComercial();
        // Columna de precio por lista: el número se valida arriba, no viene del usuario como texto.
        return await cn.QuerySingleOrDefaultAsync<ProductoComercial>($"""
            SELECT p.CIDPRODUCTO AS IdProducto, p.CCODIGOPRODUCTO AS Codigo, p.CNOMBREPRODUCTO AS Nombre,
                   ISNULL(u.CDESPLIEGUE, 'PZ') AS Unidad,
                   CAST(CASE WHEN p.CTIPOPRODUCTO = 3 THEN 1 ELSE 0 END AS bit) AS EsServicio,
                   CAST(p.CPRECIO{listaPrecios} AS decimal(18,6)) AS Precio,
                   CAST(NULLIF(p.CIMPUESTO1, 0) AS decimal(9,4)) AS TasaIvaPuntos,
                   CAST(cst.CCOSTOH AS decimal(18,6)) AS CostoComercial,    -- informativo: costo por pieza
                   CAST(ISNULL(p.CIMPORTEEXTRA1, 0) AS decimal(18,6)) AS KilosPorPieza,
                   CAST(ISNULL(p.CIMPORTEEXTRA2, 0) AS decimal(18,6)) AS MetrosPorPieza
            FROM admProductos p
            LEFT JOIN admUnidadesMedidaPeso u ON u.CIDUNIDAD = p.CIDUNIDADBASE
            OUTER APPLY (SELECT TOP 1 h.CCOSTOH FROM admCostosHistoricos h
                         JOIN admAlmacenes a ON a.CIDALMACEN = h.CIDALMACEN AND a.CCODIGOALMACEN = @codigoAlmacen
                         WHERE h.CIDPRODUCTO = p.CIDPRODUCTO ORDER BY h.CFECHACOSTOH DESC, h.CIDCOSTOH DESC) cst
            WHERE p.CSTATUSPRODUCTO = 1 AND p.CCODIGOPRODUCTO = @codigo;
            """, new { codigo = codigo.Trim().ToUpperInvariant(), codigoAlmacen });
    }

    public async Task<CreditoCliente> CreditoAsync(int idCliente, CancellationToken ct = default)
    {
        await using var cn = conexionComercial();
        // VERIFICAR contra el estado de cuenta de Comercial: cargos pendientes menos abonos sin aplicar.
        var r = await cn.QuerySingleAsync<(decimal Limite, decimal Saldo)>("""
            SELECT CAST(c.CLIMITECREDITOCLIENTE AS decimal(18,2)) AS Limite,
                   CAST(ISNULL((SELECT SUM(CASE d.CNATURALEZA WHEN 0 THEN d.CPENDIENTE WHEN 1 THEN -d.CPENDIENTE ELSE 0 END)
                                FROM admDocumentos d
                                WHERE d.CIDCLIENTEPROVEEDOR = c.CIDCLIENTEPROVEEDOR AND d.CCANCELADO = 0 AND d.CAFECTADO = 1), 0) AS decimal(18,2)) AS Saldo
            FROM admClientes c WHERE c.CIDCLIENTEPROVEEDOR = @idCliente;
            """, new { idCliente });
        return new CreditoCliente(r.Limite, r.Saldo);
    }

    public async Task<IReadOnlyList<DireccionComercial>> DireccionesClienteAsync(int idCliente, CancellationToken ct = default)
    {
        await using var cn = conexionComercial();
        var filas = await cn.QueryAsync<(int Tipo, string Calle, string NumExt, string NumInt, string Colonia, string CP,
            string Municipio, string Ciudad, string Estado, string Pais, string Telefono)>("""
            SELECT CTIPODIRECCION, CNOMBRECALLE, CNUMEROEXTERIOR, CNUMEROINTERIOR, CCOLONIA, CCODIGOPOSTAL,
                   CMUNICIPIO, CCIUDAD, CESTADO, CPAIS, CTELEFONO1
            FROM admDomicilios WHERE CTIPOCATALOGO = 1 AND CIDCATALOGO = @idCliente ORDER BY CTIPODIRECCION, CIDDIRECCION DESC;
            """, new { idCliente });
        return filas.Select(f => new DireccionComercial(f.Tipo,
            new Direccion(f.Calle, f.NumExt, f.NumInt, f.Colonia, f.CP, f.Municipio, f.Ciudad, f.Estado, f.Pais), f.Telefono)).ToList();
    }

    public async Task<DocumentoComercialEncontrado?> DocumentoPorReferenciaAsync(string codigoConcepto, string referencia, CancellationToken ct = default)
    {
        await using var cn = conexionComercial();
        return await cn.QuerySingleOrDefaultAsync<DocumentoComercialEncontrado>("""
            SELECT TOP 1 d.CIDDOCUMENTO AS IdDocumento, d.CSERIEDOCUMENTO AS Serie, CAST(d.CFOLIO AS decimal(18,0)) AS Folio,
                   CAST(d.CCANCELADO AS bit) AS Cancelado
            FROM admDocumentos d JOIN admConceptos c ON c.CIDCONCEPTODOCUMENTO = d.CIDCONCEPTODOCUMENTO
            WHERE c.CCODIGOCONCEPTO = @codigoConcepto AND d.CREFERENCIA = @referencia
            ORDER BY d.CIDDOCUMENTO DESC;
            """, new { codigoConcepto, referencia });
    }

    public async Task<IReadOnlyList<(string Codigo, string Nombre, decimal Costo)>> CostosActualesAsync(CancellationToken ct = default)
    {
        await using var cn = conexionComercial();
        var r = await cn.QueryAsync<(string, string, decimal)>("""
            SELECT p.CCODIGOPRODUCTO, p.CNOMBREPRODUCTO, CAST(ISNULL(cst.CCOSTOH, 0) AS decimal(18,6))
            FROM admProductos p
            OUTER APPLY (SELECT TOP 1 h.CCOSTOH FROM admCostosHistoricos h
                         JOIN admAlmacenes a ON a.CIDALMACEN = h.CIDALMACEN AND a.CCODIGOALMACEN = @codigoAlmacen
                         WHERE h.CIDPRODUCTO = p.CIDPRODUCTO ORDER BY h.CFECHACOSTOH DESC, h.CIDCOSTOH DESC) cst
            WHERE p.CSTATUSPRODUCTO = 1 AND p.CTIPOPRODUCTO <> 3
            ORDER BY p.CCODIGOPRODUCTO;
            """, new { codigoAlmacen });
        return r.ToList();
    }
}
