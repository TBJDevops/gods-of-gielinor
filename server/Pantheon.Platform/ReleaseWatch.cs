using System.Text.Json;
using System.Text.RegularExpressions;

namespace Pantheon.Platform;

/// <summary>
/// Knows the newest release of the game by reading the list that the launchers read (<see cref="PlatformOptions.ReleaseUrl"/>), so a
/// release locks out older games without anybody changing a setting. If the list can't be read, the last answer stays; a server
/// that has never read it lets everybody play.
/// </summary>
public sealed partial class ReleaseWatch : BackgroundService
{
    private readonly PlatformOptions _options;
    private readonly TimeProvider _time;
    private readonly ILogger<ReleaseWatch> _log;
    private volatile string? _required;

    public ReleaseWatch(PlatformOptions options, TimeProvider time, ILogger<ReleaseWatch> log) => (_options, _time, _log) = (options, time, log);

    /// <summary>The release that players need, or null.</summary>
    public string? Required => _required;

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (_options.ReleaseUrl == "") return;
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = 4 << 20 };
        string? seen = null;
        var from = DateTimeOffset.MinValue;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var list = JsonDocument.Parse(await http.GetStringAsync(_options.ReleaseUrl, ct));
                var version = list.RootElement.GetProperty("version").GetString() ?? "";
                if (!Format().IsMatch(version)) throw new JsonException("no version");
                if (version != seen)
                {
                    // The browser version goes out a little after the list.
                    from = seen == null ? DateTimeOffset.MinValue : _time.GetUtcNow().AddMilliseconds(_options.ReleaseGraceMs);
                    seen = version;
                }
                if (seen != _required && _time.GetUtcNow() >= from)
                {
                    _required = seen;
                    _log.LogInformation("players need release {Release} from now on", seen);
                }
            }
            catch (Exception e) when (!ct.IsCancellationRequested && e is HttpRequestException or OperationCanceledException or JsonException or InvalidOperationException or KeyNotFoundException)
            {
                _log.LogWarning("the newest release can't be read: {Error}", e.Message);
            }
            try { await Task.Delay(_options.ReleaseCheckMs, ct); } catch (OperationCanceledException) { }
        }
    }

    [GeneratedRegex(@"^\d{1,4}\.\d{1,4}\.\d{1,4}$")] private static partial Regex Format();
}
