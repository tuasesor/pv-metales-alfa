using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MetalesAlfa.PV.Datos.Configuracion;
using MetalesAlfa.PV.Datos.Migraciones;
using MetalesAlfa.PV.Ui.Servicios;

namespace MetalesAlfa.PV.Ui.VistasModelo;

/// <summary>
/// Configuración inicial de la caja (solo en esta máquina): servidor, usuario SQL designado por sistemas,
/// empresa de Comercial (de CompacWAdmin, como la v3) y caja. La contraseña se guarda cifrada con DPAPI.
/// </summary>
public sealed partial class ConfiguracionVM : ObservableObject
{
    private readonly Func<ConfiguracionCaja, string?, Task<IReadOnlyList<EmpresaComercial>>> _probar;
    private readonly Func<ConfiguracionCaja, string?, string?, string?, Task<ResultadoMigracion>> _guardar;

    public ConfiguracionVM(ConfiguracionCaja? actual,
        Func<ConfiguracionCaja, string?, Task<IReadOnlyList<EmpresaComercial>>> probar,
        Func<ConfiguracionCaja, string?, string?, string?, Task<ResultadoMigracion>> guardar)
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

    public ObservableCollection<EmpresaComercial> Empresas { get; } = [];
    [ObservableProperty] public partial EmpresaComercial? Empresa { get; set; }
    public bool HayEmpresas => Empresas.Count > 0;

    /// <summary>Solo se muestran si el usuario designado no puede crear la base. No se guardan.</summary>
    [ObservableProperty] public partial bool PideElevadas { get; set; }
    [ObservableProperty] public partial string UsuarioElevado { get; set; } = "";
    [ObservableProperty] public partial string ContrasenaElevada { get; set; } = "";

    /// <summary>Confirmación visible al terminar: qué se guardó y en qué quedó la base.</summary>
    [ObservableProperty] public partial bool Listo { get; set; }
    [ObservableProperty] public partial string Resumen { get; set; } = "";

    public event Action? Guardada;

    partial void OnCajaChanged(string value)
    {
        var m = value.ToUpperInvariant();
        if (m != value) Caja = m;
    }

    partial void OnEmpresaChanged(EmpresaComercial? value)
    {
        if (value is null) return;
        RutaEmpresa = value.Ruta;
        BaseComercial = value.Base;
    }

    public ConfiguracionCaja Construir() => new()
    {
        Servidor = Servidor.Trim(), Usuario = UsuarioSql.Trim(), SeguridadIntegrada = SeguridadIntegrada,
        BasePV = BasePV.Trim(), BaseComercial = BaseComercial.Trim(), RutaEmpresaComercial = RutaEmpresa.Trim(),
        Caja = Caja.Trim().ToUpperInvariant(),
    };

    /// <summary>Campos obligatorios; null si todo está bien.</summary>
    public string? Validar()
    {
        if (string.IsNullOrWhiteSpace(Servidor)) return "Falta el servidor de SQL.";
        if (!SeguridadIntegrada && string.IsNullOrWhiteSpace(UsuarioSql)) return "Falta el usuario SQL.";
        if (string.IsNullOrWhiteSpace(BasePV)) return "Falta el nombre de la base del POS.";
        if (string.IsNullOrWhiteSpace(RutaEmpresa) || string.IsNullOrWhiteSpace(BaseComercial))
            return "Elige la empresa de Comercial (botón «Probar conexión» para cargar la lista).";
        if (MetalesAlfa.PV.Ui.Servicios.EmpresaComercial.EsPredeterminada(BaseComercial)
            || MetalesAlfa.PV.Ui.Servicios.EmpresaComercial.EsPredeterminada(Empresa?.Nombre))
            return "La empresa predeterminada de Comercial no se puede usar. Elige la empresa real.";
        if (string.IsNullOrWhiteSpace(Caja)) return "Falta la caja de esta máquina.";
        return null;
    }

    private string? ContrasenaCapturada => Contrasena.Length > 0 ? Contrasena : null;

    [RelayCommand]
    public async Task ProbarAsync() => await Ejecutar(async () =>
    {
        var lista = await _probar(Construir(), ContrasenaCapturada);
        Empresas.Clear();
        foreach (var e in lista) Empresas.Add(e);
        OnPropertyChanged(nameof(HayEmpresas));
        Empresa = Empresas.FirstOrDefault(e => string.Equals(e.Ruta, RutaEmpresa, StringComparison.OrdinalIgnoreCase))
                  ?? Empresas.FirstOrDefault(e => string.Equals(e.Base, BaseComercial, StringComparison.OrdinalIgnoreCase))
                  ?? (Empresas.Count == 1 ? Empresas[0] : null);
        Avisar(Empresa is null
            ? $"Conexión correcta. Elige la empresa de Comercial ({Empresas.Count} encontradas)."
            : $"Conexión correcta. Empresa: {Empresa.Nombre}.");
    });

    [RelayCommand]
    public async Task GuardarAsync() => await Ejecutar(async () =>
    {
        if (Validar() is { } falta) { Avisar(falta, error: true); return; }
        ResultadoMigracion r;
        try
        {
            r = await _guardar(Construir(), ContrasenaCapturada,
                PideElevadas ? UsuarioElevado : null, PideElevadas ? ContrasenaElevada : null);
        }
        catch (RequierePermisosException ex)
        {
            PideElevadas = true;
            Avisar(ex.Message, error: true);
            return;
        }
        finally { ContrasenaElevada = ""; }
        PideElevadas = false;
        var c = Construir();
        var baseTxt = r.BaseCreada ? $"Base {c.BasePV} creada"
            : r.Aplicadas.Count > 0 ? $"Base {c.BasePV} actualizada a la versión {r.VersionActual}"
            : $"Base {c.BasePV} lista (versión {r.VersionActual})";
        Resumen = $"{baseTxt}.\nServidor {c.Servidor} · empresa {c.BaseComercial} · {c.Caja}.\nLa contraseña quedó cifrada solo para esta computadora.";
        Listo = true;
        Avisar("Configuración guardada.");
    });

    [RelayCommand]
    public void Continuar() => Guardada?.Invoke();

    private async Task Ejecutar(Func<Task> accion)
    {
        Ocupado = true; Mensaje = null;
        try { await accion(); }
        catch (Exception ex) { Avisar(ex.Message, error: true); }
        finally { Ocupado = false; }
    }

    private void Avisar(string t, bool error = false) { Mensaje = t; MensajeEsError = error; }
}
