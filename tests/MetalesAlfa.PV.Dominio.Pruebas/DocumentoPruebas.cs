using MetalesAlfa.PV.Dominio.Comun;
using MetalesAlfa.PV.Dominio.Documentos;
using MetalesAlfa.PV.Dominio.Seguridad;
using static MetalesAlfa.PV.Dominio.Pruebas.Usuarios;

namespace MetalesAlfa.PV.Dominio.Pruebas;

public class DocumentoPruebas
{
    private static readonly Porcentaje Iva16 = Porcentaje.DesdePuntos(16);

    private static (Documento doc, Partida placa, Partida angulo) Nuevo()
    {
        var d = new Documento(TipoDocumento.Remision, credito: true, "cl0458", "CAJA-02");
        var placa = new Partida("pl5204", "Placa A36 1/4\"", 297.68m, 28.50m, Iva16) { CostoUnitario = 23.10m, SePuedePartir = true, Kilos = 297.68m };
        var angulo = new Partida("ANG-1414", "Ángulo 1 1/4\" x 1/8\"", 10m, 342m, Iva16) { CostoUnitario = 298.40m };
        d.AgregarPartida(placa, Cajero);
        d.AgregarPartida(angulo, Cajero);
        return (d, placa, angulo);
    }

    [Fact]
    public void Calcula_importes_e_iva_al_centavo()
    {
        var (d, placa, angulo) = Nuevo();
        Assert.Equal("PL5204", placa.Codigo);
        Assert.Equal("CL0458", d.CodigoCliente);
        Assert.Equal(8483.88m, placa.Importe);
        Assert.Equal(1357.42m, placa.Iva);
        Assert.Equal(3420m, angulo.Importe);
        Assert.Equal(11903.88m, d.Subtotal);
        Assert.Equal(1904.62m, d.Iva);
        Assert.Equal(13808.50m, d.Total);
    }

    [Fact]
    public void H2_el_iva_es_16_por_ciento_y_no_0_16()
    {
        // Documento 38 de la v3: subtotal 217,602.81 guardó IVA 348.16 (0.16 %).
        var p = new Partida("X", "X", 1m, 217602.81m, Iva16);
        Assert.Equal(34816.45m, p.Iva);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    public void Porcentaje_fuera_de_rango_falla(decimal puntos) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Porcentaje.DesdePuntos(puntos));

    [Fact]
    public void Cajero_solo_solicita_descuento_y_no_puede_guardar_sin_revision()
    {
        var (d, placa, _) = Nuevo();
        d.SolicitarDescuento(placa, Porcentaje.DesdePuntos(8), Cajero);
        Assert.Equal(0m, placa.Descuento.Fraccion);
        Assert.Equal(0.08m, placa.DescuentoSolicitado.Fraccion);
        Assert.Equal(MotivoRevision.Descuento, d.MotivosPendientes);
        Assert.Throws<ReglaNegocioException>(() => d.Guardar(Cajero));
        Assert.Throws<ReglaNegocioException>(() => d.AplicarDescuento(placa, Porcentaje.DesdePuntos(8), Cajero));
    }

    [Fact]
    public void Flujo_completo_caja_supervisor_caja_exportado()
    {
        var (d, placa, angulo) = Nuevo();
        d.SolicitarDescuento(angulo, Porcentaje.DesdePuntos(8), Cajero);
        d.EnviarARevision(Cajero, "Cliente pide 8%");
        Assert.Equal(EstadoDocumento.EnRevision, d.Estado);

        // El cajero ya no puede tocarlo mientras está en revisión.
        Assert.Throws<ReglaNegocioException>(() => d.QuitarPartida(placa, Cajero));

        d.AplicarDescuento(angulo, Porcentaje.DesdePuntos(8), Supervisor);
        d.AutorizarYDevolver(Supervisor, "Autorizado 8%");
        Assert.Equal(EstadoDocumento.DevueltoACaja, d.Estado);
        Assert.Equal(273.60m, d.Descuento);

        d.AsignarFolio(1045);
        d.Guardar(Cajero);
        d.IniciarExportacion(Cajero);
        Assert.Equal("PV4-1045", d.ReferenciaComercial);
        Assert.True(d.ReferenciaComercial.Length <= 20);
        d.ConfirmarExportacion(Cajero, "RCR-1022");
        Assert.Equal(EstadoDocumento.Exportado, d.Estado);
        Assert.True(d.Bitacora.Count >= 5);
    }

