"""Bare fists, for a man who has dropped his gloves: a palm, four fingers curled into it and a thumb over them, grown into one skin.
blender -b -P match/art/build_fists.py -- match/unity/Assets/Match/Resources/Players [preview.png]"""
import math
import os
import sys

import bpy
from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import build_models as models

OUT = sys.argv[sys.argv.index("--") + 1]
PREVIEW = sys.argv[sys.argv.index("--") + 2] if len(sys.argv) > sys.argv.index("--") + 2 else None
BIG = 1.10  # a big man's hands, and they have to read from the stands


def bone(balls, a, b, ra, rb, flat=1.0, side=None):
    """A row of balls from a to b."""
    a, b = Vector(a), Vector(b)
    n = max(2, int((b - a).length / .0045))
    for k in range(n + 1):
        q = k / n
        balls.append((a.lerp(b, q), ra + (rb - ra) * q, flat))


def fist(m):
    side, d, up = models.hand_axes(m)
    o = side(models.WRIST)
    balls = []
    at = lambda t, f, h: (t * BIG if t > 0 else t, f * BIG, h * BIG)
    # forearm and wrist, wider across than it's thick
    for f in (-.011, 0, .011):
        bone(balls, at(-.150, f * 1.5, 0), at(-.045, f * 1.2, 0), .0300, .0225)
        bone(balls, at(-.045, f * 1.2, 0), at(.008, f * 1.1, .001), .0225, .0215)
    # the back of the hand, fanning out to the knuckles
    for f, out in ((.0315, .0880), (.0105, .0915), (-.0105, .0890), (-.0310, .0830)):
        bone(balls, at(.004, f * .55, .002), at(out - .008, f, .0085), .0185, .0135)
        balls.append((Vector(at(out, f, .0105)), .0128 * BIG, 1))  # the knuckle
        # down, back in, and the tip tucked under
        fat = .0112 if f > -.02 else .0098
        bone(balls, at(out, f, .0085), at(out + .004, f * .97, -.0290), fat + .0008, fat)
        bone(balls, at(out + .004, f * .97, -.0290), at(out - .031, f * .95, -.0375), fat, fat * .95)
        bone(balls, at(out - .031, f * .95, -.0375), at(out - .040, f * .93, -.0190), fat * .95, fat * .9)
    bone(balls, at(.030, 0, -.012), at(.066, 0, -.012), .0170, .0150)  # nothing to see through where a stick would go
    bone(balls, at(.050, .022, -.010), at(.070, .022, -.012), .0130, .0120)
    # the heel of the hand, and the thumb: from the wrist, along the side, over the first two fingers
    bone(balls, at(.018, -.020, -.010), at(.050, -.024, -.012), .0165, .0140)
    bone(balls, at(.012, .017, -.007), at(.044, .040, -.018), .0165, .0142)
    bone(balls, at(.044, .040, -.018), at(.070, .034, -.0440), .0130, .0118)
    bone(balls, at(.070, .034, -.0440), at(.079, .006, -.0500), .0116, .0098)

    me = bpy.data.metaballs.new("Flesh")
    me.resolution = me.render_resolution = .0040
    me.threshold = .06
    ob = bpy.data.objects.new("Flesh", me)
    bpy.context.collection.objects.link(ob)
    for (t, f, h), r, _ in balls:
        e = me.elements.new(type="BALL")
        e.co = o + d * t + models.F * f + up * h
        e.radius = r * 1.18
        e.stiffness = 6
    bpy.context.view_layer.update()
    grown = bpy.data.meshes.new_from_object(ob.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    bpy.data.objects.remove(ob)
    hand = bpy.data.objects.new("FistL" if m > 0 else "FistR", grown)
    bpy.context.collection.objects.link(hand)
    bpy.context.view_layer.objects.active = hand
    grown.materials.clear()
    grown.materials.append(models.material("Skin"))
    for p in grown.polygons:
        p.use_smooth = True
    less = hand.modifiers.new("Less", "DECIMATE")
    less.ratio = min(1, 2600 / max(1, sum(len(p.vertices) - 2 for p in grown.polygons)))
    bpy.ops.object.select_all(action="DESELECT")
    hand.select_set(True)
    bpy.ops.object.modifier_apply(modifier="Less")
    # (one flat colour; the shader wants somewhere to look all the same)
    uv = hand.data.uv_layers.new(name="UV")
    for loop in hand.data.loops:
        v = hand.data.vertices[loop.vertex_index].co - o
        uv.data[loop.index].uv = (v.dot(models.F) * 8 + .5, v.dot(d) * 8 + .5)
    return hand


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    hands = [fist(1), fist(-1)]
    models.export("Fists", hands)
    if not PREVIEW:
        return
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"
    sc.cycles.samples = 24
    world = bpy.data.worlds.new("Sky")
    sc.world = world
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[1].default_value = 0.4
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
    sun.data.energy = 3
    sun.rotation_euler = (math.radians(40), math.radians(15), math.radians(30))
    sc.collection.objects.link(sun)
    side, d, up = models.hand_axes(1)
    at = side(models.WRIST) + d * .04
    for k, eye in enumerate((up * .7 + models.F * .25 + d * .1, d * .7 + models.F * .25, models.F * .7 - up * .15, -up * .7 + models.F * .3)):
        models.render(PREVIEW.replace(".png", f"-{k}.png"), at, at + eye, (420, 420), 85)


if __name__ == "__main__":
    main()
