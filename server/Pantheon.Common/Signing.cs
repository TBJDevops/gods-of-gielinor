using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Pantheon.Common;

/// <summary>
/// Compact signed tokens: base64url(JSON) + "." + base64url(HMAC-SHA256). The purpose is part of what is signed, so a
/// token made for one use can't be passed off as another. The content is readable by anyone: never put secrets in it.
/// </summary>
public static class SignedToken
{
    private const int MaxLength = 2048;

    private sealed record Envelope<T>(T Claims, long Exp);

    public static string Create<T>(byte[] key, string purpose, T claims, DateTimeOffset expires)
    {
        var body = Base64Url.Encode(JsonSerializer.SerializeToUtf8Bytes(new Envelope<T>(claims, expires.ToUnixTimeSeconds()), Wire.Json));
        return body + "." + Base64Url.Encode(Mac(key, purpose, body));
    }

    /// <summary>The claims, or null if the token is malformed, altered, expired, or made with another key or purpose.</summary>
    public static T? TryRead<T>(byte[] key, string purpose, string? token, DateTimeOffset now) where T : class
    {
        if (token == null || token.Length > MaxLength) return null;
        int dot = token.IndexOf('.');
        if (dot <= 0) return null;
        var body = token[..dot];
        // Compared as text: decoding accepts several spellings of the same bytes, and a token must have only one.
        if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(token[(dot + 1)..]), Encoding.UTF8.GetBytes(Base64Url.Encode(Mac(key, purpose, body))))) return null;
        try
        {
            var envelope = JsonSerializer.Deserialize<Envelope<T>>(Base64Url.TryDecode(body), Wire.Json);
            return envelope != null && now.ToUnixTimeSeconds() < envelope.Exp ? envelope.Claims : null;
        }
        catch (JsonException) { return null; }
    }

    private static byte[] Mac(byte[] key, string purpose, string body) =>
        HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(purpose + "\n" + body));
}

/// <summary>Signs a request body between the platform and its match servers. Header value: "t=unix,v1=hex".</summary>
public static class RequestSignature
{
    public const string Header = "X-Pantheon-Signature";
    private static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(5);

    public static string Create(byte[] key, string matchId, byte[] body, DateTimeOffset now)
    {
        long t = now.ToUnixTimeSeconds();
        return $"t={t},v1={Convert.ToHexString(Mac(key, matchId, t, body)).ToLowerInvariant()}";
    }

    public static bool IsValid(byte[] key, string matchId, byte[] body, string? header, DateTimeOffset now)
    {
        var parts = (header ?? "").Split(",v1=");
        if (parts.Length != 2 || !parts[0].StartsWith("t=", StringComparison.Ordinal) || !long.TryParse(parts[0][2..], out long t)) return false;
        if (Math.Abs(now.ToUnixTimeSeconds() - t) > MaxAge.TotalSeconds) return false;
        byte[] mac;
        try { mac = Convert.FromHexString(parts[1]); }
        catch (FormatException) { return false; }
        return CryptographicOperations.FixedTimeEquals(mac, Mac(key, matchId, t, body));
    }

    private static byte[] Mac(byte[] key, string matchId, long t, byte[] body)
    {
        var prefix = Encoding.UTF8.GetBytes($"match-result\n{matchId}\n{t}\n");
        var all = new byte[prefix.Length + body.Length];
        prefix.CopyTo(all, 0);
        body.CopyTo(all, prefix.Length);
        return HMACSHA256.HashData(key, all);
    }
}

public static class Keys
{
    /// <summary>A separate 32-byte key for each use, from the platform's one master key.</summary>
    public static byte[] Derive(byte[] master, string use) =>
        HKDF.DeriveKey(HashAlgorithmName.SHA256, master, 32, info: Encoding.UTF8.GetBytes("pantheon/" + use));

    /// <summary>Each match has its own key, so one match server can't sign for another. It can be derived again after a
    /// platform restart, so it is never stored.</summary>
    public static byte[] ForMatch(byte[] master, string matchId) => Derive(master, "match/" + matchId);
}

public static class Base64Url
{
    public static string Encode(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static byte[]? TryDecode(string text)
    {
        var s = text.Replace('-', '+').Replace('_', '/');
        try { return Convert.FromBase64String(s.PadRight((s.Length + 3) / 4 * 4, '=')); }
        catch (FormatException) { return null; }
    }
}
