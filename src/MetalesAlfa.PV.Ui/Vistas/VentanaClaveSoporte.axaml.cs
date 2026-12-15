using Avalonia.Controls;
using MetalesAlfa.PV.Ui.VistasModelo;

namespace MetalesAlfa.PV.Ui.Vistas;

public partial class VentanaClaveSoporte : Window
{
    public VentanaClaveSoporte()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => { if (DataContext is ClaveSoporteVM vm) vm.Cerrar += _ => Close(); };
    }
}
