using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace SpaceSearch.Core.Updates;

/// <summary>Information about a published GitHub Release containing a Windows setup installer.</summary>
public sealed record UpdateRelease
{
    public required Version Version { get; init; }

    public required string TagName { get; init; }

    public required string AssetName { get; init; }

    public required string DownloadUrl { get; init; }

    public long AssetSizeBytes { get; init; }

    public string? ExpectedSha256 { get; init; }

    public string? ChecksumUrl { get; init; }

    public string? ReleaseNotes { get; init; }

    public required string HtmlUrl { get; init; }
}

public enum UpdateCheckStatus
{
    UpToDate,
    UpdateAvailable,
    NoReleasesYet,
    Failed,
}

public sealed record UpdateCheckResult(
    UpdateCheckStatus Status,
    Version CurrentVersion,
    UpdateRelease? Release = null,
    string? ErrorMessage = null);

/// <summary>
/// Checks GitHub Releases for newer versions, downloads the Windows installer with
/// SHA-256 verification, and hands off a seamless silent Inno Setup upgrade.
/// Uses <see cref="JsonDocument"/> (zero reflection) so it is 100% NativeAOT &amp; TrimMode=full safe.
/// </summary>
public sealed class UpdateService : IDisposable
{
    public const string RepoOwner = "coolqingcheng";
    public const string RepoName = "SpaceSearch";
    public const string RepoUrl = $"https://github.com/{RepoOwner}/{RepoName}";
    public const string ReleasesUrl = $"{RepoUrl}/releases";
    public const string LatestReleaseApiUrl = $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases/latest";

    private readonly HttpClient _http;

    public UpdateService(HttpClient? httpClient = null)
    {
        _http = httpClient ?? CreateHttpClient();
    }

    /// <summary>Returns the current application version from assembly metadata.</summary>
    public static Version GetCurrentVersion(Assembly? entryAssembly = null)
    {
        var asm = entryAssembly ?? Assembly.GetEntryAssembly() ?? typeof(UpdateService).Assembly;
        var info = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(info))
        {
            var plus = info.IndexOf('+');
            var clean = plus > 0 ? info[..plus] : info;
            if (TryParseTagVersion(clean, out var parsed))
            {
                return parsed;
            }
        }

        var v = asm.GetName().Version;
        if (v is not null)
        {
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
        }

