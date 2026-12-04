"""Fetch the licensed sound effects and menu music, cut them to game length and write them into MeowAudio.

Every source is CC0 1.0 (public domain), so the game may use and change it commercially without credit.
Freesound sounds come from their high-quality OGG previews, OpenGameArt tracks from the uploaded file.
Downloads are cached in Build/AudioCache. The script needs ffmpeg on PATH to decode them.

    python Tools/Audio/import_sounds.py

compose.py still renders the dungeon loop and the mixer; this script owns every clip listed in RENDERS.
"""
from pathlib import Path
import subprocess
import urllib.request
import uuid
import wave
import numpy as np

ROOT = Path(__file__).resolve().parents[2]
AUDIO = ROOT / 'Game/Assets/KittenFall/Audio/Resources/MeowAudio'
CACHE = ROOT / 'Build/AudioCache'
RATE = 44100
FREESOUND = 'https://cdn.freesound.org/previews/'

# key: (title, author, page, download)
SOURCES = {
    'steps': ('Rag Doll Footsteps', 'IENBA', 'https://freesound.org/s/826669/', FREESOUND + '826/826669_9616576-hq.ogg'),
    'limp': ('Limping and stumbling on echoey metal', 'vestibule-door', 'https://freesound.org/s/669704/',
             FREESOUND + '669/669704_14100561-hq.ogg'),
    'stinger': ('Ringer Stinger', '9voltplasma', 'https://freesound.org/s/721432/', FREESOUND + '721/721432_14554953-hq.ogg'),
    'door': ('Wooden Door breaks', 'Saladsounds', 'https://freesound.org/s/723974/', FREESOUND + '723/723974_15244025-hq.ogg'),
    'grab': ('GrabItemCloth', 'CJspellsfish', 'https://freesound.org/s/609569/', FREESOUND + '609/609569_13355471-hq.ogg'),
    'bell': ('bell8.wav', 'creeeeak', 'https://freesound.org/s/531031/', FREESOUND + '531/531031_3160531-hq.ogg'),
    'click': ('UI Click Wooden', 'Qvantor', 'https://freesound.org/s/878238/', FREESOUND + '878/878238_19512113-hq.ogg'),
    'stone': ('Impact: Small Stone 1', 'Sheyvan', 'https://freesound.org/s/568424/', FREESOUND + '568/568424_3248005-hq.ogg'),
    'breath': ('DSGNDron_Underground Eerie Breathing Ambience 8_EM', 'newlocknew', 'https://freesound.org/s/789913/',
               FREESOUND + '789/789913_5828667-hq.ogg'),
    'meaty': ('Meaty Damage Impact', 'modusmogulus', 'https://freesound.org/s/779805/', FREESOUND + '779/779805_15956618-hq.ogg'),
    'impact': ('Hit_Impact', 'gulfstreamav', 'https://freesound.org/s/842508/', FREESOUND + '842/842508_18255452-hq.ogg'),
    'creak': ('Door Creak', 'IENBA', 'https://freesound.org/s/607912/', FREESOUND + '607/607912_9616576-hq.ogg'),
    'socks': ('Walking In Socks', 'IENBA', 'https://freesound.org/s/864782/', FREESOUND + '864/864782_9616576-hq.ogg'),
    'coins': ('coins - in cloth 05', 'Anthousai', 'https://freesound.org/s/336579/', FREESOUND + '336/336579_5923045-hq.ogg'),
    'key': ('key_pickup', 'ernyall', 'https://freesound.org/s/785683/', FREESOUND + '785/785683_15125565-hq.ogg'),
    'drawer': ('drawer wood old open close fast awkward sticky catch', 'kyles', 'https://freesound.org/s/452615/',
               FREESOUND + '452/452615_612689-hq.ogg'),
    'book': ('Drag_Book_Wood_3N', 'SholeColtis', 'https://freesound.org/s/683413/', FREESOUND + '683/683413_14670263-hq.ogg'),
    'fabric': ('Fabric_Foley_2', 'Mediasaur', 'https://freesound.org/s/789039/', FREESOUND + '789/789039_10164671-hq.ogg'),
    'hanger': ('Whoosh - Plastic Hanger 2 (middle clip) 9', 'Sadiquecat', 'https://freesound.org/s/802490/',
               FREESOUND + '802/802490_5287430-hq.ogg'),
    'glass': ('UI Hover Glass Ping', 'Qvantor', 'https://freesound.org/s/878247/', FREESOUND + '878/878247_19512113-hq.ogg'),
    'wood': ('Wood impact 1.wav', 'deleted_user_2104797', 'https://freesound.org/s/325267/',
             FREESOUND + '325/325267_2104797-hq.ogg'),
    'moonlit': ('Moonlit Clouds', 'Tsorthan Grove', 'https://opengameart.org/content/moonlit-clouds',
                'https://opengameart.org/sites/default/files/moonlit_clouds.wav'),
}


