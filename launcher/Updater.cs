using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Pantheon.Sim.Data;

namespace Gielinor.Launcher
{
    /// <summary>One file of a release: where it goes, what it must be, and where it lies in the pack.</summary>
    public sealed class ReleaseFile
    {
        public string Path, Sha256;
        public long Size, Offset, Packed;
    }

    /// <summary>
    /// What a release consists of (docs/15-multiplayer.md). It comes as latest.json with latest.json.sig beside it, a signature made with
    /// the release key. Every file is checked against its hash in here, so one good signature covers everything.
    /// </summary>
    public sealed class Release
    {
        public string Version, PackUrl;
        /// <summary>Counts up with every release. An older one is never installed over a newer one.</summary>
        public long Build;
        public ReleaseFile Launcher;
        public readonly List<ReleaseFile> Files = new List<ReleaseFile>();

        public static Release Parse(string json)
        {
            var o = Json.Parse(json) as Dictionary<string, object> ?? throw new UpdateException("The list of files is damaged.");
            var r = new Release { Version = (string)o["version"], Build = (long)o["build"], PackUrl = (string)o["pack"], Launcher = File(o["launcher"]) };
            foreach (var f in (List<object>)o["files"]) r.Files.Add(File(f));
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in r.Files)
                if (!IsPlainPath(f.Path) || !seen.Add(f.Path)) throw new UpdateException("The list of files is damaged.");
            return r;
        }

        private static ReleaseFile File(object v)
        {
            var o = (Dictionary<string, object>)v;
            return new ReleaseFile { Path = (string)o["path"], Sha256 = (string)o["sha256"], Size = (long)o["size"], Offset = (long)o["offset"], Packed = (long)o["packed"] };
        }

