using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace Pantheon.Client.Audio
{
    /// <summary>
    /// Plays OSRS's music and sound effects (exported by tools/osrs-export/build_audio.py; silent without them).
    /// Everything is exported equally loud, so how loud a sound is in the game is decided here and nowhere else.
    /// </summary>
    public sealed class Sound : MonoBehaviour
    {
        private const float MusicLevel = 1f, JingleLevel = 1.2f, FightLevel = 0.7f, PlayLevel = 1.6f;
        private const float Fade = 1.6f;    // seconds for one track to make way for the next
        private const int FightVoices = 7;  // sounds of a fight at the same time; more are left out
        private const float FightGap = 0.14f; // seconds before the same sound of a fight is heard again

        private static Sound _it;
        /// <summary>Told every sound that is heard (for -autoplay-video, which mixes them again from this list).</summary>
        public static Action<string> Tap;
        /// <summary>The player's choices, 0 to 1; 0.5 is how the game was tuned.</summary>
        private static float _music = 0.5f, _effects = 0.5f;

        private readonly Dictionary<string, AudioClip> _clips = new Dictionary<string, AudioClip>();
        private readonly Dictionary<string, string[]> _lists = new Dictionary<string, string[]>();
        private readonly Dictionary<string, float> _last = new Dictionary<string, float>();
        private readonly Dictionary<string, (int track, float at)> _left = new Dictionary<string, (int, float)>();
        private readonly List<AudioSource> _fight = new List<AudioSource>();
        private AudioSource _ui, _jingle, _now, _before;
        private string _dir, _place;
        private int _track, _loading;

        public static void Create(Camera ears, string directory)
        {
            if (FindFirstObjectByType<AudioListener>() == null) ears.gameObject.AddComponent<AudioListener>();
            if (AutoPilot.Requested && !AutoPilot.Films) ears.gameObject.AddComponent<LevelMeter>(); // test runs are measured, not heard (a video is heard)
            _it = new GameObject("Sound").AddComponent<Sound>();
            _it._dir = directory;
            _it.Load();
        }

        public static void SetVolumes(int music, int effects)
        {
            _music = music / 100f;
            _effects = effects / 100f;
        }

        /// <summary>A sound of the interface or of the game as a whole.</summary>
        public static void Play(string id, float volume = 1f)
        {
            if (_it == null || _effects <= 0 || !_it._clips.TryGetValue(id, out var clip) || !_it.Rested(id, 0.06f)) return;
            _it._ui.PlayOneShot(clip, Mathf.Min(1f, PlayLevel * volume * _effects));
            Tap?.Invoke($"play {id} {Mathf.Min(1f, PlayLevel * volume * _effects):0.####} 0 1");
        }

        /// <summary>A short tune; the music steps back for it. A new one replaces the one playing.</summary>
        public static void Jingle(string id)
        {
            if (_it == null || _effects <= 0 || !_it._clips.TryGetValue("jingle_" + id, out var clip)) return;
            if (AutoPilot.Requested) Debug.Log("[sound] jingle " + id);
            _it._jingle.clip = clip;
            _it._jingle.volume = Mathf.Min(1f, JingleLevel * _effects);
            _it._jingle.Play();
            Tap?.Invoke($"jingle jingle_{id} {_it._jingle.volume:0.####}");
        }

        /// <summary>Something in a fight: quiet, a little different each time, and left out when a lot is going on.</summary>
        /// <param name="x">Where on the board, for left and right.</param>
        public static void Fight(string id, float x = 0, float volume = 1f)
        {
            if (_it == null || id == null || _effects <= 0 || Effects.Juice.Quiet || !_it._clips.TryGetValue(id, out var clip)) return;
            AudioSource free = null;
            int busy = 0;
            foreach (var s in _it._fight) if (s.isPlaying) busy++; else free = s;
            if (free == null || !_it.Rested(id, FightGap)) return;
            free.clip = clip;
            free.panStereo = Mathf.Clamp(x * 0.06f, -0.35f, 0.35f);
            free.pitch = UnityEngine.Random.Range(0.94f, 1.06f);
            free.volume = FightLevel * volume * _effects * UnityEngine.Random.Range(0.8f, 1f) / Mathf.Sqrt(1 + busy * 0.6f);
            free.Play();
            Tap?.Invoke($"play {id} {free.volume:0.####} {free.panStereo:0.###} {free.pitch:0.###}");
        }

        /// <summary>The music of a place: "menu" or a board. Coming back to a place goes on where its music was left.</summary>
        public static void Music(string place)
        {
            if (_it == null || place == null || place == _it._place) return;
            if (!_it._lists.ContainsKey(place)) return; // no music of its own: keep what is playing
            if (_it._place != null) _it._left[_it._place] = (_it._track, _it._now.clip != null ? _it._now.time : 0);
            _it._place = place;
            _it.StartCoroutine(_it._left.TryGetValue(place, out var left) ? _it.Change(left.track, left.at) : _it.Change(0, 0));
        }

        private bool Rested(string id, float gap)
        {
            if (_last.TryGetValue(id, out float at) && Time.unscaledTime - at < gap) return false;
            if (AutoPilot.Requested && !_last.ContainsKey(id)) Debug.Log("[sound] first " + id);
            _last[id] = Time.unscaledTime;
            return true;
        }

        private AudioSource Source()
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 0;
            return s;
        }

        private void Load()
        {
            _ui = Source(); _jingle = Source(); _now = Source(); _before = Source();
            _now.volume = _before.volume = 0;
            for (int i = 0; i < FightVoices; i++) _fight.Add(Source());
            var index = Path.Combine(_dir, "audio.txt");
            if (!File.Exists(index)) return;
            foreach (var line in File.ReadAllLines(index))
            {
                int cut = line.IndexOf('=');
                if (cut < 0) continue;
                var names = line.Substring(cut + 1).Split(',');
                if (line.Substring(0, cut) == "sounds") foreach (var id in names) StartCoroutine(Clip("sound", id, false, c => _clips[id] = c));
                else _lists[line.Substring(0, cut)] = names;
            }
        }

        private IEnumerator Clip(string folder, string id, bool stream, Action<AudioClip> done)
        {
            // Browsers get AAC (WebBuild makes it): it is the one kind that all of them play, iPhones too.
            bool web = Application.platform == RuntimePlatform.WebGLPlayer;
            var uri = State.Files.Url(Path.Combine(_dir, folder, id + (web ? ".m4a" : ".ogg")));
            using (var get = UnityWebRequestMultimedia.GetAudioClip(uri, web ? AudioType.ACC : AudioType.OGGVORBIS))
            {
                ((DownloadHandlerAudioClip)get.downloadHandler).compressed = stream; // a track stays packed in memory
                yield return get.SendWebRequest();
                if (get.result != UnityWebRequest.Result.Success) { Debug.LogWarning("Sound " + id + ": " + get.error); yield break; }
                var clip = DownloadHandlerAudioClip.GetContent(get);
                clip.name = id;
                done(clip);
            }
        }

        private IEnumerator Change(int track, float at)
        {
            int ticket = ++_loading;
            var list = _lists[_place];
            AudioClip next = null;
            _track = track % list.Length;
            yield return Clip("music", list[_track], true, c => next = c);
            if (next == null) yield break;
            if (ticket != _loading) { Destroy(next); yield break; } // the place changed again meanwhile
            (_now, _before) = (_before, _now);
            if (_now.clip != null) Destroy(_now.clip);
            _now.clip = next;
            _now.volume = 0;
            _now.Play();
            if (at > 0 && at < next.length - 5) _now.time = at;
            Debug.Log($"[sound] music {_place}: {next.name}");
            Tap?.Invoke($"music {next.name} {(at > 0 && at < next.length - 5 ? at : 0):0.##} {MusicLevel * _music:0.###}");
        }

        private void Update()
        {
            float full = MusicLevel * _music * (_jingle.isPlaying ? 0.3f : 1f), step = Time.unscaledDeltaTime / Fade;
            _now.volume = Mathf.MoveTowards(_now.volume, full, step * MusicLevel);
            _before.volume = Mathf.MoveTowards(_before.volume, 0, step * MusicLevel);
            if (_before.volume <= 0 && _before.isPlaying) _before.Stop();
            // A track that has ended: the place's next one, or the same again.
            if (_place != null && _now.clip != null && !_now.isPlaying && Application.isFocused && _now.time <= 0.01f && !_ending) StartCoroutine(Next());
        }

        private bool _ending;

        private IEnumerator Next()
        {
            _ending = true;
            yield return new WaitForSecondsRealtime(2f);
            if (!_now.isPlaying && _place != null) yield return Change(_track + 1, 0);
            _ending = false;
        }
    }
}
