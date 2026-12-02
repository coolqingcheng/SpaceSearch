using SpaceSearch.Core.Apps;
using SpaceSearch.Core.Everything;
using SpaceSearch.Core.Hotkey;
using SpaceSearch.Core.Icons;
using SpaceSearch.Core.Native;
using SpaceSearch.Core.Pinyin;
using SpaceSearch.Core.Recent;
using SpaceSearch.Core.Search;
using SpaceSearch.Core.Startup;
using SpaceSearch.Core.Updates;
using Xunit;

namespace SpaceSearch.Core.Tests;

public class PinyinTableTests
{
    [Fact]
    public void TableContainsCommonCharacters()
    {
        Assert.Equal("weixin", PinyinTable.Default.GetFullPinyin("微信"));
        Assert.Equal("wx", PinyinTable.Default.GetInitials("微信"));
        Assert.Equal("nihaoma", PinyinTable.Default.GetFullPinyin("你好吗"));
    }

    [Fact]
    public void InitialsKeepLatinCharacters()
    {
        Assert.Equal("qqyl", PinyinTable.Default.GetInitials("QQ音乐"));
        Assert.Equal("qqyinle", PinyinTable.Default.GetFullPinyin("QQ音乐"));
    }

    [Fact]
    public void PolyphonicCharactersKeepEveryReading()
    {
        var variants = PinyinTable.Default.GetVariants("音乐");

        Assert.Contains(variants, v => v.Full == "yinle" && v.Initials == "yl");
        Assert.Contains(variants, v => v.Full == "yinyue" && v.Initials == "yy");
    }

    [Fact]
    public void PolyphonicCharactersKeepEveryReadingOfLongerNames()
    {
        var variants = PinyinTable.Default.GetVariants("重庆");

        Assert.Contains(variants, v => v.Full == "zhongqing");
        Assert.Contains(variants, v => v.Full == "chongqing");
    }

    [Fact]
    public void MostCommonReadingComesFirst()
    {
        Assert.Equal("yinle", PinyinTable.Default.GetFullPinyin("音乐"));
        Assert.Equal("zhongqing", PinyinTable.Default.GetFullPinyin("重庆"));
        Assert.Equal("xing", PinyinTable.Default.GetSyllable('行'));
    }

    [Fact]
    public void UnknownCharactersAreKept()
    {
        Assert.Equal("abc", PinyinTable.Default.GetFullPinyin("abc"));
        Assert.Equal(string.Empty, PinyinTable.Default.GetFullPinyin(null));
    }

    [Fact]
    public void TableIsNotEmpty()
    {
        Assert.True(PinyinTable.Default.CharCount > 20000);
    }
}

public class FuzzyMatcherTests
{
    [Theory]
    [InlineData("ws", "WebStorm")]
    [InlineData("sc", "SpaceSearch")]
    [InlineData("note", "notes.txt")]
    [InlineData("wx", "wxwork")]
    public void MatchesExpectedCandidates(string query, string candidate)
    {
        Assert.True(FuzzyMatcher.Match(query, candidate).Found);
    }

    [Theory]
    [InlineData("zzz", "微信")]
    [InlineData("qqqqq", "abc")]
    public void RejectsUnrelatedCandidates(string query, string candidate)
    {
        Assert.False(FuzzyMatcher.Match(query, candidate).Found);
    }

    [Fact]
    public void AllTokensHaveToMatch()
    {
        Assert.True(FuzzyMatcher.Match("wx note", "wx note").Found);
        Assert.False(FuzzyMatcher.Match("wx zzz", "wx note").Found);
    }

    [Fact]
    public void EmptyQueryDoesNotMatch()
    {
        Assert.False(FuzzyMatcher.Match(string.Empty, "anything").Found);
    }
}

public class SearchCandidateTests
{
    private static SearchCandidate Create(string title) => new(new SearchItem { Title = title, Target = title });

    [Theory]
    [InlineData("wx", "微信")]
    [InlineData("weixin", "微信")]
    [InlineData("yinyue", "音乐")]
    [InlineData("yinle", "音乐")]
    public void MatchesChineseNamesByPinyin(string query, string title)
    {
        var candidate = Create(title);
        var match = SearchScorer.Score(candidate, query);

        Assert.NotEqual(FuzzyMatcher.NoMatch, match.Score);
    }

    [Fact]
    public void BuildsPinyinFields()
    {
        var candidate = Create("微信");

        Assert.Equal("微信", candidate.Name);
        Assert.Equal("wx", candidate.Initials);
        Assert.Equal("weixin", candidate.FullPinyin);
    }

    [Fact]
    public void ExposesEveryPinyinReading()
    {
        var candidate = Create("音乐");

        Assert.Contains(candidate.PinyinVariants, v => v.Full == "yinle");
        Assert.Contains(candidate.PinyinVariants, v => v.Full == "yinyue");
    }
}

public class SearchScorerTests
{
    private static SearchCandidate Create(string title, string? keywords = null) =>
        new(new SearchItem { Title = title, Target = title, Keywords = keywords });

