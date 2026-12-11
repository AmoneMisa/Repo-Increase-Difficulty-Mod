"""Level plant meshes: the wall Venus flytrap and the spore mushroom patch. Blender background script; no third-party models.

Run:  blender --background --factory-startup --python tools/build_plants.py -- --root .

Output: src/Art/plant_<key>.mesh.json (read by src/Visuals/ArtModelReader.cs, built by src/Plants/PlantVisual.cs)
        art/plants/<key>.png (preview render).

Contract with PlantVisual (group = part.name before '|'; every group turns around its pivot):
  flytrap   body (wall pad, leaves, stem), head (the neck end; sways), jaw_up / jaw_down (hang on head, hinge at the
            'head' pivot; exported CLOSED, the code opens them around the hinge's x axis), and the pivot 'mouth'.
            Origin: the anchor on the wall at mouth height; +y (Unity +z) points out of the wall.
  spores    body (moss, grass, pebbles), shroom0..6 (one whole mushroom each, pivot at its foot: it sways), origin on the floor.
Axes: Blender x right, y forward, z up -> Unity x, z, y.
"""
import argparse, json, math, sys
from pathlib import Path
import bpy, bmesh
from mathutils import Vector, Matrix

p = argparse.ArgumentParser()
p.add_argument('--root', type=Path, required=True)
p.add_argument('--no-render', action='store_true')
args = p.parse_args(sys.argv[sys.argv.index('--') + 1:])
root = args.root.resolve()
out = root / 'src' / 'Art'
preview = root / 'art' / 'plants'
preview.mkdir(parents=True, exist_ok=True)
C = Matrix(((1, 0, 0), (0, 0, 1), (0, 1, 0)))
parts = []; pivots = {}
# colour -> (texture file in src/Art, projection, uv scale): Unity-space planar projections 'xy' (walls), 'xz' (tops),
# 'side' (u along x+z, v up: stems). Unity x, y, z = Blender x, z, y.
TEX = {}


def reset():
    global parts, pivots
    bpy.ops.wm.read_factory_settings(use_empty=True)
    parts = []; pivots = {}


def material(color, glow=0.0, rough=.55):
    key = str((color, glow, rough)); m = bpy.data.materials.get(key)
    if m: return m
    m = bpy.data.materials.new(key); m.use_nodes = True
    b = m.node_tree.nodes.get('Principled BSDF'); b.inputs['Base Color'].default_value = (*color, 1)
    if color in TEX:  # the preview shows the same texture and projection the game uses
        tex, proj, scale = TEX[color]; nt = m.node_tree
        geo = nt.nodes.new('ShaderNodeNewGeometry'); sep = nt.nodes.new('ShaderNodeSeparateXYZ'); nt.links.new(geo.outputs['Position'], sep.inputs[0])
        comb = nt.nodes.new('ShaderNodeCombineXYZ')
        if proj == 'side':
            add = nt.nodes.new('ShaderNodeMath'); add.operation = 'ADD'
            nt.links.new(sep.outputs['X'], add.inputs[0]); nt.links.new(sep.outputs['Y'], add.inputs[1])
            nt.links.new(add.outputs[0], comb.inputs['X']); nt.links.new(sep.outputs['Z'], comb.inputs['Y'])
        else:
            nt.links.new(sep.outputs['X'], comb.inputs['X']); nt.links.new(sep.outputs['Z' if proj == 'xy' else 'Y'], comb.inputs['Y'])
        sc = nt.nodes.new('ShaderNodeVectorMath'); sc.operation = 'SCALE'; sc.inputs['Scale'].default_value = scale
        nt.links.new(comb.outputs[0], sc.inputs[0])
        img = nt.nodes.new('ShaderNodeTexImage'); img.image = bpy.data.images.load(str(out / tex), check_existing=True); img.interpolation = 'Closest'
        nt.links.new(sc.outputs[0], img.inputs['Vector'])
        mul = nt.nodes.new('ShaderNodeMix'); mul.data_type = 'RGBA'; mul.blend_type = 'MULTIPLY'; mul.inputs['Factor'].default_value = 1
        mul.inputs[6].default_value = (*color, 1); nt.links.new(img.outputs['Color'], mul.inputs[7]); nt.links.new(mul.outputs[2], b.inputs['Base Color'])
    b.inputs['Roughness'].default_value = rough
    if glow > 0:
        b.inputs['Emission Color'].default_value = (*color, 1); b.inputs['Emission Strength'].default_value = glow
    return m