        return new Version(1, 0, 0);
    }

    public static string FormatVersion(Version version) =>
        $"v{version.Major}.{version.Minor}.{Math.Max(0, version.Build)}";

    /// <summary>Parses tags like "v1.2.3", "1.2.3", or "v1.2.3-beta.1" into a normalized 3-part <see cref="Version"/>.</summary>
    public static bool TryParseTagVersion(string? tag, out Version version)
    {
        version = new Version(0, 0, 0);
        if (string.IsNullOrWhiteSpace(tag))
        {
            return false;
        }

        var text = tag.Trim().TrimStart('v', 'V');
        var dash = text.IndexOf('-');
        if (dash >= 0)
        {
            text = text[..dash];
        }

        var parts = text.Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length is < 2 or > 4)
        {
            return false;
        }

        if (!int.TryParse(parts[0], out var major) || major < 0 ||
            !int.TryParse(parts[1], out var minor) || minor < 0)
        {
            return false;
        }

        var patch = 0;
        if (parts.Length >= 3 && (!int.TryParse(parts[2], out patch) || patch < 0))
        {
            return false;
        }

        version = new Version(major, minor, patch);
        return true;
    }

    /// <summary>Checks GitHub Releases for a version newer than <paramref name="currentVersion"/>.</summary>
    public async Task<UpdateCheckResult> CheckForUpdateAsync(Version? currentVersion = null, CancellationToken cancellationToken = default)
    {
        var current = currentVersion ?? GetCurrentVersion();

        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(20));

            using var request = new HttpRequestMessage(HttpMethod.Get, LatestReleaseApiUrl);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));

            using var response = await _http.SendAsync(request, timeoutCts.Token).ConfigureAwait(false);

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return new UpdateCheckResult(UpdateCheckStatus.NoReleasesYet, current);
            }

            if (response.StatusCode == HttpStatusCode.Forbidden)
            {
                return new UpdateCheckResult(UpdateCheckStatus.Failed, current, ErrorMessage: "GitHub API 访问受限，请稍后再试或直接前往发布页下载");
            }

            response.EnsureSuccessStatusCode();

            var json = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
            return ParseReleaseJson(json, current);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return new UpdateCheckResult(UpdateCheckStatus.Failed, current, ErrorMessage: "检查更新超时，请检查网络连接");
        }
        catch (HttpRequestException)
        {
            return new UpdateCheckResult(UpdateCheckStatus.Failed, current, ErrorMessage: "无法连接 GitHub，请检查网络或代理设置");
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(UpdateCheckStatus.Failed, current, ErrorMessage: $"检查更新失败：{ex.Message}");
        }
    }

    /// <summary>Parses a GitHub latest-release JSON payload without reflection.</summary>
    public static UpdateCheckResult ParseReleaseJson(string json, Version currentVersion)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        if (root.TryGetProperty("draft", out var draftProp) && draftProp.ValueKind == JsonValueKind.True)
        {
            return new UpdateCheckResult(UpdateCheckStatus.NoReleasesYet, currentVersion);
        }

        if (root.TryGetProperty("prerelease", out var preProp) && preProp.ValueKind == JsonValueKind.True)
        {
            return new UpdateCheckResult(UpdateCheckStatus.NoReleasesYet, currentVersion);
        }

        var tagName = GetString(root, "tag_name");
        if (!TryParseTagVersion(tagName, out var latestVersion))
        {
            return new UpdateCheckResult(UpdateCheckStatus.Failed, currentVersion, ErrorMessage: "无法解析最新版本号");
        }

        var htmlUrl = GetString(root, "html_url") ?? ReleasesUrl;
        var notes = GetString(root, "body");

        string? assetName = null;
        string? downloadUrl = null;
        long assetSize = 0;
        string? expectedSha256 = null;
        string? checksumUrl = null;

        if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            foreach (var asset in assets.EnumerateArray())
            {
                var name = GetString(asset, "name");
                var url = GetString(asset, "browser_download_url");
                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(url))
                {
                    continue;
                }

                if (name.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase))
                {
                    checksumUrl = url;
                    continue;
                }

                if (name.EndsWith("-setup.exe", StringComparison.OrdinalIgnoreCase))
                {
                    assetName = name;
                    downloadUrl = url;
                    if (asset.TryGetProperty("size", out var sizeProp) && sizeProp.TryGetInt64(out var bytes))
                    {
                        assetSize = bytes;
                    }

                    var digest = GetString(asset, "digest");
                    if (!string.IsNullOrWhiteSpace(digest) && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                    {
                        expectedSha256 = digest["sha256:".Length..].Trim().ToLowerInvariant();
                    }
                }
            }
        }

        if (latestVersion <= currentVersion)
        {
            return new UpdateCheckResult(UpdateCheckStatus.UpToDate, currentVersion);
        }

        if (string.IsNullOrWhiteSpace(downloadUrl) || string.IsNullOrWhiteSpace(assetName))
        {
            return new UpdateCheckResult(UpdateCheckStatus.Failed, currentVersion, ErrorMessage: $"检测到新版本 {tagName}，但尚未找到 Windows 安装包附件");
        }

        var release = new UpdateRelease
        {
            Version = latestVersion,
            TagName = tagName!,
            AssetName = assetName,
            DownloadUrl = downloadUrl,
            AssetSizeBytes = assetSize,
            ExpectedSha256 = expectedSha256,
            ChecksumUrl = checksumUrl,
            ReleaseNotes = SummarizeNotes(notes),
            HtmlUrl = htmlUrl,
        };

        return new UpdateCheckResult(UpdateCheckStatus.UpdateAvailable, currentVersion, release);
    }

    /// <summary>
    /// Downloads the installer asset into <c>%LOCALAPPDATA%\SpaceSearch\Updates</c>,
    /// reports progress in [0, 1], and verifies SHA-256 when available.
    /// </summary>
    public async Task<string> DownloadUpdateAsync(
        UpdateRelease release,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var updatesDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SpaceSearch",
            "Updates");
        Directory.CreateDirectory(updatesDir);

        var safeName = Path.GetFileName(release.AssetName);
        var targetPath = Path.Combine(updatesDir, safeName);
        var tempPath = targetPath + ".part";

        var expectedSha = release.ExpectedSha256;
        if (string.IsNullOrWhiteSpace(expectedSha) && !string.IsNullOrWhiteSpace(release.ChecksumUrl))
        {
            expectedSha = await TryFetchExpectedSha256Async(release.ChecksumUrl, safeName, cancellationToken).ConfigureAwait(false);
        }

        // Reuse an already-downloaded installer if its SHA-256 matches.
        if (File.Exists(targetPath) && !string.IsNullOrWhiteSpace(expectedSha))
        {
            var existingHash = await ComputeSha256Async(targetPath, cancellationToken).ConfigureAwait(false);
            if (existingHash.Equals(expectedSha, StringComparison.OrdinalIgnoreCase))
            {
                progress?.Report(1.0);
                return targetPath;
            }
        }

        try
        {
            using var response = await _http.GetAsync(release.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();

            var totalBytes = response.Content.Headers.ContentLength ?? release.AssetSizeBytes;
            await using var remoteStream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            await using (var localStream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                var buffer = new byte[81920];
                long totalRead = 0;
                int read;
                while ((read = await remoteStream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    await localStream.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    totalRead += read;
                    if (totalBytes > 0)
                    {
                        progress?.Report(Math.Clamp((double)totalRead / totalBytes, 0.0, 1.0));
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(expectedSha))
            {
                var actualSha = await ComputeSha256Async(tempPath, cancellationToken).ConfigureAwait(false);
                if (!actualSha.Equals(expectedSha, StringComparison.OrdinalIgnoreCase))
                {
                    TryDelete(tempPath);
                    throw new InvalidOperationException("安装包 SHA-256 校验未通过，已中止安装");
                }
            }

            File.Move(tempPath, targetPath, overwrite: true);
            progress?.Report(1.0);
            return targetPath;
        }
        catch
        {
            TryDelete(tempPath);
            throw;
        }
    }

    /// <summary>Starts the downloaded Inno Setup installer in silent upgrade mode.</summary>
    public static bool LaunchSilentUpgrade(string installerPath)
    {
        if (string.IsNullOrWhiteSpace(installerPath) || !File.Exists(installerPath))
        {
            return false;
        }

        try
        {
            Process.Start(new ProcessStartInfo(installerPath, "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS")
            {
                UseShellExecute = true,
            });
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private async Task<string?> TryFetchExpectedSha256Async(string checksumUrl, string assetName, CancellationToken cancellationToken)
    {
        try
        {
            var text = await _http.GetStringAsync(checksumUrl, cancellationToken).ConfigureAwait(false);
            foreach (var rawLine in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = rawLine.Trim().Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2 &&
                    parts[0].Length == 64 &&
                    parts[^1].TrimStart('*').Equals(assetName, StringComparison.OrdinalIgnoreCase))
                {
                    return parts[0].ToLowerInvariant();
                }
            }
        }
        catch (Exception)
        {
            // Checksum file lookup is best-effort.
        }

        return null;
    }

    private static async Task<string> ComputeSha256Async(string filePath, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(filePath);
        var hash = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static string? GetString(JsonElement element, string property)
    {
        if (element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String)
        {
            return value.GetString();
        }

        return null;
    }

    private static string? SummarizeNotes(string? notes)
    {
        if (string.IsNullOrWhiteSpace(notes))
        {
            return null;
        }

        var lines = notes
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0)
            .Take(4);

        var summary = string.Join('\n', lines);
        return summary.Length > 260 ? summary[..260] + "…" : summary;
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception)
        {
            // Ignore cleanup errors.
        }
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient
        {
            Timeout = TimeSpan.FromMinutes(10),
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"SpaceSearch/{FormatVersion(GetCurrentVersion())}");
        return client;
    }

    public void Dispose() => _http.Dispose();
}
