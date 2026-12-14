using Dapper;
using MetalesAlfa.PV.Dominio.Comun;
using MetalesAlfa.PV.Dominio.Documentos;
using MetalesAlfa.PV.Dominio.Seguridad;
using Microsoft.Data.SqlClient;

namespace MetalesAlfa.PV.Datos.Repositorios;

public sealed record ResumenDocumento(long Folio, DateTime FechaCrea, TipoDocumento TipoDocumento, string CodigoCliente,
    string Caja, EstadoDocumento Estado, MotivoRevision MotivosPendientes, decimal Total, string? NotaCaja);

/// <summary>
/// Guarda el documento completo en UNA transacción (corrige H5: en la v3 se guardaba por partes y se tragaban errores).
/// </summary>
public sealed class DocumentoRepositorio(Func<SqlConnection> conexionPV)
{
    public async Task GuardarAsync(Documento d, UsuarioPV usuario, string equipo, CancellationToken ct = default)
    {
        await using var cn = conexionPV();
        await cn.OpenAsync(ct);
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);

        var enc = new
        {
            TipoDocumento = (byte)d.Tipo, d.Credito, d.CodigoCliente, d.Caja, Estado = (byte)d.Estado,
            MotivosPendientes = (byte)d.MotivosPendientes, d.NotaCaja, d.ComentarioSupervisor,
            d.Importe, d.Descuento, d.Subtotal, d.Iva, d.Total, d.Kilos,
            IdUsuario = usuario.IdUsuarioComercial, usuario.CodigoAgente, Equipo = equipo, d.ErrorExportacion, d.Folio
        };

        long idDocumento;
        if (d.Folio == 0)
        {
            var r = await cn.QuerySingleAsync<(long Id, long Folio)>("""
                INSERT dbo.pv_Documentos (TipoDocumento, Credito, CodigoCliente, Caja, Estado, MotivosPendientes, NotaCaja,
                    ComentarioSupervisor, Importe, Descuento, Subtotal, Iva, Total, Kilos, IdUsuarioCrea, CodigoAgente, EquipoMod, ErrorExportacion)
                OUTPUT inserted.IdDocumento, inserted.Folio
                VALUES (@TipoDocumento, @Credito, @CodigoCliente, @Caja, @Estado, @MotivosPendientes, @NotaCaja,
                    @ComentarioSupervisor, @Importe, @Descuento, @Subtotal, @Iva, @Total, @Kilos, @IdUsuario, @CodigoAgente, @Equipo, @ErrorExportacion);
                """, enc, tx);
            idDocumento = r.Id;
            d.AsignarFolio(r.Folio);
        }
        else
        {
            idDocumento = await cn.QuerySingleOrDefaultAsync<long?>("""
                UPDATE dbo.pv_Documentos SET TipoDocumento = @TipoDocumento, Estado = @Estado, MotivosPendientes = @MotivosPendientes,
                    NotaCaja = @NotaCaja, ComentarioSupervisor = @ComentarioSupervisor, Importe = @Importe, Descuento = @Descuento,
                    Subtotal = @Subtotal, Iva = @Iva, Total = @Total, Kilos = @Kilos, IdUsuarioMod = @IdUsuario,
                    FechaMod = SYSDATETIME(), EquipoMod = @Equipo, ErrorExportacion = @ErrorExportacion
                OUTPUT inserted.IdDocumento
                WHERE Folio = @Folio;
                """, enc, tx) ?? throw new ReglaNegocioException($"No existe el folio {d.Folio}.");
            await cn.ExecuteAsync("DELETE dbo.pv_Movimientos WHERE IdDocumento = @idDocumento;", new { idDocumento }, tx);
        }

        var renglon = 0;
        foreach (var p in d.Partidas)
        {
            await cn.ExecuteAsync("""
                INSERT dbo.pv_Movimientos (IdDocumento, Renglon, CodigoProducto, Descripcion, Unidad, Cantidad, PrecioUnitario,
                    DescuentoSolicitado, Descuento, TasaIva, Importe, MontoDescuento, Subtotal, Iva, Total, CostoUnitario,
                    EsServicio, SePuedePartir, Kilos, Metros, Referencia)
                VALUES (@idDocumento, @renglon, @Codigo, @Descripcion, @Unidad, @Cantidad, @PrecioUnitario,
                    @DescSol, @Desc, @Tasa, @Importe, @MontoDescuento, @Subtotal, @Iva, @Total, @CostoUnitario,
                    @EsServicio, @SePuedePartir, @Kilos, @Metros, @Referencia);
                """, new
            {
                idDocumento, renglon = ++renglon, p.Codigo, p.Descripcion, p.Unidad, p.Cantidad, p.PrecioUnitario,
                DescSol = p.DescuentoSolicitado.Fraccion, Desc = p.Descuento.Fraccion, Tasa = p.TasaIva.Fraccion,
                p.Importe, p.MontoDescuento, p.Subtotal, p.Iva, p.Total, p.CostoUnitario, p.EsServicio, p.SePuedePartir,
                p.Kilos, p.Metros, p.Referencia
            }, tx);
        }

        foreach (var e in d.EventosPendientes())
            await cn.ExecuteAsync("INSERT dbo.pv_DocumentosLog (IdDocumento, Fecha, IdUsuario, Equipo, Descripcion) VALUES (@idDocumento, @Fecha, @IdUsuario, @Equipo, @Descripcion);",
                new { idDocumento, e.Fecha, e.IdUsuario, e.Equipo, e.Descripcion }, tx);

