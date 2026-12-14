using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace MetalesAlfa.PV.Ui.Controles;

/// <summary>Icono de trazo 24×24 (recursos Ic.*). Toma el color del texto que lo rodea.</summary>
public sealed class Icono : Control
{
    public static readonly StyledProperty<Geometry?> GeometriaProperty =
        AvaloniaProperty.Register<Icono, Geometry?>(nameof(Geometria));
    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        TextElement.ForegroundProperty.AddOwner<Icono>();
    public static readonly StyledProperty<double> TamanoProperty =
        AvaloniaProperty.Register<Icono, double>(nameof(Tamano), 16);
    public static readonly StyledProperty<double> GrosorProperty =
        AvaloniaProperty.Register<Icono, double>(nameof(Grosor), 2);

    static Icono()
    {
        AffectsRender<Icono>(GeometriaProperty, ForegroundProperty, GrosorProperty);
        AffectsMeasure<Icono>(TamanoProperty);
    }

    public Geometry? Geometria { get => GetValue(GeometriaProperty); set => SetValue(GeometriaProperty, value); }
    public IBrush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    public double Tamano { get => GetValue(TamanoProperty); set => SetValue(TamanoProperty, value); }
    public double Grosor { get => GetValue(GrosorProperty); set => SetValue(GrosorProperty, value); }

    protected override Size MeasureOverride(Size availableSize) => new(Tamano, Tamano);

    public override void Render(DrawingContext context)
    {
        if (Geometria is null || Foreground is null) return;
        var escala = Tamano / 24.0;
        using (context.PushTransform(Matrix.CreateScale(escala, escala)))
            context.DrawGeometry(null, new Pen(Foreground, Grosor, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), Geometria);
    }
}
