"""Render the MeowDeep score, room loop and interaction foley from their scores."""
from pathlib import Path
import uuid
import wave
import numpy as np

ROOT = Path(__file__).resolve().parents[2] / 'Game/Assets/KittenFall/Audio/Resources/MeowAudio'
RATE = 32000
RNG = np.random.default_rng(21642)


def wav(name, samples):
    dest = ROOT / (name + '.wav')
    dest.parent.mkdir(parents=True, exist_ok=True)
    signal = np.clip(samples, -1, 1)
    with wave.open(str(dest), 'wb') as stream:
        stream.setparams((1 if samples.ndim == 1 else samples.shape[1], 2, RATE, 0, 'NONE', 'not compressed'))
        stream.writeframes(np.round(signal * 32767).astype('<i2').tobytes())


def clock(seconds):
    return np.arange(round(seconds * RATE)) / RATE


def phase(frequency, t):
    return 2 * np.pi * frequency * t


def motif(midi, length, kind):
    t = clock(length)
    f = 440 * 2 ** ((midi - 69) / 12)
    attack = 0.015 if kind != 'bow' else 0.23
    env = (1 - np.exp(-t / attack)) * np.minimum(1, (length - t) / .12)
    if kind == 'tine':
        return env * (np.sin(phase(f, t)) * np.exp(-t*2.1) + .30*np.sin(phase(f*2.99, t))*np.exp(-t*5.3))
    if kind == 'bow':
        return env * (np.sin(phase(f, t)+.10*np.sin(phase(4.5, t))) + .22*np.sin(phase(2*f, t))) * np.exp(-t*.46)
    return env * np.sin(phase(f, t)+1.3*np.exp(-t*10)*np.sin(phase(2*f, t))) * np.exp(-t*2.8)


def score(name, bpm, bass, melody, dungeon):
    beat = 60 / bpm
    count = round(32*beat*RATE)
    mix = np.zeros((count, 2))
    def note(start, midi, duration, kind, pan, gain):
        y = motif(midi, duration*beat, kind) * gain
        # Wrap reverb tails and notes across the loop boundary.
        for delay, level in [(0, 1), (.18, .14), (.37, .08)]:
            idx = (round((start*beat+delay)*RATE)+np.arange(len(y)))%count
            mix[idx, 0] += y*level*np.sqrt(1-pan)
            mix[idx, 1] += y*level*np.sqrt(pan)
    for bar, root in enumerate(bass):
        start = bar*4
        note(start, root, 3.9, 'bow', .50, .14 if dungeon else .10)
        note(start+.03, root+7, 3.1, 'bow', .68, .052)
        note(start+2.5, root+12, 1.3, 'pluck', .23, .06)
        for step, offset in enumerate(melody[bar%4]):
            if offset is not None:
                note(start+.5*step, root+offset, 2.5, 'tine', .26+.42*((bar+step)%3)/2, .13 if dungeon else .21)
    wav(name, mix)


def relic_bell():
    # One small cast bell. Each vibration mode loses energy at its own rate.
    t = clock(.84)
    modes = [(628, .28, 5.5), (1531, .21, 6.1), (2198, .13, 8.8), (3277, .07, 13)]
    body = sum(gain * np.sin(phase(hz, t)) * np.exp(-decay * t) for hz, gain, decay in modes)
    tap = .12 * np.sin(phase(4110, t)) * np.exp(-145 * t)
    envelope = (1 - np.exp(-t * 1250)) * np.minimum(1, (.84 - t) / .035)
    wav('sfx/relic-bell', (body + tap) * envelope)


