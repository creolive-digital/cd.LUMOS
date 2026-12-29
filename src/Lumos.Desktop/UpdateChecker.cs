using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace Lumos.Desktop;

/// <summary>
/// Checks the GitHub releases API for a newer LUMOS version on startup.
/// Non-critical: failures are silently swallowed. Checks at most once per day.
/// When a newer version is found, calls notifyCallback with title + message,
/// and balloonClickedCallback with the GitHub release URL so the user can download.
/// </summary>
internal sealed class UpdateChecker
{
    private static readonly string StateDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "LUMOS", "Desktop");
    private static readonly string StatePath = Path.Combine(StateDir, "update-check.txt");

    private readonly Action<string, string, string?> _notifyCallback;
    private readonly Action<string?> _balloonClickedCallback;

    private string? _pendingReleaseUrl;

    public UpdateChecker(Action<string, string, string?> notifyCallback, Action<string?> balloonClickedCallback)
    {
        _notifyCallback = notifyCallback;
        _balloonClickedCallback = balloonClickedCallback;
    }

    /// <summary>Runs the update check in the background. Does not block startup.</summary>
    public void CheckInBackground()
        => Task.Run(async () =>
        {
            try { await CheckAsync(); }
            catch { /* non-critical */ }
        });

    /// <summary>Called when the user clicks the balloon tip — opens the release URL.</summary>
    public void OnBalloonClicked() => _balloonClickedCallback(_pendingReleaseUrl);

    private async Task CheckAsync()
    {
        // Skip if checked in the last 24 hours.
        if (File.Exists(StatePath))
        {
            var lastText = await File.ReadAllTextAsync(StatePath);
            if (DateTimeOffset.TryParse(lastText.Trim(), out var last)
                && DateTimeOffset.UtcNow - last < TimeSpan.FromHours(24))
                return;
        }

        // Record the check time regardless of outcome.
        Directory.CreateDirectory(StateDir);
        await File.WriteAllTextAsync(StatePath, DateTimeOffset.UtcNow.ToString("O"));

        using var http = new HttpClient();
        http.DefaultRequestHeaders.Add("User-Agent", "LUMOS-Desktop/1.0");
        http.Timeout = TimeSpan.FromSeconds(10);

        var release = await http.GetFromJsonAsync<GithubRelease>(
            "https://api.github.com/repos/creolive-digital/cd.LUMOS/releases/latest");

        if (release?.TagName is null) return;
        var latestTag = release.TagName.TrimStart('v');
        var current   = GetCurrentVersion();

        if (IsNewer(latestTag, current))
        {
            _pendingReleaseUrl = release.HtmlUrl;
            _notifyCallback(
                "LUMOS update available",
                $"Version {latestTag} is available. Click to download.",
                release.HtmlUrl);
        }
    }

    private static string GetCurrentVersion()
    {
        var info = FileVersionInfo.GetVersionInfo(Environment.ProcessPath ?? "");
        return !string.IsNullOrEmpty(info.FileVersion) ? info.FileVersion : "0.0.0";
    }

    private static bool IsNewer(string candidate, string current)
    {
        return Version.TryParse(candidate, out var c) &&
               Version.TryParse(current,   out var cur) &&
               c > cur;
    }

    private sealed record GithubRelease(
        [property: JsonPropertyName("tag_name")] string? TagName,
        [property: JsonPropertyName("html_url")]  string? HtmlUrl);
}
