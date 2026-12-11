"""Custom monster cues rebuilt from CC0 field recordings mixed with the procedural synthesis (MonsterSynth.cs).

    python tools/build_monster_audio.py --recordings DIR --synth DIR [--voices DIR]

--recordings: the CC0 packs decoded to WAV by their original names (see tools/build_plant_audio.py for the packs).
--voices:     the CC0 voice packs decoded to WAV as <pack>__<file>.wav: 80__* ("80 CC0 creature SFX" 1 and 2, rubberduck),
              single__boar_0 ("Boar"), single__group_giggling ("Group giggling", AuraVoice), single__laugh ("Tiny creatures
              sounds"), insect__* ("Insect Sounds"), steam__* ("Steam release sounds"), gorilla__* ("Gorilla Sounds"),
              all CC0 on opengameart.org. Voices get three variants each (monster_cue_<cue>1..3), picked at random.
--synth:      the procedural cues exported by `dotnet run --project tests/MonsterTests -- DIR` (monster_<cue>.wav).

Writes src/Audio/monster_cue_<cue>.wav (mono PCM16 22050 Hz). MonsterAudio plays one of these when it is embedded and
falls back to the procedural cue otherwise. Every cue keeps the loudness (RMS) and roughly the length of the procedural
one it replaces, so the in-game balance between monsters stays as it was. Animal voices (oink, snort, hiss, giggle,
chitter, hurt, death) need --voices; without it they stay procedural. Only the finished cues are committed and shipped.
"""
import sys, wave
from pathlib import Path
import numpy as np

OUT = Path(__file__).resolve().parents[1] / 'src' / 'Audio'
RATE = 22050
REC = Path(sys.argv[sys.argv.index('--recordings') + 1])
SYN = Path(sys.argv[sys.argv.index('--synth') + 1])
rng = np.random.default_rng(7)


def load(path):
    with wave.open(str(path)) as w:
        r = w.getframerate(); d = np.frombuffer(w.readframes(w.getnframes()), '<i2') / 32768.0
    return d, r


def resample(d, r, pitch=1.0):
    n = max(1, int(len(d) * RATE / r / pitch))
    return np.interp(np.linspace(0, len(d) - 1, n), np.arange(len(d)), d)


def fades(x, a=.006, b=.012):
    fa = min(len(x), int(a * RATE)); fb = min(len(x), int(b * RATE))
    x[:fa] *= np.linspace(0, 1, fa); x[-fb:] *= np.linspace(1, 0, fb)
    return x


def rec(name, pitch=1.0, start=0.0, length=None, gain=1.0):
    """One recording at RATE, pitched by resampling (slower = lower), trimmed in source seconds, peak = gain."""
    d, r = load(REC / f'{name}.wav')
    d = d - d.mean()
    d = d[int(start * r):]
    if length: d = d[:int(length * r)]
    x = fades(resample(d, r, pitch))
    return x / max(1e-6, np.max(np.abs(x))) * gain


def syn(cue, gain=1.0, pitch=1.0):
    d, r = load(SYN / f'monster_{cue}.wav')
    x = resample(d, r, pitch)
    return x / max(1e-6, np.max(np.abs(x))) * gain


def lowpass(x, fc):
    a = 1 - np.exp(-2 * np.pi * fc / RATE); y = np.empty_like(x); s = 0.0
    for i in range(len(x)): s += a * (x[i] - s); y[i] = s
    return y


def highpass(x, fc): return x - lowpass(x, fc)


def mix(*layers):
    """(at seconds, samples) pairs, summed."""
    n = max(int(at * RATE) + len(x) for at, x in layers)
    out = np.zeros(n)
    for at, x in layers:
        i = int(at * RATE); out[i:i + len(x)] += x
    return out


def write(cue, x, stretch=1.35, variant=''):
    """Matched to the procedural cue: same RMS over its active part, no longer than stretch times its length."""
    ref, r = load(SYN / f'monster_{cue}.wav')
    x = np.asarray(x, dtype=np.float64)
    limit = int(len(ref) / r * RATE * stretch)
    if len(x) > limit: x = fades(x[:limit].copy(), 0, .05)
    x = highpass(x, 40)
    def rms(v):
        v = v[np.abs(v) > np.max(np.abs(v)) * .05]
        return np.sqrt((v ** 2).mean()) if len(v) else 1e-6
    x *= rms(ref) / rms(x)
    if np.max(np.abs(x)) > .97: x *= .97 / np.max(np.abs(x))
    assert np.all(np.isfinite(x)), cue
    with wave.open(str(OUT / f'monster_cue_{cue}{variant}.wav'), 'wb') as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(RATE)
        w.writeframes((np.clip(x, -1, 1) * 32767).astype('<i2').tobytes())
    print('MONSTER_AUDIO', cue + str(variant), round(len(x) / RATE, 2), 's')


