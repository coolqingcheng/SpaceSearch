using System.IO.Compression;
using System.Text;

// Renders a crisp modern flat-style orange SpaceSearch app & tray icon
// using supersampled signed-distance fields and writes a multi-size Windows .ico (16..256)
// plus a 128px PNG logo for in-app branding.
internal static class Program
{
    private static readonly int[] Sizes = [16, 20, 24, 32, 48, 64, 128, 256];

    private static void Main(string[] args)
    {
        var output = args.Length > 0 ? args[0] : "src/SpaceSearch.App/Assets/SpaceSearch.ico";
        var fullOutput = Path.GetFullPath(output);
        var folder = Path.GetDirectoryName(fullOutput)!;
        Directory.CreateDirectory(folder);

        var images = Sizes.Select(RenderIcoEntry).ToList();

        using (var stream = File.Create(fullOutput))
        using (var writer = new BinaryWriter(stream))
        {
            writer.Write((ushort)0); // reserved
            writer.Write((ushort)1); // type = ICO
            writer.Write((ushort)images.Count);

            var offset = 6 + (16 * images.Count);
            foreach (var image in images)
            {
                writer.Write((byte)(image.Size >= 256 ? 0 : image.Size));
                writer.Write((byte)(image.Size >= 256 ? 0 : image.Size));
                writer.Write((byte)0);
                writer.Write((byte)0);
                writer.Write((ushort)1);
                writer.Write((ushort)32);
                writer.Write(image.Data.Length);
                writer.Write(offset);
                offset += image.Data.Length;
            }

            foreach (var image in images)
            {
                writer.Write(image.Data);
            }
        }

        // Crisp 128px flat logo for SettingsWindow header.
        var logoPath = Path.Combine(folder, "SpaceSearch-logo.png");
        File.WriteAllBytes(logoPath, EncodePng(RenderRgbaTopDown(128), 128, 128));

        if (args.Length > 1)
        {
            var previewPath = Path.GetFullPath(args[1]);
            Directory.CreateDirectory(Path.GetDirectoryName(previewPath)!);
            WriteContactSheet(previewPath);
            Console.WriteLine($"wrote preview {previewPath}");
        }

        Console.WriteLine($"wrote {fullOutput} ({new FileInfo(fullOutput).Length} bytes)");
        Console.WriteLine($"wrote {logoPath} ({new FileInfo(logoPath).Length} bytes)");
    }

    private sealed record RenderedEntry(int Size, byte[] Data);

    private static RenderedEntry RenderIcoEntry(int size)
    {
        var rgba = RenderRgbaTopDown(size);
        var data = size >= 256 ? EncodePng(rgba, size, size) : BuildDibEntry(rgba, size);
        return new RenderedEntry(size, data);
    }

