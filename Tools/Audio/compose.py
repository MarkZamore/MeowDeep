"""Render the procedural dungeon score and the audio mixer.

The menu theme, room tone and all sound effects are licensed recordings imported by import_sounds.py.
"""
from pathlib import Path
import uuid
import wave
import numpy as np

ROOT = Path(__file__).resolve().parents[2] / 'Game/Assets/KittenFall/Audio/Resources/MeowAudio'
RATE = 32000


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
    score('music/dungeon-loop', 66, [38,38,34,37,38,41,34,33],
          [[None,None,24,None,None,None,None,None],[None,19,None,None,None,None,25,None],
           [None,None,None,None,28,None,None,None],[24,None,None,None,None,None,17,None]], True)
    mixer()
