using System;
using System.IO;
using KDPVolumeFormatter.Core.Models;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace KDPVolumeFormatter.Services;

public static class CoverImagePostProcessor
{
    public static byte[]? BuildPreviewPngBytes(string imagePath, int maxWidth = 560, int maxHeight = 800)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(imagePath) || !File.Exists(imagePath)) return null;
            using var source = Image.Load<Rgba32>(imagePath);
            using var resized = source.Clone(ctx => ctx.Resize(new ResizeOptions
            {
                Mode = ResizeMode.Max,
                Size = new Size(maxWidth, maxHeight)
            }));
            using var ms = new MemoryStream();
            resized.Save(ms, new PngEncoder());
            return ms.ToArray();
        }
        catch
        {
            return null;
        }
    }

    public static (byte[]? ImageBytes, string? Error) NormalizeAndValidate(byte[] sourceBytes, CoverTargetType targetType, TrimSize trimSize)
    {
        try
        {
            using var source = Image.Load<Rgba32>(sourceBytes);
            var (targetW, targetH) = GetTargetDimensions(targetType, trimSize);

            using var rendered = RenderCoverCanvas(source, targetW, targetH);
            var qualityError = ValidateQuality(rendered);
            if (!string.IsNullOrWhiteSpace(qualityError))
                return (null, qualityError);

            using var ms = new MemoryStream();
            rendered.Save(ms, new PngEncoder());
            return (ms.ToArray(), null);
        }
        catch (Exception ex)
        {
            return (null, "Cover post-process failed: " + ex.Message);
        }
    }

    public static (byte[]? ImageBytes, string? Error) ApplyManualFraming(
        byte[] sourceBytes,
        CoverTargetType targetType,
        TrimSize trimSize,
        double zoom,
        double offsetX,
        double offsetY)
    {
        try
        {
            using var source = Image.Load<Rgba32>(sourceBytes);
            var (targetW, targetH) = GetTargetDimensions(targetType, trimSize);
            using var rendered = RenderCoverCanvas(source, targetW, targetH, zoom, offsetX, offsetY);
            using var ms = new MemoryStream();
            rendered.Save(ms, new PngEncoder());
            return (ms.ToArray(), null);
        }
        catch (Exception ex)
        {
            return (null, "Manual framing failed: " + ex.Message);
        }
    }

    public static (int Width, int Height) GetTargetDimensions(CoverTargetType targetType, TrimSize trimSize)
    {
        if (targetType == CoverTargetType.EbookFront)
            return (1600, 2560);

        var (trimW, trimH) = trimSize switch
        {
            TrimSize.FiveByEight => (5.0, 8.0),
            TrimSize.FiveFiveByEightFive => (5.5, 8.5),
            TrimSize.SixByNine => (6.0, 9.0),
            _ => (6.0, 9.0)
        };

        const int baseHeight = 2700;
        var width = Math.Max(1200, (int)Math.Round(baseHeight * (trimW / trimH)));
        return (width, baseHeight);
    }

    private static Image<Rgba32> RenderCoverCanvas(Image<Rgba32> source, int targetW, int targetH, double zoom = 1.0, double offsetX = 0.0, double offsetY = 0.0)
    {
        var bg = ComputeAverageColor(source);
        var canvas = new Image<Rgba32>(targetW, targetH, bg.ToPixel<Rgba32>());

        var clampedZoom = Math.Clamp(zoom, 1.0, 3.0);
        var clampedOffsetX = Math.Clamp(offsetX, -1.0, 1.0);
        var clampedOffsetY = Math.Clamp(offsetY, -1.0, 1.0);
        // Default is fit-inside. Zoom > 1 lets users crop intentionally while choosing framing.
        var baseScale = Math.Min((double)targetW / source.Width, (double)targetH / source.Height);
        var scale = baseScale * clampedZoom;
        var scaledW = Math.Max(1, (int)Math.Round(source.Width * scale));
        var scaledH = Math.Max(1, (int)Math.Round(source.Height * scale));

        using var fitted = source.Clone(ctx => ctx.Resize(new ResizeOptions
        {
            Size = new Size(scaledW, scaledH),
            Mode = ResizeMode.Stretch
        }));

        var slackX = targetW - scaledW;
        var slackY = targetH - scaledH;
        var x = (int)Math.Round((slackX / 2.0) + ((Math.Abs(slackX) / 2.0) * clampedOffsetX));
        var y = (int)Math.Round((slackY / 2.0) + ((Math.Abs(slackY) / 2.0) * clampedOffsetY));
        canvas.Mutate(ctx => ctx.DrawImage(fitted, new Point(x, y), 1f));
        return canvas;
    }

    private static Color ComputeAverageColor(Image<Rgba32> image)
    {
        double r = 0;
        double g = 0;
        double b = 0;
        var count = 0;
        var stepX = Math.Max(1, image.Width / 32);
        var stepY = Math.Max(1, image.Height / 32);
        for (var y = 0; y < image.Height; y += stepY)
        {
            for (var x = 0; x < image.Width; x += stepX)
            {
                var p = image[x, y];
                r += p.R;
                g += p.G;
                b += p.B;
                count++;
            }
        }
        if (count <= 0) return Color.Black;
        return Color.FromRgb(
            (byte)Math.Clamp((int)Math.Round(r / count), 0, 255),
            (byte)Math.Clamp((int)Math.Round(g / count), 0, 255),
            (byte)Math.Clamp((int)Math.Round(b / count), 0, 255));
    }

    private static string? ValidateQuality(Image<Rgba32> image)
    {
        var fullStd = ComputeLumaStdDev(image, 0, 0, image.Width, image.Height);
        var centerStd = ComputeLumaStdDev(
            image,
            image.Width / 5,
            image.Height / 5,
            image.Width * 3 / 5,
            image.Height * 3 / 5);
        var topSafeStd = ComputeLumaStdDev(image, 0, 0, image.Width, image.Height * 3 / 10);

        if (fullStd < 12)
            return "Generated cover is too flat/low-contrast. Retry generation.";
        if (centerStd < 10)
            return "Generated cover has weak central subject contrast. Retry generation.";
        if (topSafeStd > 58)
            return "Generated cover is too busy in title-safe top area. Retry generation.";
        return null;
    }

    public static string BuildStyleReferenceFromImage(string imagePath)
    {
        try
        {
            if (!File.Exists(imagePath)) return "";
            using var image = Image.Load<Rgba32>(imagePath);
            var w = image.Width;
            var h = image.Height;
            var sampleStepX = Math.Max(1, w / 24);
            var sampleStepY = Math.Max(1, h / 24);

            double r = 0, g = 0, b = 0;
            var n = 0;
            for (var y = 0; y < h; y += sampleStepY)
            {
                for (var x = 0; x < w; x += sampleStepX)
                {
                    var p = image[x, y];
                    r += p.R;
                    g += p.G;
                    b += p.B;
                    n++;
                }
            }
            if (n == 0) return "";
            var ar = (int)Math.Round(r / n);
            var ag = (int)Math.Round(g / n);
            var ab = (int)Math.Round(b / n);
            var avgHex = $"#{ar:X2}{ag:X2}{ab:X2}";
            var contrast = ComputeLumaStdDev(image, 0, 0, w, h);
            var mood = contrast < 25 ? "soft/low-contrast" : contrast < 45 ? "balanced contrast" : "high-contrast dramatic";
            return $"Style reference hints from previous cover: dominant tone around {avgHex}, overall contrast mood {mood}. Keep consistent character rendering style and lighting mood.";
        }
        catch
        {
            return "";
        }
    }

    private static double ComputeLumaStdDev(Image<Rgba32> image, int x, int y, int w, int h)
    {
        var x2 = Math.Min(image.Width, Math.Max(0, x + w));
        var y2 = Math.Min(image.Height, Math.Max(0, y + h));
        var x1 = Math.Max(0, x);
        var y1 = Math.Max(0, y);
        if (x2 <= x1 || y2 <= y1) return 0;

        double sum = 0;
        double sumSq = 0;
        var count = 0;
        for (var yy = y1; yy < y2; yy++)
        {
            for (var xx = x1; xx < x2; xx++)
            {
                var p = image[xx, yy];
                var luma = (0.2126 * p.R) + (0.7152 * p.G) + (0.0722 * p.B);
                sum += luma;
                sumSq += luma * luma;
                count++;
            }
        }
        if (count == 0) return 0;
        var mean = sum / count;
        var variance = (sumSq / count) - (mean * mean);
        return variance <= 0 ? 0 : Math.Sqrt(variance);
    }
}
