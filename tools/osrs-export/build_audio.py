"""OSRS music, jingles and sound effects -> .ogg for the client, all equally loud. Usage: build_audio.py EXPORTER CACHE OUT
The exporter must have full-tracks.patch (README.md). Needs ffmpeg and numpy. Ids are in audio.json."""
import json, subprocess, sys, tempfile, wave
from pathlib import Path
import numpy as np

RATE = 22050
MUSIC_DB, JINGLE_DB, SOUND_DB = -21, -19, -19  # loudness of the loud parts, before the game's own volumes
LONGEST = 2.5  # seconds of a sound effect; the rest fades out


def run(*args):
    subprocess.run([str(a) for a in args], check=True, stdout=subprocess.DEVNULL)


def read(path):
    with wave.open(str(path)) as w:
        pcm = np.frombuffer(w.readframes(w.getnframes()), np.int16 if w.getsampwidth() == 2 else np.uint8).astype(np.float64)
        pcm = pcm / 32768 if w.getsampwidth() == 2 else (pcm - 128) / 128
        return pcm.reshape(-1, w.getnchannels()), w.getframerate()


def loudness(x, rate):
    """Level of the louder half of 50 ms pieces, so silence and fades don't count."""
    n = max(1, rate // 20)
    parts = [np.mean(x[i:i + n] ** 2) for i in range(0, max(1, len(x) - n + 1), n)]
    parts = sorted(parts)[len(parts) // 2:]
    return np.sqrt(np.mean(parts)) + 1e-9


def write(x, rate, db, out, quality):
    x = x * min(10 ** (db / 20) / loudness(x, rate), 0.9 / (np.abs(x).max() + 1e-9))
    with tempfile.TemporaryDirectory() as t:
        f = Path(t) / 'a.wav'
        with wave.open(str(f), 'wb') as w:
            w.setnchannels(x.shape[1]); w.setsampwidth(2); w.setframerate(rate)
            w.writeframes((x * 32767).astype(np.int16).tobytes())
        run('ffmpeg', '-v', 'error', '-y', '-i', f, '-c:a', 'libvorbis', '-q:a', quality, out)


def main(exporter, cache, out):
    ids = json.loads((Path(__file__).parent / 'audio.json').read_text('utf-8'))
    out = Path(out)
    for d in ('music', 'sound'):
        (out / d).mkdir(parents=True, exist_ok=True)
        for old in (out / d).glob('*.ogg'):
            old.unlink()
    with tempfile.TemporaryDirectory() as t:
        t = Path(t)
        playlists = {}
        for place, tracks in ids['music'].items():
            playlists[place] = []
            for track in tracks:
                key, _, label = track.partition(' ') if track.startswith('#') else (track, '', track)
                name = label.replace(' ', '_')
                playlists[place].append(name)
                if (out / 'music' / f'{name}.ogg').exists():
                    continue
                run(exporter, 'music', '--cache', cache, '--filter', key, '--dump', '--out', t)
                x, rate = read(t / (key.lstrip('#').replace(' ', '_') + '.wav'))
                loud = np.nonzero(np.abs(x).max(axis=1) > 0.003)[0]
                write(x[loud[0]:loud[-1] + 1], rate, MUSIC_DB, out / 'music' / f'{name}.ogg', 3)
        for name, n in ids['jingles'].items():
            run(exporter, 'jingles', '--cache', cache, '--from', n, '--to', n, '--dump', '--out', t)
            x, rate = read(t / f'jingle_{n}.wav')
            write(x, rate, JINGLE_DB, out / 'sound' / f'jingle_{name}.ogg', 4)
        for name, n in ids['sounds'].items():
            run(exporter, 'sounds', '--cache', cache, '--from', n, '--to', n, '--dump', '--out', t)
            x, rate = read(t / f'{n}.wav')
            loud = np.nonzero(np.abs(x).max(axis=1) > 0.02)[0]
            if len(loud) == 0:
                sys.exit(f'{name} ({n}) is silent')
            x = x[loud[0]:loud[-1] + 1][:int(LONGEST * rate)].copy()
            fade = min(len(x), int(0.04 * rate if len(x) < LONGEST * rate - 1 else 0.6 * rate))
            x[-fade:] *= np.linspace(1, 0, fade)[:, None]
            write(x, rate, SOUND_DB, out / 'sound' / f'{name}.ogg', 4)
    lines = [f'{place}={",".join(names)}' for place, names in playlists.items()]
    lines += ['sounds=' + ','.join(sorted(p.stem for p in (out / 'sound').glob('*.ogg')))]
    (out / 'audio.txt').write_text('\n'.join(lines) + '\n', 'utf-8')
    print(f'{len(list((out / "music").glob("*.ogg")))} tracks, {len(list((out / "sound").glob("*.ogg")))} sounds')


main(*sys.argv[1:])
