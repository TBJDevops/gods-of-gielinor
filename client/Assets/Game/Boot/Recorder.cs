using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using Unity.Collections;
using UnityEngine;

namespace Pantheon.Client
{
    /// <summary>
    /// For -autoplay-video: films the game with its sound, 60 pictures a second, however long a picture takes to save.
    /// The pictures go to ffmpeg (game.mp4), the sound as it is mixed to audio.f32 (48 kHz float stereo), and what happens
    /// when to marks.txt ("frame text"), so that tools/press/gameplay.py can cut the video from it.
    /// </summary>
    public sealed class Recorder : MonoBehaviour
    {
        public const int Rate = 60;
        public static Recorder Now { get; private set; }

        private Process _ffmpeg;
        private Stream _pictures;
        private FileStream _sound;
        private StreamWriter _marks, _sounds;
        private bool _stop, _done, _dry;
        private int _frames;

        public int Frames => _frames;
        public bool Done => _done;

        /// <param name="dry">Keep the timing and the marks, save no pictures or sound: a fast rehearsal of the same game.</param>
        public static Recorder Begin(GameObject on, string folder, bool dry = false)
        {
            Directory.CreateDirectory(folder);
            var r = on.AddComponent<Recorder>();
            Now = r;
            r._dry = dry;
            r._marks = new StreamWriter(Path.Combine(folder, "marks.txt")) { AutoFlush = true };
            r._sound = File.Create(Path.Combine(folder, "audio.f32"));
            r._sounds = new StreamWriter(Path.Combine(folder, "sounds.txt")) { AutoFlush = true };
            Audio.Sound.Tap = line => r._sounds?.WriteLine($"{r._frames} {line}");
            r.StartCoroutine(r.Film(folder));
            return r;
        }

        public void Mark(string text)
        {
            _marks?.WriteLine($"{_frames} {text}");
            UnityEngine.Debug.Log($"[video] {_frames} {text}");
        }

        public IEnumerator End()
        {
            _stop = true;
            while (!_done) yield return null;
        }

        private IEnumerator Film(string folder)
        {
            var end = new WaitForEndOfFrame();
            Time.captureFramerate = Rate;
            if (_dry)
            {
                double was = Time.realtimeSinceStartupAsDouble;
                while (!_stop)
                {
                    yield return end;
                    _frames++;
                    double at = Time.realtimeSinceStartupAsDouble;
                    Net.LocalClock.Held += at - was - 1.0 / Rate; // here the game runs faster than the clock
                    was = at;
                }
                Time.captureFramerate = 0;
                Mark("end");
                _sound.Close();
                _marks.Close();
                _sounds.Close();
                Audio.Sound.Tap = null;
                _done = true;
                yield break;
            }
            AudioRenderer.Start();
            yield return end;
            int w = Screen.width, h = Screen.height;
            var first = ScreenCapture.CaptureScreenshotAsTexture();
            string format = first.format == TextureFormat.RGBA32 ? "rgba" : first.format == TextureFormat.ARGB32 ? "argb" : first.format == TextureFormat.BGRA32 ? "bgra" : "rgb24";
            w = first.width; h = first.height;
            Destroy(first);
            Mark($"size {w}x{h} {format} sound {AudioSettings.outputSampleRate} {AudioSettings.speakerMode}");
            _ffmpeg = Process.Start(new ProcessStartInfo
            {
                FileName = "ffmpeg",
                Arguments = $"-y -v error -f rawvideo -pix_fmt {format} -s {w}x{h} -r {Rate} -i - -vf vflip -c:v libx264 -preset fast -crf 14 -pix_fmt yuv420p \"{Path.Combine(folder, "game.mp4")}\"",
                UseShellExecute = false,
                RedirectStandardInput = true,
                CreateNoWindow = true,
            });
            _pictures = _ffmpeg.StandardInput.BaseStream;
            double last = Time.realtimeSinceStartupAsDouble;
            while (!_stop)
            {
                yield return end;
                var shot = ScreenCapture.CaptureScreenshotAsTexture();
                if (shot.width == w && shot.height == h)
                {
                    var bytes = shot.GetRawTextureData();
                    _pictures.Write(bytes, 0, bytes.Length);
                    _frames++;
                }
                Destroy(shot);
                int n = AudioRenderer.GetSampleCountForCaptureFrame();
                if (n > 0)
                {
                    int channels = AudioSettings.speakerMode == AudioSpeakerMode.Mono ? 1 : 2;
                    using (var buffer = new NativeArray<float>(n * channels, Allocator.Temp))
                    {
                        AudioRenderer.Render(buffer);
                        var raw = buffer.Reinterpret<byte>(sizeof(float)).ToArray();
                        _sound.Write(raw, 0, raw.Length);
                    }
                }
                // The in-process server keeps the game's time, not the clock's.
                double now = Time.realtimeSinceStartupAsDouble;
                Net.LocalClock.Held += Math.Max(0, now - last - 1.0 / Rate);
                last = now;
            }
            AudioRenderer.Stop();
            Time.captureFramerate = 0;
            Mark("end");
            _pictures.Close();
            _ffmpeg.WaitForExit(120000);
            _sound.Close();
            Audio.Sound.Tap = null;
            _sounds.Close();
            _sounds = null;
            _marks.Close();
            _marks = null;
            _done = true;
        }
    }
}
