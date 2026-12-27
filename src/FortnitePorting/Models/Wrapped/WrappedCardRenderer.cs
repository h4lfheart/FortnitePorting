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

    private static readonly SKSamplingOptions HighQualitySampling = new(SKCubicResampler.Mitchell);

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

    private static void DrawBitmapHighQuality(SKCanvas canvas, SKBitmap bitmap, SKRect destRect)
    {
        using var image = SKImage.FromBitmap(bitmap);
        using var paint = new SKPaint { IsAntialias = true };
        canvas.DrawImage(image, destRect, HighQualitySampling, paint);
    }

    private static SKPaint ColorPaint(SKColor color) => new()
    {
        Color = color,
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
            DrawBitmapHighQuality(canvas, logo, logoRect);
            textX += logoSize + 18;
        }

        using var headerFont = new SKFont(DisplaySemibold.Value, 40);
        using var fpPaint = ColorPaint(TitleText);
        using var portingPaint = ColorPaint(Accent);
        canvas.DrawText("Fortnite ", textX, centerY + 14, SKTextAlign.Left, headerFont, fpPaint);
        canvas.DrawText("Porting", textX + headerFont.MeasureText("Fortnite "), centerY + 14, SKTextAlign.Left, headerFont, portingPaint);

        var pillText = $"{data.Year} Wrapped";
        using var pillFont = new SKFont(TextSemibold.Value, 32);
        using var pillTextPaint = ColorPaint(TextPrimary);
        var pillW = pillFont.MeasureText(pillText) + 52;
        var pillRect = new SKRoundRect(new SKRect(Width - 96 - pillW, centerY - 30, Width - 96, centerY + 30), 30, 30);

        using var pillBg = new SKPaint { Color = Layer2, IsAntialias = true };
        canvas.DrawRoundRect(pillRect, pillBg);
        canvas.DrawText(pillText, Width - 96 - pillW / 2f, centerY + 11, SKTextAlign.Center, pillFont, pillTextPaint);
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
            DrawBitmapHighQuality(canvas, data.AvatarBitmap, avatarRect);
            canvas.Restore();
        }
        else
        {
            using var fallbackBg = new SKPaint { Color = Layer2, IsAntialias = true };
            canvas.DrawRoundRect(circle, fallbackBg);
        }

        using var nameFont = new SKFont(DisplaySemibold.Value, 52);
        using var namePaint = ColorPaint(TextPrimary);
        canvas.DrawText(data.DisplayName, centerX, topY + avatarSize + 56, SKTextAlign.Center, nameFont, namePaint);

        if (!string.IsNullOrWhiteSpace(data.UserName))
        {
            using var handleFont = new SKFont(TextRegular.Value, 38);
            using var handlePaint = ColorPaint(TextSecondary);
            canvas.DrawText($"@{data.UserName}", centerX, topY + avatarSize + 102, SKTextAlign.Center, handleFont, handlePaint);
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
        using var numFont = new SKFont(DisplayHeavy.Value, 176);
        using var numPaint = ColorPaint(AccentLight);
        numPaint.Shader = numShader;
        canvas.DrawText(data.TotalAssetsExported.ToString("N0"), centerX, 646, SKTextAlign.Center, numFont, numPaint);

        using var labelFont = new SKFont(TextSemibold.Value, 40);
        using var labelPaint = ColorPaint(TextSecondary);
        canvas.DrawText("Assets Exported", centerX, 724, SKTextAlign.Center, labelFont, labelPaint);
    }

    private static void DrawTopAsset(SKCanvas canvas, WrappedCardData data)
    {
        if (data.TopAsset is not { } top) return;

        const float centerX = Width / 2f;

        using var nameFont = new SKFont(DisplayBold.Value, 52);
        using var namePaint = ColorPaint(TextPrimary);
        var truncated = TruncateText(top.DisplayName, nameFont, Width - 180);
        canvas.DrawText(truncated, centerX, 868, SKTextAlign.Center, nameFont, namePaint);

        using var labelFont = new SKFont(TextSemibold.Value, 40);
        using var labelPaint = ColorPaint(TextSecondary);
        canvas.DrawText("Favorite Asset", centerX, 922, SKTextAlign.Center, labelFont, labelPaint);

        if (top.IconSkiaBitmap is not null)
        {
            const float iconSize = 236;
            var iconLeft = centerX - iconSize / 2f;
            const float iconTop = 960;
            var iconRect = new SKRect(iconLeft, iconTop, iconLeft + iconSize, iconTop + iconSize);
            var roundRect = new SKRoundRect(iconRect, 28, 28);

            canvas.Save();
            canvas.ClipRoundRect(roundRect, antialias: true);
            DrawBitmapHighQuality(canvas, top.IconSkiaBitmap, iconRect);
            canvas.Restore();
        }
    }

    private static void DrawFooter(SKCanvas canvas)
    {
        using var footFont = new SKFont(TextSemibold.Value, 36);
        using var footPaint = ColorPaint(TextTertiary);
        canvas.DrawText("#FortnitePortingWrapped", Width / 2f, Height - 80, SKTextAlign.Center, footFont, footPaint);
    }

    private static string TruncateText(string text, SKFont font, float maxWidth)
    {
        if (font.MeasureText(text) <= maxWidth)
            return text;

        var len = text.Length;
        while (len > 1 && font.MeasureText(text[..len] + "...") > maxWidth)
            len--;

        return text[..len] + "...";
    }
}
