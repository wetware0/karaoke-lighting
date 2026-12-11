using System.Security.Cryptography;
using System.Text;

namespace KaraokeLightingController;

public sealed record TrackArtwork(byte[] Data, string MimeType);

public static class TrackArtworkReader
{
    public static TrackArtwork? ReadEmbedded(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !System.IO.File.Exists(filePath))
        {
            return null;
        }

        using TagLib.File tagFile = TagLib.File.Create(filePath);
        TagLib.IPicture? picture = tagFile.Tag.Pictures
            .FirstOrDefault(candidate => candidate.Type == TagLib.PictureType.FrontCover)
            ?? tagFile.Tag.Pictures.FirstOrDefault();

        if (picture is null)
        {
            return null;
        }

        byte[] data = picture.Data.Data;
        return data.Length == 0 ? null : new TrackArtwork(data, picture.MimeType ?? string.Empty);
    }
}

public static class CoverPalette
{
    public static RgbColor? FindPrimary(Bitmap source)
    {
        return Analyze(source).Primary;
    }

    public static CoverPaletteAnalysis Analyze(Bitmap source)
    {
        ArgumentNullException.ThrowIfNull(source);

        const int sampleSize = 64;
        using Bitmap sample = new(sampleSize, sampleSize);
        using (Graphics graphics = Graphics.FromImage(sample))
        {
            graphics.DrawImage(source, 0, 0, sampleSize, sampleSize);
        }

        Dictionary<int, ColorBucket> buckets = [];
        int opaquePixels = 0;
        int usefulPixels = 0;
        for (int y = 0; y < sample.Height; y++)
        {
            for (int x = 0; x < sample.Width; x++)
            {
                Color pixel = sample.GetPixel(x, y);
                if (pixel.A < 128)
                {
                    continue;
                }
                opaquePixels++;

                int maximum = Math.Max(pixel.R, Math.Max(pixel.G, pixel.B));
                int minimum = Math.Min(pixel.R, Math.Min(pixel.G, pixel.B));
                if (maximum < 28 || minimum > 238)
                {
                    continue;
                }

                double saturation = maximum == 0 ? 0 : (maximum - minimum) / (double)maximum;
                if (saturation < 0.12)
                {
                    continue;
                }
                usefulPixels++;

                int key = ((pixel.R >> 5) << 6) | ((pixel.G >> 5) << 3) | (pixel.B >> 5);
                if (!buckets.TryGetValue(key, out ColorBucket? bucket))
                {
                    bucket = new ColorBucket();
                    buckets[key] = bucket;
                }

                bucket.Add(pixel, saturation);
            }
        }

        if (opaquePixels == 0 || usefulPixels < opaquePixels * 0.08)
        {
            return new CoverPaletteAnalysis(null, 0, 0);
        }

        ColorBucket? winner = buckets.Values
            .OrderByDescending(bucket => bucket.Score)
            .FirstOrDefault();

        if (winner is null)
        {
            return new CoverPaletteAnalysis(null, 0, usefulPixels / (double)opaquePixels);
        }

        double usefulRatio = usefulPixels / (double)opaquePixels;
        double confidence = Math.Clamp(usefulRatio * 1.5, 0, 1) * winner.AverageSaturation;
        if (confidence < 0.40)
        {
            return new CoverPaletteAnalysis(null, confidence, usefulRatio);
        }

        Color color = winner.Average;
        int brightest = Math.Max(color.R, Math.Max(color.G, color.B));
        if (brightest < 120)
        {
            double scale = 120d / Math.Max(1, brightest);
            color = Color.FromArgb(
                Math.Min(255, (int)Math.Round(color.R * scale)),
                Math.Min(255, (int)Math.Round(color.G * scale)),
                Math.Min(255, (int)Math.Round(color.B * scale)));
        }

        return new CoverPaletteAnalysis(
            new RgbColor(color.R, color.G, color.B),
            confidence,
            usefulRatio);
    }

    public static RgbColor FromTrackIdentity(string artist, string title)
    {
        return PaletteBuilder.ForTrack(artist, title).Primary;
    }

    private sealed class ColorBucket
    {
        private long red;
        private long green;
        private long blue;
        private double saturation;

        public int Count { get; private set; }

        public double Score => Count * (0.4 + (saturation / Math.Max(1, Count)));

        public double AverageSaturation => saturation / Math.Max(1, Count);

        public Color Average => Color.FromArgb(
            (int)(red / Math.Max(1, Count)),
            (int)(green / Math.Max(1, Count)),
            (int)(blue / Math.Max(1, Count)));

        public void Add(Color color, double pixelSaturation)
        {
            red += color.R;
            green += color.G;
            blue += color.B;
            saturation += pixelSaturation;
            Count++;
        }
    }
}

public sealed record CoverPaletteAnalysis(
    RgbColor? Primary,
    double Confidence,
    double UsefulPixelRatio);
