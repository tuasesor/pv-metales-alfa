using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using MetalesAlfa.PV.Ui.VistasModelo;

namespace MetalesAlfa.PV.Ui.Vistas;

public partial class VentanaPrincipal : Window
{
    public VentanaPrincipal() => InitializeComponent();

    private PrincipalVM? VM => DataContext as PrincipalVM;

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        foreach (var (campo, caja) in Campos()) caja.KeyDown += (_, k) => _ = AlEnter(campo, k);
        TxtCodigo.Focus();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.F4) { TxtCodigo.Focus(); e.Handled = true; }
        else if (e.Key == Key.F7 && TxtDescuento.IsEnabled) { TxtDescuento.Focus(); e.Handled = true; }
        else if (e.Key == Key.Delete && Rejilla.IsKeyboardFocusWithin) { VM?.QuitarPartidaCommand.Execute(null); e.Handled = true; }
        base.OnKeyDown(e);
    }

    private IEnumerable<(CampoCaptura, TextBox)> Campos() =>
    [
        (CampoCaptura.Codigo, TxtCodigo), (CampoCaptura.Cantidad, TxtCantidad), (CampoCaptura.Kilos, TxtKilos),
        (CampoCaptura.Metros, TxtMetros), (CampoCaptura.Descuento, TxtDescuento),
    ];

    /// <summary>Enter avanza al siguiente campo que aplique al producto (se brinca kg/metros si no los maneja).</summary>
    private async Task AlEnter(CampoCaptura campo, KeyEventArgs k)
    {
        if (k.Key != Key.Enter || VM is not { } vm) return;
        k.Handled = true;
        if (campo == CampoCaptura.Codigo && !await vm.BuscarProductoAsync()) { TxtCodigo.SelectAll(); return; }
        var sig = vm.Siguiente(campo);
        if (sig == CampoCaptura.Agregar)
        {
            vm.AgregarPartidaCommand.Execute(null);
            TxtCodigo.Focus();
            return;
        }
        var caja = Campos().First(c => c.Item1 == sig).Item2;
        caja.Focus();
        caja.SelectAll();
    }
}