    /// <summary>Renders top-down unpremultiplied RGBA pixels with supersampled anti-aliasing.</summary>
    private static byte[] RenderRgbaTopDown(int size)
    {
        var pixels = new byte[size * size * 4];
        var sub = size <= 32 ? 8 : 6;
        var invSub = 1.0 / sub;
        var totalSamples = (double)(sub * sub);

        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var pr = 0.0;
                var pg = 0.0;
                var pb = 0.0;
                var pa = 0.0;

                for (var sy = 0; sy < sub; sy++)
                {
                    var py = (y + (sy + 0.5) * invSub) / size;
                    for (var sx = 0; sx < sub; sx++)
                    {
                        var px = (x + (sx + 0.5) * invSub) / size;
                        Sample(px, py, size, out var sr, out var sg, out var sb, out var sa);
                        pr += sr * sa;
                        pg += sg * sa;
                        pb += sb * sa;
                        pa += sa;
                    }
                }

                var alpha = pa / totalSamples;
                var idx = (y * size + x) * 4;

                if (alpha <= 1e-5)
                {
                    pixels[idx + 0] = 0;
                    pixels[idx + 1] = 0;
                    pixels[idx + 2] = 0;
                    pixels[idx + 3] = 0;
                }
                else
                {
                    pixels[idx + 0] = ClampByte(pr / pa);
                    pixels[idx + 1] = ClampByte(pg / pa);
                    pixels[idx + 2] = ClampByte(pb / pa);
                    pixels[idx + 3] = ClampByte(alpha * 255.0);
                }
            }
        }

        return pixels;
    }

    private static byte[] BuildDibEntry(byte[] rgbaTopDown, int size)
    {
        using var memory = new MemoryStream();
        using var writer = new BinaryWriter(memory);

        writer.Write(40);
        writer.Write(size);
        writer.Write(size * 2);
        writer.Write((ushort)1);
        writer.Write((ushort)32);
        writer.Write(0);
        writer.Write(size * size * 4);
        writer.Write(0);
        writer.Write(0);
        writer.Write(0);
        writer.Write(0);

        // Bottom-up BGRA pixels.
        var bgraBottomUp = new byte[size * size * 4];
        for (var y = 0; y < size; y++)
        {
            var srcRow = (size - 1 - y) * size * 4;
            var dstRow = y * size * 4;
            for (var x = 0; x < size; x++)
            {
                var s = srcRow + (x * 4);
                var d = dstRow + (x * 4);
                bgraBottomUp[d + 0] = rgbaTopDown[s + 2];
                bgraBottomUp[d + 1] = rgbaTopDown[s + 1];
                bgraBottomUp[d + 2] = rgbaTopDown[s + 0];
                bgraBottomUp[d + 3] = rgbaTopDown[s + 3];
            }
        }

        writer.Write(bgraBottomUp);

        // Bottom-up 1-bit AND mask.
        var stride = ((size + 31) / 32) * 4;
        var mask = new byte[stride * size];
        for (var y = 0; y < size; y++)
        {
            var srcRow = (size - 1 - y) * size * 4;
            for (var x = 0; x < size; x++)
            {
                var alpha = rgbaTopDown[srcRow + (x * 4) + 3];
                if (alpha < 128)
                {
                    mask[(y * stride) + (x >> 3)] |= (byte)(0x80 >> (x & 7));
                }
            }
        }

        writer.Write(mask);
        writer.Flush();
        return memory.ToArray();
    }

    private static void Sample(double px, double py, int size, out double r, out double g, out double b, out double a)
    {
        r = g = b = a = 0.0;

        var isTraySize = size <= 24;
        var aa = Math.Max(0.0035, 0.72 / size);

        // 1. Pure flat rounded square badge (clean modern flat geometry, zero gradient / zero shadow).
        var halfExtent = isTraySize ? 0.475 : 0.455;
        var cornerR = isTraySize ? 0.22 : 0.23;
        var qx = Math.Abs(px - 0.5) - (halfExtent - cornerR);
        var qy = Math.Abs(py - 0.5) - (halfExtent - cornerR);
        var boxDist = Hypot(Math.Max(qx, 0.0), Math.Max(qy, 0.0)) + Math.Min(Math.Max(qx, qy), 0.0) - cornerR;
        var badgeAlpha = 1.0 - SmoothStep(-aa, aa, boxDist);

        if (badgeAlpha <= 0.0)
        {
            return;
        }

        // Solid vibrant flat warm orange (#F97316) — pops sharply on both dark & light Windows taskbars.
        r = 249.0;
        g = 115.0;
        b = 22.0;

        // 2. Subtle flat recessed circular lens tint (pure flat two-tone touch for crisp depth without shadows).
        var cx = 0.435;
        var cy = 0.430;
        var lensR = isTraySize ? 0.225 : 0.212;
        var strokeHalf = isTraySize ? 0.056 : 0.043;
        var handleEndX = isTraySize ? 0.770 : 0.752;
        var handleEndY = isTraySize ? 0.765 : 0.748;
        var handleStartX = cx + (lensR * 0.70710678);
        var handleStartY = cy + (lensR * 0.70710678);

        var dCenter = Hypot(px - cx, py - cy);

        // Subtle deeper flat orange inside the lens (#EA6210) on >= 32px icons for crisp flat contrast.
        if (!isTraySize)
        {
            var innerLens = 1.0 - SmoothStep(lensR - strokeHalf - aa, lensR - strokeHalf + aa, dCenter);
            BlendOver(ref r, ref g, ref b, 230.0, 92.0, 14.0, innerLens * 0.65);
        }

        // 3. Pure flat white geometric magnifying glass (ring + rounded capsule handle).
        var dRing = Math.Abs(dCenter - lensR) - strokeHalf;
        var dHandle = DistToSegment(px, py, handleStartX, handleStartY, handleEndX, handleEndY) - strokeHalf;
        var dGlass = Math.Min(dRing, dHandle);
        var glassMask = 1.0 - SmoothStep(-aa, aa, dGlass);
        BlendOver(ref r, ref g, ref b, 255.0, 255.0, 255.0, glassMask);

        // 4. Clean flat geometric 4-point star accent in warm cream-white (sizes >= 32px).
        if (size >= 32)
        {
            var starX = px - 0.740;
            var starY = py - 0.258;
            var starR = 0.078;
            var ax = Math.Abs(starX) / starR;
            var ay = Math.Abs(starY) / starR;
            var starVal = Math.Pow(ax, 0.56) + Math.Pow(ay, 0.56);
            var starMask = 1.0 - SmoothStep(1.0 - (aa * 8.0), 1.0 + (aa * 8.0), starVal);
            BlendOver(ref r, ref g, ref b, 255.0, 244.0, 232.0, starMask);
        }

        a = badgeAlpha;
    }

    private static void WriteContactSheet(string path)
    {
        const int width = 620;
        const int height = 340;
        var canvas = new byte[width * height * 4];

        for (var y = 0; y < height; y++)
        {
            var isLight = y >= height / 2;
            var bgR = (byte)(isLight ? 0xED : 0x1C);
            var bgG = (byte)(isLight ? 0xF2 : 0x1E);
            var bgB = (byte)(isLight ? 0xF7 : 0x26);
            for (var x = 0; x < width; x++)
            {
                var idx = (y * width + x) * 4;
                canvas[idx + 0] = bgR;
                canvas[idx + 1] = bgG;
                canvas[idx + 2] = bgB;
                canvas[idx + 3] = 255;
            }
        }

        int[] previewSizes = [16, 20, 24, 32, 48, 64, 128];
        var cursorX = 24;
        foreach (var s in previewSizes)
        {
            var icon = RenderRgbaTopDown(s);
            BlitAlpha(canvas, width, height, icon, s, s, cursorX, (height / 4) - (s / 2));
            BlitAlpha(canvas, width, height, icon, s, s, cursorX, (height * 3 / 4) - (s / 2));
            cursorX += s + 24;
        }

        File.WriteAllBytes(path, EncodePng(canvas, width, height));
    }

    private static void BlitAlpha(byte[] dst, int dstW, int dstH, byte[] src, int srcW, int srcH, int ox, int oy)
    {
        for (var y = 0; y < srcH; y++)
        {
            var dy = oy + y;
            if (dy < 0 || dy >= dstH)
            {
                continue;
            }

            for (var x = 0; x < srcW; x++)
            {
                var dx = ox + x;
                if (dx < 0 || dx >= dstW)
                {
                    continue;
                }

                var si = (y * srcW + x) * 4;
                var di = (dy * dstW + dx) * 4;
                var a = src[si + 3] / 255.0;
                dst[di + 0] = ClampByte((dst[di + 0] * (1.0 - a)) + (src[si + 0] * a));
                dst[di + 1] = ClampByte((dst[di + 1] * (1.0 - a)) + (src[si + 1] * a));
                dst[di + 2] = ClampByte((dst[di + 2] * (1.0 - a)) + (src[si + 2] * a));
                dst[di + 3] = 255;
            }
        }
    }

    private static double DistToSegment(double px, double py, double ax, double ay, double bx, double by)
    {
        var abx = bx - ax;
        var aby = by - ay;
        var apx = px - ax;
        var apy = py - ay;
        var lenSq = (abx * abx) + (aby * aby);
        var t = lenSq <= 1e-12 ? 0.0 : Math.Clamp(((apx * abx) + (apy * aby)) / lenSq, 0.0, 1.0);
        return Hypot(px - (ax + (abx * t)), py - (ay + (aby * t)));
    }

    private static void BlendOver(ref double r, ref double g, ref double b, double sr, double sg, double sb, double sa)
    {
        var alpha = Math.Clamp(sa, 0.0, 1.0);
        if (alpha <= 0.0)
        {
            return;
        }

        r = (r * (1.0 - alpha)) + (sr * alpha);
        g = (g * (1.0 - alpha)) + (sg * alpha);
        b = (b * (1.0 - alpha)) + (sb * alpha);
    }

    private static double Hypot(double x, double y) => Math.Sqrt((x * x) + (y * y));

    private static byte ClampByte(double value) => (byte)Math.Clamp(Math.Round(value), 0, 255);

    private static double SmoothStep(double edge0, double edge1, double value)
    {
        if (edge0 == edge1)
        {
            return value < edge0 ? 0.0 : 1.0;
        }

        var t = Math.Clamp((value - edge0) / (edge1 - edge0), 0.0, 1.0);
        return t * t * (3.0 - (2.0 * t));
    }

    private static byte[] EncodePng(byte[] rgbaTopDown, int width, int height)
    {
        var raw = new byte[height * ((width * 4) + 1)];
        var pos = 0;
        for (var y = 0; y < height; y++)
        {
            raw[pos++] = 0;
            var rowOffset = y * width * 4;
            Buffer.BlockCopy(rgbaTopDown, rowOffset, raw, pos, width * 4);
            pos += width * 4;
        }

        using var output = new MemoryStream();
        output.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);

        var header = new List<byte>(13);
        header.AddRange(BigEndian(width));
        header.AddRange(BigEndian(height));
        header.Add(8);
        header.Add(6);
        header.Add(0);
        header.Add(0);
        header.Add(0);
        WriteChunk(output, "IHDR", header.ToArray());

        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(raw, 0, raw.Length);
        }

        WriteChunk(output, "IDAT", compressed.ToArray());
        WriteChunk(output, "IEND", []);
        return output.ToArray();
    }

    private static byte[] BigEndian(int value) =>
        [(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];

    private static void WriteChunk(Stream stream, string type, byte[] data)
    {
        var typeAndData = new byte[4 + data.Length];
        Encoding.ASCII.GetBytes(type).CopyTo(typeAndData, 0);
        data.CopyTo(typeAndData, 4);

        stream.Write(BigEndian(data.Length));
        stream.Write(typeAndData);
        stream.Write(BigEndian(unchecked((int)Crc32(typeAndData))));
    }

    private static uint Crc32(byte[] data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in data)
        {
            crc ^= b;
            for (var i = 0; i < 8; i++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
        }

        return crc ^ 0xFFFFFFFFu;
    }
}
