using System.Net;
using System.Security.Cryptography;
using System.Text;
using Gielinor.Launcher;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Pantheon.Release;

namespace Pantheon.Server.Tests;

/// <summary>The launcher's updater against packs as tools/Pantheon.Release makes them.</summary>
public sealed class UpdaterTests : IAsyncLifetime
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "updater-" + Guid.NewGuid().ToString("N"));
    private readonly RSA _key = RSA.Create(2048);
    private WebApplication _web = null!;
    private string _url = "";
    private long _sent;
    private int _breakAfter = -1;
    private Uri? _elsewhere;

    private string Site => Path.Combine(_dir, "site");
    private string Build => Path.Combine(_dir, "build");
    private string Root => Path.Combine(_dir, "installed");
    private string Modulus => Convert.ToBase64String(_key.ExportParameters(false).Modulus!);

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(Site);
        Write("GodsOfGielinor.exe", "the game");
        Write("GodsOfGielinor_Data/level0", new string('a', 200_000));
        Write("GodsOfGielinor_Data/big.bin", Convert.ToHexString(RandomNumberGenerator.GetBytes(700_000)));
        Write("GodsOfGielinor_Data/twin.bin", "the game"); // the same content twice
        Write("old/gone.txt", "soon gone");
        File.WriteAllText(Path.Combine(_dir, "launcher.exe"), "launcher 1");

        var b = WebApplication.CreateBuilder();
        b.Logging.ClearProviders();
        b.WebHost.UseUrls("http://127.0.0.1:0");
        _web = b.Build();
        _web.MapGet("/{name}", async (HttpContext http, string name) =>
        {
            if (_elsewhere != null) { http.Response.Redirect(_elsewhere.ToString()); return; }
            if (name == "game.pack") { http.Response.Redirect("/real/game.pack"); return; } // as GitHub does
            await Send(http, name);
        });
        _web.MapGet("/real/{name}", Send);
        await _web.StartAsync();
        _url = _web.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
    }

    private async Task Send(HttpContext http, string name)
    {
        var bytes = File.ReadAllBytes(Path.Combine(Site, name));
        var range = http.Request.GetTypedHeaders().Range?.Ranges.Single();
        int from = (int)(range?.From ?? 0), to = (int)(range?.To ?? bytes.Length - 1);
        if (range != null) { http.Response.StatusCode = 206; http.Response.Headers.ContentRange = $"bytes {from}-{to}/{bytes.Length}"; }
        int count = to - from + 1;
        http.Response.ContentLength = count;
        if (name == "game.pack") _sent += count;
        if (_breakAfter >= 0 && name == "game.pack")
        {
            await http.Response.Body.WriteAsync(bytes.AsMemory(from, Math.Min(count, _breakAfter)));
            await http.Response.Body.FlushAsync();
            http.Abort();
            return;
        }
        await http.Response.Body.WriteAsync(bytes.AsMemory(from, count));
    }

    public async Task DisposeAsync()
    {
        await _web.DisposeAsync();
        Directory.Delete(_dir, true);
    }

    private void Write(string path, string text)
    {
        var f = Path.Combine(Build, path);
        Directory.CreateDirectory(Path.GetDirectoryName(f)!);
        File.WriteAllText(f, text);
    }

    private void Publish(int build, RSA? key = null) => Packer.Pack(Build, Path.Combine(_dir, "launcher.exe"), Site, "0." + build, build, "game.pack", key ?? _key);

    private async Task Update(bool thorough = false)
    {
        using var up = new Updater(Root, _url, Modulus);
        await up.Install(await up.Latest(default), thorough, default);
    }

    private void SameAsBuild()
    {
        var game = Path.Combine(Root, "game");
        string[] List(string d) => Directory.GetFiles(d, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(d, f)).Order().ToArray();
        Assert.Equal(List(Build), List(game));
        foreach (var f in List(Build)) Assert.Equal(File.ReadAllBytes(Path.Combine(Build, f)), File.ReadAllBytes(Path.Combine(game, f)));
        Assert.False(Directory.Exists(Path.Combine(Root, "download")));
    }

    [Fact]
    public async Task Installs_then_downloads_only_what_changed_and_removes_what_is_gone()
    {
        Publish(1);
        await Update();
        SameAsBuild();
        File.WriteAllText(Path.Combine(Root, "game", "mine.txt"), "a player's own file");

        _sent = 0;
        Write("GodsOfGielinor_Data/level0", "changed");
        Write("new/file.txt", "new");
        File.Delete(Path.Combine(Build, "old/gone.txt"));
        Publish(2);
        await Update();
        Assert.InRange(_sent, 1, 300_000); // not the big file
        Assert.Equal("a player's own file", File.ReadAllText(Path.Combine(Root, "game", "mine.txt")));
        File.Delete(Path.Combine(Root, "game", "mine.txt"));
        SameAsBuild();

        _sent = 0;
        await Update();
        Assert.Equal(0, _sent);
    }

    [Fact]
    public async Task Refuses_a_list_that_somebody_else_signed_or_changed()
    {
        using var other = RSA.Create(2048);
        Publish(1, other);
        await Assert.ThrowsAsync<UpdateException>(() => Update());
        Publish(1);
        var list = Path.Combine(Site, "latest.json");
        File.WriteAllText(list, File.ReadAllText(list).Replace("\"version\":\"0.1\"", "\"version\":\"0.2\""));
        await Assert.ThrowsAsync<UpdateException>(() => Update());
        Assert.False(Directory.Exists(Path.Combine(Root, "game")));
    }

    [Fact]
    public async Task Refuses_a_pack_that_was_tampered_with_and_keeps_the_old_game()
    {
        Publish(1);
        await Update();
        Write("GodsOfGielinor_Data/level0", new string('b', 5000));
        Publish(2);
        var pack = Path.Combine(Site, "game.pack");
        var bytes = File.ReadAllBytes(pack);
        for (int i = 0; i < bytes.Length; i += 11) bytes[i] ^= 0x55;
        File.WriteAllBytes(pack, bytes);
        await Assert.ThrowsAsync<UpdateException>(() => Update());
        Assert.Equal(new string('a', 200_000), File.ReadAllText(Path.Combine(Root, "game", "GodsOfGielinor_Data/level0")));
        using var up = new Updater(Root, _url, Modulus);
        Assert.Equal(1, up.Installed()!.Build);
    }

    [Fact]
    public async Task Never_goes_back_to_an_older_release()
    {
        Publish(5);
        await Update();
        Write("GodsOfGielinor.exe", "an old version with a known hole");
        Publish(4);
        await Update();
        Assert.Equal("the game", File.ReadAllText(Path.Combine(Root, "game", "GodsOfGielinor.exe")));
    }

    [Fact]
    public async Task Carries_on_after_a_broken_download()
    {
        Publish(1);
        _breakAfter = 300_000;
        await Assert.ThrowsAsync<UpdateException>(() => Update());
        _breakAfter = -1;
        await Update();
        SameAsBuild();
    }

    [Fact]
    public async Task Repairs_a_damaged_file()
    {
        Publish(1);
        await Update();
        var f = Path.Combine(Root, "game", "GodsOfGielinor_Data/level0");
        File.WriteAllText(f, new string('x', 200_000)); // the same size
        await Update();
        Assert.StartsWith("x", File.ReadAllText(f));
        await Update(thorough: true);
        SameAsBuild();
    }

    [Fact]
    public async Task Follows_redirects_only_to_safe_addresses()
    {
        Publish(1);
        _elsewhere = new Uri("http://example.com/latest.json");
        var e = await Assert.ThrowsAsync<UpdateException>(() => Update());
        Assert.Contains("not safe", e.Message);
    }

    [Fact]
    public async Task Finds_its_own_successor()
    {
        Publish(1);
        using var up = new Updater(Root, _url, Modulus);
        var latest = await up.Latest(default);
        var mine = Path.Combine(_dir, "mine.exe");
        File.WriteAllText(mine, "launcher 1");
        Assert.Null(await up.NewLauncher(latest, mine, default));
        File.WriteAllText(mine, "launcher 0");
        Assert.Equal("launcher 1", File.ReadAllText((await up.NewLauncher(latest, mine, default))!));
    }

    [Theory]
    [InlineData("GodsOfGielinor.exe", true)]
    [InlineData("a/b c/d.txt", true)]
    [InlineData("../evil.exe", false)]
    [InlineData("a/../../evil.exe", false)]
    [InlineData("a/.. /evil.exe", false)]
    [InlineData("/evil.exe", false)]
    [InlineData("C:/evil.exe", false)]
    [InlineData("a\\..\\evil.exe", false)]
    [InlineData("a//b", false)]
    [InlineData("file.txt:stream", false)]
    [InlineData("trailing./x", false)]
    [InlineData("", false)]
    public void Only_plain_paths_are_allowed(string path, bool fine) => Assert.Equal(fine, Gielinor.Launcher.Release.IsPlainPath(path));
}
