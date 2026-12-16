using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Logging;

namespace Pantheon.Common;

/// <summary>Small pieces of web hosting that both servers use.</summary>
public static class Hosting
{
    /// <summary>One JSON object per line on standard output (journald and Docker collect it).</summary>
    public static void UseJsonLogs(this ILoggingBuilder logging)
    {
        logging.ClearProviders();
        logging.AddJsonConsole(o => { o.UseUtcTimestamp = true; o.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ"; o.IncludeScopes = false; });
        logging.SetMinimumLevel(LogLevel.Warning);
        logging.AddFilter("Pantheon", LogLevel.Information);
    }

    /// <summary>Takes the client's address from X-Forwarded-For, but only when a trusted proxy (loopback, or one of
    /// <paramref name="networks"/>) made the connection, and only the one entry that proxy added.</summary>
    public static void UseClientAddress(this IApplicationBuilder app, IEnumerable<string> networks)
    {
        var options = new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedFor, ForwardLimit = 1 };
        foreach (var text in networks)
        {
            var n = System.Net.IPNetwork.Parse(text);
            options.KnownIPNetworks.Add(n);
        }
        app.UseForwardedHeaders(options);
    }

    /// <summary>For hosting platforms whose edge puts the client's address in a header of its own and overwrites what the
    /// client sent (Railway: X-Real-IP). Only for services that nothing but that edge can reach.</summary>
    public static void UseAddressHeader(this IApplicationBuilder app, string? header)
    {
        if (string.IsNullOrEmpty(header)) return;
        app.Use((context, next) =>
        {
            if (IPAddress.TryParse(context.Request.Headers[header].ToString(), out var ip)) context.Connection.RemoteIpAddress = ip;
            return next(context);
        });
    }

    /// <summary>What "one client address" means for limits: an IPv4 address, or an IPv6 /64 (one home has that many).</summary>
    public static string AddressKey(HttpContext context)
    {
        var ip = context.Connection.RemoteIpAddress;
        if (ip == null) return "unknown";
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        return ip.AddressFamily == AddressFamily.InterNetworkV6 ? Convert.ToHexString(ip.GetAddressBytes(), 0, 8) : ip.ToString();
    }
}

/// <summary>Allows short bursts and a steady rate after that. Not thread-safe.</summary>
public sealed class TokenBucket
{
    private readonly double _perMs, _burst;
    private double _tokens;
    private long _last;

    public TokenBucket(double perSecond, int burst, long nowMs)
    {
        _perMs = perSecond / 1000;
        _burst = _tokens = burst;
        _last = nowMs;
    }

    public bool TryTake(long nowMs)
    {
        _tokens = Math.Min(_burst, _tokens + (nowMs - _last) * _perMs);
        _last = nowMs;
        if (_tokens < 1) return false;
        _tokens--;
        return true;
    }
}

/// <summary>Counts open connections, in total and per address.</summary>
public sealed class ConnectionLimiter
{
    private readonly int _total, _perAddress;
    private readonly Dictionary<string, int> _open = new();
    private int _count;

    public ConnectionLimiter(int total, int perAddress) { _total = total; _perAddress = perAddress; }

    public bool TryOpen(string address)
    {
        lock (_open)
        {
            int n = _open.GetValueOrDefault(address);
            if (_count >= _total || n >= _perAddress) return false;
            _open[address] = n + 1;
            _count++;
            return true;
        }
    }

    public void Close(string address)
    {
        lock (_open)
        {
            _count--;
            if (--_open[address] == 0) _open.Remove(address);
        }
    }
}
