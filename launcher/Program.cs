using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Gods of Gielinor")]
[assembly: AssemblyProduct("Gods of Gielinor")]
[assembly: AssemblyDescription("Installs, updates and starts Gods of Gielinor")]

namespace Gielinor.Launcher
{
    /// <summary>
    /// The one program players download (docs/15-multiplayer.md). Run from anywhere it installs itself and the game for this
    /// Windows user, without administrator rights. Run from its installed place it updates the game and starts it.
    /// Arguments: --install DIR and --quiet (no questions), --repair (check every file), --uninstall, --no-start.
    /// </summary>
    internal static class Program
    {
        [DllImport("kernel32.dll")] private static extern bool SetDefaultDllDirectories(uint flags);

        [STAThread]
        private static int Main(string[] args)
        {
            SetDefaultDllDirectories(0x800); // system DLLs from System32 only: a setup file runs from the downloads folder
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string Arg(string name) { int i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
            bool Has(string name) => args.Contains(name);

            string me = Assembly.GetExecutingAssembly().Location, here = Path.GetDirectoryName(me);
            if (Arg("--uninstall-from") is string gone) return Setup.Remove(gone, Has("--quiet"));
            bool installed = File.Exists(Path.Combine(here, Setup.Marker));
            if (installed && Has("--uninstall")) return Setup.StartRemoving(here, Has("--quiet"));

            // One at a time: a second click on the icon just waits for nothing.
            using (var one = new Mutex(true, "GodsOfGielinorLauncher", out bool first))
            {
                if (!first && !one.WaitOne(Has("--updated") ? 10000 : 0)) return 0;
                if (installed) Setup.CleanUp(me);
                var w = new Window(installed ? here : Arg("--install"), me, installed)
                {
                    Quiet = Has("--quiet"), Repair = Has("--repair"), Updated = Has("--updated"), StartsGame = !Has("--no-start"),
                };
                Application.Run(w);
                return w.Result;
            }
        }
    }

    /// <summary>What is fixed when the launcher is built: tools/release/release.ps1 writes the real values.</summary>
    internal static partial class Built
    {
        private static string Of(string name) => typeof(Built).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().First(a => a.Key == name).Value;

        /// <summary>The folder with latest.json. For tests another one can be given; it still has to be signed with the same key.</summary>
        public static string Url => Environment.GetEnvironmentVariable("GIELINOR_UPDATE_URL") ?? Of("UpdateUrl");
        public static string Key => Of("ReleaseKey");
    }
}
