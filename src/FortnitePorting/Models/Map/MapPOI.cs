using System;
using System.Numerics;
using Avalonia;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace FortnitePorting.Models.Map;

public partial class MapPOI(string tag, string name, Vector2 uv) : ObservableObject
{
    private const double MinFontSize = 13;
    private const double FontSizeScale = 0.020;
    private const double MinStrokeThickness = 2.5;
    private const double StrokeRatio = 0.15;
    private const double MinLabelWidth = 220;
    private const double LabelWidthScale = 0.30;
    private const double VerticalOffsetRatio = 0.72;

    private static readonly SolidColorBrush DefaultFillBrush = SolidColorBrush.Parse("#EBFFFFFF");
    private static readonly SolidColorBrush HoveredFillBrush = SolidColorBrush.Parse("#FFFFE885");
    private static readonly SolidColorBrush DefaultStrokeBrush = SolidColorBrush.Parse("#FF000000");
    private static readonly SolidColorBrush HoveredStrokeBrush = SolidColorBrush.Parse("#FF6B4F00");

    public string Tag { get; } = tag;
    public string Name { get; } = name;
    public Vector2 UV { get; } = uv;

    [ObservableProperty] private double _canvasLeft;
    [ObservableProperty] private double _canvasTop;
    [ObservableProperty] private double _fontSize = 48;
    [ObservableProperty] private double _strokeThickness = 8;
    [ObservableProperty] private double _labelWidth = 512;
    [ObservableProperty] private Thickness _labelMargin = new(-256, -28, 0, 0);
    [ObservableProperty] private bool _hasRegion;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(FillBrush), nameof(StrokeBrush))] private bool _isHovered;

    public IBrush FillBrush => IsHovered ? HoveredFillBrush : DefaultFillBrush;
    public IBrush StrokeBrush => IsHovered ? HoveredStrokeBrush : DefaultStrokeBrush;

    public void UpdateCanvasPosition(double mapWidth, double mapHeight)
    {
        CanvasLeft = UV.X * mapWidth;
        CanvasTop = UV.Y * mapHeight;
        FontSize = Math.Max(MinFontSize, mapWidth * FontSizeScale);
        StrokeThickness = Math.Max(MinStrokeThickness, FontSize * StrokeRatio);
        LabelWidth = Math.Max(MinLabelWidth, mapWidth * LabelWidthScale);
        LabelMargin = new Thickness(-LabelWidth / 2.0, -FontSize * VerticalOffsetRatio, 0, 0);
    }
}
