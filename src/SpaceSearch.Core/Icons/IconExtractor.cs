using System.Runtime.InteropServices;
using SpaceSearch.Core.Native;

namespace SpaceSearch.Core.Icons;

/// <summary>A raw 32 bit BGRA icon image (top-down row order).</summary>
public sealed class IconBitmap
{
    public required byte[] Pixels { get; init; }

    public required int Width { get; init; }

    public required int Height { get; init; }
}

/// <summary>
/// Extracts the icon of an executable, a shortcut or a document.
/// The classic GDI path is used because it works for every file type and keeps the
/// alpha channel of the modern 32 bit icons.
/// </summary>
public static class IconExtractor
{
    private static readonly object Sync = new();
    private static readonly Dictionary<string, IconBitmap?> Cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Extracts the icon of the given file, or <c>null</c> when it has none.</summary>
    public static IconBitmap? Extract(string? path, int size = 32)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        var isShellPath = path.StartsWith("shell:", StringComparison.OrdinalIgnoreCase);

        // Folders have no file on disk, but the shell still has an icon for them.
        if (!isShellPath && !File.Exists(path) && !Directory.Exists(path))
        {
            return null;
        }

        var key = path + "|" + size;
        lock (Sync)
        {
            if (Cache.TryGetValue(key, out var cached))
            {
                return cached;
            }
        }

        IconBitmap? bitmap = null;
        try
        {
            bitmap = isShellPath ? ExtractWithShellFactory(path, size) : ExtractCore(path, size);
        }
        catch (Exception)
        {
            bitmap = null;
        }

        lock (Sync)
        {
            if (Cache.Count > 512)
            {
                Cache.Clear();
            }

            Cache[key] = bitmap;
        }

