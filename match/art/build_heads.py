"""Looks at a head (see head.py):  blender -b -P match/art/build_heads.py -- look <folder> [mm per voxel] [name=value ...]"""
import math
import os
import sys
import time
from concurrent.futures import ThreadPoolExecutor

import bpy
import numpy as np
import openvdb
from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import head as H  # noqa: E402

ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []


def field(fn, lo, hi, mm):
    """fn over a box, worked out only near the skin: roughly everywhere, then finely in the blocks it passes through."""
    B = 8
    n = (np.ceil((hi - lo) / mm / B).astype(int)) * B
    m = n // B
    ax = [(np.arange(m[i]) + .5) * B * mm - mm / 2 + lo[i] for i in range(3)]
    rough = fn([k.astype(np.float32) for k in np.meshgrid(*ax, indexing="ij")])
    near = np.argwhere(np.abs(rough) < B * mm * 1.7)
    out = np.repeat(np.repeat(np.repeat(np.clip(rough, -4 * mm, 4 * mm), B, 0), B, 1), B, 2).astype(np.float32)
    g = np.stack(np.meshgrid(*[np.arange(B)] * 3, indexing="ij"), -1).reshape(-1, 3)

    def some(a):
        at = near[a:a + 100, None, :] * B + g[None]
        p = (at * mm + lo).astype(np.float32)
        out[at[..., 0], at[..., 1], at[..., 2]] = fn([p[..., 0], p[..., 1], p[..., 2]])
    with ThreadPoolExecutor(10) as pool:
        list(pool.map(some, range(0, len(near), 100)))
    return out


def mesh_of(fn, lo, hi, mm, name):
    """The surface where fn is nought, as a mesh in metres."""
    lo, hi = np.array(lo, float), np.array(hi, float)
    out = field(fn, lo, hi, mm)
    g = openvdb.FloatGrid(4 * mm)
    g.copyFromArray(np.clip(out, -4 * mm, 4 * mm))
    v, t, q = g.convertToPolygons(0.0, 0.0)
    v = (v * mm + lo) / 1000
    me = bpy.data.meshes.new(name)
    faces = [tuple(int(k) for k in f[::-1]) for f in list(q)] + [tuple(int(k) for k in f[::-1]) for f in list(t)]
    me.from_pydata([tuple(k) for k in v], [], faces)
    me.polygons.foreach_set("use_smooth", np.ones(len(me.polygons), bool))
    me.update()
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    return o


def skin(name="Skin"):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (.62, .39, .29, 1)
    b.inputs["Roughness"].default_value = .45
    b.inputs["Subsurface Weight"].default_value = 1
    b.inputs["Subsurface Radius"].default_value = (1, .35, .18)
    b.inputs["Subsurface Scale"].default_value = .004
    return m


def ball(side):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=64, ring_count=32, radius=H.BALL / 1000, location=(side * H.EYE[0] / 1000, H.EYE[1] / 1000, H.EYE[2] / 1000))
    o = bpy.context.object
    bpy.ops.object.shade_smooth()
    m = bpy.data.materials.new("Eye")
    m.use_nodes = True
    t = m.node_tree
    b = t.nodes["Principled BSDF"]
    b.inputs["Roughness"].default_value = .05
    tc, sep, ramp = t.nodes.new("ShaderNodeTexCoord"), t.nodes.new("ShaderNodeSeparateXYZ"), t.nodes.new("ShaderNodeValToRGB")
    t.links.new(tc.outputs["Object"], sep.inputs[0])
    mr = t.nodes.new("ShaderNodeMapRange")
    mr.inputs[1].default_value, mr.inputs[2].default_value = .0095, .0122
    t.links.new(sep.outputs[1], mr.inputs[0])
    t.links.new(mr.outputs[0], ramp.inputs[0])
    e = ramp.color_ramp.elements
    e[0].position, e[0].color = 0, (.75, .70, .66, 1)
    e[1].position, e[1].color = .40, (.70, .64, .60, 1)
    for pos, c in ((.46, (.03, .05, .07, 1)), (.60, (.10, .20, .28, 1)), (.88, (.16, .28, .36, 1)), (.905, (.002, .002, .002, 1))):
        k = e.new(pos)
        k.color = c
    t.links.new(ramp.outputs[0], b.inputs["Base Color"])
    o.data.materials.append(m)
    return o


