using System;
using System.IO;
using Avalonia.Platform;
using Serilog;
using SkiaSharp;

namespace FortnitePorting.Models.Wrapped;

public record WrappedCardData(
    int Year,
    string DisplayName,
    string UserName,
    SKBitmap? AvatarBitmap,
    long TotalAssetsExported,
    WrappedTopAssetItem? TopAsset);

public static class WrappedCardRenderer
{
    private const int Width = 1080;
    private const int Height = 1350;

    private static readonly SKColor WindowBg = SKColor.Parse("#100B1B");
    private static readonly SKColor ContentBg = SKColor.Parse("#0A0712");
    private static readonly SKColor CardBgTop = SKColor.Parse("#211638");
    private static readonly SKColor CardBgBottom = SKColor.Parse("#151024");
    private static readonly SKColor Layer2 = SKColor.Parse("#2D1F4B");
    private static readonly SKColor SeparatorLayer2 = SKColor.Parse("#4A3474");
    private static readonly SKColor TitleText = SKColor.Parse("#DDD8F0");
    private static readonly SKColor TextPrimary = SKColor.Parse("#E6E0F8");
    private static readonly SKColor TextSecondary = SKColor.Parse("#B4A4D4");
    private static readonly SKColor TextTertiary = SKColor.Parse("#9A7BD0");
    private static readonly SKColor Accent = SKColor.Parse("#953BF8");
    private static readonly SKColor AccentLight = SKColor.Parse("#C084FC");

    private static readonly Lazy<SKTypeface> DisplayHeavy = new(() => LoadTypeface("avares://FortnitePorting/Assets/Fonts/SF/SF-Pro-Display-Heavy.otf"));
    private static readonly Lazy<SKTypeface> DisplayBold = new(() => LoadTypeface("avares://FortnitePorting/Assets/Fonts/SF/SF-Pro-Display-Bold.otf"));
    private static readonly Lazy<SKTypeface> DisplaySemibold = new(() => LoadTypeface("avares://FortnitePorting/Assets/Fonts/SF/SF-Pro-Display-Semibold.otf"));
    private static readonly Lazy<SKTypeface> TextSemibold = new(() => LoadTypeface("avares://FortnitePorting/Assets/Fonts/SF/SF-Pro-Text-Semibold.otf"));
    private static readonly Lazy<SKTypeface> TextRegular = new(() => LoadTypeface("avares://FortnitePorting/Assets/Fonts/SF/SF-Pro-Text-Regular.otf"));
    private static readonly Lazy<SKBitmap?> LogoBitmap = new(LoadLogo);

