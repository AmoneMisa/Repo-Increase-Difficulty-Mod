"""Cut the generated card sheets into the album's atlases: python tools/build_card_art.py

Input  art/cards/sheets/<sheet>.png  (ChatGPT, see art/cards/prompts.md): a grid of pictures with dark gutters.
Output src/Cards/Art/cards_<set>.jpg  one atlas per set, 256 px square tiles, CardRules.AtlasColumns (8) to a row
       src/Cards/Art/cover_<set>.jpg  the pack covers (back of an unturned card)
       art/cards/covers/<set>.png     the same covers for the pack textures (tools/build_card_pack_textures.py)
The gutters are found from the picture itself (darkest lines near each expected cut), so a grid that is a few
pixels off still cuts cleanly; each cell is trimmed a little inside its gutter.
"""
from pathlib import Path
import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parents[1]
SHEETS = ROOT / 'art/cards/sheets'
OUT = ROOT / 'src/Cards/Art'
COVERS = ROOT / 'art/cards/covers'
TILE, COLS = 256, 8

# set -> list of (sheet, columns, rows, cells used)
SETS = {
    'monsters': [('monsters_a', 4, 4, 16), ('monsters_b', 4, 4, 13)],
    'riches': [('riches', 4, 4, 16)],
    'extractors': [('extractors', 4, 4, 12)],
    'pets': [('pets', 4, 4, 16)],
    'upgrades': [('upgrades', 4, 4, 16)],
}
COVER_ORDER = ['monsters', 'riches', 'extractors', 'pets', 'upgrades']


def cuts(profile, parts):
    """Positions of the parts-1 gutters: the darkest line within 6% of each even cut, plus the outer edges."""
    n = len(profile)
    edges = [0]
    for k in range(1, parts):
        guess = n * k // parts
        lo, hi = max(0, guess - n * 6 // 100), min(n, guess + n * 6 // 100)
        edges.append(lo + int(np.argmin(profile[lo:hi])))
    edges.append(n)
    return edges


def cells(path, cols, rows):
    img = Image.open(path).convert('RGB')
    a = np.asarray(img).astype(np.float32).mean(axis=2)
    xs, ys = cuts(a.mean(axis=0), cols), cuts(a.mean(axis=1), rows)
    out = []
    for r in range(rows):
        for c in range(cols):
            x0, x1, y0, y1 = xs[c], xs[c + 1], ys[r], ys[r + 1]
            # Trim inside the gutter and keep the cell square around its centre.
            pad = int(min(x1 - x0, y1 - y0) * .035)
            x0, x1, y0, y1 = x0 + pad, x1 - pad, y0 + pad, y1 - pad
            side = min(x1 - x0, y1 - y0)
            cx, cy = (x0 + x1) // 2, (y0 + y1) // 2
            out.append(img.crop((cx - side // 2, cy - side // 2, cx - side // 2 + side, cy - side // 2 + side)))
    return out


def main():
    OUT.mkdir(parents=True, exist_ok=True); COVERS.mkdir(parents=True, exist_ok=True)
    for name, sheets in SETS.items():
        tiles = []
        missing = [s for s, *_ in sheets if not (SHEETS / (s + '.png')).is_file()]
        if missing:
            print('SKIP', name, 'missing', missing); continue
        for sheet, cols, rows, used in sheets:
            tiles += cells(SHEETS / (sheet + '.png'), cols, rows)[:used]
        rows = (len(tiles) + COLS - 1) // COLS
        atlas = Image.new('RGB', (COLS * TILE, rows * TILE))
        for i, tile in enumerate(tiles):
            atlas.paste(tile.resize((TILE, TILE), Image.LANCZOS), (i % COLS * TILE, i // COLS * TILE))
        path = OUT / f'cards_{name}.jpg'
        atlas.save(path, quality=86, optimize=True, progressive=False)
        print('ATLAS', path.name, len(tiles), 'cards', path.stat().st_size, 'bytes')
    sheet = SHEETS / 'covers.png'
    if sheet.is_file():
        for name, cover in zip(COVER_ORDER, cells(sheet, 3, 2)):
            cover.resize((512, 512), Image.LANCZOS).save(COVERS / f'{name}.png')
            small = cover.resize((384, 384), Image.LANCZOS)
            small.save(OUT / f'cover_{name}.jpg', quality=86, optimize=True)
            print('COVER', name)
    else:
        print('SKIP covers')


if __name__ == '__main__':
    main()
