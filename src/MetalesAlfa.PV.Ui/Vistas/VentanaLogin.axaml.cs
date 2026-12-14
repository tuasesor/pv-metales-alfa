using Avalonia.Controls;
using Avalonia.Interactivity;

namespace MetalesAlfa.PV.Ui.Vistas;

public partial class VentanaLogin : Window
{
    public VentanaLogin() => InitializeComponent();

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        TxtUsuario.Focus();
    }
}