def foley():
    for i, low in enumerate((68, 76, 62), 1):
        t = clock(.32)
        dust = np.convolve(RNG.normal(0, 1, len(t)), np.ones(8)/8, mode='same')
        heel = np.sin(phase(low,t) + .8*(1-np.exp(-t*27))) * np.exp(-t*24)
        wav(f'sfx/step-stone-0{i}', (1-np.exp(-t*320))*(heel*.38+dust*.42*np.exp(-t*29)))
    t = clock(.9)
    wav('sfx/ingredient-pickup',.34*motif(76,.9,'tine')+.18*motif(83,.9,'tine'))
    wav('sfx/enemy-alert',.35*np.sin(phase(121,t)+phase(41,t*t))*(1-np.exp(-t*18))*np.exp(-t*4)+.12*motif(51,.9,'bow'))
    relic_bell()
    for kind, pitch, sec in [('hover',72,.16),('click',65,.23)]:
        wav('ui/ui-'+kind, .36*motif(pitch,sec,'pluck')+.09*motif(pitch+12,sec,'tine'))
    # Integer Fourier bins make the ventilation loop seamless.
    t = clock(8)
    air = sum(RNG.uniform(.002,.006)*np.sin(phase(k/8,t)+RNG.uniform(0,6.283)) for k in range(275,935,7))
    wav('ambience/room-tone', air+.10*np.sin(phase(42.5,t))+.045*np.sin(phase(85.25,t)))


def door_break():
    # A door torn off its hinges: a sharp crack, splinters that rattle away and the low knock of the heavy leaf.
    # It draws from its own generator, so the other clips render exactly as before.
    rng = np.random.default_rng(90417)
    t = clock(1.25)
    crack = rng.normal(0, 1, len(t)) * np.exp(-t * 38)
    crack = np.convolve(crack, np.array([.5, .3, .2]), mode='same')
    splinters = np.zeros(len(t))
    for start in rng.uniform(.01, .55, 26):
        i = int(start * RATE)
        n = min(len(t) - i, int(RATE * rng.uniform(.012, .04)))
        k = np.arange(n) / RATE
        splinters[i:i+n] += rng.uniform(.15, .45) * rng.normal(0, 1, n) * np.exp(-k * 140)
    knock = np.sin(phase(58, t) + 2.2 * np.exp(-t * 9) * np.sin(phase(29, t))) * np.exp(-t * 6.5)
    body = sum(g * np.sin(phase(hz, t)) * np.exp(-d * t) for hz, g, d in [(143, .35, 11), (231, .22, 15), (377, .12, 22)])
    attack = 1 - np.exp(-t * 900)
    mix = attack * (.55 * crack + .5 * splinters + .62 * knock + .5 * body)
    wav('sfx/door-break', mix * (.9 / np.abs(mix).max()))


def ritual():
    # The altar ritual of the fifth floor. Its own generator keeps the other clips exactly as before.
    rng = np.random.default_rng(55120)
    def shimmer(length, base, partials, decay):
        t = clock(length)
        tone = sum(g * np.sin(phase(base * r, t) + .2 * np.sin(phase(3.1 + i, t))) * np.exp(-t * decay * (1 + .3 * i))
                   for i, (r, g) in enumerate(partials))
        return t, tone * (1 - np.exp(-t * 60)) * np.minimum(1, (length - t) / .2)
    # The five artifacts rise: a low swell that opens into a fifth and an octave.
    t, swell = shimmer(3.2, 110, [(1, .4), (1.5, .26), (2, .2), (3, .1), (4.01, .06)], .35)
    swell *= np.minimum(1, t / 1.4)
    air = np.convolve(rng.normal(0, 1, len(t)), np.ones(40) / 40, mode='same') * .25 * np.sin(np.pi * t / 3.2)
    wake = swell + air
    wav('sfx/ritual-wake', wake * (.85 / np.abs(wake).max()))
    # A new word: two clear tines a fourth apart.
    lag = int(.07 * RATE)
    word = .32 * motif(81, 1.1, 'tine') + .2 * np.concatenate([np.zeros(lag), motif(86, 1.1, 'tine')[:-lag]])
    wav('sfx/ritual-word', word * (.8 / np.abs(word).max()))
    # A mistake: a falling, beating pair of low tones.
    t = clock(.9)
    fall = 1 - .18 * t
    miss = (np.sin(phase(98 * fall, t)) + .8 * np.sin(phase(104 * fall, t)) + .25 * np.sin(phase(196 * fall, t)))         * (1 - np.exp(-t * 80)) * np.exp(-t * 3.2)
    wav('sfx/ritual-miss', miss * (.8 / np.abs(miss).max()))
    # The last artifact appears: a rising bloom of a major chord with a bright bell on top.
    t, bloom = shimmer(3.6, 220, [(1, .3), (1.26, .24), (1.5, .24), (2, .18), (2.52, .1), (3, .08)], .55)
    bloom *= np.minimum(1, t / .5)
    done = bloom + .25 * motif(93, 3.6, 'tine') + .15 * motif(100, 3.6, 'tine')
    wav('sfx/ritual-done', done * (.9 / np.abs(done).max()))