def fetch(key):
    url = SOURCES[key][3]
    dest = CACHE / url.rsplit('/', 1)[1]
    if not dest.exists():
        CACHE.mkdir(parents=True, exist_ok=True)
        request = urllib.request.Request(url, headers={'User-Agent': 'MeowDeep-audio-import'})
        with urllib.request.urlopen(request, timeout=60) as response:
            dest.write_bytes(response.read())
    return dest


def load(key, channels):
    raw = subprocess.run(['ffmpeg', '-v', 'error', '-i', str(fetch(key)), '-f', 'f32le', '-ac', str(channels),
                          '-ar', str(RATE), '-'], capture_output=True, check=True).stdout
    return np.frombuffer(raw, '<f4').reshape(-1, channels).astype(np.float64)


def cut(x, start, end):
    return x[int(start * RATE):int(end * RATE)].copy()


def hit(x, near, length, window=.08, pre=.012):
    # Starts a clip just before the transient closest to `near`, so every step begins on its attack.
    lo, hi = int((near - window) * RATE), int((near + window) * RATE)
    level = np.abs(x[lo:hi]).max(1)
    first = lo + int(np.argmax(level > .25 * level.max()))
    start = max(0, first - int(pre * RATE))
    return x[start:start + int(length * RATE)].copy()


def fade(x, fade_in=.004, fade_out=.04):
    x = x.copy()
    n_in, n_out = min(len(x), int(fade_in * RATE)), min(len(x), int(fade_out * RATE))
    if n_in:
        x[:n_in] *= np.linspace(0, 1, n_in)[:, None]
    if n_out:
        x[-n_out:] *= (np.linspace(1, 0, n_out) ** 2)[:, None]
    return x


def peak(x, db):
    return x * (10 ** (db / 20) / np.abs(x).max())


def loudness(x, rms_db, peak_db=-1.0):
    # Matches the level of the procedural clip it replaces without letting a transient clip.
    gain = 10 ** (rms_db / 20) / np.sqrt((x ** 2).mean())
    return x * min(gain, 10 ** (peak_db / 20) / np.abs(x).max())


def pitch(x, ratio):
    # Plays the clip faster by `ratio`, which raises it the same way a tape would.
    src = np.arange(0, len(x) - 1, ratio)
    return np.stack([np.interp(src, np.arange(len(x)), x[:, c]) for c in range(x.shape[1])], 1)


def loop(x, cross):
    # Folds the last `cross` seconds over the start with an equal-power fade, so the clip repeats without a seam.
    n = int(cross * RATE)
    t = np.linspace(0, np.pi / 2, n)[:, None]
    body = x[:-n].copy()
    body[:n] = x[:n] * np.sin(t) + x[-n:] * np.cos(t)
    return body


def pad(x, seconds):
    return np.concatenate([x, np.zeros((int(seconds * RATE), x.shape[1]))])


def steps():
    x = load('steps', 1)
    # The first five seconds hold louder scuffs; the soft steps after them suit the cats.
    return [peak(fade(hit(x, t, .36), fade_out=.12), -5.5) for t in (6.02, 7.00, 8.48)]


def enemy_steps():
    x = load('limp', 1)
    return [peak(fade(hit(x, t, .55), fade_out=.16), -5.5) for t in (1.34, 2.96, 12.60)]


def music():
    x = load('moonlit', 2)
    # The track ends on its own fade-out, so it repeats from the top after a short rest instead of a crossfade.
    end = 74.4
    return loudness(fade(cut(x, 0, end), .02, 1.0), -24.0)


def sneak_steps():
    x = load('socks', 1)
    # Soft sock steps for a crouching cat, quieter than the walk.
    return [peak(fade(hit(x, t, .32), fade_out=.12), -12.0) for t in (1.22, 3.04, 4.70)]


def creak():
    # The steady middle of the first creak, folded into a loop; the door sets its volume and pitch by its speed.
    return loudness(loop(cut(load('creak', 1), .8, 2.65), .35), -20.0, -6.0)


def scrape():
    # The steady middle of a book pushed across wood, folded into a short loop; a dragged prop sets its level.
    return loudness(loop(cut(load('book', 1), .28, .78), .12), -20.0, -6.0)


def ui_click():
    return peak(fade(load('click', 1), .002, .03), -8.0)