    [Fact]
    public void Supervisor_puede_terminar_el_documento_el_mismo()
    {
        var (d, _, angulo) = Nuevo();
        d.SolicitarDescuento(angulo, Porcentaje.DesdePuntos(5), Cajero);
        d.EnviarARevision(Cajero, null);
        d.Guardar(Supervisor);
        Assert.Equal(EstadoDocumento.Guardado, d.Estado);
    }

    [Fact]
    public void Descuento_bajo_costo_pide_confirmacion()
    {
        var (d, _, angulo) = Nuevo();
        // 342 × 0.85 = 290.70 < 298.40
        Assert.Throws<ReglaNegocioException>(() => d.AplicarDescuento(angulo, Porcentaje.DesdePuntos(15), Supervisor));
        d.AplicarDescuento(angulo, Porcentaje.DesdePuntos(15), Supervisor, confirmaBajoCosto: true);
        Assert.Equal(0.15m, angulo.Descuento.Fraccion);
    }

    [Fact]
    public void Rechazar_quita_descuentos_y_devuelve()
    {
        var (d, _, angulo) = Nuevo();
        d.SolicitarDescuento(angulo, Porcentaje.DesdePuntos(8), Cajero);
        d.EnviarARevision(Cajero, null);
        d.AplicarDescuento(angulo, Porcentaje.DesdePuntos(8), Supervisor);
        d.Rechazar(Supervisor, "Sin descuento");
        Assert.Equal(0m, d.Descuento);
        Assert.Equal(EstadoDocumento.DevueltoACaja, d.Estado);
    }

    [Fact]
    public void Credito_excedido_obliga_a_revision()
    {
        var (d, _, _) = Nuevo();
        d.MarcarCreditoExcedido();
        Assert.Throws<ReglaNegocioException>(() => d.Guardar(Cajero));
    }

    [Fact]
    public void Cancelar_exportado_exige_cancelar_primero_en_Comercial()
    {
        var (d, _, _) = Nuevo();
        d.AsignarFolio(7);
        d.Guardar(Cajero);
        d.IniciarExportacion(Cajero);
        d.ConfirmarExportacion(Cajero, "RCR-1");
        Assert.Throws<ReglaNegocioException>(() => d.Cancelar(Cajero, "x", true));
        Assert.Throws<ReglaNegocioException>(() => d.Cancelar(Supervisor, "x", canceladoEnComercial: false));
        d.Cancelar(Supervisor, "Cliente desistió", canceladoEnComercial: true);
        Assert.Equal(EstadoDocumento.Cancelado, d.Estado);
    }

    [Fact]
    public void H1_no_se_exporta_sin_folio()
    {
        var (d, _, _) = Nuevo();
        d.Guardar(Cajero);
        Assert.Throws<ReglaNegocioException>(() => d.IniciarExportacion(Cajero));
    }

    [Fact]
    public void Error_de_exportacion_se_puede_reintentar()
    {
        var (d, _, _) = Nuevo();
        d.AsignarFolio(9);
        d.Guardar(Cajero);
        d.IniciarExportacion(Cajero);
        d.FallarExportacion(Cajero, "SDK -1");
        Assert.Equal(EstadoDocumento.ErrorExportacion, d.Estado);
        d.IniciarExportacion(Cajero);
        Assert.Equal(EstadoDocumento.Exportando, d.Estado);
    }

    [Theory]
    [InlineData("supervisor", null, Rol.Administrador)]
    [InlineData("MARIA", null, Rol.Cajero)]
    [InlineData("ROCIO", Rol.Supervisor, Rol.Supervisor)]
    public void Rol_por_omision(string usuario, Rol? configurado, Rol esperado) =>
        Assert.Equal(esperado, UsuarioPV.RolPorOmision(usuario, configurado));

    [Theory]
    [InlineData(Rol.Cajero, Accion.AplicarDescuento, false)]
    [InlineData(Rol.Cajero, Accion.Cancelar, false)]
    [InlineData(Rol.Cajero, Accion.Exportar, true)]
    [InlineData(Rol.Supervisor, Accion.Cancelar, true)]
    [InlineData(Rol.Supervisor, Accion.Configurar, false)]
    [InlineData(Rol.Administrador, Accion.Configurar, true)]
    public void Matriz_de_permisos(Rol rol, Accion accion, bool puede) =>
        Assert.Equal(puede, PoliticaPermisos.Puede(rol, accion));
}
