using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.Composition;
using Avalonia.Skia;
using ReactiveUI;
using SkiaSharp;

namespace FortnitePorting.Controls.Loading;

public sealed partial class LoadingBackground : Control
{
    private static readonly Color DefaultAccent = Color.Parse("#953bf8");
    private static readonly Lazy<SKRuntimeEffect?> SharedEffect = new(LoadShader);
    private static readonly object StopMessage = new();
    
    private const string SHADER_URI = "avares://FortnitePorting/Assets/Shaders/LoadingBackground.sksl";

    [GeneratedStyledProperty]
    public partial Color AccentColor { get; set; }

    [GeneratedStyledProperty(DefaultValue = 0.95d)]
    public partial double Intensity { get; set; }

    [GeneratedStyledProperty(DefaultValue = 11.0d)]
    public partial double CellSize { get; set; }

    [GeneratedStyledProperty(DefaultValue = 1.0d)]
    public partial double Speed { get; set; }

    [GeneratedStyledProperty(DefaultValue = 0.62d)]
    public partial double CenterCalm { get; set; }

    [GeneratedStyledProperty(DefaultValue = 310.0d)]
    public partial double RadiusX { get; set; }

    [GeneratedStyledProperty(DefaultValue = 205.0d)]
    public partial double RadiusY { get; set; }

    [GeneratedStyledProperty(DefaultValue = true)]
    public partial bool IsActive { get; set; }

    [GeneratedStyledProperty(DefaultValue = true)]
    public partial bool UseHueShift { get; set; }

    private CompositionCustomVisual? _customVisual;
    private IDisposable? _subscription;

    public LoadingBackground()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
    }

    private static SKRuntimeEffect? LoadShader()
    {
        using var stream = AssetLoader.Open(new Uri(SHADER_URI));
        using var reader = new StreamReader(stream);
        return SKRuntimeEffect.CreateShader(reader.ReadToEnd(), out _);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        if (ElementComposition.GetElementVisual(this) is not { } elementVisual) return;

        _customVisual = elementVisual.Compositor.CreateCustomVisual(new VisualHandler());
        ElementComposition.SetElementChildVisual(this, _customVisual);

        _subscription?.Dispose();
        _subscription = this.WhenAnyValue(
                x => x.AccentColor,
                x => x.IsActive,
                x => x.IsVisible,
                x => x.Bounds)
            .Subscribe(_ => SyncVisualState());
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);

        _subscription?.Dispose();
        _subscription = null;

        _customVisual?.SendHandlerMessage(StopMessage);
        ElementComposition.SetElementChildVisual(this, null);
        _customVisual = null;
    }

    private void SyncVisualState()
    {
        if (_customVisual is null) return;

        var size = Bounds.Size;
        _customVisual.Size = new Vector(size.Width, size.Height);

        var accent = AccentColor.A == 0 ? DefaultAccent : AccentColor;
        var config = new ShaderParameters
        (
            IsActive: IsActive && IsVisible && size is { Width: > 1, Height: > 1 },
            Accent: [accent.R / 255f, accent.G / 255f, accent.B / 255f],
            UseHueShift: UseHueShift ? 1f : 0f,
            Intensity: (float) Math.Clamp(Intensity, 0.0, 2.0),
            CellSize: (float) Math.Clamp(CellSize, 6.0, 32.0),
            Speed: (float) Math.Clamp(Speed, 0.0, 4.0),
            CenterCalm: (float) Math.Clamp(CenterCalm, 0.0, 1.0),
            Radius: [(float) Math.Max(60.0, RadiusX), (float) Math.Max(60.0, RadiusY)]
        );

        _customVisual.SendHandlerMessage(config);
    }

    private sealed record ShaderParameters(
        bool IsActive,
        float[] Accent,
        float UseHueShift,
        float Intensity,
        float CellSize,
        float Speed,
        float CenterCalm,
        float[] Radius);

    private sealed class VisualHandler : CompositionCustomVisualHandler
    {
        private readonly Stopwatch _clock = new();
        private double _lastTimestamp;
        private float _elapsed;
        private ShaderParameters? _config;

        public override void OnMessage(object message)
        {
            if (message is not ShaderParameters config)
            {
                _clock.Stop();
                return;
            }

            _config = config;
            if (config.IsActive)
            {
                if (!_clock.IsRunning)
                {
                    _clock.Restart();
                    _lastTimestamp = 0;
                    RegisterForNextAnimationFrameUpdate();
                }
            }
            else
            {
                _clock.Stop();
            }

            Invalidate();
        }

        public override void OnAnimationFrameUpdate()
        {
            if (!_clock.IsRunning || _config is null) return;

            var now = _clock.Elapsed.TotalSeconds;
            var delta = Math.Clamp(now - _lastTimestamp, 0.0, 0.05);
            _lastTimestamp = now;
            _elapsed += (float) (delta * _config.Speed);

            Invalidate();
            RegisterForNextAnimationFrameUpdate();
        }

        public override void OnRender(ImmediateDrawingContext drawingContext)
        {
            if (_config is not { IsActive: true } cfg) return;
            if (SharedEffect.Value is not { } effect) return;

            var width = (float) EffectiveSize.X;
            var height = (float) EffectiveSize.Y;
            if (width <= 1f || height <= 1f) return;

            if (drawingContext.TryGetFeature<ISkiaSharpApiLeaseFeature>() is not { } leaseFeature) return;

            using var lease = leaseFeature.Lease();
            var uniforms = new SKRuntimeEffectUniforms(effect)
            {
                ["iResolution"] = new[] { width, height },
                ["iTime"] = _elapsed,
                ["iAccent"] = cfg.Accent,
                ["iUseHueShift"] = cfg.UseHueShift,
                ["iIntensity"] = cfg.Intensity,
                ["iCellSize"] = cfg.CellSize,
                ["iCenterCalm"] = cfg.CenterCalm,
                ["iRadius"] = cfg.Radius
            };

            using var shader = effect.ToShader(uniforms);
            if (shader is null) return;

            using var paint = new SKPaint();
            paint.Shader = shader;
            paint.IsAntialias = false;

            var rx = MathF.Min(cfg.Radius[0], width * 0.48f);
            var ry = MathF.Min(cfg.Radius[1], height * 0.48f);
            lease.SkCanvas.DrawRect(width * 0.5f - rx, height * 0.5f - ry, rx * 2f, ry * 2f, paint);
        }
    }
}
