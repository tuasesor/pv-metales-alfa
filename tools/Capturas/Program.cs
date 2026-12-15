using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using MetalesAlfa.PV.Dominio.Autorizacion;
using MetalesAlfa.PV.Dominio.Impuestos;
using MetalesAlfa.PV.Dominio.Puertos;
using MetalesAlfa.PV.Dominio.Seguridad;
using MetalesAlfa.PV.Ui;
using MetalesAlfa.PV.Ui.Estilos;
using MetalesAlfa.PV.Ui.Vistas;
using MetalesAlfa.PV.Ui.VistasModelo;

var salida = args.Length > 0 ? args[0] : "capturas";
Directory.CreateDirectory(salida);
AppBuilder.Configure<App>().UseSkia()
    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
    .SetupWithoutStarting();

var cliente = new ClienteComercial(458, "CL0458", "ESTRUCTURAS Y HERRERÍA DEL PACÍFICO SA DE CV", "EHP980512AB1", "82000", 1, 95000, true);
foreach (var (tema, ancho, alto) in new[] { (TemaPV.Claro, 1920, 1080), (TemaPV.Claro, 1470, 1030), (TemaPV.Oscuro, 1470, 1030), (TemaPV.Contraste, 1470, 1030) })
{
    Temas.Aplicar(tema);
    var vm = new PrincipalVM(new ComercialDemo(), new UsuarioPV(5, "MARIA", Rol.Cajero, "05"), "CAJA-02", ResolutorIva.PorOmision, cliente);
    foreach (var (codigo, kg, cant) in new[] { ("PL5204", 297.68m, 0m), ("SC04", 0m, 7.32m), ("ANG-1414", 0m, 10m), ("CAN-50", 0m, 3m) })
    {
        vm.CodigoCaptura = codigo;
        await vm.BuscarProductoAsync();
        if (kg > 0) vm.KilosCaptura = kg; else vm.CantidadCaptura = cant;
        vm.AgregarPartida();
    }
    vm.CodigoCaptura = "PL5208";
    await vm.BuscarProductoAsync();
    vm.KilosCaptura = 150m;
    var w = new VentanaPrincipal { DataContext = vm, Width = ancho, Height = alto, WindowState = WindowState.Normal };
    w.Show();
    Dispatcher.UIThread.RunJobs();
    var foto = w.CaptureRenderedFrame();
    var archivo = Path.Combine(salida, $"principal_{tema}_{ancho}x{alto}.png".ToLowerInvariant());
#pragma warning disable CS0618
    foto?.Save(archivo);
#pragma warning restore CS0618
    Console.WriteLine(archivo);
    w.Close();
}

// Inicio de sesión y configuración de la caja
foreach (var tema in new[] { TemaPV.Claro, TemaPV.Oscuro })
{
    Temas.Aplicar(tema);
    var login = new VentanaLogin { DataContext = new LoginVM((u, p, c) => Task.FromResult(new UsuarioPV(1, u, Rol.Administrador, "01")), ["CAJA-01", "CAJA-02", "CAJA-03", "CAJA-04"], "CAJA-02") { Usuario = "SUPERVISOR" } };
    Guardar(login, $"login_{tema}");
}
Temas.Aplicar(TemaPV.Claro);
var esperando = new TaskCompletionSource<UsuarioPV>();
var loginOcupado = new LoginVM((_, _, _) => esperando.Task, ["CAJA-01", "CAJA-02"], "CAJA-02") { Usuario = "SUPERVISOR", Contrasena = "x" };
_ = loginOcupado.EntrarAsync();
Guardar(new VentanaLogin { DataContext = loginOcupado }, "login_validando");
var loginSoporte = new LoginVM((_, _, _) => Task.FromResult(new UsuarioPV(1, "X", Rol.Cajero, "01")), ["CAJA-01"], "CAJA-01", _ => false);
await loginSoporte.AbrirConfiguracionAsync();
Guardar(new VentanaLogin { DataContext = loginSoporte }, "login_soporte");
Guardar(new VentanaClaveSoporte { DataContext = new ClaveSoporteVM(_ => Task.CompletedTask) }, "clave_soporte");
var cfgVm = new ConfiguracionVM(null,
    (_, _) => Task.FromResult<IReadOnlyList<MetalesAlfa.PV.Ui.Servicios.EmpresaComercial>>([new("METALES ALFA", @"C:\Compac\Empresas\adMetalesAlfa"), new("PRUEBAS", @"C:\Compac\Empresas\adPruebas")]),
    (_, _, _, _) => Task.FromResult(new MetalesAlfa.PV.Datos.Migraciones.ResultadoMigracion(true, 0, 3, ["0001", "0002", "0003"])))
{ UsuarioSql = "pv_metales" };
await cfgVm.ProbarAsync();
await cfgVm.GuardarAsync();
Guardar(new VentanaConfiguracion { DataContext = cfgVm }, "configuracion_claro");

void Guardar(Window w, string nombre)
{
    w.Show();
    Dispatcher.UIThread.RunJobs();
    var archivo = Path.Combine(salida, nombre.ToLowerInvariant() + ".png");
#pragma warning disable CS0618
    w.CaptureRenderedFrame()?.Save(archivo);
#pragma warning restore CS0618
    Console.WriteLine(archivo);
    w.Close();
}

sealed class ComercialDemo : IConsultaComercial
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
