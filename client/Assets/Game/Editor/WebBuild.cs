using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Pantheon.Client.EditorTools
{
    /// <summary>
    /// The browser version (docs/16-browser.md):
    ///   Unity.exe -batchmode -quit -projectPath client -buildTarget WebGL -executeMethod Pantheon.Client.EditorTools.WebBuild.Build
    /// After Unity's own build the game's files are made ready for State/Files.cs: the small ones go into start.pack, and the
    /// units' models stay files of their own, with half as many frames. Sounds become AAC, for which ffmpeg must be on the PATH.
    /// </summary>
    public static class WebBuild
    {
        private const string Out = "Builds/Web";

        [MenuItem("Pantheon/Build Web")]
        public static void Build()
        {
            ProjectSetup.Run();
            PlayerSettings.WebGL.template = "PROJECT:Gielinor";
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
            PlayerSettings.WebGL.decompressionFallback = true; // works on any web host, without special headers
            PlayerSettings.WebGL.nameFilesAsHashes = true;     // a new version is never mixed with an old one from a cache
            PlayerSettings.WebGL.dataCaching = true;
            PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
            PlayerSettings.WebGL.powerPreference = WebGLPowerPreference.HighPerformance;
            PlayerSettings.WebGL.initialMemorySize = 128;
            PlayerSettings.SetManagedStrippingLevel(UnityEditor.Build.NamedBuildTarget.WebGL, ManagedStrippingLevel.Medium);
            PlayerSettings.SetIl2CppCodeGeneration(UnityEditor.Build.NamedBuildTarget.WebGL, UnityEditor.Build.Il2CppCodeGeneration.OptimizeSize);
            if (Directory.Exists(Out)) Directory.Delete(Out, true);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                locationPathName = Out,
                target = BuildTarget.WebGL,
                options = BuildOptions.None,
            });
            Debug.Log($"[web] Build {report.summary.result}: {report.summary.totalErrors} errors");
            if (report.summary.result == BuildResult.Succeeded) Files(Out + "/StreamingAssets");
            else if (Application.isBatchMode) EditorApplication.Exit(1);
        }

        private static void Files(string root)
        {
            Sounds(root);
            string Name(string f) => Path.GetRelativePath(root, f).Replace('\\', '/');
            var all = Directory.GetFiles(root, "*", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal).ToList();
            System.Threading.Tasks.Parallel.ForEach(all.Where(f => f.EndsWith(".gnpc")), f => File.WriteAllBytes(f, Zip(Thin(File.ReadAllBytes(f)))));
            System.Threading.Tasks.Parallel.ForEach(all.Where(f => f.EndsWith(".gtex")), f => File.WriteAllBytes(f, Zip(File.ReadAllBytes(f))));
            bool Late(string f) => f.EndsWith(".m4a") || Path.GetFileName(f).StartsWith("model.unit.");
            var small = all.Where(f => !Late(f)).ToList();
            var late = all.Where(Late).ToList();
            using (var w = new BinaryWriter(File.Create(root + "/start.pack"), Encoding.UTF8))
            {
                w.Write(small.Count);
                foreach (var f in small)
                {
                    var bytes = File.ReadAllBytes(f);
                    w.Write(Name(f));
                    w.Write(bytes.Length);
                    w.Write(bytes);
                }
                w.Write(late.Count);
                foreach (var f in late) w.Write(Name(f));
            }
            foreach (var f in small) File.Delete(f);
            Debug.Log($"[web] start.pack {new FileInfo(root + "/start.pack").Length >> 10} KB, {late.Count} more files with {late.Sum(f => new FileInfo(f).Length) >> 20} MB");
        }

        private static void Sounds(string root)
        {
            int failed = 0;
            System.Threading.Tasks.Parallel.ForEach(Directory.GetFiles(root, "*.ogg", SearchOption.AllDirectories), f =>
            {
                bool music = Path.GetFileName(Path.GetDirectoryName(f)) == "music";
                try
                {
                    using (var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ffmpeg",
                        $"-v error -y -i \"{f}\" -vn -map_metadata -1 -c:a aac -b:a {(music ? 64 : 56)}k -movflags +faststart \"{Path.ChangeExtension(f, ".m4a")}\"") { UseShellExecute = false, CreateNoWindow = true }))
                    {
                        p.WaitForExit();
                        if (p.ExitCode != 0) System.Threading.Interlocked.Increment(ref failed);
                    }
                }
                catch (System.ComponentModel.Win32Exception) { System.Threading.Interlocked.Increment(ref failed); }
                File.Delete(f);
            });
            if (failed > 0) Debug.LogError($"[web] {failed} sounds are missing: is ffmpeg installed?");
        }

        private static byte[] Zip(byte[] bytes)
        {
            if (bytes.Length > 2 && bytes[0] == 0x1f && bytes[1] == 0x8b) return bytes;
            using (var to = new MemoryStream())
            {
                using (var zip = new GZipStream(to, System.IO.Compression.CompressionLevel.Optimal)) zip.Write(bytes, 0, bytes.Length);
                return to.ToArray();
            }
        }

        /// <summary>A model (GSNP file, see OsrsModel.Load) with every second frame of its longer clips, each shown twice as long.</summary>
        private static byte[] Thin(byte[] file)
        {
            var r = new BinaryReader(new MemoryStream(file));
            var magic = r.ReadBytes(4);
            ushort version = r.ReadUInt16(), flags = r.ReadUInt16();
            int corners = (int)r.ReadUInt32(), frames = (int)r.ReadUInt32(), anims = r.ReadUInt16();
            var look = r.ReadBytes(corners * 10);
            long at = r.BaseStream.Position, normals = at + (long)frames * corners * 6;
            r.BaseStream.Position = normals + (long)frames * corners * 3;
            var keep = new List<int>();
            var clips = new List<(byte[] name, int first, List<ushort> times)>();
            for (int a = 0; a < anims; a++)
            {
                var name = r.ReadBytes(r.ReadByte());
                int first = (int)r.ReadUInt32(), count = (int)r.ReadUInt32(), step = count >= 8 ? 2 : 1;
                var times = new List<ushort>();
                int start = keep.Count;
                for (int i = 0; i < count; i++)
                {
                    ushort t = Math.Min(r.ReadUInt16(), (ushort)60);
                    if (i % step == 0) { keep.Add(first + i); times.Add(t); }
                    else times[times.Count - 1] = (ushort)Math.Min(60, times[times.Count - 1] + t);
                }
                clips.Add((name, start, times));
            }
            if (anims == 0) return file;
            long alpha = r.BaseStream.Position;
            if (!clips.Exists(c => c.times.Count > 0 && keep[c.first] == 0)) { keep.Insert(0, 0); clips = clips.ConvertAll(c => (c.name, c.first + 1, c.times)); } // the first frame is the model's shape
            else if (keep[0] != 0) return file;
            var to = new MemoryStream();
            var w = new BinaryWriter(to);
            w.Write(magic); w.Write(version); w.Write(flags); w.Write((uint)corners); w.Write((uint)keep.Count); w.Write((ushort)anims); w.Write(look);
            foreach (var f in keep) w.Write(file, (int)(at + (long)f * corners * 6), corners * 6);
            foreach (var f in keep) w.Write(file, (int)(normals + (long)f * corners * 3), corners * 3);
            foreach (var (name, first, times) in clips)
            {
                w.Write((byte)name.Length); w.Write(name); w.Write((uint)first); w.Write((uint)times.Count);
                foreach (var t in times) w.Write(t);
            }
            if ((flags & 1) != 0) foreach (var f in keep) w.Write(file, (int)(alpha + (long)f * corners), corners);
            return to.ToArray();
        }
    }
}
