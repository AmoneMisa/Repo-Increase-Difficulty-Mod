"""Level plant sounds, mono PCM16 22050 Hz.

Two layers. The synthesised cues below always build (and are the fallback). Given --recordings DIR, the cues are rebuilt
from CC0 field recordings mixed with that synthesis, which sounds far closer to the game's recorded foley. DIR holds the
packs decoded to WAV (any rate, mono), by their original file names; the packs themselves are never committed or
shipped, only the finished plant_*.wav:
  - "8 wet squish, slurp impacts" (Independent.nu, CC0)   impactsplat01..08
  - "20 Rustles of dry leaves" (qubodup, CC0)              rustle01..20
  - "100 CC0 SFX" (rubberduck, CC0)                        plop_01/02, splash_01, door_01/02, noise_02, paper_03
  https://opengameart.org/content/8-wet-squish-slurp-impacts, /20-rustles-dry-leaves, /100-cc0-sfx

Flytrap:  trap_idle1..3 (wet creaking breath, so it can be heard before it is seen), trap_warn (a rising rattle while
          someone stands in reach), trap_snap (the bite), trap_chew (wet chewing while it holds a player),
          trap_spawn (leaves unfurling), trap_wilt (withering away), trap_spit (a freed player popping out).
Spores:   spore_idle1..2 (soft bubbling and a whisper of spores), spore_burst (the cloud bursting out),
          spore_hiss (the cloud settling round a player).
Writes src/Audio/plant_*.wav.
"""
import math, struct, sys, wave
from pathlib import Path
import numpy as np

OUT = Path(__file__).resolve().parents[1] / 'src' / 'Audio'
RATE = 22050
rng = np.random.default_rng(31)


def write(name, x, level=.75):
    x = np.asarray(x, dtype=np.float64)
    fade = min(len(x), int(.01 * RATE)); x[-fade:] *= np.linspace(1, 0, fade)
    peak = max(1e-6, np.max(np.abs(x)))
    assert np.all(np.isfinite(x)), name
    data = (np.clip(x / peak * level, -1, 1) * 32767).astype('<i2')
    with wave.open(str(OUT / f'plant_{name}.wav'), 'wb') as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(RATE); w.writeframes(data.tobytes())
    print('PLANT_AUDIO', name, round(len(x) / RATE, 2), 's')


def t(seconds): return np.arange(int(seconds * RATE)) / RATE
def noise(seconds): return rng.standard_normal(int(seconds * RATE))


def band(x, fc, q=4.0):
    """Resonant band-pass (RBJ biquad, peak gain 1, stable at any centre); fc may be an array (a sweep)."""
    fc = np.broadcast_to(np.asarray(fc, dtype=np.float64), x.shape)
    y = np.zeros_like(x); x1 = x2 = y1 = y2 = 0.0
    for i in range(len(x)):
        w = 2 * math.pi * min(fc[i], RATE * .45) / RATE; alpha = math.sin(w) / (2 * q); a0 = 1 + alpha
        b0 = alpha / a0; a1 = -2 * math.cos(w) / a0; a2 = (1 - alpha) / a0
        out = b0 * x[i] - b0 * x2 - a1 * y1 - a2 * y2
        x2 = x1; x1 = x[i]; y2 = y1; y1 = out; y[i] = out
    return y


def lowpass(x, fc):
    fc = np.broadcast_to(np.asarray(fc, dtype=np.float64), x.shape)
    y = np.zeros_like(x); s = 0.0
    for i in range(len(x)):
        a = 1 - math.exp(-2 * math.pi * fc[i] / RATE); s += a * (x[i] - s); y[i] = s
    return y


def env(length, attack, decay):
    tt = t(length)
    return np.minimum(1, tt / max(attack, 1e-4)) * np.exp(-np.maximum(0, tt - attack) / decay)


def place(dst, src, at):
    i = int(at * RATE); n = min(len(src), len(dst) - i)
    if n > 0: dst[i:i + n] += src[:n]


