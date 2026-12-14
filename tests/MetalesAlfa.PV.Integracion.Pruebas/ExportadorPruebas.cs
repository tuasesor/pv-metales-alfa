using MetalesAlfa.PV.Comercial;
using MetalesAlfa.PV.Dominio.Autorizacion;
using MetalesAlfa.PV.Dominio.Comun;
using MetalesAlfa.PV.Dominio.Documentos;
using MetalesAlfa.PV.Dominio.Domicilios;
using MetalesAlfa.PV.Dominio.Puertos;
using MetalesAlfa.PV.Dominio.Seguridad;

namespace MetalesAlfa.PV.Integracion.Pruebas;

public class ExportadorPruebas
{
    private static readonly UsuarioPV Supervisor = new(3, "ROCIO", Rol.Supervisor, "03");

    private sealed class SdkFalso : ISdkComercial
    {
        public List<string> Llamadas { get; } = [];
        public List<MovimientoSdk> Movimientos { get; } = [];
        public Dictionary<string, string> Datos { get; } = [];
        public bool FallarEnMovimiento { get; init; }
        public Task IniciarSesionAsync(string u, string c, string r) => Task.CompletedTask;
        public Task<int> AltaDocumentoAsync(EncabezadoSdk e) { Llamadas.Add($"alta {e.CodigoConcepto} {e.Referencia}"); return Task.FromResult(900); }
        public Task AltaMovimientoAsync(int id, MovimientoSdk m)
        {
            if (FallarEnMovimiento && m.Consecutivo == 2) throw new ErrorSdkException(5, "fAltaMovimientoCDesct", "Producto no existe");
            Movimientos.Add(m); return Task.CompletedTask;
        }
        public Task FijarDatosDocumentoAsync(int id, IReadOnlyDictionary<string, string> d) { foreach (var kv in d) Datos[kv.Key] = kv.Value; return Task.CompletedTask; }
        public Task AltaDireccionEnvioDocumentoAsync(int id, Direccion d, string? t) { Llamadas.Add("dir-doc"); return Task.CompletedTask; }
        public Task AltaDireccionEnvioClienteAsync(int id, Direccion d, string? t) { Llamadas.Add("dir-cliente"); return Task.CompletedTask; }
        public Task<(string Serie, int Folio)> SerieFolioAsync(int id) => Task.FromResult(("RCR", 1030));
        public Task BorrarDocumentoAsync(int id) { Llamadas.Add($"borrar {id}"); return Task.CompletedTask; }
        public Task CancelarAsync(string c, string s, int f) => Task.CompletedTask;
        public Task CambiarLimiteCreditoAsync(string c, decimal l) => Task.CompletedTask;
        public Task<decimal> ExistenciaAsync(string c, string a, DateTime f) => Task.FromResult(0m);
    }

    private sealed class ConsultaFalsa(DocumentoComercialEncontrado? existente) : IConsultaComercial
    {
        public Task<ClienteComercial?> ClienteAsync(string c, CancellationToken ct) => Task.FromResult<ClienteComercial?>(null);
        public Task<IReadOnlyList<ClienteComercial>> BuscarClientesAsync(string t, int m, CancellationToken ct) => Task.FromResult<IReadOnlyList<ClienteComercial>>([]);
        public Task<ProductoComercial?> ProductoAsync(string c, int l, CancellationToken ct) => Task.FromResult<ProductoComercial?>(null);
        public Task<CreditoCliente> CreditoAsync(int i, CancellationToken ct) => Task.FromResult(new CreditoCliente(0, 0));
        public Task<IReadOnlyList<DireccionComercial>> DireccionesClienteAsync(int i, CancellationToken ct) => Task.FromResult<IReadOnlyList<DireccionComercial>>([]);
        public Task<DocumentoComercialEncontrado?> DocumentoPorReferenciaAsync(string c, string r, CancellationToken ct) => Task.FromResult(existente);
        public Task<IReadOnlyList<(string Codigo, string Nombre, decimal Costo)>> CostosActualesAsync(CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<(string, string, decimal)>>([]);
    }

