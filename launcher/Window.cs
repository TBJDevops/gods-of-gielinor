using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Gielinor.Launcher
{
    /// <summary>The launcher's only window: a picture, a line of text and a bar. It asks one question, at the first install.</summary>
    internal sealed class Window : Form
    {
        private static readonly Color Orange = Color.FromArgb(0xff, 0x98, 0x1f), Yellow = Color.FromArgb(0xff, 0xe0, 0x30), Stone = Color.FromArgb(0x3e, 0x35, 0x29), Dark = Color.FromArgb(0x1c, 0x17, 0x11);

        /// <summary>The installation; for a first install the suggested folder.</summary>
        private string _root;
        private readonly string _me;
        private readonly bool _installed;
        private readonly Image _art;
        private readonly CancellationTokenSource _stop = new CancellationTokenSource();
        private readonly Panel _choices;
        private readonly CheckBox _desktop;
        private readonly Label _folder;
        private readonly Button _go;
        private string _text = "", _small = "";
        private double _part = -1;
        private bool _busy;

        public bool Quiet, Repair, Updated, StartsGame;
        public int Result { get; private set; }

        public Window(string root, string me, bool installed)
        {
            _root = root ?? Setup.DefaultFolder;
            _me = me;
            _installed = installed;
            Text = Setup.Name;
            Icon = Icon.ExtractAssociatedIcon(me);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96, 96);
            ClientSize = new Size(760, 430);
            BackColor = Dark;
            DoubleBuffered = true;
            Font = new Font("Segoe UI", 10.5f);
            using (var s = typeof(Window).Assembly.GetManifestResourceStream("splash.png")) if (s != null) _art = new Bitmap(s);

            _choices = new Panel { BackColor = Color.Transparent, Bounds = new Rectangle(0, 330, 760, 100), Visible = false };
            _desktop = new CheckBox { Text = "Shortcut on the desktop", Checked = true, ForeColor = Color.White, AutoSize = true, Location = new Point(28, 18) };
            _folder = new Label { ForeColor = Color.Silver, AutoEllipsis = true, Bounds = new Rectangle(28, 54, 400, 24), Cursor = Cursors.Hand };
            _folder.Click += (_, __) => Choose();
            _go = Plain("Install", 560, 20, 172, 56);
            _go.Click += (_, __) => { _choices.Visible = false; Run(); };
            _choices.Controls.AddRange(new Control[] { _desktop, _folder, _go });
            Controls.Add(_choices);
            var close = Plain("✕", 720, 8, 32, 32);
            close.Font = new Font("Segoe UI", 9);
            close.Click += (_, __) => Close();
            Controls.Add(close);
            MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); } };
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool ReleaseCapture();
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);

        private static Button Plain(string text, int x, int y, int w, int h)
        {
            var b = new Button { Text = text, Bounds = new Rectangle(x, y, w, h), FlatStyle = FlatStyle.Flat, BackColor = Stone, ForeColor = Yellow, Font = new Font("Segoe UI", 13, FontStyle.Bold), Cursor = Cursors.Hand };
            b.FlatAppearance.BorderColor = Color.FromArgb(0x7a, 0x6a, 0x50);
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(0x5a, 0x4c, 0x3a);
            return b;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (_installed || Quiet) { Run(); return; }
            _choices.Visible = true;
            _folder.Text = "Into " + _root + "  (change)";
            Say("Ready to install", "About 350 MB. No administrator rights needed.");
        }

        private void Choose()
        {
            using (var d = new FolderBrowserDialog { Description = "Where should the game go? A folder \"" + Setup.Name + "\" is made there." })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                _root = Path.Combine(d.SelectedPath, Setup.Name);
                _folder.Text = "Into " + _root + "  (change)";
            }
        }

        // ---------------- work ----------------

        private async void Run()
        {
            _busy = true;
            StreamWriter log = null;
            try
            {
                string mine = _me;
                bool fresh = !_installed;
                if (fresh) mine = Setup.Place(_root, _me);
                log = new StreamWriter(Path.Combine(_root, "launcher.log"), false) { AutoFlush = true };
                var lines = log;
                void Log(string line) { lock (lines) lines.WriteLine(DateTime.Now.ToString("HH:mm:ss ") + line); }
                Log("launcher started, updates from " + Built.Url);
                using (var up = new Updater(_root, Built.Url, Built.Key) { Log = Log, Doing = t => Post(() => Say(t)), Progress = (d, a) => Post(() => Bar(d, a)) })
                {
                    // Started from the game to update it, or started twice: the files are in use until it has closed.
                    Say("Looking for updates");
                    bool free = await Task.Run(() => Setup.GameEnds(_root, 15000));
                    if (!free) Log("the game is still open");
                    Release latest = null;
                    try { latest = await Task.Run(() => up.Latest(_stop.Token)); }
                    catch (UpdateException e) when (File.Exists(Setup.Game(_root)) && up.Installed() != null)
                    {
                        Log(e.Message + " " + e.InnerException?.Message); // play what is there
                    }
                    if (!free && latest != null)
                    {
                        // Never start an old version without a word: the player would think there is no update.
                        if (Repair || !(up.Installed() is Release have) || have.Build < latest.Build)
                            throw new UpdateException("Version " + latest.Version + " is ready, but the game is still open. Close it and try again.");
                        latest = null;
                    }
                    if (latest != null)
                    {
                        if (!Updated)
                        {
                            var next = await Task.Run(() => up.NewLauncher(latest, mine, _stop.Token));
                            if (next != null)
                            {
                                Log("a new launcher");
                                Setup.Replace(mine, next);
                                if (!fresh)
                                {
                                    Process.Start(new ProcessStartInfo(mine, "--updated" + (StartsGame ? "" : " --no-start") + (Quiet ? " --quiet" : "")) { UseShellExecute = false, WorkingDirectory = _root });
                                    Close();
                                    return;
                                }
                            }
                        }
                        await Task.Run(() => up.Install(latest, Repair, _stop.Token));
                        if (fresh) Setup.Register(_root, latest.Version, latest.Files.Sum(f => f.Size), _desktop.Checked && !Quiet);
                        else Setup.Note(latest.Version);
                        Log("version " + latest.Version + " is in place");
                    }
                    if (!File.Exists(Setup.Game(_root))) throw new UpdateException("The game isn't installed completely. Connect to the internet and start again.");
                }
                _busy = false;
                if (!StartsGame) { Close(); return; }
                StartGame();
            }
            catch (OperationCanceledException) { Result = 1; _busy = false; Close(); }
            catch (Exception e)
            {
                _busy = false;
                Result = 1;
                log?.WriteLine(e);
                var words = e is UpdateException ? e.Message : e is UnauthorizedAccessException || e is IOException ? "A file couldn't be written. Is the game still open?" : "Something went wrong: " + e.Message;
                if (Quiet) { Close(); return; }
                Say("That didn't work", words);
                _part = -1;
                _desktop.Visible = _folder.Visible = false;
                _go.Text = "Try again";
                _choices.Visible = true;
            }
            finally { log?.Dispose(); }
        }

        private void StartGame()
        {
            var start = new ProcessStartInfo(Setup.Game(_root)) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(Setup.Game(_root)) };
            start.EnvironmentVariables["GIELINOR_LAUNCHER"] = Path.Combine(_root, Setup.Exe);
            Process.Start(start);
            Close();
        }

        private void Post(Action a)
        {
            try { BeginInvoke(a); } catch (InvalidOperationException) { } // the window has closed
        }

        private void Say(string text, string small = "")
        {
            _text = text;
            _small = small;
            _part = -1;
            Invalidate();
        }

        private void Bar(long done, long all)
        {
            if (all <= 0) return;
            _part = done / (double)all;
            _small = $"{done >> 20} of {Math.Max(1, all >> 20)} MB";
            Invalidate();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _stop.Cancel();
            base.OnFormClosing(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float s = ClientSize.Width / 760f;
            int low = (int)(330 * s);
            if (_art != null) g.DrawImage(_art, new Rectangle(0, 0, ClientSize.Width, low));
            else using (var f = new Font("Georgia", 34, FontStyle.Bold)) using (var b = new SolidBrush(Orange)) g.DrawString(Setup.Name, f, b, 28 * s, 120 * s);
            using (var b = new LinearGradientBrush(new Rectangle(0, (int)(200 * s), ClientSize.Width, (int)(131 * s)), Color.FromArgb(0, Dark), Dark, 90f)) g.FillRectangle(b, 0, 201 * s, ClientSize.Width, 130 * s);
            using (var b = new SolidBrush(Dark)) g.FillRectangle(b, 0, low, ClientSize.Width, ClientSize.Height - low);
            using (var f = new Font("Segoe UI", 15, FontStyle.Bold)) using (var b = new SolidBrush(Orange)) g.DrawString(_text, f, b, 24 * s, 264 * s);
            using (var f = new Font("Segoe UI", 10.5f)) using (var b = new SolidBrush(Color.White)) g.DrawString(_small, f, b, new RectangleF(26 * s, 298 * s, 700 * s, 50 * s));
            if (_busy)
            {
                var bar = new RectangleF(28 * s, 366 * s, 704 * s, 18 * s);
                using (var b = new SolidBrush(Color.Black)) g.FillRectangle(b, bar);
                if (_part > 0) using (var b = new SolidBrush(Orange)) g.FillRectangle(b, bar.X + 2, bar.Y + 2, (float)((bar.Width - 4) * _part), bar.Height - 4);
            }
            using (var p = new Pen(Color.FromArgb(0x7a, 0x6a, 0x50), 2 * s)) g.DrawRectangle(p, 1, 1, ClientSize.Width - 2, ClientSize.Height - 2);
        }
    }
}
