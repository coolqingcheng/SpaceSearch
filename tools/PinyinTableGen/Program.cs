using System.Globalization;
using System.Text;

namespace SpaceSearch.Tools.PinyinTableGen;

/// <summary>
/// Builds the compact pinyin lookup table (Resources/pinyin.bin) from the Unicode Unihan database.
///
/// usage: PinyinTableGen &lt;Unihan_Readings.txt&gt; &lt;output.bin&gt;
///
/// Binary layout (little endian):
///   magic      : "SPYP" (4 bytes)
///   version    : uint32
///   firstChar  : uint32  (U+3400)
///   charCount  : uint32
///   syllableCount : uint32
///   syllables  : syllableCount x (utf8 bytes + 0x00)
///   readings   : charCount x (uint16 count + count x uint16 syllableIndex + 1)
///
/// Readings are collected from several Unihan fields so that polyphonic characters keep
/// every common pronunciation:
///   kMandarin     - the standard reading, always ranked first
///   kHanyuPinlu   - readings with a frequency count, ordered by that count
///   kTGHZ2013     - additional readings of the 现代汉语词典
///   kXHC1983      - additional readings of the 现代汉语词典 (older revision)
///   kHanyuPinyin  - remaining readings of the 现代汉语词典
/// </summary>
internal static class Program
{
    private const int FirstChar = 0x3400;
    private const int LastChar = 0x9FFF;
    private const string Magic = "SPYP";
    private const uint Version = 2;
    private const int MaxReadingsPerChar = 4;

    private static int Main(string[] args)
    {
        if (args.Length < 2)
        {
            Console.Error.WriteLine("usage: PinyinTableGen <Unihan_Readings.txt> <output.bin>");
            return 1;
        }

        var readings = Parse(args[0]);
        Console.WriteLine($"parsed {readings.Count} characters");

        var syllables = readings.Values
            .SelectMany(list => list)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(s => s, StringComparer.Ordinal)
            .ToList();

        var syllableIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < syllables.Count; i++)
        {
            syllableIndex[syllables[i]] = i;
        }

        var charCount = LastChar - FirstChar + 1;
        var indexes = new ushort[charCount][];

        foreach (var (codePoint, list) in readings)
        {
            indexes[codePoint - FirstChar] = list
                .Take(MaxReadingsPerChar)
                .Select(s => (ushort)(syllableIndex[s] + 1))
                .ToArray();
        }

        using var stream = File.Create(args[1]);
        using var writer = new BinaryWriter(stream, Encoding.UTF8);

        writer.Write(Magic.AsSpan());
        writer.Write(Version);
        writer.Write((uint)FirstChar);
        writer.Write((uint)charCount);
        writer.Write((uint)syllables.Count);
        foreach (var syllable in syllables)
        {
            writer.Write(Encoding.UTF8.GetBytes(syllable));
            writer.Write((byte)0);
        }

        foreach (var list in indexes)
        {
            if (list is null || list.Length == 0)
            {
                writer.Write((ushort)0);
                continue;
            }

            writer.Write((ushort)list.Length);
            foreach (var index in list)
            {
                writer.Write(index);
            }
        }

