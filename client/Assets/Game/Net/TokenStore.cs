using System;
using System.IO;
using System.Text;

namespace Pantheon.Client.Net
{
    /// <summary>Where the account's refresh token is kept. Whoever has it has the account, and a guest account can't be
    /// recovered without it. Implementations throw IOException or UnauthorizedAccessException if they can't write.</summary>
    public interface ITokenStore
    {
        /// <summary>The saved token, or null.</summary>
        string Load();
        /// <param name="token">Null forgets it.</param>
        void Save(string token);
    }

    /// <summary>One small file per platform, so trying out another server doesn't replace the account.</summary>
    public sealed class FileTokenStore : ITokenStore
    {
        private readonly string _path;

        public FileTokenStore(string directory, string platformUrl)
        {
            var uri = new Uri(platformUrl);
            var name = new StringBuilder();
            foreach (char c in uri.Host + "_" + uri.Port) name.Append(char.IsLetterOrDigit(c) || c == '.' || c == '-' ? c : '_');
            _path = Path.Combine(directory, name + ".token");
        }

        public string Load()
        {
            try
            {
                var text = File.Exists(_path) ? File.ReadAllText(_path).Trim() : "";
                return text.Length > 0 ? text : null;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        public void Save(string token)
        {
            if (token == null)
            {
                foreach (var end in new[] { "", ".old", ".tmp" }) File.Delete(_path + end);
#if UNITY_WEBGL && !UNITY_EDITOR
                State.Files.Saved();
#endif
                return;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(_path));
#if UNITY_WEBGL && !UNITY_EDITOR
            State.Files.Save(_path, token);
            return;
#else
            // Write beside it first, so a crash can't leave half a file. The replaced one stays as .old.
            File.WriteAllText(_path + ".tmp", token);
            if (File.Exists(_path)) File.Replace(_path + ".tmp", _path, _path + ".old");
            else File.Move(_path + ".tmp", _path);
#endif
        }
    }

    /// <summary>Forgets everything when the game closes (tests, automatic play).</summary>
    public sealed class MemoryTokenStore : ITokenStore
    {
        private string _token;
        public MemoryTokenStore(string token = null) { _token = token; }
        public string Load() => _token;
        public void Save(string token) => _token = token;
    }
}
