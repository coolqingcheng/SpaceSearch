using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using SpaceSearch.Core.Icons;

namespace SpaceSearch.App.Services;

/// <summary>Turns the raw icon pixels of the core library into Avalonia bitmaps.</summary>
public static class IconFactory
{
    private static readonly Dictionary<string, Bitmap> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object Sync = new();

    /// <summary>Creates (or reuses) the bitmap of an icon.</summary>
    public static Bitmap? Get(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        lock (Sync)
        {
            if (Cache.TryGetValue(path, out var cached))
            {
                return cached;
            }
        }

        var bitmap = Create(path);
        if (bitmap is null)
        {
            return null;
        }

        lock (Sync)
        {
            if (Cache.Count > 256)
            {
                Cache.Clear();
            }

            Cache[path] = bitmap;
        }

        return bitmap;
    }

    private static Bitmap? Create(string path)
    {
        var icon = IconExtractor.Extract(path, 32);
        return icon is null ? null : Create(icon);
    }

    /// <summary>Converts raw BGRA pixels into an Avalonia bitmap.</summary>
    public static Bitmap? Create(IconBitmap icon)
    {
        try
        {
            var size = new PixelSize(icon.Width, icon.Height);
            var bitmap = new WriteableBitmap(size, new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Unpremul);

            using (var framebuffer = bitmap.Lock())
            {
                var rowBytes = framebuffer.RowBytes;

                unsafe
                {
                    var destination = (byte*)framebuffer.Address;

                    for (var y = 0; y < icon.Height; y++)
                    {
                        var source = icon.Pixels.AsSpan(y * icon.Width * 4, icon.Width * 4);
                        var target = new Span<byte>(destination + (y * rowBytes), icon.Width * 4);
                        source.CopyTo(target);
                    }
                }
            }

            return bitmap;
        }
        catch (Exception)
        {
            return null;
        }
    }
}