def squelch(length=.25, pitch=900, drop=.5, wet=1.0):
    """A wet squelch: band-passed noise whose centre slides down, with a short gurgle."""
    tt = t(length)
    sweep = pitch * (1 - drop * tt / length)
    s = band(noise(length), sweep, 6) * env(length, .006, length * .35)
    gurgle = np.sin(2 * np.pi * np.cumsum(180 + 120 * np.sin(tt * 70)) / RATE) * env(length, .01, length * .25) * .4 * wet
    return s + gurgle


def creak(length, f0=45, f1=70, q=12):
    """A slow wooden-wet creak: a stuttering pulse train through a resonance."""
    tt = t(length); f = np.linspace(f0, f1, len(tt)) * (1 + .15 * np.sin(tt * 9))
    phase = np.cumsum(f / RATE)
    pulses = (np.diff(np.floor(phase), prepend=0) > 0).astype(float) * (.6 + .4 * rng.random(len(tt)))
    return band(pulses, 700 + 300 * np.sin(tt * 3), q) * np.sin(np.pi * tt / length) ** .7


def crackle(length, rate_per_s, fc=4000, falling=False):
    out = np.zeros(int(length * RATE))
    for k in range(int(length * rate_per_s)):
        at = rng.random() * length * (.4 + .6 * (1 - k / max(1, length * rate_per_s)) if falling else 1)
        c = band(noise(.02), fc * (.6 + .8 * rng.random()), 3) * env(.02, .0005, .004) * (.3 + .7 * rng.random())
        place(out, c, at)
    return out


# ------------------------------------------------------------------------------------------------ flytrap

for k in range(3):
    L = 1.4 + .3 * k
    x = creak(L, 38 + 6 * k, 55 + 10 * k) * .8
    breath = lowpass(noise(L), 500 + 300 * np.sin(np.pi * t(L) / L)) * np.sin(np.pi * t(L) / L) ** 1.5 * 1.4
    x += breath
    place(x, squelch(.3, 700 + 150 * k, .55) * .6, L * (.55 + .1 * k))   # a wet smack of the lips
    write(f'trap_idle{k + 1}', x, .6)

L = .9
tt = t(L)
rattle = band(noise(L), 2600 + 1400 * tt / L, 3) * (.5 + .5 * np.sign(np.sin(2 * np.pi * np.cumsum(28 + 30 * tt / L) / RATE)))
hiss = band(noise(L), 5200, 2) * .35
write('trap_warn', (rattle + hiss) * (tt / L) ** 1.3 * np.minimum(1, (L - tt) / .05), .65)

L = .7
x = np.zeros(int(L * RATE))
place(x, band(noise(.012), 3500, 1.5) * env(.012, .0003, .003) * 2.5, 0)              # the clap of the lobes
place(x, np.sin(2 * np.pi * np.cumsum(np.linspace(140, 55, int(.25 * RATE))) / RATE) * env(.25, .002, .07) * 1.4, .002)  # body thump
place(x, squelch(.35, 1100, .6) * 1.1, .015)
place(x, crackle(.25, 40, 3000), .02)
write('trap_snap', x, .9)

L = 1.3
x = np.zeros(int(L * RATE))
for k, at in enumerate((0, .42, .86)):
    place(x, squelch(.32, 650 + 90 * k, .5, 1.3), at)
    place(x, crackle(.15, 50, 2200) * .6, at + .05)
write('trap_chew', lowpass(x, 2400), .6)                                               # muffled: a player inside

L = 1.4
x = crackle(L, 60, 4500) * .9 + band(noise(L), 3000, 1.5) * .15 * np.sin(np.pi * t(L) / L)
x += creak(L, 30, 60, 8) * .6
write('trap_spawn', x, .55)

L = 1.5
tt = t(L)
sigh = lowpass(noise(L), 1800 * (1 - tt / L) + 150) * np.sin(np.pi * tt / L) ** .8 * 1.6
x = sigh + crackle(L, 35, 2800, falling=True) + creak(L, 60, 25, 8) * .5
write('trap_wilt', x, .55)