    [Fact]
    public void TokensMayUseDifferentFields()
    {
        var candidate = Create("微信音乐");

        var match = SearchScorer.Score(candidate, "wx 音乐");

        Assert.NotEqual(FuzzyMatcher.NoMatch, match.Score);
    }

    [Fact]
    public void UnmatchedTokensRejectTheCandidate()
    {
        var candidate = Create("微信音乐");

        Assert.Equal(FuzzyMatcher.NoMatch, SearchScorer.Score(candidate, "wx zzz").Score);
    }

    [Fact]
    public void TitleMatchesAreHighlighted()
    {
        var candidate = Create("微信");

        var match = SearchScorer.Score(candidate, "微信");

        Assert.Equal(SearchScorer.FieldName, match.Field);
        Assert.Equal([0, 1], match.Positions);
    }

    [Fact]
    public void PolyphonicNamesMatchThroughEveryReading()
    {
        var candidate = Create("音乐");

        Assert.NotEqual(FuzzyMatcher.NoMatch, SearchScorer.Score(candidate, "yinyue").Score);
        Assert.NotEqual(FuzzyMatcher.NoMatch, SearchScorer.Score(candidate, "yy").Score);
    }
}

public class StartupManagerTests
{
    private const string TestValueName = "SpaceSearch.Core.Tests.Run";

    [Fact]
    public void WritesAndRemovesTheAutoStartEntry()
    {
        try
        {
            Assert.True(StartupManager.SetEnabled(true, TestValueName));
            Assert.True(StartupManager.IsRegistered(TestValueName));

            Assert.True(StartupManager.SetEnabled(false, TestValueName));
            Assert.False(StartupManager.IsRegistered(TestValueName));
        }
        finally
        {
            StartupManager.SetEnabled(false, TestValueName);
        }
    }
}

public class HotkeyManagerTests
{
    [Fact]
    public void RegistersAFreeShortcut()
    {
        using var manager = new HotkeyManager();

        // Ctrl + Shift + F12 is not used by any other program.
        var spec = new HotkeySpec(HotkeySpec.ModControl | HotkeySpec.ModShift | HotkeySpec.ModNoRepeat, 0x7B);

        Assert.True(manager.Register(spec, () => { }), $"Win32 error {manager.LastError}");
        Assert.Equal(spec, manager.Registered);
    }

    [Fact]
    public void ForgetsTheShortcutAfterUnregistering()
    {
        using var manager = new HotkeyManager();
        var spec = new HotkeySpec(HotkeySpec.ModControl | HotkeySpec.ModShift | HotkeySpec.ModNoRepeat, 0x7A);

        manager.Register(spec, () => { });

        // Registering again replaces the old shortcut.
        Assert.True(manager.Register(spec, () => { }), $"Win32 error {manager.LastError}");
        Assert.Equal(spec, manager.Registered);
    }

    [Fact]
    public void ReturnsFalseWhenShortcutIsAlreadyTaken()
    {
        using var first = new HotkeyManager();
        using var second = new HotkeyManager();
        var spec = new HotkeySpec(HotkeySpec.ModControl | HotkeySpec.ModShift | HotkeySpec.ModNoRepeat, 0x79);

        Assert.True(first.Register(spec, () => { }));
        Assert.False(second.Register(spec, () => { }));
        Assert.Equal(1409, second.LastError);
        Assert.Null(second.Registered);
    }

    [Fact]
    public void FiresCallbackAndEventOnWmHotkey()
    {
        using var manager = new HotkeyManager();
        var spec = new HotkeySpec(HotkeySpec.ModControl | HotkeySpec.ModShift | HotkeySpec.ModNoRepeat, 0x78);

        var callbackHit = new ManualResetEventSlim(false);
        var pressedHit = new ManualResetEventSlim(false);
        manager.Pressed += () => pressedHit.Set();

        Assert.True(manager.Register(spec, () => callbackHit.Set()));
        Assert.NotEqual(IntPtr.Zero, manager.WindowHandle);

        Assert.True(User32.PostMessage(manager.WindowHandle, User32.WM_HOTKEY, (IntPtr)0xBEEF, IntPtr.Zero));
        Assert.True(callbackHit.Wait(TimeSpan.FromSeconds(2)));
        Assert.True(pressedHit.Wait(TimeSpan.FromSeconds(2)));
    }
}

public class HotkeySpecTests
{
    [Theory]
    [InlineData("Alt+Space", 0x20u)]
    [InlineData("Ctrl+Shift+A", (uint)'A')]
    [InlineData("Win+D", (uint)'D')]
    [InlineData("Alt+F2", 0x71u)]
    public void ParsesShortcuts(string text, uint expectedKey)
    {
        Assert.True(HotkeySpec.TryParse(text, out var spec));
        Assert.Equal(expectedKey, spec.VirtualKey);
    }

