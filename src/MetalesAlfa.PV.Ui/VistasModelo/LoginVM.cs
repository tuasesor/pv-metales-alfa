using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MetalesAlfa.PV.Dominio.Seguridad;

namespace MetalesAlfa.PV.Ui.VistasModelo;

/// <summary>Inicio de sesión: solo usuario, contraseña y caja. El agente y el rol salen de la configuración.</summary>
public sealed partial class LoginVM(Func<string, string, string, Task<UsuarioPV>> iniciar, IEnumerable<string> cajas, string cajaPorOmision)
    : ObservableObject
{
    public ObservableCollection<string> Cajas { get; } = new(cajas);

    [ObservableProperty] public partial string Usuario { get; set; } = "";
    [ObservableProperty] public partial string Contrasena { get; set; } = "";
    [ObservableProperty] public partial string? Caja { get; set; } = cajaPorOmision;
    [ObservableProperty] public partial string? Error { get; set; }
    [ObservableProperty] public partial bool Ocupado { get; set; }

    public event Action<UsuarioPV, string>? Entro;
    public event Action? PideConfiguracion;

    [RelayCommand]
    public void AbrirConfiguracion() => PideConfiguracion?.Invoke();

    /// <summary>Los usuarios de Comercial van en mayúsculas.</summary>
    partial void OnUsuarioChanged(string value)
    {
        var m = value.ToUpperInvariant();
        if (m != value) Usuario = m;
    }

    [RelayCommand]
    public async Task EntrarAsync()
    {
        Error = null;
        if (string.IsNullOrWhiteSpace(Usuario)) { Error = "Escribe tu usuario de Comercial."; return; }
        if (Caja is null) { Error = "Elige la caja."; return; }
        Ocupado = true;
        try
        {
            var u = await iniciar(Usuario.Trim().ToUpperInvariant(), Contrasena, Caja);
            Entro?.Invoke(u, Caja);
        }
        catch (Exception ex) { Error = ex.Message; }
        finally { Ocupado = false; Contrasena = ""; }
    }
}