def finish(o, name, group, color, glow=0.0, flat=False, rough=.55, bumps=0.0, bump_size=.05):
    """Bakes the transform, then roughens the surface with noise so nothing reads as smooth clay."""
    o.name = group + '|fixed|' + name; o['color'] = color
    o.data.materials.append(material(color, glow, rough)); parts.append(o)
    bpy.ops.object.select_all(action='DESELECT'); o.select_set(True); bpy.context.view_layer.objects.active = o
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    if bumps > 0:
        tex = bpy.data.textures.new('noise', 'CLOUDS'); tex.noise_scale = bump_size; tex.noise_depth = 2
        m = o.modifiers.new('bumps', 'DISPLACE'); m.texture = tex; m.strength = bumps; m.mid_level = .5
        m.texture_coords = 'GLOBAL'
        bpy.ops.object.modifier_apply(modifier=m.name)
    bm = bmesh.new(); bm.from_mesh(o.data); bmesh.ops.recalc_face_normals(bm, faces=bm.faces); bm.to_mesh(o.data); bm.free()
    for f in o.data.polygons: f.use_smooth = not flat
    return o


def ball(name, pos, scale, color, group='body', rot=(0, 0, 0), glow=0.0, seg=(16, 10), rough=.55, bumps=0.0, bump_size=.05):
    if isinstance(scale, (int, float)): scale = (scale,) * 3
    bpy.ops.mesh.primitive_uv_sphere_add(segments=seg[0], ring_count=seg[1], location=pos, rotation=rot)
    o = bpy.context.object; o.scale = scale
    return finish(o, name, group, color, glow, rough=rough, bumps=bumps, bump_size=bump_size)


def cone(name, a, b, r1, r2, color, group='body', glow=0.0, verts=10):
    a = Vector(a); b = Vector(b); d = b - a
    bpy.ops.mesh.primitive_cone_add(vertices=verts, radius1=r1, radius2=r2, depth=d.length, location=(a + b) / 2)
    o = bpy.context.object
    o.rotation_mode = 'QUATERNION'; o.rotation_quaternion = Vector((0, 0, 1)).rotation_difference(d.normalized())
    return finish(o, name, group, color, glow)


def box(name, pos, size, color, group='body', rot=(0, 0, 0)):
    bpy.ops.mesh.primitive_cube_add(size=1, location=pos, rotation=rot)
    o = bpy.context.object; o.scale = size
    return finish(o, name, group, color, flat=True)


def tube(name, pts, radii, color, group='body', ring=10, bumps=0.0, bump_size=.04):
    """A smooth tube through points (one mesh, no joints), radius per point."""
    bm = bmesh.new(); rings = []
    for i, p in enumerate(pts):
        d = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
        side = d.cross(Vector((0, 0, 1)) if abs(d.z) < .9 else Vector((1, 0, 0))).normalized(); up = side.cross(d)
        rings.append([bm.verts.new(p + (side * math.cos(k * 2 * math.pi / ring) + up * math.sin(k * 2 * math.pi / ring)) * radii[i]) for k in range(ring)])
    for i in range(len(rings) - 1):
        for k in range(ring):
            bm.faces.new((rings[i][k], rings[i][(k + 1) % ring], rings[i + 1][(k + 1) % ring], rings[i + 1][k]))
    bm.faces.new(list(reversed(rings[0]))); bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(o)
    return finish(o, name, group, color, bumps=bumps, bump_size=bump_size)


