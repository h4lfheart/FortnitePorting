using System.Runtime.InteropServices;
using System.Windows.Input;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using FortnitePorting.Services;
using Serilog;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using ImageSharp = SixLabors.ImageSharp.Image;
using ImageSharpSize = SixLabors.ImageSharp.Size;

namespace FortnitePorting.Controls.ScrollingCards;

public sealed record ScrollingCardItem(string Url, string? Title = null, string? Artist = null, string? SocialUrl = null);

public partial class ScrollingCardGrid : Canvas
{
    public static readonly StyledProperty<IEnumerable<ScrollingCardItem>> ItemsProperty =
        AvaloniaProperty.Register<ScrollingCardGrid, IEnumerable<ScrollingCardItem>>(nameof(Items), []);

    public static readonly StyledProperty<double> CardGapProperty =
        AvaloniaProperty.Register<ScrollingCardGrid, double>(nameof(CardGap), 16);

    public static readonly StyledProperty<double> ImageOpacityProperty =
        AvaloniaProperty.Register<ScrollingCardGrid, double>(nameof(ImageOpacity), 1);

    public static readonly StyledProperty<ICommand?> CardCommandProperty =
        AvaloniaProperty.Register<ScrollingCardGrid, ICommand?>(nameof(CardCommand));

    public static readonly StyledProperty<bool> IsInteractiveProperty =
        AvaloniaProperty.Register<ScrollingCardGrid, bool>(nameof(IsInteractive), true);

    public IEnumerable<ScrollingCardItem> Items
    {
        get => GetValue(ItemsProperty);
        set => SetValue(ItemsProperty, value);
    }

    public double CardGap
    {
        get => GetValue(CardGapProperty);
        set => SetValue(CardGapProperty, value);
    }

    public double ImageOpacity
    {
        get => GetValue(ImageOpacityProperty);
        set => SetValue(ImageOpacityProperty, value);
    }

    public ICommand? CardCommand
    {
        get => GetValue(CardCommandProperty);
        set => SetValue(CardCommandProperty, value);
    }

    public bool IsInteractive
    {
        get => GetValue(IsInteractiveProperty);
        set => SetValue(IsInteractiveProperty, value);
    }

    private const int RowCount = 6;
    private const int DecodeWidth = 256;
    private const int MaxParallelLoads = 4;

    private static readonly HttpClient Http = new();
    private static readonly BoxShadows CardShadow = BoxShadows.Parse("0 0 22 3 #66000000");

    private readonly List<RowInfo> _rows = [];
    private readonly Dictionary<string, (Bitmap Dim, Bitmap Bright)> _bitmapCache = [];
    private readonly Dictionary<string, Task<(Bitmap Dim, Bitmap Bright)?>> _loadTasks = [];
    private readonly SemaphoreSlim _loadSlots = new(MaxParallelLoads);
    private readonly double[] _rowSpeeds = [26, 34, 30, 38, 28, 32];
    private Rect _builtBounds;
    private List<ScrollingCardItem>? _builtItems;
    private double _builtOpacity = double.NaN;
    private bool _isAnimating;
    private TimeSpan? _lastFrameTime;

