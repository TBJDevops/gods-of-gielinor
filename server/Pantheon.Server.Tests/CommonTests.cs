using System.Text;
using Pantheon.Common;

namespace Pantheon.Server.Tests;

public class SigningTests
{
    private static readonly byte[] Master = Enumerable.Range(0, 32).Select(i => (byte)i).ToArray();
    private static readonly byte[] Key = Keys.ForMatch(Master, "m1");
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
    private static readonly JoinClaims Claims = new("m1", 3, "a1");

    private static string Token() => SignedToken.Create(Key, "join", Claims, Now.AddMinutes(1));

    [Fact]
    public void A_token_is_read_back_until_it_expires()
    {
        Assert.Equal(Claims, SignedToken.TryRead<JoinClaims>(Key, "join", Token(), Now));
        Assert.Null(SignedToken.TryRead<JoinClaims>(Key, "join", Token(), Now.AddMinutes(1)));
    }

    [Fact]
    public void A_token_is_only_good_for_its_key_and_purpose()
    {
        Assert.Null(SignedToken.TryRead<JoinClaims>(Keys.ForMatch(Master, "m2"), "join", Token(), Now));
        Assert.Null(SignedToken.TryRead<JoinClaims>(Key, "access", Token(), Now));
    }

    [Fact]
    public void Changed_or_broken_tokens_are_refused()
    {
        var token = Token();
        var parts = token.Split('.');
        var forged = Base64Url.Encode(Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(Base64Url.TryDecode(parts[0])!).Replace("\"seat\":3", "\"seat\":4")));
        Assert.NotEqual(parts[0], forged);
        // The last character of the signature carries two bits that decoding ignores; spaces are ignored as well.
        var twin = token[..^1] + (char)(token[^1] + 1);
        Assert.Equal(Base64Url.TryDecode(parts[1]), Base64Url.TryDecode(twin.Split('.')[1]));
        foreach (var bad in new[] { twin, token + " ", null, "", ".", "a.b", parts[0], parts[0] + ".", forged + "." + parts[1], token + "A", "!" + token, new string('a', 5000) + ".b" })
            Assert.Null(SignedToken.TryRead<JoinClaims>(Key, "join", bad, Now));
    }

    [Fact]
    public void A_signed_result_is_bound_to_its_body_match_and_time()
    {
        var body = Encoding.UTF8.GetBytes("{}");
        var header = RequestSignature.Create(Key, "m1", body, Now);
        Assert.True(RequestSignature.IsValid(Key, "m1", body, header, Now.AddMinutes(4)));
        Assert.False(RequestSignature.IsValid(Key, "m1", body, header, Now.AddMinutes(6)));
        Assert.False(RequestSignature.IsValid(Key, "m2", body, header, Now));
        Assert.False(RequestSignature.IsValid(Key, "m1", Encoding.UTF8.GetBytes("{ }"), header, Now));
        foreach (var bad in new[] { null, "", "t=1", "t=x,v1=00", header.Replace("v1=", "v1=zz"), header.Replace("t=1", "t=2") })
            Assert.False(RequestSignature.IsValid(Key, "m1", body, bad, Now));
    }
}

public class NameAndLimitTests
{
    [Theory]
    [InlineData("  Zezima  ", "Zezima")]
    [InlineData("a \t\n  b", "a b")]
    [InlineData("<color=red>Bob</color>", "colorredBobcolor")]
    [InlineData("Alice (bot)", "Alice bot")]
    [InlineData("‮evil\u0000​", "evil")]
    [InlineData("Jörg-Ж_1.'", "Jörg-Ж_1.'")]
    [InlineData("123456789012345678901234", "12345678901234567890")]
    [InlineData("😀", "")]
    [InlineData(null, "")]
    public void Names_are_cleaned(string? name, string expected) => Assert.Equal(expected, NameRules.Clean(name));

    [Fact]
    public void Token_bucket_allows_a_burst_and_then_the_rate()
    {
        var bucket = new TokenBucket(perSecond: 10, burst: 3, nowMs: 0);
        Assert.Equal(3, Enumerable.Range(0, 10).Count(_ => bucket.TryTake(0)));
        Assert.False(bucket.TryTake(50));
        Assert.True(bucket.TryTake(150));
        Assert.Equal(3, Enumerable.Range(0, 10).Count(_ => bucket.TryTake(100000)));
    }

    [Fact]
    public void Connections_are_limited_per_address_and_in_total()
    {
        var limiter = new ConnectionLimiter(total: 3, perAddress: 2);
        Assert.True(limiter.TryOpen("a"));
        Assert.True(limiter.TryOpen("a"));
        Assert.False(limiter.TryOpen("a"));
        Assert.True(limiter.TryOpen("b"));
        Assert.False(limiter.TryOpen("c"));
        limiter.Close("a");
        Assert.True(limiter.TryOpen("c"));
    }
}