def leaf(name, base, direction, normal, length, width, color, group='body', curl=.06, teeth=7, thick=.008):
    """A thin, pointed, toothed leaf blade with a slight arch away from <normal>."""
    direction = direction.normalized(); normal = normal.normalized(); side = direction.cross(normal).normalized()
    bm = bmesh.new(); steps = 14; cols = 5; grid = []
    for i in range(steps + 1):
        u = i / steps; w = width * math.sin(math.pi * min(1, u * 1.1)) ** .8
        if 0 < i < steps and i % 2 == 0: w *= 1.18  # serrated edge
        row = []
        for j in range(cols):
            v = j / (cols - 1) * 2 - 1
            lift = curl * math.sin(math.pi * u) + curl * .6 * v * v - .02 * abs(v)  # arched, edges curling up
            row.append(bm.verts.new(base + direction * length * u + side * w * v + normal * lift))
        grid.append(row)
    for i in range(steps):
        for j in range(cols - 1):
            bm.faces.new((grid[i][j], grid[i][j + 1], grid[i + 1][j + 1], grid[i + 1][j]))
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(o)
    sol = o.modifiers.new('thick', 'SOLIDIFY'); sol.thickness = thick
    bpy.context.view_layer.objects.active = o; o.select_set(True)
    bpy.ops.object.modifier_apply(modifier=sol.name)
    split = o.modifiers.new('edges', 'EDGE_SPLIT'); split.split_angle = math.radians(50)
    bpy.ops.object.modifier_apply(modifier=split.name)
    return finish(o, name, group, color)


def apply_all():
    pass  # every part bakes its transform in finish()


# ---------------------------------------------------------------------------------------------- flytrap