RENDERS = {
    'sfx/step-stone-01': lambda: steps()[0],
    'sfx/step-stone-02': lambda: steps()[1],
    'sfx/step-stone-03': lambda: steps()[2],
    'sfx/enemy-step-01': lambda: enemy_steps()[0],
    'sfx/enemy-step-02': lambda: enemy_steps()[1],
    'sfx/enemy-step-03': lambda: enemy_steps()[2],
    'sfx/enemy-alert': lambda: loudness(fade(cut(load('stinger', 1), 0, 3.2), .004, .9), -21.0),
    'sfx/door-break': lambda: peak(fade(load('door', 1), .002, .12), -1.0),
    'sfx/ingredient-pickup': lambda: peak(fade(load('grab', 1), .003, .08), -5.0),
    # The bell rings every 1.1 s while carried, so one ring must fade before the next.
    'sfx/relic-bell': lambda: peak(fade(hit(load('bell', 1), .14, .95), fade_out=.35), -9.0),
    'sfx/item-thud': lambda: peak(pad(fade(load('stone', 1), .001, .02), .1), -5.5),
    'sfx/sneak-step-01': lambda: sneak_steps()[0],
    'sfx/sneak-step-02': lambda: sneak_steps()[1],
    'sfx/sneak-step-03': lambda: sneak_steps()[2],
    'sfx/cat-hurt': lambda: peak(fade(load('meaty', 1), .002, .1), -7.0),
    'sfx/enemy-hit': lambda: peak(fade(cut(load('impact', 1), .01, .55), .002, .12), -7.0),
    'sfx/door-creak': creak,
    # Only the first pull of the drawer, before it is shut and opened again.
    'sfx/chest-open': lambda: peak(fade(cut(load('drawer', 1), 0, .5), .004, .1), -8.0),
    'sfx/key-found': lambda: peak(fade(cut(load('key', 1), .14, .7), .004, .12), -9.0),
    'sfx/prop-drag': scrape,
    'sfx/item-equip': lambda: peak(fade(cut(load('fabric', 1), .02, .48), .003, .08), -10.0),
    'sfx/paw-reach': lambda: peak(fade(cut(load('hanger', 1), 0, .4), .002, .1), -12.0),
    'sfx/prop-fall': lambda: peak(fade(hit(load('wood', 1), .49, .55), .001, .15), -10.0),
    'ui/ui-trail': lambda: peak(fade(cut(load('glass', 1), 0, .36), .001, .1), -13.0),
    'ui/ui-purchase': lambda: peak(fade(load('coins', 1), .002, .08), -10.0),
    'ui/ui-click': ui_click,
    'ui/ui-hover': lambda: peak(fade(pitch(ui_click(), 1.26), .002, .03), -14.0),
    'ambience/room-tone': lambda: loudness(loop(cut(load('breath', 2), .8, 21.2), 2.5), -21.7, -6.0),
    'music/menu-loop': music,
}

META = """fileFormatVersion: 2
guid: {guid}
AudioImporter:
  externalObjects: {{}}
  serializedVersion: 8
  defaultSettings:
    serializedVersion: 2
    loadType: 0
    sampleRateSetting: 0
    sampleRateOverride: 44100
    compressionFormat: 1
    quality: 1
    conversionMode: 0
    preloadAudioData: 0
  platformSettingOverrides: {{}}
  forceToMono: 0
  normalize: {normalize}
  loadInBackground: 0
  ambisonic: 0
  3D: 1
  userData:
  assetBundleName:
  assetBundleVariant:
"""


def write(name, samples):
    dest = AUDIO / (name + '.wav')
    dest.parent.mkdir(parents=True, exist_ok=True)
    pcm = np.round(np.clip(samples, -1, 1) * 32767).astype('<i2')
    with wave.open(str(dest), 'wb') as stream:
        stream.setparams((samples.shape[1], 2, RATE, 0, 'NONE', 'not compressed'))
        stream.writeframes(pcm.tobytes())
    meta = dest.with_name(dest.name + '.meta')
    # Effects keep the level rendered here. Unity's import normalisation would raise every one of them to full scale,
    # so a soft sneak step would sound as loud as a breaking door. The music keeps it, like the dungeon loop.
    normalize = 0 if name.startswith(('sfx/', 'ui/')) else 1
    if not meta.exists():
        # A stable GUID keeps references intact when the clip is rendered again on another machine.
        meta.write_text(META.format(guid=uuid.uuid5(uuid.NAMESPACE_URL, 'meowdeep.audio.' + name).hex,
                                    normalize=normalize), encoding='utf-8', newline='\n')
    else:
        text = meta.read_text(encoding='utf-8')
        fixed = text.replace(f'  normalize: {1 - normalize}\n', f'  normalize: {normalize}\n')
        if fixed != text:
            meta.write_text(fixed, encoding='utf-8', newline='\n')
    print(f'{name}: {len(samples) / RATE:.2f} s, {samples.shape[1]} ch')


if __name__ == '__main__':
    for name, render in RENDERS.items():
        write(name, render())
