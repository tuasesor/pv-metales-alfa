using MetalesAlfa.PV.Dominio.Autorizacion;
using MetalesAlfa.PV.Dominio.Impuestos;
using MetalesAlfa.PV.Dominio.Puertos;
using MetalesAlfa.PV.Dominio.Seguridad;
using MetalesAlfa.PV.Ui.VistasModelo;

namespace MetalesAlfa.PV.Ui.Pruebas;

public class PrincipalVMPruebas
{
    private static readonly ClienteComercial Cliente = new(458, "CL0458", "ESTRUCTURAS", "EHP980512AB1", "82000", 1, 95000, true);

    private static PrincipalVM Nuevo(Rol rol = Rol.Cajero) =>
        new(new ComercialDemo(), new UsuarioPV(5, "MARIA", rol, "05"), "CAJA-02", ResolutorIva.PorOmision, Cliente);

    [Fact]
    public async Task Placa_en_kg_se_convierte_a_fraccion_de_pieza()
    {
        var vm = Nuevo();
        vm.CodigoCaptura = "pl5204";
        Assert.True(await vm.BuscarProductoAsync());
        Assert.Equal("PL5204", vm.CodigoCaptura);
        Assert.True(vm.KilosHabilitado && vm.MetrosHabilitado);
        vm.KilosCaptura = 297.68m;
        Assert.Equal((0.637158m, 3.887m), (vm.CantidadCaptura, vm.MetrosCaptura));
        vm.AgregarPartida();
        Assert.Single(vm.Partidas);
        Assert.Equal(6155.13m, vm.Documento.Importe);
        Assert.Equal("", vm.CodigoCaptura);
    }

    [Theory]
    [InlineData("PL5204", Rol.Cajero, new[] { CampoCaptura.Cantidad, CampoCaptura.Kilos, CampoCaptura.Metros, CampoCaptura.Agregar })]
    [InlineData("ANG-1414", Rol.Cajero, new[] { CampoCaptura.Cantidad, CampoCaptura.Metros, CampoCaptura.Agregar })]
    [InlineData("CAN-50", Rol.Cajero, new[] { CampoCaptura.Cantidad, CampoCaptura.Agregar })]
    [InlineData("CAN-50", Rol.Supervisor, new[] { CampoCaptura.Cantidad, CampoCaptura.Descuento, CampoCaptura.Agregar })]
    public async Task Enter_se_brinca_kg_y_metros_si_el_producto_no_los_maneja(string codigo, Rol rol, CampoCaptura[] esperado)
    {
        var vm = Nuevo(rol);
        vm.CodigoCaptura = codigo;
        await vm.BuscarProductoAsync();
        var recorrido = new List<CampoCaptura>();
        var c = CampoCaptura.Codigo;
        do { c = vm.Siguiente(c); recorrido.Add(c); } while (c != CampoCaptura.Agregar);
        Assert.Equal(esperado, recorrido);
    }

    [Fact]
    public async Task Producto_inexistente_avisa_y_no_agrega()
    {
        var vm = Nuevo();
        vm.CodigoCaptura = "NOEXISTE";
        Assert.False(await vm.BuscarProductoAsync());
        Assert.True(vm.MensajeEsError);
        vm.AgregarPartida();
        Assert.Empty(vm.Partidas);
    }

    [Fact]
    public async Task Cajero_que_captura_descuento_solo_lo_solicita()
    {
        var vm = Nuevo();
        vm.CodigoCaptura = "CAN-50";
        await vm.BuscarProductoAsync();
        vm.CantidadCaptura = 3;
        vm.DescuentoCaptura = 10;
        vm.AgregarPartida();
        var p = vm.Documento.Partidas.Single();
        Assert.Equal((10m, 0m), (p.DescuentoSolicitado.Puntos, p.Descuento.Puntos));
        Assert.False(vm.PuedeDescontar);
    }

    [Fact]
    public async Task Login_valida_campos_y_avisa_errores()
    {
        MetalesAlfa.PV.Dominio.Seguridad.UsuarioPV? entro = null;
        var vm = new LoginVM((u, p, c) => u == "SUPERVISOR" ? Task.FromResult(new UsuarioPV(1, u, Rol.Administrador, "01"))
                                                         : throw new InvalidOperationException("Usuario o contraseña incorrectos según Comercial."),
                             ["CAJA-01", "CAJA-02"], "CAJA-02");
        vm.Entro += (u, _) => { entro = u; return Task.CompletedTask; };
        await vm.EntrarAsync();
        Assert.Equal("Escribe tu usuario de Comercial.", vm.Error);
        vm.Usuario = "maria"; vm.Contrasena = "x";
        Assert.Equal("MARIA", vm.Usuario);
        await vm.EntrarAsync();
        Assert.Contains("incorrectos", vm.Error);
        Assert.Equal("", vm.Contrasena);
        vm.Usuario = "supervisor";
        await vm.EntrarAsync();
        Assert.Equal(Rol.Administrador, entro!.Rol);
        Assert.True(vm.Ocupado);                       // queda bloqueado mientras abre la principal
    }

