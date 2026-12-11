"""Tileable surface textures for the level plants (greyscale detail, tinted by each part's colour in game).

Run:  python tools/build_plant_textures.py
Output: src/Art/plant_leaf.png, plant_flesh.png, plant_cap.png, plant_stem.png, plant_moss.png (128 px, point-filtered
in game like the native textures). Original procedural noise; no third-party images.
"""
from pathlib import Path
import numpy as np
from PIL import Image

out = Path(__file__).resolve().parent.parent / 'src' / 'Art'
N = 128
rng = np.random.default_rng(7)


def noise(cells, seed):
    """Tileable value noise in [0, 1] (smooth-interpolated random grid that wraps)."""
    g = np.random.default_rng(seed).random((cells, cells))
    t = np.arange(N) * cells / N; i = t.astype(int); f = t - i; f = f * f * (3 - 2 * f)
    i1 = (i + 1) % cells
    a = g[i][:, i] * (1 - f)[None, :] + g[i][:, i1] * f[None, :]
    b = g[i1][:, i] * (1 - f)[None, :] + g[i1][:, i1] * f[None, :]
    return a * (1 - f)[:, None] + b * f[:, None]


def fbm(seed, octaves=(4, 8, 16, 32), weights=(.5, .25, .15, .1)):
    return sum(w * noise(c, seed + k) for k, (c, w) in enumerate(zip(octaves, weights)))


def save(name, v):
    v = np.clip(v, 0, 1)
    Image.fromarray((v * 255).astype(np.uint8), 'L').convert('RGB').save(out / name, optimize=True)
    print('PLANT_TEXTURE', name)


yy, xx = np.mgrid[0:N, 0:N] / N

# Leaf: mottled with lighter veins branching off diagonals.
m = fbm(1)
veins = np.zeros((N, N))
for k in range(6):
    d = np.abs(((xx * 2 + yy * (1 + k * .3) + k * .17) % 1) - .5)
    veins = np.maximum(veins, np.clip(1 - d * 40, 0, 1) * (.4 + .6 * noise(8, 30 + k)))
save('plant_leaf.png', .72 + .2 * (m - .5) * 2 + .16 * veins)

# Flesh (inside the trap): wet mottle with dark gland dots.
m = fbm(2)
dots = np.zeros((N, N))
for _ in range(140):
    cx, cy, r = rng.random(), rng.random(), .006 + .012 * rng.random()
    dx = np.minimum(np.abs(xx - cx), 1 - np.abs(xx - cx)); dy = np.minimum(np.abs(yy - cy), 1 - np.abs(yy - cy))
    dots = np.maximum(dots, np.clip(1 - np.sqrt(dx * dx + dy * dy) / r, 0, 1))
save('plant_flesh.png', .8 + .18 * (m - .5) * 2 - .35 * dots)

# Cap: blotchy, with pale flecks and fine dark cracks.
m = fbm(3)
cracks = np.clip(1 - np.abs(noise(12, 40) - .5) * 30, 0, 1) * .5
flecks = (noise(32, 41) > .78) * .18
save('plant_cap.png', .74 + .24 * (m - .5) * 2 + flecks - cracks * .5)

# Stem: fibres running along v, a little knotted.
fib = np.zeros((N, N))
for k in range(3):
    col = noise(64 >> k, 50 + k)[0]  # one row of noise, repeated down the texture
    fib += (np.tile(col, (N, 1)) - .5) * (.5 / (k + 1))
save('plant_stem.png', .8 + .35 * fib + .1 * (fbm(5) - .5))

# Moss: fine clumpy grain.
save('plant_moss.png', .66 + .3 * (fbm(6, (8, 16, 32, 64), (.25, .3, .25, .2)) - .5) * 2.2)
