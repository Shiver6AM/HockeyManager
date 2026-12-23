"""
Builds the dressing room behind the league's pages in Blender, and lights it once for every club.

    python match/art/room_pictures.py <work dir>
    blender -b -P match/art/build_room.py -- portraits <work dir>
    blender -b -P match/art/build_room.py -- <home|team|look> <work dir> match/unity/Assets/Match/Resources/Room [width samples sheet]

A picture can't be painted for every club, and people design their own, so what a club changes is rendered apart. Light adds
up: the room with everything the club colours in black, plus what each of those things adds to it in white, multiplied by the
club's colour for it. What it adds includes the light it throws on everything round it, so a red room glows red. The game
does the adding (Room.shader). For a view this writes, as linear light:

    <view>-base.exr     the room, with the club's things black
    <view>-shelf.exr    what the shelves add
    <view>-carpet.exr   what the carpet adds
    <view>-shirt.exr    what the sweaters and the names over them add
    <view>-gear.png     what the helmets (r), gloves (g) and skates (b) add, as the square root of a quarter; and where the sweaters are (a)
    <view>-sheet.png    where on the sheet of sweaters each point of them is, 16 bits each way
    <view>.json         where the crest on the carpet and the screen on the far wall fall in the picture

"look" writes look.png: Blender's own film (AgX, punchy) as a table of colours, for the shader to finish with.

Metres; -Y is where you stand, +Y the far wall. The gear is the game's own player's, taken to pieces.
"""
import importlib.util
import json
import math
import os
import random
import struct
import sys
import zlib

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

ARGS = sys.argv[sys.argv.index("--") + 1:]
VIEW, WORK = ARGS[0], os.path.abspath(ARGS[1])
OUT = os.path.abspath(ARGS[2]) if len(ARGS) > 2 else WORK
WIDE = int(ARGS[3]) if len(ARGS) > 3 else 2560
SHEET = "sheet" in ARGS  # only where the sweaters are, again
SAMPLES = int(ARGS[4]) if len(ARGS) > 4 else 600
HERE = os.path.dirname(os.path.abspath(__file__))

sys.argv = ["blender", "--", os.path.join(WORK, "models")]
spec = importlib.util.spec_from_file_location("build_models", os.path.join(HERE, "build_models.py"))
men = importlib.util.module_from_spec(spec)
spec.loader.exec_module(men)

BAY = 0.86          # a place on the bench
BAYS = 12           # a side
SOFFIT = 2.92       # the wooden ceiling
FAR = 5.1           # the far wall
CREST = (0, 0.426, 3.6)  # the crest's middle and size on the carpet
SCREEN = (1.36, 1.08, 2.36)  # half its width, its bottom and top
CELLS = (8, 3, 0.75)  # the sheet of sweaters: across, down, and how much of it they fill; the names are under them
WHITE = {"shelf": 0.5, "carpet": 0.3, "shirt": 0.6, "helmet": 0.4, "gloves": 0.4, "skates": 0.4}  # how light the "white" ones are

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
things = bpy.context.collection
dice = random.Random(5)
paints = {k: [] for k in WHITE}  # the club's things: (material, what makes it white)


def linear(s):
    v = [int(s[i:i + 2], 16) / 255 for i in (1, 3, 5)]
    return tuple(c / 12.92 if c <= .04045 else ((c + .055) / 1.055) ** 2.4 for c in v)


# ---------------------------------------------------------------- what things are made of

def shader(m):
    return next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")


def picture(name, data=False):
    i = bpy.data.images.load(os.path.join(WORK, name), check_existing=True)
    if data:
        i.colorspace_settings.name = "Non-Color"
    return i