    [Fact]
    public async Task Configuracion_solo_la_abre_un_administrador()
    {
        var abrio = false;
        var vm = new LoginVM((u, p, c) => Task.FromResult(new UsuarioPV(2, u, u == "SUPERVISOR" ? Rol.Administrador : Rol.Cajero, "01")),
                             ["CAJA-01"], "CAJA-01");
        vm.PideConfiguracion += () => abrio = true;
        await vm.AbrirConfiguracionAsync();
        Assert.False(abrio); Assert.Contains("Administrador", vm.Error);
        vm.Usuario = "maria"; vm.Contrasena = "x";
        await vm.AbrirConfiguracionAsync();
        Assert.False(abrio); Assert.Contains("Solo un Administrador", vm.Error);
        vm.Usuario = "supervisor"; vm.Contrasena = "x";
        await vm.AbrirConfiguracionAsync();
        Assert.True(abrio); Assert.False(vm.Ocupado);
    }

    [Fact]
    public async Task Mientras_valida_bloquea_y_dice_que_hace()
    {
        var tcs = new TaskCompletionSource<UsuarioPV>();
        var vm = new LoginVM((_, _, _) => tcs.Task, ["CAJA-01"], "CAJA-01") { Usuario = "SUPERVISOR", Contrasena = "x" };
        var t = vm.EntrarAsync();
        Assert.True(vm.Ocupado);
        Assert.False(vm.EntrarCommand.CanExecute(null));
        Assert.False(vm.AbrirConfiguracionCommand.CanExecute(null));
        Assert.Contains("Validando", vm.Estado);
        tcs.SetException(new InvalidOperationException("Comercial rechazó"));
        await t;
        Assert.False(vm.Ocupado); Assert.Null(vm.Estado);
    }
}

public class ConfiguracionVMPruebas
{
    private static ConfiguracionVM Nuevo(Func<Task<MetalesAlfa.PV.Datos.Migraciones.ResultadoMigracion>>? guardar = null) => new(null,
        (_, _) => Task.FromResult<IReadOnlyList<MetalesAlfa.PV.Ui.Servicios.EmpresaComercial>>(
            [new("METALES ALFA", @"C:\Compac\Empresas\adMetalesAlfa"), new("PRUEBAS", @"C:\Compac\Empresas\adPruebas")]),
        (_, _, _, _) => guardar is null ? Task.FromResult(new MetalesAlfa.PV.Datos.Migraciones.ResultadoMigracion(true, 0, 3, ["1", "2", "3"])) : guardar())
    { UsuarioSql = "sa", RutaEmpresa = "" };

    [Fact]
    public async Task No_guarda_sin_empresa_y_la_carga_de_CompacWAdmin()
    {
        var vm = Nuevo();
        await vm.GuardarAsync();
        Assert.True(vm.MensajeEsError);
        Assert.False(vm.Listo);
        await vm.ProbarAsync();
        Assert.Equal("adMetalesAlfa", vm.Empresa!.Base);   // coincide con la base por omisión
        Assert.Equal(@"C:\Compac\Empresas\adMetalesAlfa", vm.RutaEmpresa);
        await vm.GuardarAsync();
        Assert.True(vm.Listo);
        Assert.Contains("creada", vm.Resumen);
    }

