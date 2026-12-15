using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using MetalesAlfa.PV.Datos.Repositorios;
using MetalesAlfa.PV.Dominio.Puertos;
using MetalesAlfa.PV.Dominio.Seguridad;
using MetalesAlfa.PV.Ui.Servicios;
using MetalesAlfa.PV.Ui.Vistas;
using MetalesAlfa.PV.Ui.VistasModelo;

namespace MetalesAlfa.PV.Ui;

public partial class App : Application
{
    /// <summary>Pesos mexicanos y formato de números de México en toda la aplicación.</summary>
    public static readonly System.Globalization.CultureInfo Cultura = new("es-MX");

    public override void Initialize()
    {
        System.Globalization.CultureInfo.DefaultThreadCurrentCulture = Cultura;
        System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = Cultura;
        System.Globalization.CultureInfo.CurrentCulture = Cultura;
        System.Globalization.CultureInfo.CurrentUICulture = Cultura;
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime d && OperatingSystem.IsWindows())
        {
            d.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var arranque = new Arranque(d);
            d.Exit += (_, _) => { if (OperatingSystem.IsWindows()) arranque.Dispose(); };
            _ = arranque.IniciarAsync();
        }
        base.OnFrameworkInitializationCompleted();
    }
}

/// <summary>Flujo: configuración de la caja (si falta) → base lista → inicio de sesión → pantalla principal.</summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
internal sealed class Arranque(IClassicDesktopStyleApplicationLifetime vida) : IDisposable
{
    private readonly ServicioPV _pv = new();

    public async Task IniciarAsync()
    {
        var cfg = _pv.LeerConfiguracion(out var motivo);
        if (cfg is null) { MostrarConfiguracion(motivo); return; }
        if (string.IsNullOrWhiteSpace(cfg.RutaEmpresaComercial))
        { MostrarConfiguracion("Falta elegir la empresa de Comercial: usa «Probar conexión» y elígela de la lista."); return; }
        _pv.Usar(cfg);
        try { await _pv.PrepararBaseAsync(); }
        catch (Exception ex) { MostrarConfiguracion("No se pudo preparar la base del POS: " + ex.Message); return; }
        await MostrarLoginAsync();
    }

    private void MostrarConfiguracion(string? aviso)
    {
        var actual = _pv.Almacen.Existe ? _pv.LeerConfiguracion(out _) : null;
        var vm = new ConfiguracionVM(actual, _pv.ProbarAsync, _pv.GuardarYPrepararAsync) { Mensaje = aviso, MensajeEsError = aviso is not null };
        var w = new VentanaConfiguracion { DataContext = vm };
        vm.Guardada += async () => { await MostrarLoginAsync(); w.Close(); };
        w.Closed += (_, _) => { if (vida.MainWindow == w) vida.Shutdown(); };
        Mostrar(w);
    }

    private async Task MostrarLoginAsync()
    {
        var cajas = await _pv.CajasAsync();
        var vm = new LoginVM(_pv.IniciarSesionAsync, cajas, _pv.Conexiones!.Configuracion.Caja, _pv.VerificarClaveSoporte);
        var w = new VentanaLogin { DataContext = vm };
        vm.Entro += async (u, caja) => { await MostrarPrincipalAsync(u, caja); w.Close(); };  // si falla, el login muestra el error
        vm.PideConfiguracion += () => { MostrarConfiguracion(null); w.Close(); };
        w.Closed += (_, _) => { if (vida.MainWindow == w) vida.Shutdown(); };
        Mostrar(w);
    }

    private async Task MostrarPrincipalAsync(UsuarioPV usuario, string caja)
    {
        var f = _pv.Conexiones!;
        var catalogos = new CatalogosRepositorio(f.PV);
        var config = await catalogos.ConfiguracionAsync();
        var iva = await catalogos.ResolutorIvaAsync();
        var codigoPublico = config.TryGetValue("Cliente.PublicoGeneral", out var c) ? c : "PUBLICO";
        var publico = await _pv.Comercial!.ClienteAsync(codigoPublico)
                      ?? new ClienteComercial(0, codigoPublico, "PÚBLICO EN GENERAL", "XAXX010101000", "", 1, 0, false);
        var docs = new DocumentoRepositorio(f.PV);
        var vm = new PrincipalVM(_pv.Comercial!, usuario, caja, iva, publico, d => docs.GuardarAsync(d, usuario, Environment.MachineName));
        var w = new VentanaPrincipal { DataContext = vm };
        w.Closed += (_, _) => vida.Shutdown();
        Mostrar(w);
        // El primer Administrador que entra puede cambiar la clave de soporte inicial.
        if (usuario.Rol == Rol.Administrador && _pv.ClaveSoporteEsPorOmision)
        {
            var cvm = new ClaveSoporteVM(_pv.CambiarClaveSoporteAsync);
            await new VentanaClaveSoporte { DataContext = cvm }.ShowDialog(w);
        }
    }

    private void Mostrar(Window w)
    {
        vida.MainWindow = w;
        w.Show();
    }

    public void Dispose() => _pv.Dispose();
}