    public ScrollingCardGrid()
    {
        ClipToBounds = false;

        RenderTransform = new RotateTransform(-3);
        RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == ItemsProperty || change.Property == ImageOpacityProperty)
        {
            if (IsLoaded) TaskService.RunDispatcher(Rebuild);
        }
    }

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        Rebuild();
    }

    protected override void OnUnloaded(RoutedEventArgs e)
    {
        base.OnUnloaded(e);
        StopRows();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (Math.Abs(e.PreviousSize.Width - e.NewSize.Width) > 10 ||
            Math.Abs(e.PreviousSize.Height - e.NewSize.Height) > 10)
        {
            TaskService.RunDispatcher(Rebuild);
        }
    }

    private void StopRows()
    {
        _isAnimating = false;
        _lastFrameTime = null;
        _rows.Clear();
        _builtBounds = default;
        _builtItems = null;
        _builtOpacity = double.NaN;
    }

    private void StartAnimationLoop()
    {
        if (_isAnimating || _rows.Count == 0) return;

        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null) return;

        _isAnimating = true;
        _lastFrameTime = null;
        topLevel.RequestAnimationFrame(OnAnimationFrame);
    }

    private void OnAnimationFrame(TimeSpan timestamp)
    {
        if (!_isAnimating || !IsLoaded || _rows.Count == 0)
        {
            _isAnimating = false;
            return;
        }

        if (_lastFrameTime is { } last)
        {
            var dt = Math.Clamp((timestamp - last).TotalSeconds, 0, 0.1);
            foreach (var row in _rows)
            {
                row.Offset += row.Velocity * dt;
                if (row.Velocity < 0 && row.Offset <= -row.SetWidth)
                    row.Offset += row.SetWidth;
                else if (row.Velocity > 0 && row.Offset >= 0)
                    row.Offset -= row.SetWidth;

                row.Transform.X = row.Offset;
            }
        }

        _lastFrameTime = timestamp;
        TopLevel.GetTopLevel(this)?.RequestAnimationFrame(OnAnimationFrame);
    }

    private void Rebuild()
    {
        if (!IsLoaded) return;

        var items = Items?
            .Where(item => !string.IsNullOrWhiteSpace(item.Url))
            .ToList() ?? [];

        if (items.Count == 0 || Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            StopRows();
            Children.Clear();
            _builtBounds = default;
            _builtItems = null;
            return;
        }

        if (Bounds == _builtBounds && ImageOpacity == _builtOpacity &&
            _builtItems is not null && items.SequenceEqual(_builtItems))
        {
            return;
        }

        var previousOpacity = _builtOpacity;
        StopRows();
        Children.Clear();

        if (!double.IsNaN(previousOpacity) && ImageOpacity != previousOpacity)
        {
            _bitmapCache.Clear();
        }

        _builtBounds = Bounds;
        _builtItems = items;
        _builtOpacity = ImageOpacity;

        var rowHeight = Math.Round(Math.Max(0, (Bounds.Height - CardGap * (RowCount - 1)) / RowCount));
        var cardWidth = Math.Round(rowHeight * 16.0 / 9.0);
        if (rowHeight <= 0 || cardWidth <= 0) return;

        var step = cardWidth + CardGap;
        var setCount = (int) Math.Ceiling(Bounds.Width / step) + 1;
        var setWidth = setCount * step;

        for (var r = 0; r < RowCount; r++)
        {
            BuildRow(r, items, cardWidth, rowHeight, step, setCount, setWidth);
        }

        StartAnimationLoop();
    }

    private void BuildRow(int rowIndex, List<ScrollingCardItem> items, double cardWidth, double rowHeight, double step, int setCount, double setWidth)
    {
        var direction = rowIndex % 2 == 0 ? -1 : 1;
        var initialOffset = direction < 0 ? 0 : -setWidth;
        var transform = new TranslateTransform(initialOffset, 0);

        var container = new Canvas
        {
            Width = Bounds.Width,
            Height = rowHeight,
            RenderTransform = transform
        };

        SetTop(container, rowIndex * (rowHeight + CardGap));
        Children.Add(container);

        var rowItems = items.ToList();
        rowItems.Shuffle();

        var set = Enumerable.Range(0, setCount)
            .Select(i => rowItems[i % rowItems.Count])
            .ToList();

        for (var i = 0; i < setCount * 2; i++)
        {
            var card = CreateCard(set[i % setCount], cardWidth, rowHeight);
            SetLeft(card, i * step);
            container.Children.Add(card);
        }

        var speed = _rowSpeeds[rowIndex % _rowSpeeds.Length];
        _rows.Add(new RowInfo(transform, initialOffset, direction * speed, setWidth));
    }

    private Grid CreateCard(ScrollingCardItem item, double cardWidth, double rowHeight)
    {
        var image = CreateCardImage(cardWidth, rowHeight, isVisible: true, opacity: 1);

        var host = new Grid
        {
            Width = cardWidth,
            Height = rowHeight,
            Background = Brushes.Transparent,
            RenderTransform = new ScaleTransform(1, 1),
            RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative)
        };

        host.Children.Add(image);

        if (!string.IsNullOrWhiteSpace(item.SocialUrl))
        {
            host.Cursor = new Cursor(StandardCursorType.Hand);
        }

        WireCardInteractions(host, item, cardWidth, rowHeight);
        _ = ApplyImageAsync(image, item.Url);

        return host;
    }

    private static Image CreateCardImage(double width, double height, bool isVisible, double opacity)
    {
        var image = new Image
        {
            Width = width,
            Height = height,
            Stretch = Stretch.UniformToFill,
            IsHitTestVisible = false,
            IsVisible = isVisible,
            Opacity = opacity,
            Clip = new RectangleGeometry(new Rect(0, 0, width, height), 12, 12)
        };

        RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.LowQuality);
        return image;
    }

    private void WireCardInteractions(Grid host, ScrollingCardItem item, double cardWidth, double rowHeight)
    {
        var state = new CardState();
        Border? shadow = null;
        Image? brightImage = null;
        ScrollingCardOverlay? overlay = null;

        host.PointerEntered += (_, _) =>
        {
            if (!IsInteractive) return;

            if (shadow is null)
            {
                shadow = new Border
                {
                    CornerRadius = new CornerRadius(12),
                    IsHitTestVisible = false,
                    Opacity = 0,
                    BoxShadow = CardShadow
                };
                host.Children.Insert(0, shadow);
            }

            if (brightImage is null)
            {
                brightImage = CreateCardImage(cardWidth, rowHeight, isVisible: true, opacity: 0);
                if (_bitmapCache.TryGetValue(item.Url, out var cached))
                {
                    brightImage.Source = cached.Bright;
                }
                host.Children.Add(brightImage);
            }

            if (overlay is null && !string.IsNullOrWhiteSpace(item.Title))
            {
                overlay = new ScrollingCardOverlay
                {
                    Title = item.Title,
                    Artist = item.Artist,
                    IsHitTestVisible = false,
                    Opacity = 0
                };
                host.Children.Add(overlay);
            }

            state.Hovered = true;
            state.FadeCts?.Cancel();
            state.FadeCts?.Dispose();
            state.FadeCts = new CancellationTokenSource();
            var token = state.FadeCts.Token;

            brightImage.IsVisible = true;
            shadow.IsVisible = true;
            _ = AnimateAsync(shadow, 1, 1, token);
            _ = AnimateAsync(host, 1, 1.05, token);
            _ = AnimateAsync(brightImage, 1, 1, token);

            if (overlay is null) return;
            overlay.IsVisible = true;
            _ = AnimateAsync(overlay, 1, 1, token);
        };

        host.PointerExited += async (_, _) =>
        {
            if (!IsInteractive) return;

            state.Hovered = false;
            state.FadeCts?.Cancel();
            state.FadeCts?.Dispose();
            state.FadeCts = new CancellationTokenSource();
            var token = state.FadeCts.Token;

            var fades = new List<Task> { AnimateAsync(host, 1, 1, token) };
            if (brightImage is not null) fades.Add(AnimateAsync(brightImage, 0, 1, token));
            if (shadow is not null) fades.Add(AnimateAsync(shadow, 0, 1, token));
            if (overlay is not null) fades.Add(AnimateAsync(overlay, 0, 1, token));

            await Task.WhenAll(fades);

            if (state.Hovered) return;
            if (brightImage is not null) brightImage.IsVisible = false;
            if (shadow is not null) shadow.IsVisible = false;
            if (overlay is not null) overlay.IsVisible = false;
        };

        host.PointerPressed += (_, _) =>
        {
            if (!IsInteractive) return;
            if (CardCommand?.CanExecute(item) == true) CardCommand.Execute(item);
        };
    }

    private static (Bitmap Dim, Bitmap Bright) DecodeProcessed(byte[] data, double opacity)
    {
        using var image = ImageSharp.Load<Rgba32>(data);
        image.Mutate(ctx => ctx.Resize(new ResizeOptions
        {
            Size = new ImageSharpSize(DecodeWidth, DecodeWidth),
            Mode = ResizeMode.Max
        }));

        var width = image.Width;
        var height = image.Height;
        var rowLength = width * 4;
        var dimPixels = new byte[rowLength * height];
        var brightPixels = new byte[rowLength * height];

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var pixel = image[x, y];

                var index = (y * width + x) * 4;
                dimPixels[index] = pixel.B;
                dimPixels[index + 1] = pixel.G;
                dimPixels[index + 2] = pixel.R;
                dimPixels[index + 3] = (byte) Math.Round(pixel.A * opacity);

                brightPixels[index] = pixel.B;
                brightPixels[index + 1] = pixel.G;
                brightPixels[index + 2] = pixel.R;
                brightPixels[index + 3] = pixel.A;
            }
        }

        return (MakeBitmap(dimPixels, width, height), MakeBitmap(brightPixels, width, height));
    }

    private static Bitmap MakeBitmap(byte[] pixels, int width, int height)
    {
        var rowLength = width * 4;
        var bitmap = new WriteableBitmap(new PixelSize(width, height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Unpremul);

        using (var frameBuffer = bitmap.Lock())
        {
            for (var y = 0; y < height; y++)
            {
                Marshal.Copy(pixels, y * rowLength, frameBuffer.Address + y * frameBuffer.RowBytes, rowLength);
            }
        }

        return bitmap;
    }

    private async Task ApplyImageAsync(Image image, string url)
    {
        var bitmaps = await GetBitmapAsync(url);
        if (bitmaps is null) return;

        image.Source = bitmaps.Value.Dim;
    }

    private static async Task AnimateAsync(Visual target, double opacityTo, double scaleTo, CancellationToken token)
    {
        var fromOpacity = target.Opacity;
        var transform = target.RenderTransform as ScaleTransform;
        var fromScale = transform?.ScaleX ?? 1;

        if (Math.Abs(fromOpacity - opacityTo) < 0.01 && Math.Abs(fromScale - scaleTo) < 0.001) return;

        var startSetters = new List<Setter> { new Setter(Visual.OpacityProperty, fromOpacity) };
        var endSetters = new List<Setter> { new Setter(Visual.OpacityProperty, opacityTo) };

        if (transform is not null)
        {
            startSetters.Add(new Setter(ScaleTransform.ScaleXProperty, fromScale));
            startSetters.Add(new Setter(ScaleTransform.ScaleYProperty, fromScale));
            endSetters.Add(new Setter(ScaleTransform.ScaleXProperty, scaleTo));
            endSetters.Add(new Setter(ScaleTransform.ScaleYProperty, scaleTo));
        }

        var startFrame = new KeyFrame { Cue = new Cue(0d) };
        startFrame.Setters.AddRange(startSetters);

        var endFrame = new KeyFrame { Cue = new Cue(1d) };
        endFrame.Setters.AddRange(endSetters);

        var animation = new Animation
        {
            Duration = TimeSpan.FromMilliseconds(180),
            FillMode = FillMode.Both,
            Children = { startFrame, endFrame }
        };

        try
        {
            await animation.RunAsync(target, token);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private Task<(Bitmap Dim, Bitmap Bright)?> GetBitmapAsync(string url)
    {
        if (_bitmapCache.TryGetValue(url, out var cached)) return Task.FromResult<(Bitmap Dim, Bitmap Bright)?>(cached);
        if (_loadTasks.TryGetValue(url, out var pending)) return pending;

        var task = LoadBitmapAsync(url);
        _loadTasks[url] = task;
        return task;
    }

    private async Task<(Bitmap Dim, Bitmap Bright)?> LoadBitmapAsync(string url)
    {
        await _loadSlots.WaitAsync();
        try
        {
            var data = await Http.GetByteArrayAsync(url);
            var opacity = ImageOpacity;
            var bitmaps = await Task.Run(() => DecodeProcessed(data, opacity));
            _bitmapCache[url] = bitmaps;
            return bitmaps;
        }
        catch (Exception exception)
        {
            Log.Error(exception, "Failed to load background image {Url}", url);
            return null;
        }
        finally
        {
            _loadSlots.Release();
            _loadTasks.Remove(url);
        }
    }

    private sealed class CardState
    {
        public bool Hovered;
        public CancellationTokenSource? FadeCts;
    }

    private sealed class RowInfo(TranslateTransform transform, double offset, double velocity, double setWidth)
    {
        public TranslateTransform Transform { get; } = transform;
        public double Offset { get; set; } = offset;
        public double Velocity { get; } = velocity;
        public double SetWidth { get; } = setWidth;
    }
}