def lift():
    # The lift that carries the squad to the next floor: the start, the ride that loops while the floor loads,
    # and the stop. Its own generator keeps the other clips exactly as before.
    rng = np.random.default_rng(31877)
    # The latch lets go with a heavy clank and the motor spins up.
    t = clock(1.4)
    latch = np.convolve(rng.normal(0, 1, len(t)) * np.exp(-t * 45), np.ones(12) / 12, mode='same')
    knock = np.sin(phase(62, t) + 1.5 * np.exp(-t * 10) * np.sin(phase(31, t))) * np.exp(-t * 7)
    spin = 55 * (.62 + .38 * np.minimum(1, t / 1.2))
    turn = 2 * np.pi * np.cumsum(spin) / RATE
    motor = (.5 * np.sin(turn) + .25 * np.sin(2 * turn) + .12 * np.sin(3 * turn)) * np.minimum(1, t / .5)
    start = (1 - np.exp(-t * 900)) * (.7 * latch + .8 * knock) + .55 * motor * np.minimum(1, (1.4 - t) / .15)
    wav('sfx/lift-start', start * (.85 / np.abs(start).max()))
    # The ride: the motor's hum, the cables and a knock at each rail joint. Every part repeats within the
    # four seconds, so the clip loops without a seam.
    t = clock(4)
    hum = (.5 * np.sin(phase(55, t)) + .25 * np.sin(phase(110, t)) + .12 * np.sin(phase(165, t))
           + .06 * np.sin(phase(220, t))) * (1 + .12 * np.sin(phase(.5, t)))
    spectrum = np.fft.rfft(rng.normal(0, 1, len(t)))
    band = np.fft.rfftfreq(len(t), 1 / RATE)
    spectrum *= np.exp(-((np.log(np.maximum(band, 1)) - np.log(900)) ** 2) / .5)
    cables = np.fft.irfft(spectrum, len(t))
    cables *= (1 + .5 * np.sin(phase(3, t))) / np.abs(cables).max()
    joints = np.zeros(len(t))
    for at in (.25, 1.25, 2.25, 3.25):
        i = int(at * RATE)
        k = clock(.3)
        joints[i:i + len(k)] += np.sin(phase(70, k) + np.exp(-k * 12) * np.sin(phase(35, k))) * np.exp(-k * 16)
    ride = .6 * hum + .16 * cables + .35 * joints
    wav('sfx/lift-ride', ride * (.7 / np.abs(ride).max()))
    # The stop: the brake grinds down, the car settles with a thud and a bell rings once.
    t = clock(2.2)
    grind = np.convolve(rng.normal(0, 1, len(t)), np.ones(6) / 6, mode='same')
    grind *= np.sin(phase(380, t) * (1 - .25 * t)) * np.exp(-t * 4) * np.minimum(1, t / .05)
    lag = int(.45 * RATE)
    thud = np.zeros(len(t))
    k = clock(1)
    thud[lag:lag + len(k)] = (np.sin(phase(52, k) + 1.8 * np.exp(-k * 9) * np.sin(phase(26, k))) * np.exp(-k * 6)
                              * (1 - np.exp(-k * 900)))
    ring = int(.8 * RATE)
    bell = np.zeros(len(t))
    bell[ring:] = .5 * motif(88, 2.2 - .8, 'tine')[:len(t) - ring]
    stop = .35 * grind + .9 * thud + bell
    wav('sfx/lift-stop', stop * (.85 / np.abs(stop).max()))


