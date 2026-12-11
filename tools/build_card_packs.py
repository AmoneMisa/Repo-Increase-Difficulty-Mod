"""Card pack valuables, one model per set (same pouch, the set's own texture).

"C:/Program Files/Blender Foundation/Blender 5.2/blender.exe" -b --python tools/build_card_packs.py

A sealed foil pouch, 16 x 23 cm, lying flat: a pillowed body that thins toward the edges, flat crimped seals at
both ends with a serrated tear edge, and a slight bend so it does not look like a board. The front of the pouch
maps to the left half of src/Art/card_pack_<set>.png, the back to the right half (tools/build_card_pack_textures.py).
Writes src/Art/v11_card_pack_<set>.mesh.json and a preview render per set in art/cards/packs.
"""
import sys, math, json
from pathlib import Path
import bpy
from mathutils import Vector
sys.path.insert(0, str(Path(__file__).resolve().parent))
import rework_valuables08 as export
from valuable_meshkit import reset, mesh, box

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / 'art/cards/packs'
SETS = ['monsters', 'riches', 'extractors', 'pets', 'upgrades']
WIDTH, LENGTH, THICK = .16, .23, .034
SEAL = .018          # flat crimp at each end
NX, NY = 28, 40      # grid of each face


def height(x, y):
    """Half-thickness of the pouch at (x, y): a soft pillow, flat on the seals and side folds."""
    body = LENGTH / 2 - SEAL
    if abs(y) >= body: return 0.0
    u = abs(x) / (WIDTH / 2); v = abs(y) / body
    return THICK / 2 * max(0.0, 1 - u ** 6) ** .5 * max(0.0, 1 - v ** 5) ** .6


def bend(x, y):
    """A faint curl along the length, as a pouch lies on the floor."""
    return .006 * (y / (LENGTH / 2)) ** 2


def pouch(material):
    verts, faces, uvs = [], [], []
    def grid(side):
        start = len(verts)
        for j in range(NY + 1):
            for i in range(NX + 1):
                x = -WIDTH / 2 + WIDTH * i / NX
                y = -LENGTH / 2 + LENGTH * j / NY
                if j in (0, NY):  # serrated tear edge
                    y += (.004 if i % 2 else 0) * (1 if j == 0 else -1)
                z = bend(x, y) + side * (height(x, y) + .0006)
                verts.append((x, y, z))
                # Front (top) to the left half of the texture, back to the right half, mirrored so it reads from below.
                u = (x / WIDTH + .5) * .5
                uvs.append((u if side > 0 else 1 - u, y / LENGTH + .5))
        for j in range(NY):
            for i in range(NX):
                a = start + j * (NX + 1) + i
                quad = (a, a + 1, a + NX + 2, a + NX + 1)
                faces.append(quad if side > 0 else tuple(reversed(quad)))
        return start
    top, bottom = grid(1), grid(-1)
    # Close the rim: the side folds and the seal edges.
    ring = [(0, i) for i in range(NX)] + [(j, NX) for j in range(NY)] + [(NY, i) for i in range(NX, 0, -1)] + [(j, 0) for j in range(NY, 0, -1)]
    for k in range(len(ring)):
        (j0, i0), (j1, i1) = ring[k], ring[(k + 1) % len(ring)]
        a0, a1 = top + j0 * (NX + 1) + i0, top + j1 * (NX + 1) + i1
        b0, b1 = bottom + j0 * (NX + 1) + i0, bottom + j1 * (NX + 1) + i1
        faces.append((a1, a0, b0, b1))
    ob = mesh('Card pack pouch', verts, faces, material)
    uv = ob.data.uv_layers.new(name='UVMap')
    for poly in ob.data.polygons:
        rim = poly.index >= 2 * NX * NY
        for li in poly.loop_indices:
            vi = ob.data.loops[li].vertex_index
            uv.data[li].uv = (.002, .5) if rim else uvs[vi]
    return ob


def textured(set_key):
    m = bpy.data.materials.new('Card pack foil ' + set_key); m.use_nodes = True
    p = m.node_tree.nodes['Principled BSDF']
    p.inputs['Roughness'].default_value = .38; p.inputs['Metallic'].default_value = .3
    t = m.node_tree.nodes.new('ShaderNodeTexImage')
    t.image = bpy.data.images.load(str(ROOT / 'src/Art' / f'card_pack_{set_key}.png'), check_existing=True)
    m.node_tree.links.new(t.outputs['Color'], p.inputs['Base Color'])
    return m


def render(set_key, parts, folder):
    scene = bpy.context.scene
    floor = export.solid('Preview floor', (.045, .055, .068))
    box('Preview_ground', (0, 0, -.03), (4, 4, .02), floor)
    scene.render.engine = 'CYCLES'; scene.cycles.samples = 24; scene.cycles.use_denoising = True
    scene.render.resolution_x = scene.render.resolution_y = 640
    scene.world.use_nodes = True; scene.world.node_tree.nodes['Background'].inputs['Strength'].default_value = .4
    for p, power, color in [((-1, -1.4, 1.6), 60, (.8, .88, 1)), ((1.2, .6, 1.2), 70, (1, .8, .55))]:
        bpy.ops.object.light_add(type='AREA', location=p); light = bpy.context.object
        light.data.energy = power; light.data.size = 1.2; light.data.color = color
        light.rotation_euler = (Vector((0, 0, 0)) - light.location).to_track_quat('-Z', 'Y').to_euler()
    bpy.ops.object.camera_add(location=(.16, -.3, .34)); cam = bpy.context.object
    cam.rotation_euler = (Vector((0, 0, .005)) - cam.location).to_track_quat('-Z', 'Y').to_euler()
    cam.data.lens = 50; scene.camera = cam
    scene.render.filepath = str(folder / f'card_pack_{set_key}.png'); bpy.ops.render.render(write_still=True)


def build(set_key):
    reset()
    folder = OUT; folder.mkdir(parents=True, exist_ok=True)
    pouch(textured(set_key))
    parts = export.prepare_parts()
    key = 'card_pack_' + set_key
    runtime = export.runtime_export(key, parts, folder)
    for mat in runtime['materials']:
        mat['metallic'] = .3
    (ROOT / 'src/Art' / f'v11_{key}.mesh.json').write_text(json.dumps(runtime, separators=(',', ':')), encoding='utf8')
    (folder / f'v08_{key}.mesh.json').unlink(missing_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=str(folder / f'{key}.blend'))
    render(set_key, parts, folder)
    print('CARD_PACK', key, 'verts', sum(len(o.data.vertices) for o in parts), flush=True)


keys = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
for k in keys or SETS: build(k)