def studio(size=(900, 1100), samples=48):
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"
    prefs = bpy.context.preferences.addons["cycles"].preferences
    prefs.compute_device_type = "OPTIX"
    prefs.get_devices()
    for d in prefs.devices:
        d.use = d.type == "OPTIX"
    sc.cycles.device = "GPU"
    sc.cycles.samples, sc.cycles.use_denoising = samples, True
    sc.render.resolution_x, sc.render.resolution_y = size
    sc.view_settings.view_transform, sc.view_settings.look = "AgX", "AgX - Medium High Contrast"
    w = bpy.data.worlds.new("W")
    sc.world = w
    w.use_nodes = True
    w.node_tree.nodes["Background"].inputs[0].default_value = (.35, .42, .55, 1)
    w.node_tree.nodes["Background"].inputs[1].default_value = .25
    for at, power, size_, colour in (((-.9, 1.2, .8), 26, .5, (1, .95, .88)), ((1.3, .6, .2), 8, .8, (.8, .88, 1)), ((.7, -1.2, .8), 30, .4, (.85, .92, 1)), ((-.9, -.9, .6), 20, .4, (1, 1, 1))):
        l = bpy.data.lights.new("L", "AREA")
        l.energy, l.size, l.color = power, size_, colour
        o = bpy.data.objects.new("L", l)
        o.location = at
        o.rotation_euler = (Vector((0, .03, -.03)) - Vector(at)).to_track_quat("-Z", "Y").to_euler()
        sc.collection.objects.link(o)


def shoot(path, turn, up=0, far=1.6, lens=175, at=(0, .01, -.018)):
    sc = bpy.context.scene
    cam = bpy.data.objects.get("Cam") or bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    if cam.name not in sc.collection.objects:
        sc.collection.objects.link(cam)
    a, e = math.radians(turn), math.radians(up)
    cam.data.lens = lens
    cam.location = Vector(at) + Vector((math.sin(a) * math.cos(e), math.cos(a) * math.cos(e), math.sin(e))) * far
    cam.rotation_euler = (Vector(at) - cam.location).to_track_quat("-Z", "Y").to_euler()
    sc.camera = cam
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)


def look(folder, mm, face, tag=""):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    t0 = time.time()
    o = mesh_of(lambda p: H.head(p, face), (-105, -112, -165), (105, 125, 122), mm, "Head")
    print("MESH", len(o.data.vertices), round(time.time() - t0, 1), "s")
    v = np.empty(len(o.data.vertices) * 3, np.float32)
    o.data.vertices.foreach_get("co", v)
    v = v.reshape(-1, 3) * 1000
    parts = {}
    q = [v[:, i] for i in range(3)]
    H.head(q, face, parts=parts)
    c = H.paint(q, face, parts)
    hair = np.maximum(.55 * H.beard_zone(q, face), .85 * H.step(6, 3.5, np.abs(q[2] - H.brow_at(np.abs(q[0]), face))) * H.step(5, 8, np.abs(q[0])) * H.step(56, 50, np.abs(q[0])) * (q[1] > 40))
    c = c * (1 - .75 * hair[:, None])
    a = o.data.color_attributes.new("Col", "FLOAT_COLOR", "POINT")
    a.data.foreach_set("color", np.concatenate([c, np.ones((len(c), 1))], 1).astype(np.float32).ravel())
    m = skin()
    n = m.node_tree.nodes.new("ShaderNodeVertexColor")
    n.layer_name = "Col"
    m.node_tree.links.new(n.outputs[0], m.node_tree.nodes["Principled BSDF"].inputs["Base Color"])
    o.data.materials.append(m)
    for s in (1, -1):
        ball(s)
    studio()
    for name, a, e in (("front", 0, 0), ("quarter", 38, 4), ("side", 90, 0)):
        shoot(os.path.join(folder, f"{tag}{name}.png"), a, e)
    print("DONE", round(time.time() - t0, 1), "s")


if __name__ == "__main__" and ARGS and ARGS[0] == "look":
    face = H.Face(**{k: float(v) for k, v in (a.split("=") for a in ARGS[3:])})
    look(os.path.abspath(ARGS[1]), float(ARGS[2]) if len(ARGS) > 2 else 1.5, face)
