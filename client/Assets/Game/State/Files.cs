using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace Pantheon.Client.State
{
    /// <summary>
    /// The files that come with the game, and the saved ones. On a PC they are just files. In a browser the small ones (data, pictures,
    /// objects of the boards: start.pack, made by ProjectSetup.BuildWeb) are fetched before the game starts and lie in a folder in
    /// memory, so that the rest of the code doesn't notice; a unit's model is fetched when it is first needed.
    /// </summary>
    public static class Files
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern int GacFetch(string url);
        [DllImport("__Internal")] private static extern void GacTake(byte[] to);
        [DllImport("__Internal")] private static extern void GacPrefetch(string baseUrl, string names, string query);
        [DllImport("__Internal")] private static extern void GacSync();

        private static readonly HashSet<string> Later = new HashSet<string>();
        private static string _query = "";

        /// <summary>The folder with data/ and osrs/.</summary>
        public const string Root = "/game";

        /// <summary>The address of a file that the browser itself loads (sound).</summary>
        public static string Url(string path) => Application.streamingAssetsPath + path.Substring(Root.Length) + _query;

        public static bool Exists(string path) => File.Exists(path) || Later.Contains(path);

        public static byte[] Bytes(string path)
        {
            if (File.Exists(path)) return File.ReadAllBytes(path);
            int n = GacFetch(Url(path));
            if (n < 0) throw new IOException("not loaded: " + path);
            var bytes = new byte[n];
            if (n > 0) GacTake(bytes);
            return bytes;
        }

        /// <param name="failed">Told when the player has to try again.</param>
        public static IEnumerator Prepare(Action ready, Action<string> failed)
        {
            _query = "?v=" + Application.version + "-" + Application.buildGUID;
            using (var get = UnityWebRequest.Get(Application.streamingAssetsPath + "/start.pack" + _query))
            {
                yield return get.SendWebRequest();
                if (get.result != UnityWebRequest.Result.Success) { failed(get.error); yield break; }
                using (var r = new BinaryReader(new MemoryStream(get.downloadHandler.data), Encoding.UTF8))
                {
                    for (int i = r.ReadInt32(); i > 0; i--)
                    {
                        var path = Root + "/" + r.ReadString();
                        Directory.CreateDirectory(Path.GetDirectoryName(path));
                        File.WriteAllBytes(path, r.ReadBytes(r.ReadInt32()));
                    }
                    for (int i = r.ReadInt32(); i > 0; i--) Later.Add(Root + "/" + r.ReadString());
                }
            }
            ready();
        }

        /// <summary>Brings files into the browser's cache while nothing else is going on.</summary>
        public static void Prefetch(IEnumerable<string> paths)
        {
            var names = new StringBuilder();
            foreach (var p in paths) if (Later.Contains(p)) names.Append(names.Length > 0 ? "\n" : "").Append(p.Substring(Root.Length));
            if (names.Length > 0) GacPrefetch(Application.streamingAssetsPath, names.ToString(), _query);
        }

        public static void Save(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text);
            GacSync();
        }

        public static void Saved() => GacSync();
#else
        public static string Root => Application.streamingAssetsPath;
        public static string Url(string path) => new Uri(Path.GetFullPath(path)).AbsoluteUri;
        public static bool Exists(string path) => File.Exists(path);
        public static byte[] Bytes(string path) => File.ReadAllBytes(path);
        public static void Prefetch(IEnumerable<string> paths) { }

        /// <summary>Writes beside the file first, so a crash can't leave half of it.</summary>
        public static void Save(string path, string text)
        {
            File.WriteAllText(path + ".tmp", text);
            if (File.Exists(path)) File.Replace(path + ".tmp", path, null);
            else File.Move(path + ".tmp", path);
        }
#endif
    }
}