def mat(name, color=(.8, .8, .8), rough=.6, metal=0, img=None, bump=0, scale=300, emit=None, power=0, coat=0, sheen=0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    t, b = m.node_tree, shader(m)
    b.inputs["Base Color"].default_value = (*color, 1)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    b.inputs["Coat Weight"].default_value = coat
    b.inputs["Sheen Weight"].default_value = sheen
    if img:
        i = t.nodes.new("ShaderNodeTexImage")
        i.image = picture(img)
        t.links.new(i.outputs[0], b.inputs["Base Color"])
    if emit:
        b.inputs["Emission Color"].default_value = (*emit, 1)
        b.inputs["Emission Strength"].default_value = power
    if bump:
        n, o, u = t.nodes.new("ShaderNodeTexNoise"), t.nodes.new("ShaderNodeTexCoord"), t.nodes.new("ShaderNodeBump")
        n.inputs["Scale"].default_value = scale
        n.inputs["Detail"].default_value = 6
        u.inputs["Strength"].default_value = bump
        u.inputs["Distance"].default_value = .01
        t.links.new(o.outputs["Object"], n.inputs["Vector"])
        t.links.new(n.outputs[0], u.inputs["Height"])
        t.links.new(u.outputs[0], b.inputs["Normal"])
    return m


def wood(name, axis):
    m = mat(name, rough=.42, coat=.25)
    t = m.node_tree
    p, n, r, g = (t.nodes.new(k) for k in ("ShaderNodeMapping", "ShaderNodeTexNoise", "ShaderNodeValToRGB", "ShaderNodeNewGeometry"))
    grain = [34, 34, 34]
    grain[axis] = 1.6
    p.inputs["Scale"].default_value = grain
    for k, v in (("Scale", 1), ("Detail", 8), ("Roughness", .62), ("Distortion", .6)):
        n.inputs[k].default_value = v
    dark, light = r.color_ramp.elements
    dark.position, dark.color = .32, (*linear("#B9742F"), 1)
    light.position, light.color = .68, (*linear("#DDA056"), 1)
    t.links.new(g.outputs["Position"], p.inputs["Vector"])
    t.links.new(p.outputs[0], n.inputs["Vector"])
    t.links.new(n.outputs[0], r.inputs[0])
    t.links.new(r.outputs[0], shader(m).inputs["Base Color"])
    return m


CLOTH = {"knit": 1.3289867917934695, "nylon": 1.3784578312204618, "folds": 1.592100231503931}  # how deep each was, from room_pictures.py


def cloth(m, fold=.55, creased=.0125, weave="knit", size=.020, deep=.00055):
    """The game's own cloth: folds, and the weave over them."""
    t, b = m.node_tree, shader(m)
    new = t.nodes.new
    for l in list(b.inputs["Normal"].links):
        t.links.remove(l)
    where, who, apart, moved = new("ShaderNodeTexCoord"), new("ShaderNodeObjectInfo"), new("ShaderNodeVectorMath"), new("ShaderNodeVectorMath")
    apart.operation, moved.operation = "SCALE", "ADD"
    apart.inputs[0].default_value = (1, .7, 1.3)
    t.links.new(who.outputs["Random"], apart.inputs["Scale"])
    t.links.new(where.outputs["Object"], moved.inputs[0])
    t.links.new(apart.outputs[0], moved.inputs[1])
    last = None
    for name, s, d in (("folds", fold, creased), (weave, size, deep)):
        p, i, u = new("ShaderNodeVectorMath"), new("ShaderNodeTexImage"), new("ShaderNodeBump")
        p.operation = "SCALE"
        p.inputs["Scale"].default_value = 1 / s
        i.image = picture(f"feel-{name}.png", True)
        i.projection, i.projection_blend = "BOX", .3
        u.inputs["Strength"].default_value = 1
        u.inputs["Distance"].default_value = d * CLOTH[name]
        t.links.new(moved.outputs[0], p.inputs[0])
        t.links.new(p.outputs[0], i.inputs["Vector"])
        t.links.new(i.outputs[0], u.inputs["Height"])
        if last:
            t.links.new(last, u.inputs["Normal"])
        last = u.outputs[0]
    t.links.new(last, b.inputs["Normal"])
    b.inputs["Roughness"].default_value = .92
    b.inputs["Sheen Weight"].default_value = .3
    b.inputs["Sheen Roughness"].default_value = .5


# ---------------------------------------------------------------- the gear, off the game's own player

def dress(ob, colours):
    for m in ob.data.materials:
        n, b = m.name.split(".")[0], shader(m)
        if n in colours:
            b.inputs["Base Color"].default_value = (*linear(colours[n]), 1)
        if n == "Helmet":
            b.inputs["Roughness"].default_value = .22
            b.inputs["Coat Weight"].default_value = .6
        if n in ("Pants", "Socks"):
            cloth(m, .50, .0085, "nylon", .012, .00035)
        if n == "Jersey":
            cloth(m)


X, Y, Z = (1, 0, 0), (0, 1, 0), (0, 0, 1)
PLAIN = {"Helmet": "#101114", "Gloves": "#15161a", "Rolls": "#15161a", "Cuffs": "#b9bcc2", "Holders": "#c9ccd2", "Skates": "#0c0d10", "Pants": "#16171b", "Socks": "#16171b", "Jersey": "#1a1b20"}


def posed(bends, keep_rig=False):
    rig, near, far = men.skater()
    dress(near, PLAIN)
    for bone, axis, degrees in bends:
        men.bend(rig, bone, axis, degrees)
    me = bpy.data.meshes.new_from_object(near.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    names = [m.name.split(".")[0] for m in near.data.materials]
    for o in (near, far, rig):
        bpy.data.objects.remove(o)
    return me, names


def cut(source, keep, test=None):
    me, names = source
    me = me.copy()
    b = bmesh.new()
    b.from_mesh(me)
    bmesh.ops.delete(b, geom=[f for f in b.faces if names[f.material_index] not in keep or (test and not test(f.calc_center_median()))], context="FACES")
    b.to_mesh(me)
    b.free()
    return me


def standing(me, turn=None):
    """Its middle at nought, and standing on it."""
    if turn:
        me.transform(turn)
    v = [q.co for q in me.vertices]
    low, high = (Vector([pick(c[k] for c in v) for k in range(3)]) for pick in (min, max))
    me.transform(Matrix.Translation((-(low.x + high.x) / 2, -(low.y + high.y) / 2, -low.z)))
    return me


def film(width, height, samples):
    scene.render.engine = "CYCLES"
    c = scene.cycles
    c.samples, c.use_denoising, c.max_bounces, c.sample_clamp_indirect = samples, True, 8, 6
    p = bpy.context.preferences.addons["cycles"].preferences
    p.compute_device_type = "OPTIX"
    p.get_devices()
    for d in p.devices:
        d.use = d.type == "OPTIX"
    c.device, c.denoiser = "GPU", "OPTIX"
    scene.render.resolution_x, scene.render.resolution_y = width, height
    scene.view_settings.view_transform, scene.view_settings.look, scene.view_settings.exposure = "AgX", "AgX - Punchy", .25


def camera(at, look, lens, shift=(0, 0)):
    c = bpy.data.cameras.new("camera")
    o = bpy.data.objects.new("camera", c)
    things.objects.link(o)
    scene.camera = o
    c.clip_start, c.lens = .05, lens
    c.shift_x, c.shift_y = shift
    o.location = at
    o.rotation_euler = (Vector(look) - Vector(at)).to_track_quat("-Z", "Y").to_euler()
    bpy.context.view_layer.update()
    return o


def world(colour, power=1):
    scene.world = bpy.data.worlds.new("world")
    scene.world.use_nodes = True
    back = scene.world.node_tree.nodes["Background"]
    back.inputs[0].default_value, back.inputs[1].default_value = (*colour, 1), power


# ---------------------------------------------------------------- Blender's film, as a table

if VIEW == "look":
    N = 48
    t = np.arange(N) / (N - 1)
    light = 2 ** (t * 14 - 9) - 2 ** -9  # (Room.shader undoes this)
    r = np.zeros((N, N * N, 4), np.float32)
    r[..., 3] = 1
    r[..., 0] = np.tile(light, N)[None, :]
    r[..., 1] = light[:, None]
    r[..., 2] = np.repeat(light, N)[None, :]
    i = bpy.data.images.new("look", N * N, N, float_buffer=True, is_data=False)
    i.colorspace_settings.name = "Linear Rec.709"
    i.pixels.foreach_set(r.ravel())
    film(16, 16, 1)
    scene.render.image_settings.file_format, scene.render.image_settings.color_mode, scene.render.image_settings.color_depth = "PNG", "RGB", "16"
    i.save_render(os.path.join(OUT, "look.png"), scene=scene)
    sys.exit()

# ---------------------------------------------------------------- those who came before, in black and white

if VIEW == "portraits":
    film(480, 600, 200)
    scene.view_settings.look = "AgX - Greyscale" if "AgX - Greyscale" in [k.name for k in scene.view_settings.bl_rna.properties["look"].enum_items] else "None"
    world((.35, .35, .36), .35)
    for power, at in ((420, (-2.4, -3.4, 3.2)), (420, (2.6, 1.6, 2.8)), (40, (3, -3, 1.6))):
        l = bpy.data.lights.new("l", "AREA")
        l.energy, l.size = power, 1.2
        o = bpy.data.objects.new("l", l)
        things.objects.link(o)
        o.location = at
        o.rotation_euler = (Vector((0, 0, 1.3)) - Vector(at)).to_track_quat("-Z", "Y").to_euler()
    camera((0, -4.6, 1.35), (0, 0, 1.42), 118)
    scene.view_settings.exposure = -1.1
    scene.render.image_settings.file_format, scene.render.image_settings.color_mode = "PNG", "BW"
    for k in range(8):
        across = dice.uniform(4, 14)
        man, names = posed([("UpperArm.L", Y, 36 - across * .4), ("Forearm.L", X, dice.uniform(30, 80)), ("UpperArm.R", Y, -36 + across * .4), ("Forearm.R", X, dice.uniform(30, 80)), ("Head", Z, dice.uniform(-16, 16))])
        for m in man.materials:
            if m.name.startswith("Jersey"):
                shader(m).inputs["Base Color"].default_value = (*(linear("#1a1b20") if k % 3 else linear("#c4c6ca")), 1)
        o = bpy.data.objects.new("man", man)
        things.objects.link(o)
        o.rotation_euler = (0, 0, math.radians((26, -34, 8, -16, 40, -46, 18, -4)[k]))
        s = o.modifiers.new("s", "SUBSURF")
        s.levels = s.render_levels = 1
        scene.render.filepath = os.path.join(WORK, f"portrait-{k}.png")
        bpy.ops.render.render(write_still=True)
        bpy.data.objects.remove(o)
    sys.exit()

# ---------------------------------------------------------------- the room's materials

MAPLE_X, MAPLE_Y, MAPLE_Z = wood("Maple x", 0), wood("Maple y", 1), wood("Maple z", 2)
SHELF = mat("Shelf", rough=.38, coat=.3)
LOWER = mat("Lower wall", (.62, .61, .58), .75, bump=.04)
DARK = mat("Dark", (.012, .013, .017), .5)
STEEL = mat("Chrome", (.6, .62, .65), .3, 1)
TILE = mat("Tile", (.72, .71, .69), .85, bump=.05, scale=120)
PANEL = mat("Panel light", emit=(1, .95, .88), power=15)
LAMP = mat("Lamp", emit=(1, .86, .66), power=30)
FRAME = mat("Frame", (.02, .02, .022), .4)
GLASS = mat("Screen", (0, 0, 0), .2)
CARPET = mat("Carpet", rough=.96, bump=.3, scale=220, sheen=.2)
SHIRT = mat("Sweater", rough=.85)
cloth(SHIRT)
TAG = mat("Name", rough=.4)
PORTRAITS = [mat(f"Portrait {k}", rough=.3, img=f"portrait-{k}.png") for k in range(8)]
PLAQUES = [mat(f"Plaque {k}", rough=.35, metal=.3, img=f"plaque-{k}.png") for k in range(24)]
paints["shelf"].append(SHELF)
paints["shirt"] += [SHIRT, TAG]
wear = CARPET.node_tree.nodes.new("ShaderNodeTexImage")
wear.image = picture("carpet.png", True)


def box(x0, x1, y0, y1, z0, z1, m, parent=None, bevel=.004):
    me, b = bpy.data.meshes.new("box"), bmesh.new()
    bmesh.ops.create_cube(b, size=1)
    for v in b.verts:
        v.co = Vector(((x0 + x1) / 2 + v.co.x * (x1 - x0), (y0 + y1) / 2 + v.co.y * (y1 - y0), (z0 + z1) / 2 + v.co.z * (z1 - z0)))
    if bevel:
        bmesh.ops.bevel(b, geom=b.edges[:], offset=bevel, segments=2, affect="EDGES")
    b.to_mesh(me)
    b.free()
    me.materials.append(m)
    o = bpy.data.objects.new("box", me)
    things.objects.link(o)
    o.parent = parent
    return o


def quad(points, m, parent=None, uv=((0, 0), (1, 0), (1, 1), (0, 1))):
    me = bpy.data.meshes.new("quad")
    me.from_pydata(points, [], [(0, 1, 2, 3)])
    layer = me.uv_layers.new()
    for k in range(4):
        layer.data[k].uv = uv[k]
    me.materials.append(m)
    o = bpy.data.objects.new("quad", me)
    things.objects.link(o)
    o.parent = parent
    return o


def disc(radius, depth, m, segments=32):
    me, b = bpy.data.meshes.new("disc"), bmesh.new()
    bmesh.ops.create_cone(b, cap_ends=True, segments=segments, radius1=radius, radius2=radius, depth=depth)
    b.to_mesh(me)
    b.free()
    me.materials.append(m)
    o = bpy.data.objects.new("disc", me)
    things.objects.link(o)
    return o


def put(me, at, parent, turn=0, smooth=True):
    o = bpy.data.objects.new("gear", me)
    things.objects.link(o)
    o.parent, o.location, o.rotation_euler = parent, at, (0, 0, turn)
    if smooth:
        s = o.modifiers.new("s", "SUBSURF")
        s.levels = s.render_levels = 1
    return o


hung = posed([("UpperArm.L", Y, 33), ("Forearm.L", Y, 9), ("UpperArm.R", Y, -33), ("Forearm.R", Y, -9)])
for m in hung[0].materials:
    part = {"Helmet": "helmet", "Gloves": "gloves", "Skates": "skates", "Rolls": "gloves", "Cuffs": "gloves", "Pants": "shelf"}.get(m.name.split(".")[0])
    if part:
        paints[part].append(m)
sweater = cut(hung, {"Jersey"})
sweater.transform(Matrix.Translation((0, 0, -.27)) @ Matrix.Diagonal((1.0, .60, 1.16, 1)) @ Matrix.Rotation(math.pi, 4, "Z"))
for f in sweater.polygons:
    f.material_index = 0
sweater.materials.clear()
sweater.materials.append(SHIRT)
helmet = standing(cut(hung, {"Helmet", "Visor"}))
pants = standing(cut(hung, {"Pants"}), Matrix.Diagonal((.95, .7, 1, 1)))
gloves = [standing(cut(hung, {"Gloves", "Cuffs", "Rolls", "Palm"}, lambda c, k=k: c.x * k > 0 and .45 < c.z < 1.25), Matrix.Rotation(math.radians(82), 4, "X")) for k in (1, -1)]
skates = standing(cut(hung, {"Skates", "Steel", "Holders"}))


def cell(i, tag):
    """A place's part of the sheet: its left, bottom, width and height."""
    across, down, fills = CELLS
    c, r = i % across, i // across
    if tag:
        h = (1 - fills) / down
        return c / across, r * h, 1 / across, h
    h = fills / down
    return c / across, 1 - fills + r * h, 1 / across, h


# ---------------------------------------------------------------- two long benches, bowing out and closing toward the far end

def wall(y):
    return 4.55 * math.sqrt(max(0, 1 - (y / 6.1) ** 2))


right = [Vector((wall(y), y)) for y in (-4.9 + 10.0 * k / 80 for k in range(81))]
left = [Vector((-p.x, p.y)) for p in right]


def inward(line, k):
    a, b = line[max(0, k - 1)], line[min(len(line) - 1, k + 1)]
    t = (b - a).normalized()
    n = Vector((-t.y, t.x))
    return n if n.dot(-line[k]) > 0 else -n


def sweep(line, profile, m, closed=True):
    """A shape (out from the wall, up) carried along it."""
    n, verts = len(profile), []
    for k, p in enumerate(line):
        q = inward(line, k)
        verts += [(p.x + q.x * d, p.y + q.y * d, z) for d, z in profile]
    faces = [(k * n + j, k * n + (j + 1) % n, (k + 1) * n + (j + 1) % n, (k + 1) * n + j) for k in range(len(line) - 1) for j in range(n if closed else n - 1)]
    if closed:
        faces += [tuple(range(n)), tuple((len(line) - 1) * n + j for j in range(n))]
    me = bpy.data.meshes.new("sweep")
    me.from_pydata(verts, [], faces)
    if closed:
        b = bmesh.new()
        b.from_mesh(me)
        bmesh.ops.recalc_face_normals(b, faces=b.faces[:])
        b.to_mesh(me)
        b.free()
    me.materials.append(m)
    o = bpy.data.objects.new("sweep", me)
    things.objects.link(o)
    if closed:
        v = o.modifiers.new("b", "BEVEL")
        v.width, v.segments, v.limit_method = .008, 2, "ANGLE"


def along(line, s):
    for k in range(len(line) - 1):
        d = (line[k + 1] - line[k]).length
        if s <= d or k == len(line) - 2:
            return line[k].lerp(line[k + 1], s / d), inward(line, k)
        s -= d


def places(line, first, start):
    for k in range(BAYS):
        i = first + k
        dice.seed(i * 7 + 1)
        p, q = along(line, start + BAY * (k + .5))
        e = bpy.data.objects.new("place", None)
        things.objects.link(e)
        e.location, e.rotation_euler = (p.x, p.y, 0), (0, 0, math.atan2(q.y, q.x) + math.pi / 2)  # (so -Y is into the room)
        for x in (-BAY / 2, BAY / 2) if k == BAYS - 1 else (-BAY / 2,):
            box(x - .008, x + .008, -.46, 0, 1.70, 2.06, SHELF, e, .002)
        l, b, w, h = cell(i, True)
        quad([(-.28, -.4765, 1.648), (.28, -.4765, 1.648), (.28, -.4765, 1.732), (-.28, -.4765, 1.732)], TAG, e, ((l, b), (l + w, b), (l + w, b + h), (l, b + h)))
        put(helmet, (dice.uniform(-.1, .1), -.25, 2.06), e, dice.uniform(-.3, .3))
        for j, g in enumerate(gloves):
            put(g, (-.27 + .17 * j, -.27, 1.73), e, dice.uniform(-.3, .3))
        put(skates, (.17, -.24, 1.73), e, dice.uniform(-.3, .3))
        put(pants, (.16, -.13, 1.02), e, dice.uniform(-.2, .2), smooth=False)
        box(-.012, .012, -.42, -.40, 1.60, 1.70, STEEL, e, .003)
        own = sweater.copy()
        l, b, w, h = cell(i, False)
        for d in own.uv_layers.active.data:
            d.uv = (l + (d.uv.x % 1.0001) * w, b + min(max(d.uv.y, 0), 1) * h)
        put(own, (0, -.40, 0), e, dice.uniform(-.28, .28))
        o = disc(.045, .02, DARK, 24)
        o.parent, o.location, o.rotation_euler = e, (0, -.622, .22), (math.radians(90 - 15.6), 0, 0)
        low, high = 2.33, 2.80
        for j, s in enumerate((-.215, .215)):
            if first == 0:  # those who came before
                box(s - .205, s + .205, -.02, -.004, low - .012, high + .012, FRAME, e, 0)
                quad([(s - .19, -.021, low), (s + .19, -.021, low), (s + .19, -.021, high), (s - .19, -.021, high)], PORTRAITS[(2 * k + j) % 8], e)
            else:  # and the teams they were
                box(s - .19, s + .19, -.02, -.004, low, high, STEEL, e, 0)
                quad([(s - .18, -.022, low + .01), (s + .18, -.022, low + .01), (s + .18, -.022, high - .01), (s - .18, -.022, high - .01)], PLAQUES[2 * k + j], e)


flat = lambda d0, d1, z0, z1: [(d0, z0), (d1, z0), (d1, z1), (d0, z1)]
for line in (right, left):
    sweep(line, [(0, 0), (0, 1.78)], LOWER, False)
    sweep(line, [(0, 1.78), (0, 3.3)], MAPLE_Y, False)
    sweep(line, [(0, 0), (.56, 0), (.68, .43), (.70, .47), (0, .47)], MAPLE_Y)
    for a in (flat(0, .46, 1.70, 1.73), flat(0, .46, 2.03, 2.06), flat(.45, .475, 1.645, 1.735), flat(.45, .47, 2.02, 2.075)):
        sweep(line, a, SHELF)
start = sum((right[k + 1] - right[k]).length for k in range(80)) - BAYS * BAY - .12
places(left, 0, start)
places(right, BAYS, start)
quad([(-5, -7, 0), (5, -7, 0), (5, 6.5, 0), (-5, 6.5, 0)], CARPET)

# The far end: a screen over cabinets.
half = wall(FAR) + .05
quad([(-half, FAR, 0), (half, FAR, 0), (half, FAR, 3.3), (-half, FAR, 3.3)], MAPLE_X)
box(-1.72, 1.72, FAR - .42, FAR, 0, .86, MAPLE_X)
box(-1.75, 1.75, FAR - .44, FAR, .86, .90, DARK)
for j in range(1, 8):
    x = -1.72 + .43 * j
    box(x - .004, x + .004, FAR - .424, FAR - .41, .04, .84, DARK, bevel=0)
box(-SCREEN[0] - .06, SCREEN[0] + .06, FAR - .10, FAR - .02, SCREEN[1] - .06, SCREEN[2] + .06, FRAME)
screen = [(-SCREEN[0], FAR - .103, SCREEN[1]), (SCREEN[0], FAR - .103, SCREEN[1]), (SCREEN[0], FAR - .103, SCREEN[2]), (-SCREEN[0], FAR - .103, SCREEN[2])]
quad(screen, GLASS)
quad([(5, -5.6, 0), (-5, -5.6, 0), (-5, -5.6, 3.3), (5, -5.6, 3.3)], MAPLE_X)

# The ceiling: wood, with an oval let into it, and lettering round the oval.
RX, RY, CY, N = 2.75, 4.0, .35, 128
verts, faces = [], []
for k in range(N):
    c, s = math.cos(2 * math.pi * k / N), math.sin(2 * math.pi * k / N)
    t = min(5 / max(abs(c), 1e-6), 6.6 / max(abs(s), 1e-6))
    verts += [(RX * c, CY + RY * s, SOFFIT), (c * t, s * t, SOFFIT)]
    faces.append((2 * k, 2 * k + 1, (2 * k + 3) % (2 * N), (2 * k + 2) % (2 * N)))
me = bpy.data.meshes.new("soffit")
me.from_pydata(verts, [], faces)
me.materials.append(MAPLE_X)
things.objects.link(bpy.data.objects.new("soffit", me))
verts = [(RX * math.cos(2 * math.pi * k / N), CY + RY * math.sin(2 * math.pi * k / N), SOFFIT + up) for k in range(N) for up in (0, .36)]
me = bpy.data.meshes.new("ring")
me.from_pydata(verts, [], [(2 * k, (2 * k + 2) % (2 * N), (2 * k + 3) % (2 * N), 2 * k + 1) for k in range(N)])
layer = me.uv_layers.new()
for k in range(N):
    for j, (at, v) in enumerate(((k, 0), (k + 1, 0), (k + 1, 1), (k, 1))):
        ends = at in (N // 2, N)
        layer.data[4 * k + j].uv = ((0 if j in (1, 2) else 1) if ends else 1 - (at / (N / 2)) % 1, v)
RING = wood("Ring", 2)
t, b = RING.node_tree, shader(RING)
grain = b.inputs["Base Color"].links[0].from_socket
mix, words = t.nodes.new("ShaderNodeMix"), t.nodes.new("ShaderNodeTexImage")
mix.data_type = "RGBA"
words.image = picture("ring.png", True)
mix.inputs[7].default_value = (.012, .012, .016, 1)
t.links.new(words.outputs[0], mix.inputs[0])
t.links.new(grain, mix.inputs[6])
t.links.new(mix.outputs[2], b.inputs["Base Color"])
me.materials.append(RING)
things.objects.link(bpy.data.objects.new("ring", me))
quad([(-5, -6.6, SOFFIT + .36), (5, -6.6, SOFFIT + .36), (5, 6.6, SOFFIT + .36), (-5, 6.6, SOFFIT + .36)], TILE)
for j in range(-6, 7):
    box(-3, 3, CY + j * .62 - .008, CY + j * .62 + .008, SOFFIT + .345, SOFFIT + .362, DARK if j % 2 else STEEL, bevel=0)
for x, y in ((0, -2.6), (-1.2, -1.5), (1.2, -1.5), (0, -.4), (-1.2, .7), (1.2, .7), (0, 1.8), (-1.0, 2.7), (1.0, 2.7), (0, 3.5)):
    box(x - .52, x + .52, y - .11, y + .11, SOFFIT + .33, SOFFIT + .35, PANEL, bevel=0)

a = bpy.data.lights.new("ceiling", "AREA")
a.shape, a.size, a.size_y, a.energy, a.color = "ELLIPSE", 3.4, 6, 260, (1, .95, .88)
o = bpy.data.objects.new("ceiling", a)
things.objects.link(o)
o.location, o.visible_camera, o.visible_glossy = (0, .3, SOFFIT + .30), False, False
for side in (-1, 1):
    for j in range(8):
        y = -4.2 + j * 1.15
        x = side * (wall(y) - .95)
        if (x / RX) ** 2 + ((y - CY) / RY) ** 2 < 1.06:
            x = side * (RX * math.sqrt(max(0, 1.12 - ((y - CY) / RY) ** 2)) + .1)
        disc(.085, .012, LAMP).location = (x, y, SOFFIT - .004)
        l = bpy.data.lights.new("lamp", "SPOT")
        l.energy, l.spot_size, l.spot_blend, l.shadow_soft_size, l.color = 75, math.radians(110), .7, .09, (1, .88, .72)
        o = bpy.data.objects.new("lamp", l)
        things.objects.link(o)
        o.location = (x, y, SOFFIT - .03)
world((.02, .02, .022))

# ---------------------------------------------------------------- the pictures

HIGH = WIDE * 9 // 16
eye = {"home": lambda: camera((0, -5.3, 2.1), (0, 1.6, 1.05), 19, (.05, 0)), "team": lambda: camera((0, -5.35, 2.75), (0, .2, .25), 18, (.04, -.05))}[VIEW]()
film(WIDE, HIGH, SAMPLES)


def onto(corners):
    """The 3 x 3 that takes a point of the picture (0 to 1, from the bottom left) to one between these corners."""
    from bpy_extras.object_utils import world_to_camera_view
    rows, want = [], []
    for (u, v), at in zip(((0, 0), (1, 0), (1, 1), (0, 1)), corners):
        x, y, _ = world_to_camera_view(scene, eye, Vector(at))
        rows += [[x, y, 1, 0, 0, 0, -u * x, -u * y], [0, 0, 0, x, y, 1, -v * x, -v * y]]
        want += [u, v]
    return [float(k) for k in np.linalg.solve(np.array(rows), np.array(want))] + [1.0]


x, y, size = CREST
json.dump({"crest": onto([(x - size / 2, y - size / 2, 0), (x + size / 2, y - size / 2, 0), (x + size / 2, y + size / 2, 0), (x - size / 2, y + size / 2, 0)]), "screen": onto(screen)}, open(os.path.join(OUT, VIEW + ".json"), "w"))


def paint(which):
    """Everything the club colours in black, but for one."""
    for name, ms in paints.items():
        for m in ms:
            c = WHITE[name] if name == which else 0
            shader(m).inputs["Base Color"].default_value = (c, c, c, 1)
    t, b = CARPET.node_tree, shader(CARPET)
    if which == "carpet":
        t.links.new(wear.outputs[0], b.inputs["Base Color"])
    else:
        for l in list(b.inputs["Base Color"].links):
            t.links.remove(l)
        b.inputs["Base Color"].default_value = (0, 0, 0, 1)


def take(name):
    scene.render.image_settings.file_format, scene.render.image_settings.color_depth = "OPEN_EXR", "32"
    scene.render.image_settings.exr_codec = "ZIP"  # (nothing lost: the sheet's places are exact, or letters fray)
    scene.render.filepath = path = os.path.join(WORK, f"{VIEW}-{name}.raw.exr")
    bpy.ops.render.render(write_still=True)
    i = bpy.data.images.load(path)
    a = np.empty(WIDE * HIGH * 4, np.float32)
    i.pixels.foreach_get(a)
    bpy.data.images.remove(i)
    return a.reshape(HIGH, WIDE, 4)[..., :3]


def light(name, a):
    """Kept as half floats: Unity squeezes them on its way in."""
    i = bpy.data.images.new(name, WIDE, HIGH, float_buffer=True, is_data=True)
    i.pixels.foreach_set(np.concatenate([a, np.ones((HIGH, WIDE, 1), np.float32)], 2).astype(np.float32).ravel())
    s = scene.render.image_settings
    s.file_format, s.color_mode, s.color_depth, s.exr_codec = "OPEN_EXR", "RGB", "16", "DWAA"
    was = scene.view_settings.view_transform, scene.view_settings.look, scene.view_settings.exposure
    i.save_render(os.path.join(OUT, f"{VIEW}-{name}.exr"), scene=scene)
    scene.view_settings.view_transform, scene.view_settings.look, scene.view_settings.exposure = was
    s.color_mode = "RGBA"


def png(name, a):
    """Rows from the bottom up, 8 or 16 bits, 3 or 4 colours."""
    wide = a.dtype == np.uint16
    rows = a[::-1].astype(">u2") if wide else a[::-1]
    raw = b"".join(b"\0" + r.tobytes() for r in rows)
    chunk = lambda k, d: struct.pack(">I", len(d)) + k + d + struct.pack(">I", zlib.crc32(k + d))
    head = struct.pack(">IIBBBBB", a.shape[1], a.shape[0], 16 if wide else 8, 2 if a.shape[2] == 3 else 6, 0, 0, 0)
    open(os.path.join(OUT, f"{VIEW}-{name}.png"), "wb").write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", head) + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b""))


gear = []
if not SHEET:
    paint("")
    base = take("base")
    light("base", base)
    for name in WHITE:
        paint(name)
        added = np.maximum(take(name) - base, 0) / (WHITE[name] if name != "carpet" else .5)  # (the carpet's picture is a half where it isn't worn)
        if name in ("shelf", "carpet", "shirt"):
            light(name, added)
        else:
            gear.append(added.mean(2))

# Where the sweaters are, and which part of the sheet: things that shine with it, and nothing else in the light.
for o in list(scene.objects):
    if o.type == "LIGHT":
        bpy.data.objects.remove(o)
world((0, 0, 0))
for m in bpy.data.materials:
    if not m.use_nodes:
        continue
    t = m.node_tree
    shown = m in (SHIRT, TAG)
    t.nodes.clear()
    e, o = t.nodes.new("ShaderNodeEmission"), t.nodes.new("ShaderNodeOutputMaterial")
    e.inputs[0].default_value = (1, 1, 1, 1) if shown else (0, 0, 0, 1)
    t.links.new(e.outputs[0], o.inputs[0])
scene.cycles.samples, scene.cycles.use_denoising = 64, False
over = take("over")[..., 0].clip(0, 1)
for m in (SHIRT, TAG):
    t = m.node_tree
    uv, one, e = t.nodes.new("ShaderNodeUVMap"), t.nodes.new("ShaderNodeVectorMath"), next(n for n in t.nodes if n.type == "EMISSION")
    one.inputs[1].default_value = (0, 0, 1)
    t.links.new(uv.outputs[0], one.inputs[0])
    t.links.new(one.outputs[0], e.inputs[0])
scene.cycles.samples, scene.cycles.pixel_filter_type, scene.render.filter_size = 1, "BOX", .01
scene.cycles.use_adaptive_sampling = False
uv = take("uv").copy()
# (A little past their edges, for the points that are only partly theirs.)
for _ in range(4):
    for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
        near = np.roll(uv, (dy, dx), (0, 1))
        bare = (uv[..., 2] < .5) & (near[..., 2] > .5)
        uv[bare] = near[bare]
png("sheet", (uv.clip(0, 1) * 65535 + .5).astype(np.uint16))
if gear:
    png("gear", np.stack([(np.sqrt((g / 4).clip(0, 1)) * 255 + .5) for g in gear] + [over * 255 + .5], 2).astype(np.uint8))
print("DONE")
