using SkiaSharp;

namespace ProfileMatcher.Core.Ocr;

/// <summary>
/// Prepares an image for OCR: grayscale, contrast stretch and upscale. The same step runs
/// automatically before every OCR call; nothing has to be done by hand.
/// </summary>
public static class ImagePreprocessor
{
    /// <param name="invert">Turns light text on a dark background into dark text on light.</param>
    public static byte[] Prepare(byte[] imageBytes, double upscale, int maxWidth, bool invert)
    {
        using var source = Decode(imageBytes);
        return Prepare(source, upscale, maxWidth, invert);
    }

    /// <summary>Decodes an image; anything that is not a readable picture gives an <see cref="InvalidDataException"/>.</summary>
    public static SKBitmap Decode(byte[] imageBytes)
    {
        try
        {
            return SKBitmap.Decode(imageBytes)
                ?? throw new InvalidDataException("The image could not be decoded (unsupported or corrupt image).");
        }
        catch (InvalidDataException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new InvalidDataException("The image could not be decoded (unsupported or corrupt image).", ex);
        }
    }

    public static byte[] Prepare(SKBitmap source, double upscale, int maxWidth, bool invert)
    {
        // Scale: enlarge small images, never exceed maxWidth.
        var targetWidth = (int)Math.Min(source.Width * upscale, Math.Max(maxWidth, source.Width));
        targetWidth = Math.Max(targetWidth, 1);
        var targetHeight = (int)Math.Round(source.Height * (targetWidth / (double)source.Width));

        var info = new SKImageInfo(targetWidth, targetHeight, SKColorType.Gray8, SKAlphaType.Opaque);
        using var gray = new SKBitmap(info);
        using (var canvas = new SKCanvas(gray))
        {
            canvas.Clear(SKColors.White);
            using var paint = new SKPaint { IsAntialias = true };
            var sampling = new SKSamplingOptions(SKCubicResampler.Mitchell);
            using var image = SKImage.FromBitmap(source);
            canvas.DrawImage(image, new SKRect(0, 0, targetWidth, targetHeight), sampling, paint);
        }

        StretchContrast(gray, invert);

        using var outImage = SKImage.FromBitmap(gray);
        using var data = outImage.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    /// <summary>Linear stretch between the 1st and 99th percentile, optionally inverted.</summary>
    private static void StretchContrast(SKBitmap gray, bool invert)
    {
        var pixels = gray.GetPixelSpan();
        var histogram = new long[256];
        foreach (var p in pixels)
            histogram[p]++;

        var total = (long)pixels.Length;
        long acc = 0;
        int low = 0, high = 255;
        for (var i = 0; i < 256; i++)
        {
            acc += histogram[i];
            if (acc >= total * 0.01) { low = i; break; }
        }
        acc = 0;
        for (var i = 255; i >= 0; i--)
        {
            acc += histogram[i];
            if (acc >= total * 0.01) { high = i; break; }
        }
        if (high <= low)
        {
            low = 0;
            high = 255;
        }

        var lut = new byte[256];
        for (var i = 0; i < 256; i++)
        {
            var v = (i - low) * 255.0 / (high - low);
            v = Math.Clamp(v, 0, 255);
            lut[i] = (byte)(invert ? 255 - v : v);
        }

        for (var i = 0; i < pixels.Length; i++)
            pixels[i] = lut[pixels[i]];
    }
}
