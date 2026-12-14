using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MetalesAlfa.PV.Datos.Configuracion;

namespace MetalesAlfa.PV.Ui.VistasModelo;

/// <summary>
/// Configuración inicial de la caja (solo en esta máquina): servidor, usuario SQL designado por sistemas,
/// bases y caja. La contraseña se guarda cifrada con DPAPI; todo lo demás vive en la base del POS.
/// </summary>
public sealed partial class ConfiguracionVM : ObservableObject
{
    private readonly Func<ConfiguracionCaja, string?, Task> _probar;
    private readonly Func<ConfiguracionCaja, string?, string?, string?, Task> _guardar;

    public ConfiguracionVM(ConfiguracionCaja? actual,
        Func<ConfiguracionCaja, string?, Task> probar,
        Func<ConfiguracionCaja, string?, string?, string?, Task> guardar)
    {
        _probar = probar;
        _guardar = guardar;
        var c = actual ?? new ConfiguracionCaja();
        Servidor = c.Servidor; UsuarioSql = c.Usuario; SeguridadIntegrada = c.SeguridadIntegrada;
        BasePV = c.BasePV; BaseComercial = c.BaseComercial; RutaEmpresa = c.RutaEmpresaComercial; Caja = c.Caja;
    }

    [ObservableProperty] public partial string Servidor { get; set; }
    [ObservableProperty] public partial string UsuarioSql { get; set; }
    [ObservableProperty] public partial string Contrasena { get; set; } = "";
    [ObservableProperty] public partial bool SeguridadIntegrada { get; set; }
    [ObservableProperty] public partial string BasePV { get; set; }
    [ObservableProperty] public partial string BaseComercial { get; set; }
    [ObservableProperty] public partial string RutaEmpresa { get; set; }
    [ObservableProperty] public partial string Caja { get; set; }
    [ObservableProperty] public partial string? Mensaje { get; set; }
    [ObservableProperty] public partial bool MensajeEsError { get; set; }
    [ObservableProperty] public partial bool Ocupado { get; set; }

    /// <summary>Solo se muestran si el usuario designado no puede crear la base. No se guardan.</summary>
    [ObservableProperty] public partial bool PideElevadas { get; set; }
    [ObservableProperty] public partial string UsuarioElevado { get; set; } = "";
    [ObservableProperty] public partial string ContrasenaElevada { get; set; } = "";

    public event Action? Guardada;

    public ConfiguracionCaja Construir() => new()
    {
        Servidor = Servidor.Trim(), Usuario = UsuarioSql.Trim(), SeguridadIntegrada = SeguridadIntegrada,
        BasePV = BasePV.Trim(), BaseComercial = BaseComercial.Trim(), RutaEmpresaComercial = RutaEmpresa.Trim(),
        Caja = Caja.Trim().ToUpperInvariant(),
    };

    private string? ContrasenaCapturada => Contrasena.Length > 0 ? Contrasena : null;

    [RelayCommand]
    public async Task ProbarAsync() => await Ejecutar(async () =>
    {
        await _probar(Construir(), ContrasenaCapturada);
        Avisar("Conexión correcta con SQL Server y con la empresa de Comercial.");
    });

    [RelayCommand]
    public async Task GuardarAsync() => await Ejecutar(async () =>
    {
        try
        {
            await _guardar(Construir(), ContrasenaCapturada,
                PideElevadas ? UsuarioElevado : null, PideElevadas ? ContrasenaElevada : null);
        }
        catch (Datos.Migraciones.RequierePermisosException ex)
        {
            PideElevadas = true;
            Avisar(ex.Message, error: true);
            return;
        }
        finally { ContrasenaElevada = ""; }
        PideElevadas = false;
        Avisar("Configuración guardada y base lista.");
        Guardada?.Invoke();
    });

    private async Task Ejecutar(Func<Task> accion)
    {
        Ocupado = true; Mensaje = null;
        try { await accion(); }
        catch (Exception ex) { Avisar(ex.Message, error: true); }
        finally { Ocupado = false; }
    }

    private void Avisar(string t, bool error = false) { Mensaje = t; MensajeEsError = error; }
}
