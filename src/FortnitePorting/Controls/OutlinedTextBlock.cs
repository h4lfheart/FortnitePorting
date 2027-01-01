using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace FortnitePorting.Controls;

public partial class OutlinedTextBlock : Control
{
    [GeneratedStyledProperty]
    public partial string? Text { get; set; }

    [GeneratedStyledProperty]
    public partial FontFamily? FontFamily { get; set; }

    [GeneratedStyledProperty]
    public partial double FontSize { get; set; }

    [GeneratedStyledProperty]
    public partial FontWeight FontWeight { get; set; }

    [GeneratedStyledProperty]
    public partial IBrush? Fill { get; set; }

    [GeneratedStyledProperty]
    public partial IBrush? Stroke { get; set; }

    [GeneratedStyledProperty]
    public partial double StrokeThickness { get; set; }

    private Geometry? _textGeometry;
    private Pen? _strokePen;
    private double _textWidth;
    private double _textHeight;

    static OutlinedTextBlock()
    {
        AffectsRender<OutlinedTextBlock>(
            TextProperty,
            FontFamilyProperty,
            FontSizeProperty,
            FontWeightProperty,
            FillProperty,
            StrokeProperty,
            StrokeThicknessProperty);

        AffectsMeasure<OutlinedTextBlock>(
            TextProperty,
            FontFamilyProperty,
            FontSizeProperty,
            FontWeightProperty,
            StrokeThicknessProperty);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == TextProperty ||
            change.Property == FontFamilyProperty ||
            change.Property == FontSizeProperty ||
            change.Property == FontWeightProperty)
        {
            _textGeometry = null;
        }
        else if (change.Property == StrokeProperty || change.Property == StrokeThicknessProperty)
        {
            _strokePen = null;
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        EnsureGeometry();
        var pad = StrokeThickness;
        return new Size(_textWidth + pad * 2, _textHeight + pad * 2);
    }

    public override void Render(DrawingContext context)
    {
        EnsureGeometry();
        if (_textGeometry is null) return;

        var offsetX = (Bounds.Width - _textWidth) / 2.0;
        var offsetY = (Bounds.Height - _textHeight) / 2.0;

        using (context.PushTransform(Matrix.CreateTranslation(offsetX, offsetY)))
        {
            if (Stroke is not null && StrokeThickness > 0)
            {
                _strokePen ??= new Pen(Stroke, StrokeThickness, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
                context.DrawGeometry(null, _strokePen, _textGeometry);
            }

            if (Fill is not null)
            {
                context.DrawGeometry(Fill, null, _textGeometry);
            }
        }
    }

    private void EnsureGeometry()
    {
        if (_textGeometry is not null) return;

        if (string.IsNullOrEmpty(Text))
        {
            _textWidth = 0;
            _textHeight = 0;
            return;
        }

        var fontFamily = FontFamily ?? FontFamily.Default;
        var fontSize = FontSize > 0 ? FontSize : 12;
        var fontWeight = FontWeight > 0 ? FontWeight : FontWeight.Normal;

        var formattedText = new FormattedText(
            Text,
            CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            new Typeface(fontFamily, FontStyle.Normal, fontWeight),
            fontSize,
            Brushes.Transparent);

        _textWidth = formattedText.Width;
        _textHeight = formattedText.Height;
        _textGeometry = formattedText.BuildGeometry(new Point(0, 0));
    }
}