def flytrap():
    greens = [(.1, .3, .06), (.14, .36, .07), (.08, .24, .05), (.17, .38, .09)]
    deep = (.04, .13, .03); red = (.55, .04, .06); dark_red = (.3, .02, .04); lip = (.72, .2, .12)
    cilia = (.62, .7, .3); vein = (.25, .04, .05); wall = Vector((0, 1, 0))
    TEX.clear()
    for g in greens + [deep, (.07, .1, .04), (.3, .46, .16)]: TEX[g] = ('plant_leaf.png', 'xy', 2.5)
    for c in (red, dark_red, lip): TEX[c] = ('plant_flesh.png', 'xz', 4.0)
    # A gnarled root clump on the wall (y = 0 is the wall plane) and a rosette of toothed leaves, some lying on the
    # wall, some sticking out.
    ball('pad', (0, .035, 0), (.17, .05, .15), deep, seg=(24, 14), bumps=.03, bump_size=.04)
    for i in range(5):
        a = i * 1.3
        ball(f'root{i}', (math.cos(a) * .12, .03, math.sin(a) * .1), (.07, .035, .05), (.07, .1, .04), seg=(14, 8), bumps=.012, bump_size=.03)
    for i, (ang, length, out) in enumerate([(-75, .44, .05), (-35, .52, .12), (5, .4, .3), (40, .5, .1), (85, .38, .2),
                                           (130, .34, .06), (170, .42, .15), (215, .36, .08), (255, .3, .25)]):
        r = math.radians(ang); d = Vector((math.cos(r), out, math.sin(r)))
        leaf(f'leaf{i}', Vector((0, .05, 0)), d, wall if out < .2 else Vector((0, .3, 1)), length, .07 + .02 * (i % 2),
             greens[i % 4], curl=.04 + .02 * (i % 3))
        leaf(f'rib{i}', Vector((0, .056, 0)), d, wall, length * .85, .006, (.3, .46, .16), thick=.006, teeth=0, curl=.045)
    # One smooth stem, slightly gnarly, out of the wall to the hinge, with two sheath leaves.
    hinge = Vector((0, .42, .02)); pts = []; radii = []
    for k in range(13):
        t = k / 12
        pts.append(Vector((.04 * math.sin(t * 3), .05 + .37 * t, -.12 * math.sin(t * math.pi) + .02 * t)))
        radii.append(.062 - .028 * t + .006 * math.sin(t * 19))
    tube('stem', pts, radii, greens[2], ring=12, bumps=.008, bump_size=.025)
    for k, (t, a) in enumerate([(.35, 40), (.6, -60)]):
        p = pts[int(t * 12)]; r = math.radians(a)
        leaf(f'sheath{k}', p, Vector((math.cos(r), .5, math.sin(r))), Vector((0, -1, .3)), .16, .04, greens[1], curl=.03)
    ball('neck', tuple(hinge - Vector((0, .04, 0))), (.085, .075, .075), greens[0], group='head', seg=(20, 12), bumps=.01, bump_size=.03)
    pivots['head'] = tuple(hinge)
    # Jaws (closed: lips meet at z = hinge.z). Each lobe: a lumpy green shell, a wet red inside darker at the heart,
    # a raised lip, veins, three trigger hairs inside and long thin cilia round the rim.
    for side, group in ((1, 'jaw_up'), (-1, 'jaw_down')):
        centre = hinge + Vector((0, .22, .075 * side))
        ball('shell', tuple(centre), (.2, .23, .075), greens[3 if side > 0 else 0], group, seg=(32, 18), bumps=.014, bump_size=.035)
        ball('inside', tuple(centre - Vector((0, 0, .02 * side))), (.18, .21, .058), red, group, seg=(32, 18), rough=.2, bumps=.012, bump_size=.03)
        ball('heart', tuple(centre - Vector((0, -.02, .034 * side))), (.11, .13, .03), dark_red, group, seg=(24, 14), rough=.2, bumps=.008, bump_size=.02)
        for g in range(13):  # glands: tiny red bumps over the inside
            a = g * 2.39996; rr = .16 * math.sqrt((g + .5) / 13)
            gp = centre + Vector((math.sin(a) * rr, math.cos(a) * rr * 1.1, -.045 * side))
            ball(f'gland{g}', tuple(gp), .009, (.7, .08, .1), group, seg=(8, 5), rough=.2)
        ball('lip', tuple(centre - Vector((0, 0, .055 * side))), (.207, .237, .016), lip, group, seg=(32, 10), rough=.35, bumps=.006, bump_size=.02)
        for v in range(9):  # veins fanning over the outside
            a = math.radians(-70 + v * 17.5)
            s = centre + Vector((math.sin(a) * .1, math.cos(a) * .09 - .02, .062 * side))
            ball(f'vein{v}', tuple(s), (.008, .12, .008), vein, group, rot=(0, 0, -a), seg=(8, 6))
        for h in range(3):  # trigger hairs
            a = math.radians(-30 + h * 30)
            base = centre + Vector((math.sin(a) * .07, math.cos(a) * .06, -.05 * side))
            cone(f'trigger{h}', base, base + Vector((0, .01, -.035 * side)), .004, .0, cilia, group, verts=5)
        for t in range(21):  # cilia round the front rim, long and thin, crossing the lips
            a = math.radians(-100 + t * 10)
            base = centre + Vector((math.sin(a) * .205, math.cos(a) * .235, -.055 * side))
            bend = .015 * math.sin(t * 2.3)
            tip = base + Vector((math.sin(a) * .045 + bend, math.cos(a) * .045, -.13 * side))
            cone(f'cilium{t}', base, tip, .007, .0005, cilia, group, verts=6)
    pivots['jaw_up'] = tuple(hinge); pivots['jaw_down'] = tuple(hinge)
    pivots['mouth'] = tuple(hinge + Vector((0, .22, 0)))
    export('flytrap')
    render('flytrap', Vector((.0, .5, .05)), Vector((1.6, 1.9, .55)))


