using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MetalesAlfa.PV.Dominio.Seguridad;

namespace MetalesAlfa.PV.Ui.VistasModelo;

/// <summary>
/// Inicio de sesión: solo usuario, contraseña y caja. El agente y el rol salen de la configuración.
/// Mientras valida, toda la ventana queda bloqueada y muestra en qué paso va.
/// La configuración de la caja solo la abre un Administrador (valida usuario y contraseña con Comercial).
/// </summary>
public sealed partial class LoginVM(Func<string, string, string, Task<UsuarioPV>> iniciar, IEnumerable<string> cajas, string cajaPorOmision)
    : ObservableObject
{
    public ObservableCollection<string> Cajas { get; } = new(cajas);

    [ObservableProperty] public partial string Usuario { get; set; } = "";
    [ObservableProperty] public partial string Contrasena { get; set; } = "";
    [ObservableProperty] public partial string? Caja { get; set; } = cajaPorOmision;
    [ObservableProperty] public partial string? Error { get; set; }
    [ObservableProperty] public partial string? Estado { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Libre))]
    [NotifyCanExecuteChangedFor(nameof(EntrarCommand), nameof(AbrirConfiguracionCommand))]
    public partial bool Ocupado { get; set; }

    public bool Libre => !Ocupado;

    /// <summary>Se dispara al entrar. La ventana sigue bloqueada mientras se abre la principal.</summary>
    public event Func<UsuarioPV, string, Task>? Entro;
    public event Action? PideConfiguracion;

    /// <summary>Los usuarios de Comercial van en mayúsculas.</summary>
    partial void OnUsuarioChanged(string value)
    {
        var m = value.ToUpperInvariant();
        if (m != value) Usuario = m;
    }

    private string? Validar()
    {
        if (string.IsNullOrWhiteSpace(Usuario)) return "Escribe tu usuario de Comercial.";
        if (Caja is null) return "Elige la caja.";
        return null;
    }

    [RelayCommand(CanExecute = nameof(Libre))]
    public async Task EntrarAsync()
    {
        Error = null;
        if (Validar() is { } falta) { Error = falta; return; }
        Ocupado = true;
        var entro = false;
        try
        {
            Estado = "Validando usuario y contraseña con Comercial…";
            var u = await iniciar(Usuario.Trim().ToUpperInvariant(), Contrasena, Caja!);
            Estado = $"Bienvenido, {u.Nombre}. Abriendo el punto de venta…";
            entro = true;
            if (Entro is not null) await Entro(u, Caja!);
        }
        catch (Exception ex) { Error = ex.Message; entro = false; }
        finally
        {
            Contrasena = "";
            if (!entro) { Ocupado = false; Estado = null; }
        }
    }

    /// <summary>Solo un Administrador puede cambiar servidor, bases o empresa de esta caja.</summary>
    [RelayCommand(CanExecute = nameof(Libre))]
    public async Task AbrirConfiguracionAsync()
    {
        Error = null;
        if (string.IsNullOrWhiteSpace(Usuario) || Contrasena.Length == 0)
        { Error = "Para cambiar la configuración escribe el usuario y la contraseña de un Administrador."; return; }
        Ocupado = true;
        try
        {
            Estado = "Verificando permisos de Administrador…";
            var u = await iniciar(Usuario.Trim().ToUpperInvariant(), Contrasena, Caja ?? Cajas.FirstOrDefault() ?? "");
            if (u.Rol != Rol.Administrador)
            { Error = "Solo un Administrador puede cambiar la configuración de la caja."; return; }
            PideConfiguracion?.Invoke();
        }
        catch (Exception ex) { Error = ex.Message; }
        finally { Ocupado = false; Estado = null; Contrasena = ""; }
    }
}
