using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MetalesAlfa.PV.Datos.Configuracion;

namespace MetalesAlfa.PV.Ui.VistasModelo;

/// <summary>Cambio de la clave de soporte. Se ofrece al Administrador mientras siga la clave inicial.</summary>
public sealed partial class ClaveSoporteVM(Func<string, Task> cambiar) : ObservableObject
{
    [ObservableProperty] public partial string Nueva { get; set; } = "";
    [ObservableProperty] public partial string Confirmacion { get; set; } = "";
    [ObservableProperty] public partial string? Error { get; set; }
    [ObservableProperty] public partial bool Ocupado { get; set; }

    public event Action<bool>? Cerrar;   // true = se cambió

    [RelayCommand]
    public async Task GuardarAsync()
    {
        Error = ClaveSoporte.Revisar(Nueva, Confirmacion);
        if (Error is not null) return;
        Ocupado = true;
        try { await cambiar(Nueva); Nueva = Confirmacion = ""; Cerrar?.Invoke(true); }
        catch (Exception ex) { Error = "No se pudo guardar: " + ex.Message; }
        finally { Ocupado = false; }
    }

    [RelayCommand]
    public void MasTarde() => Cerrar?.Invoke(false);
}
