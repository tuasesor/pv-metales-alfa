using System.Globalization;
using MetalesAlfa.PV.Dominio.Documentos;
using MetalesAlfa.PV.Dominio.Domicilios;
using MetalesAlfa.PV.Dominio.Puertos;

namespace MetalesAlfa.PV.Comercial;

public sealed record SolicitudExportacion(
    Documento Documento,
    string CodigoConcepto,
    string Serie,
    string RazonSocial,
    string CodigoAgente,
    string CodigoAlmacen,
    string Equipo,
    string Usuario,
    DatosEnvio? Envio = null,
    Direccion? DireccionEnvio = null,
    int? IdClienteParaGuardarDireccion = null);

public sealed record ResultadoExportacion(int IdDocumento, string Serie, int Folio, bool YaExistia)
{
    public string Texto => $"{Serie}-{Folio}";
}

/// <summary>
/// Exporta un documento a Comercial sin duplicar (corrige H1):
/// 1. Busca por concepto + referencia PV4-folio; si ya existe, no lo vuelve a crear.
/// 2. Si falla un movimiento, borra el documento a medias.
/// </summary>
public sealed class ExportadorComercial(ISdkComercial sdk, IConsultaComercial consulta)
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public async Task<ResultadoExportacion> ExportarAsync(SolicitudExportacion s, CancellationToken ct = default)
    {
        var d = s.Documento;
        var referencia = d.ReferenciaComercial;

        var previo = await consulta.DocumentoPorReferenciaAsync(s.CodigoConcepto, referencia, ct);
        if (previo is { Cancelado: false })
            return new ResultadoExportacion(previo.IdDocumento, previo.Serie, (int)previo.Folio, YaExistia: true);

        var id = await sdk.AltaDocumentoAsync(new EncabezadoSdk(s.CodigoConcepto, s.Serie, DateTime.Today, d.CodigoCliente, s.CodigoAgente, referencia));
        try
        {
            var n = 0;
            foreach (var p in d.Partidas)
            {
                await sdk.AltaMovimientoAsync(id, new MovimientoSdk(++n, p.Codigo, s.CodigoAlmacen, p.Cantidad, p.PrecioUnitario,
                    p.Descuento.Puntos, p.MontoDescuento, p.Referencia, p.Kilos));
            }

            var datos = new Dictionary<string, string>
            {
                ["CRAZONSOCIAL"] = s.RazonSocial,
                ["CIMPORTEEXTRA3"] = d.Folio.ToString(Inv),
                ["CIMPORTEEXTRA4"] = d.Kilos.ToString(Inv),
                ["CTEXTOEXTRA1"] = s.Equipo,
                ["CTEXTOEXTRA2"] = s.Usuario,
                ["CPESO"] = (s.Envio?.PesoKg ?? d.Kilos).ToString(Inv)
            };
            if (s.Envio is { } e)
            {
                datos["CDESTINATARIO"] = e.Recibe;
                datos["CCUENTAMENSAJERIA"] = e.Referencias;   // así lo usan como «referencia» (máx. 60)
            }
            await sdk.FijarDatosDocumentoAsync(id, datos);
        }
        catch
        {
            try { await sdk.BorrarDocumentoAsync(id); } catch { /* se informa el error original */ }
            throw;
        }

        if (s.DireccionEnvio is { } dir)
        {
            await sdk.AltaDireccionEnvioDocumentoAsync(id, dir, s.Envio?.Telefono);
            if (s.IdClienteParaGuardarDireccion is { } idCliente)
                await sdk.AltaDireccionEnvioClienteAsync(idCliente, dir, s.Envio?.Telefono);
        }

        var (serie, folio) = await sdk.SerieFolioAsync(id);
        return new ResultadoExportacion(id, serie, folio, YaExistia: false);
    }
}