        return bitmap;
    }

    private static IconBitmap? ExtractWithShellFactory(string shellPath, int size)
    {
        var hbitmap = ShellAppsFolder.ExtractHbitmap(shellPath, Math.Max(size, 48));
        if (hbitmap == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            var pixels = ReadHbitmap(hbitmap, out var width, out var height, out var hasAlpha);
            if (pixels is null)
            {
                return null;
            }

            if (hasAlpha)
            {
                NormalizeAlpha(pixels);
            }
            else
            {
                SetOpaque(pixels);
            }

            return new IconBitmap { Pixels = pixels, Width = width, Height = height };
        }
        finally
        {
            Gdi.DeleteObject(hbitmap);
        }
    }

    private static IconBitmap? ExtractCore(string path, int size)
    {
        // The classic API is fast and works for executables.
        var icon = ExtractWithGdi(path, size);
        if (icon is not null)
        {
            return icon;
        }

        // The shell also knows how to handle installer shortcuts and documents.
        return ExtractWithShell(path, size);
    }

    /// <summary>Reads the icon of a file through the shell.</summary>
    private static IconBitmap? ExtractWithShell(string path, int size)
    {
        var flags = Shell32.ShgfiIcon | (size <= 16 ? Shell32.ShgfiSmallIcon : 0u);
        var info = new Shell32.SHELFILEINFO();

        var result = Shell32.SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf<Shell32.SHELFILEINFO>(), flags);
        if (result == 0 || info.hIcon == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            if (!User32.GetIconInfo(info.hIcon, out var iconInfo) || iconInfo.hbmColor == IntPtr.Zero)
            {
                return null;
            }

            var pixels = ReadHbitmap(iconInfo.hbmColor, out var width, out var height, out var hasAlpha);
            if (pixels is null)
            {
                return null;
            }

            if (hasAlpha)
            {
                NormalizeAlpha(pixels);
            }
            else if (iconInfo.hbmMask != IntPtr.Zero)
            {
                ApplyMaskAlpha(iconInfo.hbmMask, pixels, width, height);
            }
            else
            {
                SetOpaque(pixels);
            }

            return new IconBitmap { Pixels = pixels, Width = width, Height = height };
        }
        finally
        {
            User32.DestroyIcon(info.hIcon);
        }
    }

    private static IconBitmap? ExtractWithGdi(string path, int size)
    {
        // The first call only asks for the number of icons in the file.
        if (User32.ExtractIconEx(path, -1, out _, out _, 0) <= 0)
        {
            return null;
        }

        if (User32.ExtractIconEx(path, 0, out var large, out var small, 1) <= 0)
        {
            return null;
        }

        var icon = size <= 16 ? small : large;
        if (icon == IntPtr.Zero)
        {
            icon = large != IntPtr.Zero ? large : small;
        }

        if (icon == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            if (!User32.GetIconInfo(icon, out var info) || info.hbmColor == IntPtr.Zero)
            {
                return null;
            }

            var pixels = ReadHbitmap(info.hbmColor, out var width, out var height, out var hasAlpha);
            if (pixels is null)
            {
                return null;
            }

            if (hasAlpha)
            {
                // 32 bit icons already carry a usable alpha channel.
                NormalizeAlpha(pixels);
            }
            else if (info.hbmMask != IntPtr.Zero)
            {
                // Older icons store the transparency in a separate 1 bit mask.
                ApplyMaskAlpha(info.hbmMask, pixels, width, height);
            }
            else
            {
                SetOpaque(pixels);
            }

            return new IconBitmap { Pixels = pixels, Width = width, Height = height };
        }
        finally
        {
            if (large != IntPtr.Zero)
            {
                User32.DestroyIcon(large);
            }

            if (small != IntPtr.Zero)
            {
                User32.DestroyIcon(small);
            }
        }
    }

    /// <summary>Reads a bitmap into a top-down BGRA buffer.</summary>
    private static byte[]? ReadHbitmap(IntPtr hbitmap, out int width, out int height, out bool hasAlpha)
    {
        width = 0;
        height = 0;
        hasAlpha = false;

        var hdc = Gdi.GetDC(IntPtr.Zero);
        if (hdc == IntPtr.Zero)
        {
            return null;
        }

        var memDc = Gdi.CreateCompatibleDC(hdc);
        if (memDc == IntPtr.Zero)
        {
            Gdi.ReleaseDC(IntPtr.Zero, hdc);
            return null;
        }

        var previous = Gdi.SelectObject(memDc, hbitmap);
        try
        {
            // GetDIBits does not report the size of the bitmap, GetObject does.
            if (!Gdi.GetObject(hbitmap, Marshal.SizeOf<Gdi.BITMAP>(), out var info))
            {
                return null;
            }

            width = info.bmWidth;
            height = Math.Abs(info.bmHeight);
            hasAlpha = info.bmBitsPixel == 32;

            if (width <= 0 || height <= 0)
            {
                width = 0;
                height = 0;
                return null;
            }

            // Request top-down rows directly via negative biHeight; GetDIBits handles bottom-up sources automatically.
            var header = new Gdi.BITMAPINFOHEADER
            {
                biSize = (uint)Marshal.SizeOf<Gdi.BITMAPINFOHEADER>(),
                biWidth = width,
                biHeight = -height,
                biPlanes = 1,
                biBitCount = 32,
                biCompression = 0,
            };

            var buffer = new byte[width * height * 4];

            var copied = Gdi.GetDIBits(memDc, hbitmap, 0, (uint)height, buffer, ref header, 0);
            if (copied == 0)
            {
                width = 0;
                height = 0;
                return null;
            }

            return buffer;
        }
        finally
        {
            Gdi.SelectObject(memDc, previous);
            Gdi.DeleteDC(memDc);
            Gdi.ReleaseDC(IntPtr.Zero, hdc);
        }
    }

    /// <summary>Some drivers leave the alpha byte at zero, which would make the icon invisible.</summary>
    private static void NormalizeAlpha(byte[] pixels)
    {
        var anyVisible = false;
        for (var i = 3; i < pixels.Length; i += 4)
        {
            if (pixels[i] != 0)
            {
                anyVisible = true;
                break;
            }
        }

        if (anyVisible)
        {
            return;
        }

        SetOpaque(pixels);
    }

    private static void SetOpaque(byte[] pixels)
    {
        for (var i = 3; i < pixels.Length; i += 4)
        {
            pixels[i] = 0xFF;
        }
    }

    private static void ApplyMaskAlpha(IntPtr maskBitmap, byte[] pixels, int width, int height)
    {
        var hdc = Gdi.GetDC(IntPtr.Zero);
        if (hdc == IntPtr.Zero)
        {
            return;
        }

        var memDc = Gdi.CreateCompatibleDC(hdc);
        if (memDc == IntPtr.Zero)
        {
            Gdi.ReleaseDC(IntPtr.Zero, hdc);
            return;
        }

        var previous = Gdi.SelectObject(memDc, maskBitmap);
        try
        {
            var header = new Gdi.BITMAPINFOHEADER
            {
                biSize = (uint)Marshal.SizeOf<Gdi.BITMAPINFOHEADER>(),
                biWidth = width,
                biHeight = -height,
                biPlanes = 1,
                biBitCount = 1,
                biCompression = 0,
            };

            var stride = ((width + 31) / 32) * 4;
            var mask = new byte[stride * height];
            if (Gdi.GetDIBits(memDc, maskBitmap, 0, (uint)height, mask, ref header, 0) == 0)
            {
                return;
            }

            for (var y = 0; y < height; y++)
            {
                var maskRow = y * stride;
                var pixelRow = y * width * 4;
                for (var x = 0; x < width; x++)
                {
                    var bit = (mask[maskRow + (x >> 3)] >> (7 - (x & 7))) & 1;
                    var alpha = (byte)(bit == 0 ? 255 : 0);
                    pixels[pixelRow + (x * 4) + 3] = alpha;
                }
            }
        }
        finally
        {
            Gdi.SelectObject(memDc, previous);
            Gdi.DeleteDC(memDc);
            Gdi.ReleaseDC(IntPtr.Zero, hdc);
        }
    }
}