# ---------------------------------------------------------------------------------------------- spores

def spores():
    moss = [(.08, .17, .05), (.11, .22, .06), (.06, .13, .04)]; grass = [(.16, .3, .08), (.2, .34, .1), (.12, .24, .06)]
    stem = (.66, .61, .5); stem_dark = (.48, .43, .33); gill = (.42, .32, .26)
    caps = [((.27, .08, .26), (.47, .25, .4)), ((.33, .11, .3), (.55, .3, .45)), ((.22, .06, .22), (.42, .22, .36))]
    spot = (.75, .95, .25)
    TEX.clear()
    for c in moss + grass: TEX[c] = ('plant_moss.png', 'xz', 3.0)
    for c in (stem, stem_dark, (.4, .37, .29), gill): TEX[c] = ('plant_stem.png', 'side', 6.0)
    for d, l in caps: TEX[d] = TEX[l] = ('plant_cap.png', 'xz', 5.0)
    # Lumpy moss with tufts of grass and a few pebbles.
    ball('moss', (0, 0, .005), (.46, .42, .04), moss[0], seg=(40, 16), bumps=.035, bump_size=.06)
    for i in range(14):
        a = i * 2.4; r = .08 + .03 * (i % 5)
        ball(f'clump{i}', (math.cos(a) * r * 2.2, math.sin(a) * r * 2, .03), (.07, .06, .035), moss[i % 3], seg=(14, 8), bumps=.02, bump_size=.03)
    for i in range(70):
        a = i * 2.39996; r = .08 + .36 * ((i * 37) % 100) / 100
        base = Vector((math.cos(a) * r, math.sin(a) * r * .92, .02))
        tip = base + Vector((.03 * math.sin(i), .03 * math.cos(i * 1.7), .05 + .07 * ((i * 13) % 10) / 10))
        cone(f'blade{i}', base, tip, .006, .0, grass[i % 3], verts=4)
    for i in range(5):
        a = i * 1.9 + .5
        ball(f'pebble{i}', (math.cos(a) * .4, math.sin(a) * .36, .015), (.03, .025, .018), (.3, .29, .27), seg=(10, 6), bumps=.006, bump_size=.02)
    shrooms = [((-.02, .02), .34, .17), ((.3, .14), .22, .11), ((-.2, .14), .26, .13), ((.06, -.22), .2, .1),
               ((-.16, -.16), .15, .08), ((.28, -.12), .13, .07), ((-.32, -.02), .12, .065)]
    for i, ((x, y), h, cap) in enumerate(shrooms):
        lean = Vector((x * .3, y * .3, 0)); dark, light = caps[i % 3]
        g = f'shroom{i}'; pivots[g] = (x, y, 0)  # each mushroom sways from its own foot
        pts = []; radii = []
        for k in range(9):
            t = k / 8
            pts.append(Vector((x, y, 0)) + lean * t * t + Vector((0, 0, h * t)))
            radii.append(cap * (.34 - .12 * t + .22 * max(0, .25 - t) * 4))  # bulbous foot, thin neck
        tube(f'stem{i}', pts, radii, stem if i % 2 else stem_dark, group=g, ring=14, bumps=.009, bump_size=.03)
        for fbr in range(6):  # fibres running up the stem
            a = fbr * math.pi / 3 + i
            fp = [pp + Vector((math.cos(a), math.sin(a), 0)) * (radii[j] * .97) for j, pp in enumerate(pts[1:8], 1)]
            tube(f'fibre{i}_{fbr}', fp, [cap * .02] * len(fp), stem_dark if i % 2 else (.4, .37, .29), group=g, ring=4)
        top = pts[-1]
        if cap > .1:  # a ragged ring (annulus) round the bigger stems
            ball(f'ring{i}', tuple(pts[6]), (cap * .36, cap * .36, cap * .05), stem_dark, group=g, seg=(18, 6), bumps=.01, bump_size=.02)
        # Gills: thin radial plates under the cap.
        n = 22 if cap > .12 else 14
        for gi in range(n):
            a = gi * 2 * math.pi / n
            mid = top + Vector((math.cos(a) * cap * .5, math.sin(a) * cap * .5, .01))
            box(f'gill{i}_{gi}', tuple(mid), (cap * .82, .004, cap * .13), gill, group=g, rot=(0, 0, a))
        # The cap: a darker crown over a lighter rim, lumpy and a little lopsided.
        squash = 1 + .12 * math.sin(i * 1.7)
        ball(f'rim{i}', tuple(top + Vector((0, 0, cap * .12))), (cap * squash, cap / squash, cap * .32), light, group=g,
             rot=(.12 * math.sin(i), .12 * math.cos(i), 0), seg=(40, 16), rough=.75, bumps=cap * .16, bump_size=.06)
        ball(f'cap{i}', tuple(top + Vector((0, 0, cap * .26))), (cap * .9 * squash, cap * .9 / squash, cap * .5), dark, group=g,
             rot=(.12 * math.sin(i), .12 * math.cos(i), 0), seg=(40, 20), rough=.7, bumps=cap * .18, bump_size=.05)
        for f in range(16 if cap > .1 else 8):  # pale flakes of the veil left on the cap
            a = f * 2.39996 + i * .7; rr = cap * .85 * math.sqrt((f + .5) / (16 if cap > .1 else 8))
            k = math.sqrt(max(0, 1 - (rr / (cap * .9)) ** 2))
            pos = top + Vector((math.cos(a) * rr, math.sin(a) * rr, cap * .26 + cap * .5 * k + .002))
            ball(f'flake{i}_{f}', tuple(pos), (cap * .07, cap * .05, cap * .012), (.62, .5, .52), group=g, rot=(0, 0, a), seg=(8, 4),
                 rough=.8, bumps=cap * .02, bump_size=.01)
        for s in range(9 if cap > .1 else 5):  # raised glowing warts
            a = s * 2.4 + i; rr = cap * .8 * (.1 + .62 * ((s * 7 + i) % 4) / 3)
            k = math.sqrt(max(0, 1 - (rr / (cap * .9)) ** 2))
            pos = top + Vector((math.cos(a) * rr, math.sin(a) * rr, cap * .26 + cap * .5 * k))
            ball(f'wart{i}_{s}', tuple(pos), (cap * .1, cap * .1, cap * .07), spot, group=g, glow=4.0, seg=(10, 6),
                 bumps=cap * .03, bump_size=.01)
    export('spores')
    render('spores', Vector((0, 0, .15)), Vector((1.0, -1.3, .8)))


