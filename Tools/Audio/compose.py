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
    mixer()