    [Fact]
    public async Task No_permite_la_empresa_predeterminada()
    {
        var vm = Nuevo();
        await vm.ProbarAsync();
        vm.RutaEmpresa = @"C:\Compac\Empresas\adPredeterminada";
        vm.BaseComercial = "adPredeterminada";
        await vm.GuardarAsync();
        Assert.True(vm.MensajeEsError);
        Assert.False(vm.Listo);
        Assert.True(MetalesAlfa.PV.Ui.Servicios.EmpresaComercial.EsPredeterminada("Empresa Predeterminada"));
        Assert.Equal("adMetalesAlfa", MetalesAlfa.PV.Ui.Servicios.EmpresaComercial.BaseDe(@"C:\Compac\Empresas\adMetalesAlfa\"));
    }

    [Fact]
    public async Task Sin_permiso_pide_credenciales_elevadas_una_vez()
    {
        var vm = Nuevo(() => throw new MetalesAlfa.PV.Datos.Migraciones.RequierePermisosException("Sin permiso", new Exception()));
        await vm.ProbarAsync();
        vm.Caja = "caja-03";
        Assert.Equal("CAJA-03", vm.Caja);
        await vm.GuardarAsync();
        Assert.True(vm.PideElevadas);
        Assert.False(vm.Listo);
    }
}

internal sealed class ComercialDemo : IConsultaComercial
{
    private static readonly Dictionary<string, ProductoComercial> P = new()
    {
        ["PL5204"] = new(10, "PL5204", "Placa 1/4\" 5x20 (153x6.1mt 467.2)", "PZA", false, 9660.29m, 16, 7613.2313m, 467.20m, 6.10m),
        ["PL5208"] = new(11, "PL5208", "Placa 1/2\" 5x20 (153x6.1mt 934.4)", "PZA", false, 19120.00m, 16, 16671.67m, 934.40m, 6.10m),
        ["SC04"] = new(20, "SC04", "Servicio de corte 1/4\"", "M", true, 35.00m, 16, null, 0, 0),
        ["ANG-1414"] = new(30, "ANG-1414", "Ángulo 1 1/4\" x 1/8\" (6.10 m)", "PZA", false, 342.00m, 16, 298.40m, 0, 6.10m),
        ["CAN-50"] = new(40, "CAN-50", "Candado latón 50 mm", "PZA", false, 431.0345m, 16, 305m, 0, 0),
    };
    public Task<ProductoComercial?> ProductoAsync(string c, int l, CancellationToken ct = default) => Task.FromResult(P.GetValueOrDefault(c));
    public Task<ClienteComercial?> ClienteAsync(string c, CancellationToken ct = default) => Task.FromResult<ClienteComercial?>(null);
    public Task<IReadOnlyList<ClienteComercial>> BuscarClientesAsync(string t, int m = 50, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<ClienteComercial>>([]);
    public Task<CreditoCliente> CreditoAsync(int i, CancellationToken ct = default) => Task.FromResult(new CreditoCliente(95000, 23650));
    public Task<IReadOnlyList<DireccionComercial>> DireccionesClienteAsync(int i, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<DireccionComercial>>([]);
    public Task<DocumentoComercialEncontrado?> DocumentoPorReferenciaAsync(string c, string r, CancellationToken ct = default) => Task.FromResult<DocumentoComercialEncontrado?>(null);
    public Task<IReadOnlyList<(string Codigo, string Nombre, decimal Costo)>> CostosActualesAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<(string, string, decimal)>>([]);
}

public class ClaveSoportePruebas
{
    [Fact]
    public void Crea_y_verifica_hash_sin_guardar_la_clave()
    {
        var h = MetalesAlfa.PV.Datos.Configuracion.ClaveSoporte.Crear("Prueba2026xyz");
        Assert.DoesNotContain("Prueba2026xyz", h);
        Assert.True(MetalesAlfa.PV.Datos.Configuracion.ClaveSoporte.Verificar("Prueba2026xyz", h));
        Assert.False(MetalesAlfa.PV.Datos.Configuracion.ClaveSoporte.Verificar("prueba2026xyz", h));
        Assert.False(MetalesAlfa.PV.Datos.Configuracion.ClaveSoporte.Verificar("x", "basura"));
        Assert.NotNull(MetalesAlfa.PV.Datos.Configuracion.ClaveSoporte.Revisar("corta1", "corta1"));
        Assert.NotNull(MetalesAlfa.PV.Datos.Configuracion.ClaveSoporte.Revisar("SoloLetrasLargas", "SoloLetrasLargas"));
        Assert.NotNull(MetalesAlfa.PV.Datos.Configuracion.ClaveSoporte.Revisar("Prueba2026xyz", "Prueba2026xy"));
        Assert.Null(MetalesAlfa.PV.Datos.Configuracion.ClaveSoporte.Revisar("Prueba2026xyz", "Prueba2026xyz"));
    }

    /// <summary>La clave inicial no está en el repositorio: se prueba solo si se da en PV_CLAVE_SOPORTE.</summary>
    [Fact]
    public void El_hash_inicial_corresponde_a_la_clave_entregada()
    {
        var clave = Environment.GetEnvironmentVariable("PV_CLAVE_SOPORTE");
        if (string.IsNullOrEmpty(clave)) return;
        Assert.True(MetalesAlfa.PV.Datos.Configuracion.ClaveSoporte.Verificar(clave, MetalesAlfa.PV.Datos.Configuracion.ClaveSoporte.HashPorOmision));
    }

    [Fact]
    public async Task Login_abre_configuracion_con_clave_de_soporte()
    {
        var abrio = false;
        var vm = new LoginVM((u, p, c) => throw new InvalidOperationException("sin conexión"), ["CAJA-01"], "CAJA-01",
                             clave => clave == "Soporte2026ok");
        vm.PideConfiguracion += () => abrio = true;
        await vm.AbrirConfiguracionAsync();          // sin usuario: muestra la clave de soporte
        Assert.True(vm.MostrarSoporte);
        vm.ClaveSoporteTexto = "mala";
        await vm.AbrirConSoporteAsync();
        Assert.False(abrio); Assert.Contains("incorrecta", vm.Error);
        vm.ClaveSoporteTexto = "Soporte2026ok";
        await vm.AbrirConSoporteAsync();
        Assert.True(abrio); Assert.Equal("", vm.ClaveSoporteTexto);
    }

    [Fact]
    public async Task Cambio_de_clave_valida_y_cierra()
    {
        string? guardada = null; bool? cerro = null;
        var vm = new ClaveSoporteVM(c => { guardada = c; return Task.CompletedTask; });
        vm.Cerrar += c => cerro = c;
        vm.Nueva = "corta"; vm.Confirmacion = "corta";
        await vm.GuardarAsync();
        Assert.NotNull(vm.Error); Assert.Null(guardada);
        vm.Nueva = "NuevaClave2027"; vm.Confirmacion = "NuevaClave2027";
        await vm.GuardarAsync();
        Assert.Equal("NuevaClave2027", guardada); Assert.True(cerro);
    }
}