L = .5
pop = np.sin(2 * np.pi * np.cumsum(np.linspace(420, 90, int(.18 * RATE))) / RATE) * env(.18, .002, .05)
x = np.zeros(int(L * RATE)); place(x, pop * 1.2, 0); place(x, squelch(.4, 800, .6) * .9, .03)
write('trap_spit', x, .7)

# ------------------------------------------------------------------------------------------------ spores

for k in range(2):
    L = 1.8
    x = band(noise(L), 6000, 1.2) * .12 * np.sin(np.pi * t(L) / L)                    # spores whispering out
    for b in range(7 + 3 * k):                                                       # soft bubbles
        f = 300 + 500 * rng.random(); d = .05 + .05 * rng.random()
        bub = np.sin(2 * np.pi * np.cumsum(np.linspace(f, f * 1.6, int(d * RATE))) / RATE) * env(d, .003, d * .3)
        place(x, bub * (.3 + .4 * rng.random()), rng.random() * (L - .2))
    write(f'spore_idle{k + 1}', lowpass(x, 3500), .45)

L = 2.2
tt = t(L)
poof = lowpass(noise(L), 3500 * np.exp(-tt * 2.2) + 200) * env(L, .015, .55) * 2
thump = np.sin(2 * np.pi * np.cumsum(np.linspace(110, 45, len(tt))) / RATE) * env(L, .003, .12)
fizz = band(noise(L), 7000, 1.5) * env(L, .05, .9) * .25
write('spore_burst', poof + thump + fizz, .85)

L = 1.6
tt = t(L)
write('spore_hiss', band(noise(L), 4500 + 1500 * np.sin(tt * 2), 1.5) * np.sin(np.pi * tt / L) ** 1.2, .4)


# ------------------------------------------------------------------------------------------------ recorded layer