def mixer():
    groups = ['Master','Music','World','Voice','Interface']
    guid = lambda value: uuid.uuid5(uuid.NAMESPACE_DNS,'meowdeep.audio.'+value).hex
    grp = lambda n: 24300000+n
    fx = lambda n: 24400000+n
    ref = lambda n: '{fileID: '+str(n)+'}'
    lines = ['%YAML 1.1','%TAG !u! tag:unity3d.com,2011:','--- !u!241 &24100000','AudioMixerController:',
             '  m_ObjectHideFlags: 0','  m_CorrespondingSourceObject: {fileID: 0}','  m_PrefabInstance: {fileID: 0}',
             '  m_PrefabAsset: {fileID: 0}','  m_Name: MeowDeep','  m_OutputGroup: {fileID: 0}',
             '  m_MasterGroup: '+ref(grp(0)),'  m_Snapshots:','  - '+ref(24500000),
             '  m_StartSnapshot: '+ref(24500000),'  m_SuspendThreshold: -80','  m_EnableSuspend: 1','  m_UpdateMode: 0',
             '  m_ExposedParameters:']
    for group in groups:
        lines += ['  - guid: '+guid(group+'.volume'),'    name: '+group+'Level']
    lines += ['  m_AudioMixerGroupViews:','  - guids:']+['    - '+guid(g) for g in groups]+['    name: Mix','  m_CurrentViewIndex: 0','  m_TargetSnapshot: '+ref(24500000)]
    for i,group in enumerate(groups):
        lines += [f'--- !u!243 &{grp(i)}','AudioMixerGroupController:','  m_ObjectHideFlags: 0','  m_CorrespondingSourceObject: {fileID: 0}',
                  '  m_PrefabInstance: {fileID: 0}','  m_PrefabAsset: {fileID: 0}','  m_Name: '+group,
                  '  m_AudioMixer: '+ref(24100000),'  m_GroupID: '+guid(group)]
        lines += ['  m_Children:']+['  - '+ref(grp(j)) for j in range(1,5)] if i==0 else ['  m_Children: []']
        lines += ['  m_Volume: '+guid(group+'.volume'),'  m_Pitch: '+guid(group+'.pitch'),'  m_Send: 00000000000000000000000000000000',
                  '  m_Effects:','  - '+ref(fx(i)),'  m_UserColorIndex: 0','  m_Mute: 0','  m_Solo: 0','  m_BypassEffects: 0',
                  f'--- !u!244 &{fx(i)}','AudioMixerEffectController:','  m_ObjectHideFlags: 0','  m_CorrespondingSourceObject: {fileID: 0}',
                  '  m_PrefabInstance: {fileID: 0}','  m_PrefabAsset: {fileID: 0}','  m_Name: ','  m_EffectID: '+guid(group+'.fx'),
                  '  m_EffectName: Attenuation','  m_MixLevel: '+guid(group+'.mix'),'  m_Parameters: []','  m_SendTarget: {fileID: 0}',
                  '  m_EnableWetMix: 0','  m_Bypass: 0']
    lines += ['--- !u!245 &24500000','AudioMixerSnapshotController:','  m_ObjectHideFlags: 0','  m_CorrespondingSourceObject: {fileID: 0}',
              '  m_PrefabInstance: {fileID: 0}','  m_PrefabAsset: {fileID: 0}','  m_Name: Expedition','  m_AudioMixer: '+ref(24100000),
              '  m_SnapshotID: '+guid('snapshot'),'  m_FloatValues: {}','  m_TransitionOverrides: {}']
    (ROOT/'MeowDeep.mixer').write_text('\n'.join(lines)+'\n',encoding='utf-8')


if __name__ == '__main__':
    score('music/menu-loop', 82, [50,46,53,48,50,46,48,45],
          [[19,None,22,None,17,None,None,15],[19,None,None,17,None,14,None,None],
           [16,None,19,21,None,19,None,None],[17,None,None,12,None,None,14,None]], False)
    score('music/dungeon-loop', 66, [38,38,34,37,38,41,34,33],
          [[None,None,24,None,None,None,None,None],[None,19,None,None,None,None,25,None],
           [None,None,None,None,28,None,None,None],[24,None,None,None,None,None,17,None]], True)
    foley()
    door_break()
    ritual()
    lift()
    mixer()