# ---------------------------------------------------------------------------------------------- export / render

def vec(v): return dict(zip(('x', 'y', 'z'), [round(float(x), 5) for x in v]))


def export(key):
    data = {'version': 1, 'fps': 30, 'frames': 1, 'parts': [], 'pivots': [{'name': n, 'position': vec(C @ Vector(v))} for n, v in pivots.items()]}
    total = 0; tris = 0; bad = 0
    for o in parts:
        mesh = o.data; mesh.calc_loop_triangles(); vs = []; ns = []; uv = []; ts = []; raw = []; rawn = []; indices = {}
        normal = o.matrix_world.to_3x3().inverted().transposed(); before = bad
        for tri in mesh.loop_triangles:
            for li in reversed(tri.loops):
                loop = mesh.loops[li]; v = mesh.vertices[loop.vertex_index]
                n = (C @ (normal @ mesh.corner_normals[li].vector)).normalized(); co = C @ (o.matrix_world @ v.co)
                if n.length < .5: n = Vector((0, 1, 0))
                keyv = (loop.vertex_index, round(n.x, 3), round(n.y, 3), round(n.z, 3))
                if keyv not in indices:
                    tex, proj, scale = TEX.get(tuple(o['color']), ('', 'xy', 2.0))
                    u, w = (co.x + co.z, co.y) if proj == 'side' else (co.x, co.z) if proj == 'xz' else (co.x, co.y)
                    indices[keyv] = len(vs); vs.append(vec(co)); ns.append(vec(n)); uv.append({'x': round(u * scale, 4), 'y': round(w * scale, 4)})
                    raw.append(co.copy()); rawn.append(n.copy())
                ts.append(indices[keyv])
        for i in range(0, len(ts), 3):
            a, b, c = (raw[ts[i + k]] for k in range(3)); fn = (b - a).cross(c - a)
            if fn.length > 1e-9 and fn.dot(rawn[ts[i]] + rawn[ts[i + 1]] + rawn[ts[i + 2]]) < 0: bad += 1
        if bad > before: print('FLIPPED', o.name, bad - before, flush=True)
        total += len(vs); tris += len(ts) // 3
        data['parts'].append({'name': o.name, 'vertices': vs, 'normals': ns, 'uv': uv, 'triangles': ts,
            'color': dict(zip(('r', 'g', 'b', 'a'), [*o['color'], 1])), 'texture': TEX.get(tuple(o['color']), ('',))[0],
            'rest': {'position': vec((0, 0, 0)), 'rotation': {'x': 0, 'y': 0, 'z': 0, 'w': 1}, 'scale': vec((1, 1, 1))}, 'samples': []})
    if bad > tris * .002: raise SystemExit(f'{key}: {bad} of {tris} triangles wound against their normals')
    (out / ('plant_' + key + '.mesh.json')).write_text(json.dumps(data, separators=(',', ':')), encoding='utf8')
    print('PLANT_EXPORTED', key, 'parts', len(parts), 'verts', total, 'tris', tris, 'flipped', bad, flush=True)


