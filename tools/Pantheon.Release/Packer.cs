using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Pantheon.Sim.Data;

namespace Pantheon.Release;

/// <summary>
/// Makes what the launcher updates from (docs/15-multiplayer.md): one pack with every file compressed by itself, the list
/// latest.json that says where each one lies and what its hash is, and the list's signature.
/// </summary>
public static class Packer
{
    /// <param name="packUrl">Where the pack will be, as an address or relative to latest.json.</param>
    public static (int files, long plain, long packed) Pack(string game, string launcher, string output, string version, long build, string packUrl, RSA key)
    {
        Directory.CreateDirectory(output);
        var files = Directory.GetFiles(game, "*", SearchOption.AllDirectories)
            .Select(f => (path: Path.GetRelativePath(game, f).Replace('\\', '/'), file: f))
            .Where(f => !f.path.Contains("DoNotShip") && !f.path.Contains("BackUpThisFolder"))
            .OrderBy(f => f.path, StringComparer.Ordinal).ToList();
        if (!files.Exists(f => f.path == "GodsOfGielinor.exe")) throw new InvalidOperationException("There is no GodsOfGielinor.exe in " + game);

        var json = new JsonWriter().Obj().Prop("version", version).Prop("build", build).Prop("pack", packUrl);
        long plain = 0, end;
        using (var pack = File.Create(Path.Combine(output, "game.pack")))
        {
            json.Obj("launcher");
            Add(pack, "launcher", launcher, json);
            json.End();
            json.Arr("files");
            foreach (var (path, file) in files)
            {
                json.Obj();
                plain += Add(pack, path, file, json);
                json.End();
            }
            end = pack.Length;
        }
        var list = Encoding.UTF8.GetBytes(json.End().End().ToString());
        File.WriteAllBytes(Path.Combine(output, "latest.json"), list);
        File.WriteAllText(Path.Combine(output, "latest.json.sig"), Convert.ToBase64String(key.SignData(list, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)));
        return (files.Count, plain, end);
    }

    private static long Add(FileStream pack, string path, string file, JsonWriter json)
    {
        var bytes = File.ReadAllBytes(file);
        long offset = pack.Position;
        using (var zip = new DeflateStream(pack, CompressionLevel.SmallestSize, leaveOpen: true)) zip.Write(bytes);
        json.Prop("path", path).Prop("sha256", Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant()).Prop("size", bytes.LongLength).Prop("offset", offset).Prop("packed", pack.Position - offset);
        return bytes.LongLength;
    }
}