# Pig: a wet crunching chomp.
write('chomp', mix((0, rec('impactsplat06', .85, length=.45)), (0, syn('chomp', .45)), (.01, rec('wooden_02', .8, gain=.35))))
# Basilisk / monster bite: a quick wet snap with a hard click of teeth.
write('bite', mix((0, rec('impactsplat07', 1.1, gain=.9)), (0, syn('bite', .5)), (0, highpass(rec('switch_01', .9, gain=.4), 1500))))
# Spitting venom: a wet spray.
write('spit', mix((0, rec('splash_02', 1.25, gain=.8)), (.02, rec('impactsplat01', 1.2, length=.5, gain=.6)), (0, syn('spit', .35))))
# The basilisk's coils squeezing: a slow wet strain with a creak under it.
write('squeeze', mix((0, lowpass(rec('impactsplat05', .55, length=.9), 2500)), (.1, lowpass(rec('door_02', .7, start=.3, length=.9, gain=.45), 2200)),
                     (0, syn('squeeze', .4))))
# Moving through cover.
write('rustle', mix((0, lowpass(rec('rustle06', .85, length=.6), 7000)), (0, syn('rustle', .3))))
# A heavy body sliding over the floor: slowed leaves, dull.
write('slither', mix((0, lowpass(rec('rustle04', .55, length=.45), 2800)), (0, syn('slither', .5))))
# The rattle: dry, fast shaking.
write('rattle', mix((0, highpass(rec('rustle10', 1.8, gain=.7), 1200)), (.25, highpass(rec('rustle09', 1.9, gain=.6), 1200)), (0, syn('rattle', .7))))
# A heavy blow landing.
write('thud', mix((0, rec('slam_03', .7)), (0, lowpass(rec('hit_04', .6, gain=.6), 1500)), (0, syn('thud', .45))))
# A stomp: the body landing on a floor.
write('stomp', mix((0, lowpass(rec('slam_02', .65), 1800)), (0, syn('stomp', .5))))
# Fireball: a crackling burst.
write('fireball', mix((0, rec('explosion', 1.25, gain=.9)), (0, syn('fireball', .55)), (.05, highpass(rec('paper_04', 1.4, gain=.25), 2500))))
# Turning to stone: grinding, cracking wood slowed into rock, over the magic.
write('petrify', mix((0, syn('petrify', .6)), (.05, lowpass(rec('wooden_01', .55, gain=.8), 2500)), (.4, lowpass(rec('wooden_03', .5, gain=.7), 2200)),
                     (.75, lowpass(rec('wooden_02', .45, gain=.6), 2000)), (.2, lowpass(rec('rustle04', .4, length=.9, gain=.35), 1800))))
# The naga drawing a blade: a metal scrape and ring.
write('bladedraw', mix((0, highpass(rec('metal_08', 1.25, gain=.8), 800)), (.05, highpass(rec('metal_11', .9, gain=.4), 2000)), (0, syn('bladedraw', .4))))
# A blade slash (used by elites).
write('slash', mix((0, syn('slash', .6)), (.06, highpass(rec('metal_02', 1.0, gain=.5), 1500))))
# The fairy: a little bell and a glassy sparkle.
write('chime', mix((0, rec('bell_01', 1.5, gain=.7)), (0, syn('chime', .5))))
write('sparkle', mix((0, rec('glass_04', 1.6, gain=.6)), (.12, rec('bell_02', 1.9, gain=.4)), (0, syn('sparkle', .5))))
# Wings beating: a paper flap.
write('flap', mix((0, lowpass(rec('paper_01', 1.1, length=.25), 5000)), (0, syn('flap', .4))))


# ------------------------------------------------------------------------------------------------ voices

