using Avalonia;
using Avalonia.Styling;

namespace MetalesAlfa.PV.Ui.Estilos;

public enum TemaPV { Claro, Oscuro, Contraste }

public static class Temas
{
    /// <summary>Alto contraste: hereda del oscuro de Fluent y sobreescribe la paleta.</summary>
    public static readonly ThemeVariant Contraste = new("Contraste", ThemeVariant.Dark);

    public static ThemeVariant Variante(TemaPV t) => t switch
    {
        TemaPV.Oscuro => ThemeVariant.Dark,
        TemaPV.Contraste => Contraste,
        _ => ThemeVariant.Light,
    };

    public static void Aplicar(TemaPV t)
    {
        if (Application.Current is { } app) app.RequestedThemeVariant = Variante(t);
    }
}
