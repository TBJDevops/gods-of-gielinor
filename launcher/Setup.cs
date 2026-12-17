using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Gielinor.Launcher
{
    /// <summary>Everything outside the game's files: where it goes, shortcuts, the entry under Windows' installed apps, removal.</summary>
    internal static class Setup
    {
        public const string Name = "Gods of Gielinor";
        /// <summary>Marks a folder as our installation, so that removing never touches another one.</summary>
        public const string Marker = "gods-of-gielinor.install";
        public const string Exe = Name + ".exe";
        private const string Entry = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\GodsOfGielinor";

        public static string DefaultFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", Name);
        public static string Game(string root) => Path.Combine(root, "game", "GodsOfGielinor.exe");

        /// <summary>Puts the launcher in its folder. The game's files come afterwards.</summary>
        public static string Place(string root, string me)
        {
            if (Directory.Exists(root) && Directory.EnumerateFileSystemEntries(root).Any() && !File.Exists(Path.Combine(root, Marker)))
                throw new UpdateException("That folder already has other things in it. Choose an empty one.");
            Directory.CreateDirectory(root);
            File.WriteAllText(Path.Combine(root, Marker), "Made by the installer of " + Name + ". Removing the game removes this folder.");
            var to = Path.Combine(root, Exe);
            if (!string.Equals(Path.GetFullPath(to), Path.GetFullPath(me), StringComparison.OrdinalIgnoreCase)) File.Copy(me, to, true);
            return to;
        }

        private static string Link(Environment.SpecialFolder where) => Path.Combine(Environment.GetFolderPath(where), Name + ".lnk");

        public static void Register(string root, string version, long bytes, bool desktop)
        {
            Shortcut(Link(Environment.SpecialFolder.Programs), root);
            if (desktop) Shortcut(Link(Environment.SpecialFolder.DesktopDirectory), root);
            using (var k = Registry.CurrentUser.CreateSubKey(Entry))
            {
                var exe = Path.Combine(root, Exe);
                k.SetValue("DisplayName", Name);
                k.SetValue("DisplayIcon", exe);
                k.SetValue("DisplayVersion", version);
                k.SetValue("InstallLocation", root);
                k.SetValue("UninstallString", $"\"{exe}\" --uninstall");
                k.SetValue("QuietUninstallString", $"\"{exe}\" --uninstall --quiet");
                k.SetValue("EstimatedSize", (int)(bytes >> 10), RegistryValueKind.DWord);
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }
        }

        /// <summary>After an update: the version that Windows shows.</summary>
        public static void Note(string version)
        {
            using (var k = Registry.CurrentUser.OpenSubKey(Entry, true)) k?.SetValue("DisplayVersion", version);
        }

        private static void Shortcut(string at, string root)
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic link = shell.CreateShortcut(at);
            link.TargetPath = Path.Combine(root, Exe);
            link.WorkingDirectory = root;
            link.Description = "Play " + Name;
            link.Save();
        }

        // ---------------- replacing the launcher ----------------

        /// <summary>A running program can be renamed but not overwritten: the old one steps aside.</summary>
        public static void Replace(string me, string with)
        {
            var old = me + ".old";
            File.Delete(old);
            File.Move(me, old);
            try { File.Copy(with, me); }
            catch { File.Move(old, me); throw; }
        }

        public static void CleanUp(string me)
        {
            for (int i = 0; i < 20 && File.Exists(me + ".old"); i++)
            {
                try { File.Delete(me + ".old"); }
                catch (UnauthorizedAccessException) { Thread.Sleep(100); } // still running
                catch (IOException) { Thread.Sleep(100); }
            }
        }

        // ---------------- the game's process ----------------

        /// <summary>
        /// Waits until the game of this installation isn't running any more. A game that was closed but hangs while ending has no
        /// window any more and would block every update until the computer restarts: after five seconds it is ended.
        /// </summary>
        public static bool GameEnds(string root, int ms)
        {
            var game = Path.GetFullPath(Game(root));
            var clock = Stopwatch.StartNew();
            while (Running(game, endLeftovers: clock.ElapsedMilliseconds > 5000))
            {
                if (clock.ElapsedMilliseconds > ms) return false;
                Thread.Sleep(200);
            }
            return true;
        }

        private static bool Running(string game, bool endLeftovers)
        {
            foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(game)))
                using (p)
                    try
                    {
                        if (!string.Equals(p.MainModule.FileName, game, StringComparison.OrdinalIgnoreCase) || p.HasExited) continue;
                        // One that has just started has no window yet either.
                        bool leftover = p.MainWindowHandle == IntPtr.Zero && DateTime.Now - p.StartTime > TimeSpan.FromMinutes(1);
                        if (!leftover || !endLeftovers) return true;
                        p.Kill();
                        if (!p.WaitForExit(3000)) return true;
                    }
                    catch (InvalidOperationException) { } // just ended
                    catch (System.ComponentModel.Win32Exception) { }
            return false;
        }

        // ---------------- removing ----------------

        /// <summary>A program can't delete itself: a copy in the temporary folder does it.</summary>
        public static int StartRemoving(string root, bool quiet)
        {
            if (!quiet && MessageBox.Show("Remove " + Name + " from this computer?\n\nYour online account and your saved games stay.", Name, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return 1;
            if (!GameEnds(root, 0)) { MessageBox.Show("Close the game first.", Name); return 1; }
            var folder = Path.Combine(Path.GetTempPath(), "gielinor-remove-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            var copy = Path.Combine(folder, "remove.exe");
            File.Copy(Application.ExecutablePath, copy);
            Process.Start(new ProcessStartInfo(copy, $"--uninstall-from \"{root}\"" + (quiet ? " --quiet" : "")) { UseShellExecute = false, WorkingDirectory = folder });
            return 0;
        }

        public static int Remove(string root, bool quiet)
        {
            if (!File.Exists(Path.Combine(root, Marker))) return 1;
            foreach (var where in new[] { Environment.SpecialFolder.Programs, Environment.SpecialFolder.DesktopDirectory }) File.Delete(Link(where));
            Registry.CurrentUser.DeleteSubKeyTree(Entry, false);
            for (int i = 0; ; i++)
            {
                try
                {
                    // The marker goes last, so that a second try still knows the folder.
                    foreach (var d in Directory.GetDirectories(root)) Directory.Delete(d, true);
                    foreach (var f in Directory.GetFiles(root)) if (Path.GetFileName(f) != Marker) File.Delete(f);
                    Directory.Delete(root, true);
                    break;
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    if (i < 25) { Thread.Sleep(200); continue; } // the launcher is just closing
                    if (!quiet) MessageBox.Show("Some files are still in use. Delete this folder by hand:\n" + root, Name);
                    return 1;
                }
            }
            if (!quiet) MessageBox.Show(Name + " has been removed.", Name);
            return 0;
        }
    }
}