    [Fact]
    public void FormatsShortcuts()
    {
        Assert.Equal("Alt+Space", HotkeySpec.Default.ToString());

        Assert.True(HotkeySpec.TryParse("Alt+Space", out var spec));
        Assert.Equal("Alt+Space", spec.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("Space")]
    [InlineData("Alt+")]
    [InlineData("Alt+UnknownKey")]
    public void RejectsInvalidShortcuts(string text)
    {
        Assert.False(HotkeySpec.TryParse(text, out _));
    }
}

public class PackagedAppTests
{
    [Fact]
    public void AppCatalogDiscoversPackagedAppsAndExtractsIcons()
    {
        var catalog = new AppCatalog();
        var packaged = catalog.Entries
            .Where(entry => entry.Target.StartsWith(@"shell:AppsFolder\", StringComparison.OrdinalIgnoreCase))
            .ToList();

        Assert.NotEmpty(packaged);

        var icon = packaged
            .Select(entry => IconExtractor.Extract(entry.IconPath, 32))
            .FirstOrDefault(bitmap => bitmap is not null);

        Assert.NotNull(icon);
        Assert.True(icon!.Width > 0 && icon.Height > 0);
    }
}

public class HistoryAndEverythingTests
{
    [Fact]
    public void UsageTrackerSupportsSingleRemoveAndRestore()
    {
        var tracker = new UsageTracker();
        var probeKey = $"__spacesearch_unit_test_{Guid.NewGuid():N}__";

        try
        {
            tracker.SetCount(probeKey, 5);
            Assert.Equal(5, tracker.CountOf(probeKey));

            var removed = tracker.Remove(probeKey);
            Assert.Equal(5, removed);
            Assert.Equal(0, tracker.CountOf(probeKey));

            tracker.SetCount(probeKey, removed);
            Assert.Equal(5, tracker.CountOf(probeKey));
        }
        finally
        {
            tracker.Remove(probeKey);
        }
    }

    [Fact]
    public void EverythingLauncherFindsExecutableSafely()
    {
        // Either returns an existing Everything.exe path or null when not installed; must never throw.
        var path = EverythingLauncher.FindExecutable();
        if (path is not null)
        {
            Assert.True(File.Exists(path));
        }
    }
}

public class UpdateServiceTests
{
    [Theory]
    [InlineData("v1.0.0", 1, 0, 0)]
    [InlineData("1.2.3", 1, 2, 3)]
    [InlineData("V2.5", 2, 5, 0)]
    [InlineData("v1.4.2-beta.1", 1, 4, 2)]
    public void ParsesReleaseTags(string tag, int major, int minor, int patch)
    {
        Assert.True(UpdateService.TryParseTagVersion(tag, out var version));
        Assert.Equal(new Version(major, minor, patch), version);
    }

    [Theory]
    [InlineData("")]
    [InlineData("latest")]
    [InlineData("v1")]
    public void RejectsInvalidTags(string tag)
    {
        Assert.False(UpdateService.TryParseTagVersion(tag, out _));
    }

    [Fact]
    public void DetectsNewerGitHubReleaseAndSha256()
    {
        const string json = """
            {
              "tag_name": "v1.2.0",
              "draft": false,
              "prerelease": false,
              "html_url": "https://github.com/coolqingcheng/SpaceSearch/releases/tag/v1.2.0",
              "body": "- 新增内置多套主题\n- 支持自动更新",
              "assets": [
                {
                  "name": "SpaceSearch-1.2.0-setup.exe",
                  "size": 12800000,
                  "digest": "sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef",
                  "browser_download_url": "https://github.com/coolqingcheng/SpaceSearch/releases/download/v1.2.0/SpaceSearch-1.2.0-setup.exe"
                },
                {
                  "name": "SHA256SUMS.txt",
                  "size": 100,
                  "browser_download_url": "https://github.com/coolqingcheng/SpaceSearch/releases/download/v1.2.0/SHA256SUMS.txt"
                }
              ]
            }
            """;

        var result = UpdateService.ParseReleaseJson(json, new Version(1, 0, 0));
        Assert.Equal(UpdateCheckStatus.UpdateAvailable, result.Status);
        Assert.NotNull(result.Release);
        Assert.Equal(new Version(1, 2, 0), result.Release!.Version);
        Assert.Equal("SpaceSearch-1.2.0-setup.exe", result.Release.AssetName);
        Assert.Equal("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef", result.Release.ExpectedSha256);

        var upToDate = UpdateService.ParseReleaseJson(json, new Version(1, 2, 0));
        Assert.Equal(UpdateCheckStatus.UpToDate, upToDate.Status);
    }

    [Fact]
    public void IgnoresDraftAndPrereleasePayloads()
    {
        const string draftJson = """{"tag_name":"v2.0.0","draft":true,"prerelease":false,"assets":[]}""";
        var result = UpdateService.ParseReleaseJson(draftJson, new Version(1, 0, 0));
        Assert.Equal(UpdateCheckStatus.NoReleasesYet, result.Status);
    }
}