        writer.Flush();
        Console.WriteLine($"wrote {args[1]} ({new FileInfo(args[1]).Length} bytes, {syllables.Count} syllables)");
        return 0;
    }

    private static Dictionary<int, List<string>> Parse(string path)
    {
        var sources = new Dictionary<int, CharSources>();

        foreach (var line in File.ReadLines(path))
        {
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            var parts = line.Split('\t');
            if (parts.Length < 3 || !parts[0].StartsWith("U+", StringComparison.Ordinal))
            {
                continue;
            }

            if (!int.TryParse(parts[0].AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var codePoint))
            {
                continue;
            }

            if (codePoint < FirstChar || codePoint > LastChar)
            {
                continue;
            }

            var field = parts[1];
            if (field is not ("kMandarin" or "kHanyuPinlu" or "kTGHZ2013" or "kXHC1983" or "kHanyuPinyin"))
            {
                continue;
            }

            if (!sources.TryGetValue(codePoint, out var entry))
            {
                entry = new CharSources();
                sources[codePoint] = entry;
            }

            switch (field)
            {
                case "kMandarin":
                    entry.Mandarin.AddRange(SplitReadings(parts[2]).Select(r => r.Syllable));
                    break;
                case "kHanyuPinlu":
                    entry.Pinlu.AddRange(SplitReadings(parts[2]));
                    break;
                case "kTGHZ2013":
                    entry.Tghz.AddRange(SplitReadings(parts[2]).Select(r => r.Syllable));
                    break;
                case "kXHC1983":
                    entry.Xhc.AddRange(SplitReadings(parts[2]).Select(r => r.Syllable));
                    break;
                case "kHanyuPinyin":
                    entry.HanyuPinyin.AddRange(SplitReadings(parts[2]).Select(r => r.Syllable));
                    break;
            }
        }

        var result = new Dictionary<int, List<string>>(sources.Count);
        var mandarinMismatch = 0;

        foreach (var (codePoint, entry) in sources)
        {
            var ordered = BuildOrder(entry, ref mandarinMismatch);
            if (ordered.Count > 0)
            {
                result[codePoint] = ordered;
            }
        }

        var polyphonic = result.Count(pair => pair.Value.Count > 1);
        Console.WriteLine($"polyphonic characters: {polyphonic}");
        Console.WriteLine($"characters where kMandarin is not the most frequent reading: {mandarinMismatch}");

        return result;
    }

    /// <summary>
    /// Builds the reading order of a character: the standard reading first, then the readings
    /// ordered by their frequency in real usage, then the remaining dictionary readings.
    /// </summary>
    private static List<string> BuildOrder(CharSources entry, ref int mandarinMismatch)
    {
        var result = new List<string>();

        void Add(string syllable)
        {
            if (syllable.Length > 0 && !result.Contains(syllable))
            {
                result.Add(syllable);
            }
        }

        var mandarin = entry.Mandarin.FirstOrDefault() ?? string.Empty;

        // The frequency list is the only source that knows how common a reading really is.
        var pinlu = entry.Pinlu
            .Where(p => p.Syllable.Length > 0)
            .GroupBy(p => p.Syllable, StringComparer.Ordinal)
            .Select(g => (Syllable: g.Key, Count: g.Max(p => p.Count)))
            .OrderByDescending(p => p.Count)
            .ThenBy(p => p.Syllable, StringComparer.Ordinal)
            .Select(p => p.Syllable)
            .ToList();

        if (pinlu.Count > 0 && mandarin.Length > 0 && !pinlu.Contains(mandarin, StringComparer.Ordinal))
        {
            // The standard reading is not part of the frequency list, keep it in front.
            mandarinMismatch++;
        }

        Add(mandarin);
        foreach (var syllable in pinlu)
        {
            Add(syllable);
        }

        foreach (var syllable in entry.Tghz)
        {
            Add(syllable);
        }

        foreach (var syllable in entry.Xhc)
        {
            Add(syllable);
        }

        foreach (var syllable in entry.HanyuPinyin)
        {
            Add(syllable);
        }

        return result;
    }

    /// <summary>
    /// Splits a Unihan reading list. The individual fields use slightly different notations:
    ///   kMandarin    "lè"                 "lè,yuè"
    ///   kHanyuPinlu  "lè(283) yuè(54)"    reading with a frequency count
    ///   kTGHZ2013    "212.030:lè 453.020:yuè"   reading with a dictionary location
    ///   kHanyuPinyin "10567.070:kě,gē,kè"     readings with a shared dictionary location
    /// All of them are handled by the same tokenizer.
    /// </summary>
    private static List<(string Syllable, int Count)> SplitReadings(string value)
    {
        var result = new List<(string, int)>();

        foreach (var raw in value.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries))
        {
            var text = raw;

            // Strip a leading "number." dictionary location.
            var colon = text.IndexOf(':');
            if (colon >= 0)
            {
                text = text[(colon + 1)..];
            }

            // Strip a trailing "(count)" frequency.
            var count = 0;
            var open = text.IndexOf('(');
            var close = text.LastIndexOf(')');
            if (open >= 0 && close > open)
            {
                if (!int.TryParse(text[(open + 1)..close], NumberStyles.Integer, CultureInfo.InvariantCulture, out count))
                {
                    count = 0;
                }

                text = text[..open];
            }

            var syllable = StripTones(text.Trim());
            if (IsSyllable(syllable))
            {
                result.Add((syllable, count));
            }
        }

        return result;
    }

    /// <summary>
    /// Checks that a value really is a pinyin syllable. Some Unihan fields list a dictionary
    /// location without a reading ("1284.101,1284.110:xìn"); those numbers must be ignored.
    /// </summary>
    private static bool IsSyllable(string value)
    {
        if (value.Length == 0)
        {
            return false;
        }

        foreach (var c in value)
        {
            if (c is < 'a' or > 'z')
            {
                return false;
            }
        }

        return true;
    }

    private static string StripTones(string value)
    {
        var decomposed = value.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            builder.Append(c);
        }

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }

    private sealed class CharSources
    {
        public List<string> Mandarin { get; } = [];

        public List<(string Syllable, int Count)> Pinlu { get; } = [];

        public List<string> Tghz { get; } = [];

        public List<string> Xhc { get; } = [];

        public List<string> HanyuPinyin { get; } = [];
    }
}


