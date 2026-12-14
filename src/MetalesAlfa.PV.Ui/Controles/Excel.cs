using Avalonia;
using Avalonia.Controls;

namespace MetalesAlfa.PV.Ui.Controles;

/// <summary>Excel.Alternar="True" en un DataGrid pinta renglones alternados aunque se reciclen.</summary>
public static class Excel
{
    public static readonly AttachedProperty<bool> AlternarProperty =
        AvaloniaProperty.RegisterAttached<DataGrid, bool>("Alternar", typeof(Excel));

    static Excel() => AlternarProperty.Changed.AddClassHandler<DataGrid>((g, e) =>
    {
        if (e.NewValue is true) g.LoadingRow += Marcar; else g.LoadingRow -= Marcar;
    });

    public static bool GetAlternar(DataGrid g) => g.GetValue(AlternarProperty);
    public static void SetAlternar(DataGrid g, bool v) => g.SetValue(AlternarProperty, v);

    private static void Marcar(object? sender, DataGridRowEventArgs e) =>
        e.Row.Classes.Set("par", e.Row.Index % 2 == 1);
}