        await tx.CommitAsync(ct);
        d.MarcarEventosGuardados();
    }

    public async Task<Documento?> ObtenerAsync(long folio, CancellationToken ct = default)
    {
        await using var cn = conexionPV();
        using var multi = await cn.QueryMultipleAsync("""
            SELECT IdDocumento, Folio, TipoDocumento, Credito, CodigoCliente, Caja, Estado, MotivosPendientes, NotaCaja,
                   ComentarioSupervisor, ErrorExportacion, SerieComercial, FolioComercial
            FROM dbo.pv_Documentos WHERE Folio = @folio;
            SELECT m.* FROM dbo.pv_Movimientos m JOIN dbo.pv_Documentos d ON d.IdDocumento = m.IdDocumento
            WHERE d.Folio = @folio ORDER BY m.Renglon;
            """, new { folio });
        var e = await multi.ReadSingleOrDefaultAsync<FilaDocumento>();
        if (e is null) return null;
        var partidas = (await multi.ReadAsync<FilaMovimiento>()).Select(m =>
        {
            var p = new Partida(m.CodigoProducto, m.Descripcion, m.Cantidad, m.PrecioUnitario, Porcentaje.DesdeFraccion(m.TasaIva))
            {
                Unidad = m.Unidad, CostoUnitario = m.CostoUnitario, EsServicio = m.EsServicio, SePuedePartir = m.SePuedePartir,
                Kilos = m.Kilos, Metros = m.Metros, Referencia = m.Referencia
            };
            p.RestaurarDescuentos(Porcentaje.DesdeFraccion(m.DescuentoSolicitado), Porcentaje.DesdeFraccion(m.Descuento));
            return p;
        }).ToList();
        var docComercial = e.SerieComercial is null ? null : $"{e.SerieComercial}-{e.FolioComercial}";
        return Documento.Restaurar(e.Folio, (TipoDocumento)e.TipoDocumento, e.Credito, e.CodigoCliente, e.Caja,
            (EstadoDocumento)e.Estado, (MotivoRevision)e.MotivosPendientes, e.NotaCaja, e.ComentarioSupervisor,
            e.ErrorExportacion, docComercial, partidas);
    }

    /// <summary>Bandeja del supervisor (En revisión de todas las cajas) o «Devueltos a mi caja».</summary>
    public async Task<IReadOnlyList<ResumenDocumento>> ListarAsync(EstadoDocumento estado, string? caja = null, CancellationToken ct = default)
    {
        await using var cn = conexionPV();
        var filas = await cn.QueryAsync<(long Folio, DateTime FechaCrea, byte TipoDocumento, string CodigoCliente, string Caja,
            byte Estado, byte MotivosPendientes, decimal Total, string? NotaCaja)>("""
            SELECT Folio, FechaCrea, TipoDocumento, CodigoCliente, Caja, Estado, MotivosPendientes, Total, NotaCaja
            FROM dbo.pv_Documentos WHERE Estado = @estado AND (@caja IS NULL OR Caja = @caja) ORDER BY FechaCrea;
            """, new { estado = (byte)estado, caja });
        return filas.Select(f => new ResumenDocumento(f.Folio, f.FechaCrea, (TipoDocumento)f.TipoDocumento, f.CodigoCliente, f.Caja,
            (EstadoDocumento)f.Estado, (MotivoRevision)f.MotivosPendientes, f.Total, f.NotaCaja)).ToList();
    }

    public async Task MarcarExportadoAsync(long folio, int idDocumentoComercial, string serie, int folioComercial, CancellationToken ct = default)
    {
        await using var cn = conexionPV();
        await cn.ExecuteAsync("""
            UPDATE dbo.pv_Documentos SET IdDocumentoComercial = @idDocumentoComercial, SerieComercial = @serie, FolioComercial = @folioComercial
            WHERE Folio = @folio;
            """, new { folio, idDocumentoComercial, serie, folioComercial });
    }

    public async Task<IReadOnlyList<(DateTime Fecha, int IdUsuario, string Equipo, string Descripcion)>> BitacoraAsync(long folio)
    {
        await using var cn = conexionPV();
        var r = await cn.QueryAsync<(DateTime, int, string, string)>("""
            SELECT l.Fecha, l.IdUsuario, l.Equipo, l.Descripcion FROM dbo.pv_DocumentosLog l
            JOIN dbo.pv_Documentos d ON d.IdDocumento = l.IdDocumento WHERE d.Folio = @folio ORDER BY l.IdLog;
            """, new { folio });
        return r.ToList();
    }

    private sealed record FilaDocumento(long IdDocumento, long Folio, byte TipoDocumento, bool Credito, string CodigoCliente,
        string Caja, byte Estado, byte MotivosPendientes, string? NotaCaja, string? ComentarioSupervisor, string? ErrorExportacion,
        string? SerieComercial, int? FolioComercial);

    private sealed class FilaMovimiento
    {
        public string CodigoProducto { get; init; } = "";
        public string Descripcion { get; init; } = "";
        public string Unidad { get; init; } = "";
        public decimal Cantidad { get; init; }
        public decimal PrecioUnitario { get; init; }
        public decimal DescuentoSolicitado { get; init; }
        public decimal Descuento { get; init; }
        public decimal TasaIva { get; init; }
        public decimal? CostoUnitario { get; init; }
        public bool EsServicio { get; init; }
        public bool SePuedePartir { get; init; }
        public decimal Kilos { get; init; }
        public decimal Metros { get; init; }
        public string? Referencia { get; init; }
    }
}