if '--recordings' in sys.argv:
    REC = Path(sys.argv[sys.argv.index('--recordings') + 1])

    def rec(name, pitch=1.0, start=0.0, length=None, gain=1.0):
        """One recording at RATE, pitched by resampling (slower = lower), trimmed, peak 1 times gain."""
        with wave.open(str(REC / f'{name}.wav')) as w:
            r = w.getframerate(); d = np.frombuffer(w.readframes(w.getnframes()), '<i2') / 32768.0
        d = d - d.mean()
        d = d[int(start * r):]
        if length: d = d[:int(length * r)]  # length is in source seconds
        n = int(len(d) * RATE / r / pitch)
        x = np.interp(np.linspace(0, len(d) - 1, n), np.arange(len(d)), d)
        f = min(len(x), int(.008 * RATE)); x[:f] *= np.linspace(0, 1, f); x[-f:] *= np.linspace(1, 0, f)
        return x / max(1e-6, np.max(np.abs(x))) * gain

    def mix(length, *layers):
        out = np.zeros(int(length * RATE))
        for at, x in layers: place(out, x, at)
        return out

    # Flytrap breathing: a slowed door creak for the wet stem, a sigh, a quiet smack of the lips and a leaf stir.
    for k, (door, smack, leaf) in enumerate((('door_01', 'impactsplat07', 'rustle12'),
                                             ('door_02', 'impactsplat08', 'rustle20'),
                                             ('door_01', 'impactsplat03', 'rustle05'))):
        L = 1.6 + .3 * k
        creaky = lowpass(rec(door, .55 + .08 * k, start=.3 + .5 * k, length=.9, gain=.45), 1800)
        breath = lowpass(noise(L), 500 + 300 * np.sin(np.pi * t(L) / L)) * np.sin(np.pi * t(L) / L) ** 1.5 * .5
        x = mix(L, (0, creaky), (0, breath), (L * (.5 + .1 * k), lowpass(rec(smack, 1.25, gain=.35), 3000)),
                (.1, lowpass(rec(leaf, .7, gain=.25), 5000)))
        write(f'trap_idle{k + 1}', x, .6)

    # Warning: the leaves shaking hard, sped up, over the synthesised rattle.
    L = .9; tt = t(L)
    shake = mix(L, (0, rec('rustle09', 1.4, gain=.8)), (.3, rec('rustle10', 1.6, gain=.9)), (.55, rec('rustle17', 1.5, gain=1)))
    rattle = band(noise(L), 2600 + 1400 * tt / L, 3) * .25
    write('trap_warn', (shake + rattle) * np.minimum(1, (tt / L) ** .8 * 1.4), .65)

    # The bite: a heavy wet splat, a low body thump and a sharp clap of the lobes.
    x = mix(.9, (0, band(noise(.012), 3500, 1.5) * env(.012, .0003, .003) * .8),
            (.004, np.sin(2 * np.pi * np.cumsum(np.linspace(130, 50, int(.25 * RATE))) / RATE) * env(.25, .002, .07) * .7),
            (.01, rec('impactsplat03', .8, gain=1)), (.03, rec('impactsplat05', .9, length=.6, gain=.5)))
    write('trap_snap', x, .9)

    # Chewing with a player inside: muffled squelches on the beat of the animation (every .43 s).
    x = mix(1.3, (0, rec('impactsplat04', .75, gain=1)), (.43, rec('impactsplat02', .8, start=.1, gain=.85)),
            (.86, rec('impactsplat08', .7, gain=.95)))
    write('trap_chew', lowpass(x, 2200), .6)

    # Spawn: leaves unfurling with a stem creak under them.
    x = mix(1.6, (0, lowpass(rec('rustle04', .85, length=1.6, gain=.9), 7000)), (.25, lowpass(rec('rustle06', .75, gain=.6), 6000)),
            (0, creak(1.4, 30, 60, 8) * .25))
    write('trap_spawn', x, .55)

    # Wilting: a slow dry rustle sinking in pitch, a sigh and a last limp creak.
    L = 1.8; tt = t(L)
    sigh = lowpass(noise(L), 1800 * (1 - tt / L) + 150) * np.sin(np.pi * tt / L) ** .8 * .5
    x = mix(L, (0, lowpass(rec('rustle03', .65, length=1.2, gain=.9), 5000)), (0, sigh),
            (.6, lowpass(rec('door_02', .45, start=1.0, length=.5, gain=.4), 1500)))
    write('trap_wilt', x * np.linspace(1, .6, len(x)), .55)

    # A player spat out: a deep plop and a wet slap.
    x = mix(.7, (0, rec('plop_01', .6, gain=.9)), (.04, rec('impactsplat07', .85, gain=.8)))
    write('trap_spit', x, .7)

    # Spores idling: tiny low plops under a whisper of spores.
    for k in range(2):
        L = 1.8
        x = band(noise(L), 6000, 1.2) * .06 * np.sin(np.pi * t(L) / L)
        for b in range(4 + 2 * k):
            place(x, lowpass(rec('plop_02' if (b + k) % 2 else 'plop_01', 1.3 + .5 * rng.random(), gain=.25 + .25 * rng.random()), 4000),
                  rng.random() * (L - .3))
        write(f'spore_idle{k + 1}', x, .45)

    # The burst: a slowed splash for the soft puff, the synthesised low thump and a long settling fizz.
    L = 2.2; tt = t(L)
    thump = np.sin(2 * np.pi * np.cumsum(np.linspace(110, 45, len(tt))) / RATE) * env(L, .003, .12) * .6
    poof = lowpass(noise(L), 3000 * np.exp(-tt * 2.2) + 200) * env(L, .015, .5) * .7
    x = mix(L, (0, lowpass(rec('splash_01', .5, gain=.9), 3500)), (0, thump), (0, poof),
            (.1, lowpass(rec('noise_02', .45, gain=.35), 4000) ))
    write('spore_burst', x + band(noise(L), 7000, 1.5) * env(L, .05, .9) * .08, .85)

    # The cloud settling on a player: slowed paper rustle into a soft hiss.
    L = 1.6; tt = t(L)
    hiss = band(noise(L), 4500 + 1500 * np.sin(tt * 2), 1.5) * np.sin(np.pi * tt / L) ** 1.2 * .5
    write('spore_hiss', mix(L, (0, hiss), (.05, lowpass(rec('paper_03', .5, gain=.6), 5000))), .4)
    print('PLANT_AUDIO recorded layer from', REC)