    public static byte[] RenderPng(WrappedCardData data)
    {
        var info = new SKImageInfo(Width, Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        var canvas = surface.Canvas;

        DrawBackground(canvas);
        DrawFrame(canvas);
        DrawHeader(canvas, data);
        DrawUserBadge(canvas, data);
        DrawHeroStat(canvas, data);
        DrawTopAsset(canvas, data);
        DrawFooter(canvas);

        using var image = surface.Snapshot();
        using var encoded = image.Encode(SKEncodedImageFormat.Png, 100);
        return encoded.ToArray();
    }

    private static SKTypeface LoadTypeface(string avaresUri)
    {
        using var stream = AssetLoader.Open(new Uri(avaresUri));
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        memory.Position = 0;
        return SKTypeface.FromStream(memory) ?? SKTypeface.Default;
    }

    private static SKBitmap? LoadLogo()
    {
        try
        {
            using var stream = AssetLoader.Open(new Uri("avares://FortnitePorting/Assets/LogoRebrand.png"));
            return SKBitmap.Decode(stream);
        }
        catch (Exception e)
        {
            Log.Warning(e, "Failed to load logo for Wrapped card");
            return null;
        }
    }

    private static SKPaint CreateImagePaint() => new()
    {
        FilterQuality = SKFilterQuality.High,
        IsAntialias = true,
    };

    private static SKPaint TextPaint(SKTypeface typeface, float size, SKColor color, SKTextAlign align = SKTextAlign.Left) => new()
    {
        Typeface = typeface,
        TextSize = size,
        Color = color,
        TextAlign = align,
        IsAntialias = true,
    };

    private static void DrawBackground(SKCanvas canvas)
    {
        using var bgPaint = new SKPaint
        {
            Shader = SKShader.CreateLinearGradient(
                new SKPoint(0, 0),
                new SKPoint(0, Height),
                [WindowBg, ContentBg],
                SKShaderTileMode.Clamp)
        };
        canvas.DrawRect(0, 0, Width, Height, bgPaint);
    }

    private static void DrawFrame(SKCanvas canvas)
    {
        var rect = new SKRoundRect(new SKRect(44, 44, Width - 44, Height - 44), 32, 32);

        using var cardFill = new SKPaint
        {
            Shader = SKShader.CreateLinearGradient(
                new SKPoint(0, 44),
                new SKPoint(0, Height - 44),
                [CardBgTop, CardBgBottom],
                SKShaderTileMode.Clamp),
            IsAntialias = true
        };
        canvas.DrawRoundRect(rect, cardFill);

        using var stroke = new SKPaint
        {
            Color = SeparatorLayer2,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 2,
            IsAntialias = true
        };
        canvas.DrawRoundRect(rect, stroke);
    }

    private static void DrawHeader(SKCanvas canvas, WrappedCardData data)
    {
        const float left = 96;
        const float centerY = 122;

        var textX = left;
        if (LogoBitmap.Value is { } logo)
        {
            const float logoSize = 62;
            var logoRect = new SKRect(left, centerY - logoSize / 2f, left + logoSize, centerY + logoSize / 2f);
            using var logoPaint = CreateImagePaint();
            canvas.DrawBitmap(logo, logoRect, logoPaint);
            textX += logoSize + 18;
        }

        using var fpPaint = TextPaint(DisplaySemibold.Value, 40, TitleText);
        using var portingPaint = TextPaint(DisplaySemibold.Value, 40, Accent);
        canvas.DrawText("Fortnite ", textX, centerY + 14, fpPaint);
        canvas.DrawText("Porting", textX + fpPaint.MeasureText("Fortnite "), centerY + 14, portingPaint);

        var pillText = $"{data.Year} Wrapped";
        using var pillTextPaint = TextPaint(TextSemibold.Value, 32, TextPrimary, SKTextAlign.Center);
        var pillW = pillTextPaint.MeasureText(pillText) + 52;
        var pillRect = new SKRoundRect(new SKRect(Width - 96 - pillW, centerY - 30, Width - 96, centerY + 30), 30, 30);

        using var pillBg = new SKPaint { Color = Layer2, IsAntialias = true };
        canvas.DrawRoundRect(pillRect, pillBg);
        canvas.DrawText(pillText, Width - 96 - pillW / 2f, centerY + 11, pillTextPaint);
    }

    private static void DrawUserBadge(SKCanvas canvas, WrappedCardData data)
    {
        const float centerX = Width / 2f;
        const float topY = 200;
        const float avatarSize = 124;

        var avatarRect = new SKRect(centerX - avatarSize / 2f, topY, centerX + avatarSize / 2f, topY + avatarSize);
        var circle = new SKRoundRect(avatarRect, avatarSize / 2f, avatarSize / 2f);

        if (data.AvatarBitmap is not null)
        {
            canvas.Save();
            canvas.ClipRoundRect(circle, antialias: true);
            using var avatarPaint = CreateImagePaint();
            canvas.DrawBitmap(data.AvatarBitmap, avatarRect, avatarPaint);
            canvas.Restore();
        }
        else
        {
            using var fallbackBg = new SKPaint { Color = Layer2, IsAntialias = true };
            canvas.DrawRoundRect(circle, fallbackBg);
        }

        using var namePaint = TextPaint(DisplaySemibold.Value, 52, TextPrimary, SKTextAlign.Center);
        canvas.DrawText(data.DisplayName, centerX, topY + avatarSize + 56, namePaint);

        if (!string.IsNullOrWhiteSpace(data.UserName))
        {
            using var handlePaint = TextPaint(TextRegular.Value, 38, TextSecondary, SKTextAlign.Center);
            canvas.DrawText($"@{data.UserName}", centerX, topY + avatarSize + 102, handlePaint);
        }
    }

    private static void DrawHeroStat(SKCanvas canvas, WrappedCardData data)
    {
        const float centerX = Width / 2f;

        using var numShader = SKShader.CreateLinearGradient(
            new SKPoint(0, 500),
            new SKPoint(0, 660),
            [AccentLight, Accent],
            SKShaderTileMode.Clamp);
        using var numPaint = TextPaint(DisplayHeavy.Value, 176, AccentLight, SKTextAlign.Center);
        numPaint.Shader = numShader;
        canvas.DrawText(data.TotalAssetsExported.ToString("N0"), centerX, 646, numPaint);

        using var labelPaint = TextPaint(TextSemibold.Value, 40, TextSecondary, SKTextAlign.Center);
        canvas.DrawText("Assets Exported", centerX, 724, labelPaint);
    }

    private static void DrawTopAsset(SKCanvas canvas, WrappedCardData data)
    {
        if (data.TopAsset is not { } top) return;

        const float centerX = Width / 2f;

        using var namePaint = TextPaint(DisplayBold.Value, 52, TextPrimary, SKTextAlign.Center);
        var truncated = TruncateText(top.DisplayName, namePaint, Width - 180);
        canvas.DrawText(truncated, centerX, 868, namePaint);

        using var labelPaint = TextPaint(TextSemibold.Value, 40, TextSecondary, SKTextAlign.Center);
        canvas.DrawText("Favorite Asset", centerX, 922, labelPaint);

        if (top.IconSkiaBitmap is not null)
        {
            const float iconSize = 236;
            var iconLeft = centerX - iconSize / 2f;
            const float iconTop = 960;
            var iconRect = new SKRect(iconLeft, iconTop, iconLeft + iconSize, iconTop + iconSize);
            var roundRect = new SKRoundRect(iconRect, 28, 28);

            canvas.Save();
            canvas.ClipRoundRect(roundRect, antialias: true);
            using var iconPaint = CreateImagePaint();
            canvas.DrawBitmap(top.IconSkiaBitmap, iconRect, iconPaint);
            canvas.Restore();
        }
    }

    private static void DrawFooter(SKCanvas canvas)
    {
        using var footPaint = TextPaint(TextSemibold.Value, 36, TextTertiary, SKTextAlign.Center);
        canvas.DrawText("#FortnitePortingWrapped", Width / 2f, Height - 80, footPaint);
    }

    private static string TruncateText(string text, SKPaint paint, float maxWidth)
    {
        if (paint.MeasureText(text) <= maxWidth)
            return text;

        var len = text.Length;
        while (len > 1 && paint.MeasureText(text[..len] + "...") > maxWidth)
            len--;

        return text[..len] + "...";
    }
}
