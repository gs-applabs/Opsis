using System;
using System.IO;
using SkiaSharp;

namespace MotionDesk.Services;

/// <summary>Bounded, static raster decoding; no dependence on installed WebP codecs.
/// Native Skia is loaded only when a pack image is decoded or a WebP tile is displayed.</summary>
public static class WallpaperPackImage
{
    public static SKBitmap Decode(byte[] bytes, string extension, int maxWidth = 8192, int maxHeight = 8192, long maxPixels = 40_000_000)
    {
        if (bytes.Length == 0 || bytes.Length > 32 * 1024 * 1024)
            throw new InvalidDataException("Image byte quota exceeded.");
        using var stream = new MemoryStream(bytes, writable: false);
        using var codec = SKCodec.Create(stream) ?? throw new InvalidDataException("Invalid image.");
        var expected = extension.ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => SKEncodedImageFormat.Jpeg,
            ".png" => SKEncodedImageFormat.Png,
            ".webp" => SKEncodedImageFormat.Webp,
            _ => throw new InvalidDataException("Unsupported image extension.")
        };
        var info = codec.Info;
        if (codec.EncodedFormat != expected || codec.FrameCount > 1 ||
            info.Width <= 0 || info.Height <= 0 || info.Width > maxWidth || info.Height > maxHeight ||
            (long)info.Width * info.Height > maxPixels)
            throw new InvalidDataException("Invalid image format, animation or dimensions.");
        var bitmap = new SKBitmap(new SKImageInfo(info.Width, info.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        try
        {
            if (bitmap.GetPixels() == IntPtr.Zero ||
                codec.GetPixels(bitmap.Info, bitmap.GetPixels()) != SKCodecResult.Success)
                throw new InvalidDataException("Incomplete or invalid image data.");
            return bitmap;
        }
        catch { bitmap.Dispose(); throw; }
    }

    // Copy premultiplied BGRA directly to the WinForms bitmap, avoiding
    // the previous in-memory PNG encode/decode round trip.
    internal static System.Drawing.Bitmap ToDrawingBitmap(SKBitmap source)
    {
        if (source.ColorType != SKColorType.Bgra8888 || source.AlphaType != SKAlphaType.Premul)
            throw new InvalidDataException("Expected premultiplied BGRA bitmap.");
        var result = new System.Drawing.Bitmap(source.Width, source.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        try
        {
            var bounds = new System.Drawing.Rectangle(0,0,result.Width,result.Height);
            var data = result.LockBits(bounds,System.Drawing.Imaging.ImageLockMode.WriteOnly,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            try
            {
                var row = new byte[checked(source.Width * 4)];
                IntPtr pixels = source.GetPixels();
                if (pixels == IntPtr.Zero) throw new InvalidDataException("Missing image pixels.");
                for (int y=0;y<source.Height;y++)
                {
                    System.Runtime.InteropServices.Marshal.Copy(IntPtr.Add(pixels, checked(y*source.RowBytes)),row,0,row.Length);
                    System.Runtime.InteropServices.Marshal.Copy(row,0,IntPtr.Add(data.Scan0,checked(y*data.Stride)),row.Length);
                }
            }
            finally { result.UnlockBits(data); }
            return result;
        }
        catch { result.Dispose(); throw; }
    }

    public static System.Drawing.Image ReadThumbnail(string path, int width)
    {
        // Bound the bytes actually read, not only an earlier FileInfo snapshot.
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
        long length = stream.Length;
        if (length is <= 0 or > 32L * 1024 * 1024)
            throw new InvalidDataException("Image byte quota exceeded.");
        var bytes = new byte[checked((int)length)];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1) throw new InvalidDataException("Image size changed during read.");
        using var bitmap = Decode(bytes, Path.GetExtension(path));
        // Fit both dimensions with one scale, rather than clipping the
        // computed height and stretching tall posters into a different ratio.
        int w = Math.Clamp(width, 1, Math.Min(960, bitmap.Width));
        int h = Math.Max(1, (int)((long)bitmap.Height * w / bitmap.Width));
        if (h > 960)
        {
            h = 960;
            w = Math.Max(1, (int)((long)bitmap.Width * h / bitmap.Height));
        }
        using var thumb = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(thumb))
        {
            canvas.Clear(SKColors.Transparent);
            canvas.DrawBitmap(bitmap, new SKRect(0, 0, w, h), new SKSamplingOptions(SKFilterMode.Linear));
        }
        return ToDrawingBitmap(thumb);
    }
}