if '--voices' in sys.argv:
    VOX = Path(sys.argv[sys.argv.index('--voices') + 1])

    def vox(name, pitch=1.0, start=0.0, length=None, gain=1.0):
        global REC
        saved, REC = REC, VOX
        try: return rec(name, pitch, start, length, gain)
        finally: REC = saved

    def variants(cue, makers, stretch=1.4):
        for i, make in enumerate(makers, 1): write(cue, make(), stretch, i)

    # Pig: a boar's grunt over low creature grunts, with the procedural oink keeping it piggy.
    variants('oink', [
        lambda: mix((0, vox('single__boar_0', .8)), (0, vox('80__grunt_03', 1.15, gain=.6)), (0, syn('oink', .45))),
        lambda: mix((0, vox('single__boar_0', .7, gain=.9)), (.03, vox('80__grunt_08', 1.4, gain=.6)), (0, syn('oink', .4, 1.08))),
        lambda: mix((0, vox('80__grunt_01', 1.3)), (0, vox('single__boar_0', .9, gain=.6)), (0, syn('oink', .45, .93))),
    ])
    # The gorgon's bull snort: a nasal blast and a gorilla huff, low.
    variants('snort', [
        lambda: mix((0, lowpass(vox('80__nose', .65), 3500)), (.05, vox('gorilla__gorilla_snarl_01', .8, length=.5, gain=.6)), (0, syn('snort', .4))),
        lambda: mix((0, lowpass(vox('80__nose', .55, gain=.9), 3000)), (0, lowpass(vox('80__breath', .7, gain=.6), 3000)), (0, syn('snort', .4, .9))),
        lambda: mix((0, vox('gorilla__gorilla_grunt', .85, start=.2, length=.55)), (0, lowpass(vox('80__nose', .6, gain=.7), 3000)), (0, syn('snort', .35))),
    ])
    # Basilisk and naga hiss: pressurised steam, darkened, with a breath under it.
    variants('hiss', [
        lambda: mix((0, lowpass(vox('steam__steam_hisses_-_Marker_#1', .8, length=.75), 6500)), (0, vox('80__breath_02', .8, gain=.4)), (0, syn('hiss', .4))),
        lambda: mix((0, lowpass(vox('steam__steam_hisses_-_Marker_#2', .7, start=.1, length=.7), 5500)), (0, syn('hiss', .45, 1.05))),
        lambda: mix((0, lowpass(vox('steam__steam_hisses_-_Marker_#4', .75, length=.7), 6000)), (.02, vox('80__breath', .9, gain=.35)), (0, syn('hiss', .4, .95))),
    ], stretch=1.2)
    # Fairy and twins giggle: real giggling, pitched a little up, with the tiny creature's laugh.
    variants('giggle', [
        lambda: mix((0, vox('single__group_giggling', 1.25, start=.3, length=1.3)), (0, syn('giggle', .3))),
        lambda: mix((0, vox('single__laugh', 1.15, length=1.2)), (.1, vox('single__group_giggling', 1.3, start=2.2, length=1.0, gain=.5)), (0, syn('giggle', .25))),
        lambda: mix((0, vox('single__group_giggling', 1.35, start=3.6, length=1.3)), (0, syn('giggle', .3, 1.05))),
    ])
    # The naga's chitter: insects and bugs, a touch lower.
    variants('chitter', [
        lambda: mix((0, vox('insect__insect0', .85)), (.3, vox('80__bug_04', .9, gain=.7)), (0, syn('chitter', .4))),
        lambda: mix((0, vox('insect__insect2', .8)), (.15, vox('80__bug_10', .95, gain=.6)), (0, syn('chitter', .4, .95))),
        lambda: mix((0, vox('80__bug_01', .9)), (.25, vox('insect__insect5', .85, gain=.7)), (0, syn('chitter', .4, 1.05))),
    ], stretch=1.2)
    # Any custom monster taking a hit.
    variants('hurt', [
        lambda: mix((0, vox('80__hurt_04', .9)), (0, syn('hurt', .4))),
        lambda: mix((0, vox('80__hurt_05', .85)), (0, syn('hurt', .4, .95))),
        lambda: mix((0, vox('80__hurt_03', .9)), (0, syn('hurt', .4, 1.05))),
    ], stretch=1.6)
    # And dying.
    variants('death', [
        lambda: mix((0, vox('80__die_03', .9)), (.05, lowpass(vox('80__monster_20', 1.0, length=.8, gain=.5), 3000)), (0, syn('death', .4))),
        lambda: mix((0, vox('80__die_02', .8)), (0, syn('death', .45, .95))),
        lambda: mix((0, vox('80__monster_06', .9)), (.1, vox('80__die_03', 1.0, gain=.5)), (0, syn('death', .4, 1.05))),
    ], stretch=1.5)
