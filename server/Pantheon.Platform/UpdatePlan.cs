namespace Pantheon.Platform;

/// <summary>
/// When the server will be updated, set by an admin (<c>/update 60</c>). Every game shows the time left, and no match starts
/// that would probably still run then. Only in memory: the update itself restarts the platform, and that ends the countdown.
/// </summary>
public sealed class UpdatePlan
{
    public const int MaxMinutes = 24 * 60;

    private readonly PlatformOptions _options;
    private readonly TimeProvider _time;
    private long _at; // UTC ticks; 0 = none

    public UpdatePlan(PlatformOptions options, TimeProvider time)
    {
        _options = options;
        _time = time;
    }

    public void Set(TimeSpan from) => Interlocked.Exchange(ref _at, (_time.GetUtcNow() + from).UtcTicks);
    public void Cancel() => Interlocked.Exchange(ref _at, 0);

    /// <summary>Time left, zero when it is due, null when nothing is planned.</summary>
    public TimeSpan? Left
    {
        get
        {
            long at = Interlocked.Read(ref _at);
            return at == 0 ? null : TimeSpan.FromTicks(Math.Max(0, at - _time.GetUtcNow().UtcTicks));
        }
    }

    /// <summary>Time left until no more matches start.</summary>
    public TimeSpan? OpenFor => Left is not { } left ? null : left > Game ? left - Game : TimeSpan.Zero;

    /// <summary>A match that starts now would not be over in time.</summary>
    public bool Closed => OpenFor == TimeSpan.Zero;

    private TimeSpan Game => TimeSpan.FromMinutes(_options.GameMinutes);

    /// <summary>What the games are told; null = nothing planned.</summary>
    public object? Message => Left is { } left ? new { InMs = (long)left.TotalMilliseconds, OpenMs = (long)OpenFor!.Value.TotalMilliseconds } : null;
}