        /// <summary>Only names below the game's own folder: nothing absolute, no "..", no drive or stream.</summary>
        public static bool IsPlainPath(string p) =>
            !string.IsNullOrEmpty(p) && p.Length < 200 && p.IndexOfAny(new[] { ':', '*', '?', '"', '<', '>', '|', '\\', '\0' }) < 0
            && p.Split('/').All(part => part.Length > 0 && part.Trim('.', ' ') == part.Trim(' ') && part.Trim('.').Length > 0 && !part.EndsWith(" ", StringComparison.Ordinal));
    }

    /// <summary>Something went wrong that the player can be told in words.</summary>
    public sealed class UpdateException : Exception
    {
        public UpdateException(string message, Exception inner = null) : base(message, inner) { }
    }

    /// <summary>
    /// Brings a folder up to the latest release. It downloads only the files that differ, checks each one, and moves them in
    /// place at the end; if it is interrupted, the next run carries on. No user interface in here.
    /// </summary>
    public sealed class Updater : IDisposable
    {
        private const int MaxList = 4 << 20;
        /// <summary>Unchanged files between two wanted ones are downloaded too if they are this small: it saves a request.</summary>
        private const long Gap = 256 << 10;

        private readonly string _root, _game, _staged, _record;
        private readonly Uri _base;
        private readonly string _modulus;
        private readonly HttpClient _http;

        /// <summary>Bytes fetched and to fetch.</summary>
        public Action<long, long> Progress = (done, all) => { };
        /// <summary>What is being done, in words.</summary>
        public Action<string> Doing = what => { };
        public Action<string> Log = line => { };

        /// <param name="root">The installation; the game is in its folder "game".</param>
        /// <param name="url">The folder that has latest.json.</param>
        /// <param name="modulus">The release key's public half (RSA modulus, base64; the exponent is 65537).</param>
        public Updater(string root, string url, string modulus)
        {
            _root = root;
            _game = Path.Combine(root, "game");
            _staged = Path.Combine(root, "download");
            _record = Path.Combine(root, "installed.json");
            _base = new Uri(url.TrimEnd('/') + "/");
            _modulus = modulus;
            _http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(30) };
            _http.DefaultRequestHeaders.UserAgent.ParseAdd("GielinorLauncher/1");
        }

        /// <summary>The release that is installed completely, or null.</summary>
        public Release Installed()
        {
            try { return File.Exists(_record) ? Release.Parse(File.ReadAllText(_record)) : null; }
            catch (Exception e) { Log("installed.json: " + e.Message); return null; }
        }

        // ---------------- the list ----------------

        /// <summary>Fetches the newest release and checks its signature.</summary>
        public async Task<Release> Latest(CancellationToken ct)
        {
            var list = await Small("latest.json", ct).ConfigureAwait(false);
            var signature = await Small("latest.json.sig", ct).ConfigureAwait(false);
            if (!Signed(list, Encoding.ASCII.GetString(signature), _modulus)) throw new UpdateException("The update isn't signed by the makers of the game. It was not installed.");
            try { _latestText = Encoding.UTF8.GetString(list); return Release.Parse(_latestText); }
            catch (Exception e) when (!(e is UpdateException)) { throw new UpdateException("The list of files is damaged.", e); }
        }

        private string _latestText;

        public static bool Signed(byte[] data, string signature, string modulus)
        {
            try
            {
                using (var rsa = RSA.Create())
                {
                    rsa.ImportParameters(new RSAParameters { Modulus = Convert.FromBase64String(modulus), Exponent = new byte[] { 1, 0, 1 } });
                    return rsa.VerifyData(data, Convert.FromBase64String(signature.Trim()), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                }
            }
            catch (FormatException) { return false; }
            catch (CryptographicException) { return false; }
        }

        private async Task<byte[]> Small(string name, CancellationToken ct)
        {
            using (var r = await Get(new Uri(_base, name), null, ct).ConfigureAwait(false))
            using (var from = await r.Content.ReadAsStreamAsync().ConfigureAwait(false))
            using (var to = new MemoryStream())
            {
                var buffer = new byte[65536];
                int n;
                while ((n = await from.ReadAsync(buffer, 0, buffer.Length, ct).ConfigureAwait(false)) > 0)
                {
                    to.Write(buffer, 0, n);
                    if (to.Length > MaxList) throw new UpdateException("The list of files is damaged.");
                }
                return to.ToArray();
            }
        }

        /// <summary>Follows redirects itself: only to https (or this computer, for tests), and keeping the range.</summary>
        private async Task<HttpResponseMessage> Get(Uri url, RangeHeaderValue range, CancellationToken ct)
        {
            for (int hops = 0; hops < 6; hops++)
            {
                if (url.Scheme != "https" && !(url.Scheme == "http" && url.IsLoopback)) throw new UpdateException("The update server's address is not safe.");
                var ask = new HttpRequestMessage(HttpMethod.Get, url);
                ask.Headers.Range = range;
                HttpResponseMessage r;
                try { r = await _http.SendAsync(ask, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false); }
                catch (HttpRequestException e) { throw new UpdateException("The update server can't be reached.", e); }
                catch (TaskCanceledException e) when (!ct.IsCancellationRequested) { throw new UpdateException("The update server doesn't answer.", e); }
                int code = (int)r.StatusCode;
                if (code >= 300 && code < 400 && r.Headers.Location != null)
                {
                    url = new Uri(url, r.Headers.Location);
                    r.Dispose();
                    continue;
                }
                if (r.IsSuccessStatusCode) return r;
                r.Dispose();
                throw new UpdateException("The update server answered with error " + code + ".");
            }
            throw new UpdateException("The update server sends us in circles.");
        }

        // ---------------- the files ----------------

        private static string Local(string root, string path) => Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar));

        public static string Hash(string file)
        {
            using (var sha = SHA256.Create())
            using (var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16))
                return Hex(sha.ComputeHash(s));
        }

        private static string Hex(byte[] b) => string.Concat(b.Select(x => x.ToString("x2")));

        private static bool Is(string file, ReleaseFile f)
        {
            var info = new FileInfo(file);
            return info.Exists && info.Length == f.Size && Hash(file) == f.Sha256;
        }

        /// <summary>The files that aren't what the release says.</summary>
        /// <param name="thorough">Read every file instead of trusting the record of what was installed.</param>
        public List<ReleaseFile> Missing(Release latest, bool thorough)
        {
            var known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var installed = thorough ? null : Installed();
            if (installed != null) foreach (var f in installed.Files) known[f.Path] = f.Sha256;
            return latest.Files.Where(f =>
            {
                var at = Local(_game, f.Path);
                var info = new FileInfo(at);
                if (!info.Exists || info.Length != f.Size) return true;
                return known.TryGetValue(f.Path, out var had) ? had != f.Sha256 : Hash(at) != f.Sha256;
            }).ToList();
        }

        /// <summary>Brings the game up to this release.</summary>
        public async Task Install(Release latest, bool thorough, CancellationToken ct)
        {
            var old = Installed();
            if (old != null && old.Build > latest.Build) { Log("the server has an older release than this one"); return; }
            Doing("Checking the files");
            var need = Missing(latest, thorough);
            if (need.Count == 0 && old != null && old.Build == latest.Build) return;
            Log(need.Count + " of " + latest.Files.Count + " files to fetch");

            // Files kept from an interrupted run don't come twice.
            Directory.CreateDirectory(_staged);
            var wanted = new HashSet<string>(need.Select(f => f.Sha256));
            foreach (var f in Directory.GetFiles(_staged)) if (!wanted.Contains(Path.GetFileName(f))) File.Delete(f);
            var fetch = need.GroupBy(f => f.Sha256).Select(g => g.First()).Where(f => !Is(Path.Combine(_staged, f.Sha256), f)).OrderBy(f => f.Offset).ToList();
            var space = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(_root)));
            long room = fetch.Sum(f => f.Size) + (64 << 20);
            if (space.IsReady && space.AvailableFreeSpace < room) throw new UpdateException("There isn't enough room on the disk: " + (room >> 20) + " MB are needed.");
            Doing(old == null ? "Downloading the game" : "Downloading the update");
            await Fetch(latest, fetch, ct).ConfigureAwait(false);

            Doing("Putting the files in place");
            // From here until the end nothing counts as installed, so an interruption leads to a thorough check.
            File.Delete(_record);
            foreach (var f in need)
            {
                var to = Local(_game, f.Path);
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                var from = Path.Combine(_staged, f.Sha256);
                if (File.Exists(to)) { File.SetAttributes(to, FileAttributes.Normal); File.Delete(to); }
                File.Copy(from, to); // two paths may share one content
            }
            if (old != null)
            {
                var now = new HashSet<string>(latest.Files.Select(f => f.Path), StringComparer.OrdinalIgnoreCase);
                foreach (var f in old.Files.Where(f => !now.Contains(f.Path))) File.Delete(Local(_game, f.Path));
            }
            File.WriteAllText(_record + ".new", _latestText);
            File.Move(_record + ".new", _record);
            try { Directory.Delete(_staged, true); } catch (IOException) { }
        }

        /// <summary>Downloads files into the staging folder, each named after its hash.</summary>
        private async Task Fetch(Release latest, List<ReleaseFile> files, CancellationToken ct)
        {
            long all = files.Sum(f => f.Packed), done = 0;
            Progress(0, all);
            for (int at = 0; at < files.Count;)
            {
                // Neighbours in the pack come with one request.
                int end = at + 1;
                while (end < files.Count && files[end].Offset - (files[end - 1].Offset + files[end - 1].Packed) <= Gap) end++;
                int tries = 0;
                while (at < end)
                {
                    try
                    {
                        long from = files[at].Offset, to = files[end - 1].Offset + files[end - 1].Packed;
                        using (var r = await Get(new Uri(_base, latest.PackUrl), new RangeHeaderValue(from, to - 1), ct).ConfigureAwait(false))
                        using (var body = await r.Content.ReadAsStreamAsync().ConfigureAwait(false))
                        {
                            long pos = r.StatusCode == HttpStatusCode.PartialContent ? from : 0; // a server that ignores ranges sends everything
                            for (; at < end; at++)
                            {
                                await Skip(body, files[at].Offset - pos, ct).ConfigureAwait(false);
                                await Unpack(body, files[at], n => Progress(done + n, all), ct).ConfigureAwait(false);
                                pos = files[at].Offset + files[at].Packed;
                                done += files[at].Packed;
                                tries = 0;
                            }
                        }
                    }
                    catch (Exception e) when ((e is IOException || e is UpdateException || e is HttpRequestException || e is InvalidDataException) && ++tries < 4 && !ct.IsCancellationRequested)
                    {
                        Log("again after: " + e.Message); // goes on with the file that failed
                        await Task.Delay(1000 * tries, ct).ConfigureAwait(false);
                    }
                    catch (Exception e) when (e is IOException || e is InvalidDataException) { throw new UpdateException("The download was interrupted. Start again to carry on.", e); }
                }
            }
        }

        private static async Task Skip(Stream s, long count, CancellationToken ct)
        {
            var buffer = new byte[65536];
            while (count > 0)
            {
                int n = await s.ReadAsync(buffer, 0, (int)Math.Min(buffer.Length, count), ct).ConfigureAwait(false);
                if (n == 0) throw new IOException("the pack ends too early");
                count -= n;
            }
        }

        private async Task Unpack(Stream body, ReleaseFile f, Action<long> progress, CancellationToken ct)
        {
            var part = new Part(body, f.Packed) { Passed = progress };
            var name = Path.Combine(_staged, f.Sha256);
            using (var sha = SHA256.Create())
            {
                long size = 0;
                using (var to = new FileStream(name + ".part", FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16))
                using (var plain = new DeflateStream(part, CompressionMode.Decompress))
                {
                    var buffer = new byte[65536];
                    int n;
                    while ((n = await plain.ReadAsync(buffer, 0, buffer.Length, ct).ConfigureAwait(false)) > 0)
                    {
                        size += n;
                        if (size > f.Size) throw new IOException(f.Path + " is too big");
                        sha.TransformBlock(buffer, 0, n, null, 0);
                        to.Write(buffer, 0, n);
                    }
                }
                sha.TransformFinalBlock(new byte[0], 0, 0);
                if (size != f.Size || Hex(sha.Hash) != f.Sha256) { File.Delete(name + ".part"); throw new IOException(f.Path + " arrived damaged"); }
            }
            await Skip(body, part.Left, ct).ConfigureAwait(false);
            File.Delete(name);
            File.Move(name + ".part", name);
        }

        /// <summary>The next bytes of a longer stream.</summary>
        private sealed class Part : Stream
        {
            private readonly Stream _from;
            private readonly long _all;
            public long Left { get; private set; }
            public Action<long> Passed = n => { };

            public Part(Stream from, long length) { _from = from; _all = Left = length; }

            private int Took(int n)
            {
                Left -= n;
                Passed(_all - Left);
                return n;
            }

            public override int Read(byte[] buffer, int offset, int count)
            {
                count = (int)Math.Min(count, Left);
                return count == 0 ? 0 : Took(_from.Read(buffer, offset, count));
            }

            public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct)
            {
                count = (int)Math.Min(count, Left);
                return count == 0 ? 0 : Took(await _from.ReadAsync(buffer, offset, count, ct).ConfigureAwait(false));
            }

            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }

        // ---------------- the launcher itself ----------------

        /// <summary>Fetches the release's launcher if this one differs. Returns where it is, or null.</summary>
        public async Task<string> NewLauncher(Release latest, string mine, CancellationToken ct)
        {
            if (Is(mine, latest.Launcher) || Installed() is Release here && here.Build > latest.Build) return null; // never back to an old one
            Directory.CreateDirectory(_staged);
            await Fetch(latest, new List<ReleaseFile> { latest.Launcher }, ct).ConfigureAwait(false);
            return Path.Combine(_staged, latest.Launcher.Sha256);
        }

        public void Dispose() => _http.Dispose();
    }
}
