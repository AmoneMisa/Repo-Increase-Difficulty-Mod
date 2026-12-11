"""Card pack textures, one per set: python tools/build_card_pack_textures.py

Layout (1024 x 736, the pouch's 16 x 23 cm proportions): the left half is the front, the right half the back.
The front shows the set's cover picture (art/cards/covers/<set>.png, cut from the generated cover sheet by
tools/build_card_art.py) in a gold window on the set's foil colour, with crimped metal seals at both ends.
No lettering: every word the player reads comes from the game's own font in the HUD.
"""
import math
import numpy as np
from pathlib import Path
from PIL import Image, ImageDraw, ImageFilter, ImageChops

ROOT = Path(__file__).resolve().parents[1]
COVERS = ROOT / 'art/cards/covers'
OUT = ROOT / 'src/Art'
W, H = 512, 736
CRIMP = 58  # 1.8 cm of the 23 cm pouch

SETS = {
    'monsters':   ((140, 22, 30), (255, 92, 70)),
    'riches':     ((178, 120, 18), (255, 222, 120)),
    'extractors': ((12, 104, 122), (110, 236, 255)),
    'pets':       ((40, 128, 52), (170, 255, 140)),
    'upgrades':   ((70, 44, 168), (190, 150, 255)),
}


def foil(base, light, seed):
    """A foil sheet: a vertical gradient with soft diagonal sheen bands and fine grain."""
    y, x = np.mgrid[0:H, 0:W].astype(np.float32)
    sheen = (.5 + .5 * np.sin((x * .9 + y) / 46.0)) ** 6
    k = .72 + .28 * (1 - np.abs(y / H - .45) * 1.6) + .35 * sheen
    rgb = np.stack([base[i] * k + light[i] * .25 * sheen for i in range(3)], -1)
    rgb += np.random.default_rng(abs(hash(seed)) % 2**32).normal(0, 3, (H, W, 1))
    return Image.fromarray(np.clip(rgb, 0, 255).astype(np.uint8))


def crimp(img, light):
    d = ImageDraw.Draw(img)
    for top in (0, H - CRIMP):
        d.rectangle([0, top, W, top + CRIMP], fill=(176, 180, 190))
        for x in range(0, W, 10):
            d.line([x, top, x, top + CRIMP], fill=(120, 124, 136), width=3)
            d.line([x + 5, top, x + 5, top + CRIMP], fill=(222, 226, 234), width=2)
        edge = top + CRIMP if top == 0 else top
        d.line([0, edge, W, edge], fill=light, width=4)


def star(d, cx, cy, r, fill, points=5, inner=.45):
    pts = []
    for i in range(points * 2):
        a = -math.pi / 2 + i * math.pi / points
        rr = r if i % 2 == 0 else r * inner
        pts.append((cx + rr * math.cos(a), cy + rr * math.sin(a)))
    d.polygon(pts, fill=fill)


def front(name, base, light):
    img = foil(base, light, name)
    crimp(img, light)
    d = ImageDraw.Draw(img)
    box = (44, 112, W - 44, 112 + (W - 88))
    cover = COVERS / (name + '.png')
    d.rounded_rectangle([box[0] - 12, box[1] - 12, box[2] + 12, box[3] + 12], 22, fill=(70, 46, 10))
    d.rounded_rectangle([box[0] - 8, box[1] - 8, box[2] + 8, box[3] + 8], 18, fill=(236, 190, 82))
    if cover.is_file():
        art = Image.open(cover).convert('RGB').resize((box[2] - box[0], box[3] - box[1]), Image.LANCZOS)
        mask = Image.new('L', art.size, 0)
        ImageDraw.Draw(mask).rounded_rectangle([0, 0, art.size[0] - 1, art.size[1] - 1], 12, fill=255)
        img.paste(art, box[:2], mask)
    else:
        d.rounded_rectangle(box, 12, fill=tuple(int(c * .35) for c in base))
        star(d, (box[0] + box[2]) / 2, (box[1] + box[3]) / 2, 120, light)
    # Five stars under the window: the pack's "rarity" row.
    y = box[3] + 56
    for i in range(5):
        star(d, W / 2 + (i - 2) * 58, y, 20 if i != 2 else 27, (255, 226, 130))
    # Glow band above the bottom seal.
    d.rectangle([30, H - CRIMP - 64, W - 30, H - CRIMP - 52], fill=light)
    return img


def back(name, base, light):
    dark = tuple(int(c * .55) for c in base)
    img = foil(dark, base, name + 'back')
    crimp(img, light)
    d = ImageDraw.Draw(img)
    for i in range(-H, W + H, 44):
        d.line([i, CRIMP, i + H, H - CRIMP], fill=tuple(min(255, c + 18) for c in dark), width=10)
    crimp(img, light)
    cx, cy = W / 2, H / 2
    d.ellipse([cx - 130, cy - 130, cx + 130, cy + 130], fill=(236, 190, 82))
    d.ellipse([cx - 116, cy - 116, cx + 116, cy + 116], fill=base)
    star(d, cx, cy, 92, (255, 236, 160), points=4, inner=.3)
    return img


def main():
    OUT.mkdir(exist_ok=True)
    for name, (base, light) in SETS.items():
        sheet = Image.new('RGB', (W * 2, H))
        sheet.paste(front(name, base, light), (0, 0))
        sheet.paste(back(name, base, light), (W, 0))
        # Half size in the game: 256 px across a 16 cm face is finer than the valuables around it.
        sheet = sheet.resize((W, H // 2), Image.LANCZOS)
        path = OUT / f'card_pack_{name}.png'
        sheet.save(path, optimize=True)
        print('PACK_TEXTURE', path.name, path.stat().st_size)


if __name__ == '__main__':
    main()