def render(key, target, eye):
    if args.no_render: return
    scene = bpy.context.scene; scene.render.engine = 'CYCLES'; scene.cycles.samples = 48; scene.cycles.use_denoising = True
    scene.view_settings.view_transform = 'Standard'
    scene.render.resolution_x = 640; scene.render.resolution_y = 640
    world = bpy.data.worlds.new('w'); world.use_nodes = True; scene.world = world
    world.node_tree.nodes['Background'].inputs[0].default_value = (.03, .035, .04, 1)
    if key == 'flytrap':  # a wall behind it, opened jaws for the preview
        bpy.ops.mesh.primitive_plane_add(size=4, location=(0, -.01, 0), rotation=(math.radians(90), 0, 0))
        bpy.context.object.data.materials.append(material((.32, .3, .27)))
        h = Vector(pivots['jaw_up'])
        for o in parts:
            g = o.name.split('|')[0]
            if g in ('jaw_up', 'jaw_down'):
                a = math.radians(-38 if g == 'jaw_up' else 38)
                o.matrix_world = Matrix.Translation(h) @ Matrix.Rotation(-a, 4, 'X') @ Matrix.Translation(-h) @ o.matrix_world
    else:
        bpy.ops.mesh.primitive_plane_add(size=4, location=(0, 0, 0))
        bpy.context.object.data.materials.append(material((.25, .23, .2)))
    bpy.ops.object.light_add(type='AREA', location=tuple(eye + Vector((.5, .2, 1.2)))); l = bpy.context.object; l.data.energy = 120; l.data.size = 2
    l.rotation_euler = (target - l.location).to_track_quat('-Z', 'Y').to_euler()
    bpy.ops.object.camera_add(location=tuple(eye)); cam = bpy.context.object; scene.camera = cam
    cam.rotation_euler = (target - cam.location).to_track_quat('-Z', 'Y').to_euler(); cam.data.lens = 50
    scene.render.filepath = str(preview / (key + '.png')); bpy.ops.render.render(write_still=True)


reset(); flytrap()
reset(); spores()