    private static SolicitudExportacion Solicitud(DatosEnvio? envio = null, Direccion? dir = null, int? idCliente = null)
    {
        var d = new Documento(TipoDocumento.Remision, true, "CL0458", "CAJA-02");
        var iva = Porcentaje.DesdePuntos(16);
        d.AgregarPartida(new Partida("PL5204", "Placa", 297.68m, 28.5m, iva) { Kilos = 297.68m, Referencia = "2 Pz Placa 1/4\"" }, Supervisor);
        var ang = new Partida("ANG-1414", "Ángulo", 10m, 342m, iva) { CostoUnitario = 298.40m };
        d.AgregarPartida(ang, Supervisor);
        d.AplicarDescuento(ang, Porcentaje.DesdePuntos(8), Supervisor);
        d.AsignarFolio(1045);
        return new SolicitudExportacion(d, "821", "RCR", "ESTRUCTURAS DEL PACIFICO", "03", "1", "CAJA-02", "ROCIO", envio, dir, idCliente);
    }

    [Fact]
    public async Task Exporta_con_descuento_en_puntos_y_datos_de_envio()
    {
        var sdk = new SdkFalso();
        var envio = DatosEnvio.Crear("ing. ruiz", "6691010101", "porton negro frente a gasolinera", 297.68m);
        var dir = new Direccion("AV DEL MAR", "1820", "", "TELLERIA", "82017", "MAZATLAN", "MAZATLAN", "SINALOA");
        var r = await new ExportadorComercial(sdk, new ConsultaFalsa(null)).ExportarAsync(Solicitud(envio, dir));

        Assert.False(r.YaExistia);
        Assert.Equal("RCR-1030", r.Texto);
        Assert.Equal("alta 821 PV4-1045", sdk.Llamadas[0]);
        Assert.Equal(8m, sdk.Movimientos[1].PorcentajeDescuentoPuntos);
        Assert.Equal(273.60m, sdk.Movimientos[1].ImporteDescuento);
        Assert.Equal(297.68m, sdk.Movimientos[0].Kilos);
        Assert.Equal("PORTON NEGRO FRENTE A GASOLINERA", sdk.Datos["CCUENTAMENSAJERIA"]);
        Assert.Equal("ING. RUIZ", sdk.Datos["CDESTINATARIO"]);
        Assert.Equal("1045", sdk.Datos["CIMPORTEEXTRA3"]);
        Assert.Contains("dir-doc", sdk.Llamadas);
        Assert.DoesNotContain("dir-cliente", sdk.Llamadas); // casilla desmarcada por omisión
    }

    [Fact]
    public async Task Si_ya_existe_en_Comercial_no_lo_duplica()
    {
        var sdk = new SdkFalso();
        var r = await new ExportadorComercial(sdk, new ConsultaFalsa(new DocumentoComercialEncontrado(500, "RCR", 1022, false)))
            .ExportarAsync(Solicitud());
        Assert.True(r.YaExistia);
        Assert.Equal(500, r.IdDocumento);
        Assert.Empty(sdk.Llamadas);
    }

    [Fact]
    public async Task Si_falla_un_movimiento_borra_el_documento_a_medias()
    {
        var sdk = new SdkFalso { FallarEnMovimiento = true };
        await Assert.ThrowsAsync<ErrorSdkException>(() => new ExportadorComercial(sdk, new ConsultaFalsa(null)).ExportarAsync(Solicitud()));
        Assert.Equal("borrar 900", sdk.Llamadas[^1]);
    }

    [Fact]
    public async Task Guarda_en_el_cliente_solo_si_se_marca()
    {
        var sdk = new SdkFalso();
        var dir = new Direccion("TACUBA", "74", "A", "LOMAS", "82050", "MAZATLAN", "MAZATLAN", "SINALOA");
        await new ExportadorComercial(sdk, new ConsultaFalsa(null)).ExportarAsync(Solicitud(dir: dir, idCliente: 7));
        Assert.Contains("dir-cliente", sdk.Llamadas);
    }
}
