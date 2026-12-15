"""Neon Coast city kit, built from code in Blender: original 1980s coastal art deco / streamline
buildings, neon word signs, palms and street props.

Run headless:  python make_city.py <out_dir> [--render]
Blender axes: X along the street, Y out of the facade (front faces +Y), Z up. Base at z = 0.
Every export carries Marker_Front (in front of the facade) and Marker_Up so the game can orient it.
Material slot names are mapped to game materials by the Unity scene builder:
Wall, Trim, Accent, Awning, Neon, NeonB, WindowLit, WindowDark, Glass, Metal, Roof, Trunk, Frond, Board.
"""
import math
import os
import random
import sys

import bpy  # must come first: provides bmesh and mathutils
import bmesh
from mathutils import Vector

COL = {
    "Wall": (0.95, 0.78, 0.8, 1), "Trim": (0.95, 0.94, 0.9, 1), "Accent": (0.16, 0.62, 0.6, 1),
    "Awning": (1.0, 0.45, 0.38, 1), "Neon": (0.1, 0.9, 1.0, 1), "NeonB": (1.0, 0.2, 0.7, 1),
    "WindowLit": (1.0, 0.8, 0.5, 1), "WindowDark": (0.05, 0.08, 0.1, 1), "Glass": (0.06, 0.1, 0.12, 1),
    "Metal": (0.5, 0.52, 0.55, 1), "Roof": (0.4, 0.4, 0.42, 1), "Trunk": (0.45, 0.35, 0.25, 1),
    "Frond": (0.2, 0.42, 0.18, 1), "Board": (0.06, 0.05, 0.08, 1),
}
EMIT = {"Neon", "NeonB", "WindowLit"}


def mat(name):
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name)
        m.use_nodes = True
        b = m.node_tree.nodes.get("Principled BSDF")
        b.inputs["Base Color"].default_value = COL[name]
        b.inputs["Roughness"].default_value = 0.2 if name in ("Glass", "WindowDark") else 0.7
        if name in EMIT:
            b.inputs["Emission Color"].default_value = COL[name]
            b.inputs["Emission Strength"].default_value = 3.0
    return m


def link(ob, parent):
    bpy.context.scene.collection.objects.link(ob)
    if parent is not None:
        ob.parent = parent
    return ob


def mesh_obj(name, bm, material, parent):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(name, me)
    ob.data.materials.append(mat(material))
    return link(ob, parent)


def box(name, c, size, material, parent, bevel=0.0, rot=None):
    """size = full extents (x, y, z); c = centre."""
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    for v in bm.verts:
        v.co = Vector((v.co.x * size[0], v.co.y * size[1], v.co.z * size[2]))
    if bevel > 0:
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=2, affect="EDGES", profile=0.5)
    ob = mesh_obj(name, bm, material, parent)
    ob.location = c
    if rot:
        ob.rotation_euler = rot
    return ob


def cyl(name, c, r, h, material, parent, segs=24, axis="Z", r2=None):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, segments=segs, radius1=r, radius2=r if r2 is None else r2, depth=h)
    if axis == "Y":
        for v in bm.verts:
            v.co = Vector((v.co.x, v.co.z, -v.co.y))
    ob = mesh_obj(name, bm, material, parent)
    ob.location = c
    for p in ob.data.polygons:
        p.use_smooth = True
    return ob


def empty(name, parent=None, loc=(0, 0, 0)):
    e = bpy.data.objects.new(name, None)
    e.location = loc
    return link(e, parent)


def markers(root, depth, height):
    empty("Marker_Front", root, (0, depth / 2 + 5, 0))
    empty("Marker_Up", root, (0, 0, height + 5))


def windows(root, x0, x1, z, h, y, rng, pane=1.5, gap=0.35, lit=0.4, axis="X"):
    """A row of panes on a facade plane (y = facade position), alternating lit and dark."""
    n = max(1, int((x1 - x0 + gap) / (pane + gap)))
    span = n * pane + (n - 1) * gap
    start = (x0 + x1) / 2 - span / 2 + pane / 2
    for i in range(n):
        x = start + i * (pane + gap)
        m = "WindowLit" if rng.random() < lit else "WindowDark"
        if axis == "X":
            box("Pane", (x, y, z), (pane, 0.06, h), m, root)
        else:
            box("Pane", (y, x, z), (0.06, pane, h), m, root)


# ---------------------------------------------------------------- buildings
def streamline_hotel(rng):
    """Four-storey streamline hotel: ribbon windows under continuous eyebrow ledges, a rounded
    corner tower with portholes, a tall central fin above the entrance, canopy over the shopfront."""
    root = empty("StreamlineHotel")
    W, D, G, F, N = 22.0, 16.0, 4.4, 3.4, 4
    H = G + F * N
    box("Body", (0, 0, H / 2), (W, D, H), "Wall", root)
    box("Parapet", (0, 0, H + 0.35), (W + 0.3, D + 0.3, 0.7), "Trim", root)
    fy = D / 2
    # shopfront
    box("Shopfront", (0, fy + 0.02, 1.8), (W - 3, 0.08, 3.0), "Glass", root)
    for x in range(-10, 11, 4):
        box("Pier", (x, fy + 0.15, G / 2), (0.6, 0.3, G), "Trim", root)
    box("Canopy", (0, fy + 1.2, G - 0.3), (W - 2, 2.4, 0.18), "Awning", root)
    box("CanopyEdge", (0, fy + 2.4, G - 0.42), (W - 2, 0.06, 0.4), "Trim", root)
    for f in range(N):
        z = G + F * f + F * 0.45
        windows(root, -W / 2 + 1.2, W / 2 - 6.5, z, 1.4, fy + 0.03, rng, lit=0.45)
        windows(root, -D / 2 + 1.2, D / 2 - 1.2, z, 1.4, -W / 2 - 0.03, rng, lit=0.35, axis="Y")
        box("Eyebrow", (0, fy + 0.45, z + 1.05), (W, 0.9, 0.14), "Trim", root)
        box("EyebrowSide", (-W / 2 - 0.45, 0, z + 1.05), (0.9, D, 0.14), "Trim", root)
    # rounded corner tower (front right) with portholes and accent rings
    tx, ty, tr = W / 2 - 1.6, fy - 1.6, 3.4
    cyl("CornerTower", (tx, ty, (H + 4) / 2), tr, H + 4, "Wall", root, segs=40)
    for z in (G, G + F * 2, H + 0.2):
        cyl("Ring", (tx, ty, z), tr + 0.15, 0.3, "Accent", root, segs=40)
    cyl("TowerCap", (tx, ty, H + 4.2), tr + 0.3, 0.4, "Trim", root, segs=40)
    for f in range(N):
        for a in (35, 75, 115):
            r = math.radians(a)
            p = (tx + math.cos(r) * (tr + 0.02), ty + math.sin(r) * (tr + 0.02), G + F * f + 1.7)
            port = cyl("Porthole", p, 0.45, 0.1, "WindowLit" if rng.random() < 0.5 else "WindowDark", root, segs=16, axis="Y")
            port.rotation_euler = (0, 0, r - math.pi / 2)
    # central fin over the entrance
    box("Fin", (-2.0, fy + 0.6, (H + 6) / 2 + 1), (0.7, 1.2, H + 4), "Trim", root)
    box("FinStep", (-2.0, fy + 0.6, H + 5.4), (1.4, 1.4, 0.8), "Accent", root)
    box("FinNeon", (-2.0, fy + 1.22, (H + 6) / 2 + 1), (0.12, 0.06, H + 2), "Neon", root)
    for x in (-6, 2, 6):
        box("RoofUnit", (x, -3, H + 1.1), (2.2, 1.6, 1.4), "Metal", root)
    markers(root, D, H)
    return root


def ziggurat(rng):
    """Six-storey symmetric deco block: vertical piers between window stacks, coloured spandrels,
    a stepped (ziggurat) parapet with a central plinth, arcade at street level."""
    root = empty("Ziggurat")
    W, D, G, F, N = 20.0, 18.0, 4.6, 3.3, 6
    H = G + F * N
    fy = D / 2
    box("Body", (0, 0, H / 2), (W, D, H), "Wall", root)
    # stepped top
    for k, (w, h) in enumerate(((W * 0.7, 1.6), (W * 0.45, 1.6), (W * 0.2, 2.4))):
        z = H + sum(x[1] for x in ((W * 0.7, 1.6), (W * 0.45, 1.6), (W * 0.2, 2.4))[:k]) + h / 2
        box("Step", (0, fy - 1.5 - k * 0.4, z), (w, 3.0, h), "Wall" if k < 2 else "Trim", root)
        box("StepTrim", (0, fy - 1.5 - k * 0.4 + 1.5, z + h / 2 - 0.1), (w + 0.2, 0.2, 0.2), "Accent", root)
    box("Cornice", (0, fy + 0.1, H - 0.2), (W + 0.4, 0.5, 0.4), "Trim", root)
    cols = 6
    pitch = W / cols
    for i in range(cols + 1):
        x = -W / 2 + i * pitch
        box("Pier", (x, fy + 0.25, (G + H) / 2), (0.7, 0.5, H - G + 0.5), "Trim", root)
    for i in range(cols):
        x = -W / 2 + (i + 0.5) * pitch
        for f in range(N):
            z = G + F * f + F * 0.5
            m = "WindowLit" if rng.random() < 0.4 else "WindowDark"
            box("Pane", (x, fy + 0.03, z), (pitch - 1.4, 0.06, F * 0.55), m, root)
            box("Spandrel", (x, fy + 0.05, z - F * 0.42), (pitch - 1.0, 0.08, 0.5), "Accent", root)
    # arcade
    for i in range(cols):
        x = -W / 2 + (i + 0.5) * pitch
        box("Bay", (x, fy + 0.02, 1.7), (pitch - 1.0, 0.08, 2.8), "Glass", root)
    box("ArcadeBeam", (0, fy + 0.3, G - 0.4), (W, 0.6, 0.8), "Trim", root)
    box("Plinth", (0, fy - 0.3, H + 5.6 + 1.0), (3.0, 1.2, 2.0), "Trim", root)
    markers(root, D, H)
    return root


def motel(rng):
    """Two-storey motel: rooms off an open upper walkway with a tube railing, stair at one end,
    flat roof with a sign pylon."""
    root = empty("Motel")
    W, D, F = 30.0, 11.0, 3.3
    H = F * 2
    fy = D / 2
    box("Body", (0, 0, H / 2), (W, D, H), "Wall", root)
    box("Roofline", (0, 0.6, H + 0.2), (W + 0.4, D + 1.6, 0.4), "Trim", root)
    box("Walkway", (0, fy + 1.0, F), (W, 2.0, 0.25), "Trim", root)
    box("Rail", (0, fy + 1.95, F + 1.0), (W, 0.06, 0.06), "Metal", root)
    for x in range(-15, 16, 2):
        box("Baluster", (x, fy + 1.95, F + 0.55), (0.05, 0.05, 0.9), "Metal", root)
    for x in range(-14, 15, 4):
        box("Post", (x, fy + 1.9, F / 2), (0.25, 0.25, F), "Trim", root)
    for floor in range(2):
        for i in range(7):
            x = -12.0 + i * 4.0
            z0 = floor * F
            box("Door", (x - 0.8, fy + 0.03, z0 + 1.1), (0.95, 0.06, 2.1), "Accent", root)
            box("Window", (x + 0.7, fy + 0.03, z0 + 1.6), (1.5, 0.06, 1.1), "WindowLit" if rng.random() < 0.5 else "WindowDark", root)
    box("Stair", (W / 2 + 1.0, fy - 1.0, F / 2), (1.6, 4.0, 0.3), "Trim", root, rot=(math.radians(35), 0, 0))
    box("Pylon", (W / 2 - 2, fy + 2.5, H + 4.0), (0.6, 0.6, 8.0), "Trim", root)
    box("PylonBoard", (W / 2 - 2, fy + 2.5, H + 6.5), (1.0, 0.4, 5.0), "Board", root)
    box("PylonNeon", (W / 2 - 2, fy + 2.74, H + 6.5), (0.12, 0.05, 4.6), "NeonB", root)
    markers(root, D, H)
    return root


def deco_tower(rng):
    """Twelve-storey deco tower: continuous vertical piers, two setbacks, a mast with neon rings."""
    root = empty("DecoTower")
    W, D, F, N = 18.0, 18.0, 3.3, 12
    H = 4.6 + F * N
    fy = D / 2

    def block(w, d, z0, z1):
        box("Block", (0, 0, (z0 + z1) / 2), (w, d, z1 - z0), "Wall", root)
        box("Band", (0, 0, z1 + 0.2), (w + 0.4, d + 0.4, 0.4), "Trim", root)
        n = int(w / 2.4)
        for i in range(n + 1):
            x = -w / 2 + i * w / n
            for face in (1, -1):
                box("Pier", (x, face * (d / 2 + 0.2), (z0 + z1) / 2), (0.45, 0.4, z1 - z0), "Trim", root)
        for i in range(n):
            x = -w / 2 + (i + 0.5) * w / n
            for f in range(int((z1 - z0 - 1) / F)):
                z = z0 + 1 + F * f + F * 0.5
                m = "WindowLit" if rng.random() < 0.35 else "WindowDark"
                box("Pane", (x, d / 2 + 0.03, z), (w / n - 0.9, 0.06, F * 0.6), m, root)

    block(W, D, 0, H * 0.66)
    block(W * 0.75, D * 0.75, H * 0.66 + 0.4, H * 0.9)
    block(W * 0.5, D * 0.5, H * 0.9 + 0.4, H)
    box("Entrance", (0, fy + 0.05, 2.2), (6, 0.1, 4.0), "Glass", root)
    box("EntranceFrame", (0, fy + 0.3, 4.5), (7, 0.6, 0.6), "Accent", root)
    cyl("Mast", (0, 0, H + 6), 0.35, 12, "Metal", root, segs=12)
    for z in (H + 3, H + 6, H + 9):
        cyl("MastRing", (0, 0, z), 0.9, 0.15, "Neon", root, segs=20)
    markers(root, D, H)
    return root


# ---------------------------------------------------------------- neon signs
def neon_word(word, vertical=False, board=True):
    """Glowing tube lettering (outline tubes from the built-in font) on a dark backing board."""
    root = empty("Sign_" + word.replace(" ", "_") + ("_V" if vertical else ""))
    letters = [word] if not vertical else [c for c in word if c != " "]
    objs = []
    for i, txt in enumerate(letters):
        cu = bpy.data.curves.new("t", "FONT")
        cu.body = txt
        cu.align_x = "CENTER"; cu.align_y = "CENTER"
        cu.size = 1.0 if not vertical else 1.3
        cu.fill_mode = "NONE"
        cu.bevel_depth = 0.085   # thick tubes so they read from the street
        cu.bevel_resolution = 2
        ob = bpy.data.objects.new("txt", cu)
        bpy.context.scene.collection.objects.link(ob)
        ob.rotation_euler = (math.radians(90), 0, math.radians(180))   # text reads correctly from +Y
        ob.location = (0, 0.12, -i * 1.15 if vertical else 0)
        bpy.context.view_layer.objects.active = ob
        ob.select_set(True)
        bpy.ops.object.convert(target="MESH")
        ob.select_set(False)
        ob.data.materials.clear(); ob.data.materials.append(mat("Neon"))
        ob.name = "Letters"
        ob.parent = root
        objs.append(ob)
    # board sized to the lettering
    bpy.context.view_layer.update()
    xs, zs = [], []
    for ob in objs:
        for c in ob.bound_box:
            w = ob.matrix_world @ Vector(c)
            xs.append(w.x); zs.append(w.z)
    x0, x1, z0, z1 = min(xs) - 0.35, max(xs) + 0.35, min(zs) - 0.3, max(zs) + 0.3
    if board:
        box("Board", ((x0 + x1) / 2, 0, (z0 + z1) / 2), (x1 - x0, 0.16, z1 - z0), "Board", root)
        t = 0.06
        for (cx, cz, sx, sz) in (((x0 + x1) / 2, z1, x1 - x0, t), ((x0 + x1) / 2, z0, x1 - x0, t),
                                 (x0, (z0 + z1) / 2, t, z1 - z0), (x1, (z0 + z1) / 2, t, z1 - z0)):
            box("Frame", (cx, 0.1, cz), (sx, 0.06, sz), "NeonB", root)
    # base the sign so its bottom-centre sits at the origin
    for ob in root.children:
        ob.location.z -= z0
        ob.location.x -= (x0 + x1) / 2
    markers(root, 0.2, z1 - z0)
    return root


# ---------------------------------------------------------------- props
def palm(rng, name="Palm", height=9.0, lean=0.8):
    """Curved ringed trunk and drooping pinnate fronds."""
    root = empty(name)
    segs = 14
    pts = []
    for i in range(segs + 1):
        t = i / segs
        pts.append(Vector((lean * t * t, 0, height * t)))
    for i in range(segs):
        a, b = pts[i], pts[i + 1]
        r0 = 0.24 - 0.09 * (i / segs)
        c = cyl("Trunk", (a + b) / 2, r0, (b - a).length + 0.02, "Trunk", root, segs=10, r2=r0 * 0.9)
        d = (b - a).normalized()
        c.rotation_euler = Vector((0, 0, 1)).rotation_difference(d).to_euler()
        cyl("Ring", a, r0 + 0.03, 0.08, "Trunk", root, segs=10)
    top = pts[-1]
    nf = 13
    for k in range(nf):
        ang = 2 * math.pi * k / nf + rng.uniform(-0.2, 0.2)
        L = rng.uniform(3.4, 4.4)
        droop = rng.uniform(0.9, 1.6)
        bm = bmesh.new()
        n = 10
        spine = []
        for j in range(n + 1):
            s = j / n
            spine.append(Vector((math.cos(ang) * L * s, math.sin(ang) * L * s, 0.6 * s - droop * s * s)))
        side = Vector((-math.sin(ang), math.cos(ang), 0))
        left, right = [], []
        for j, p in enumerate(spine):
            s = j / n
            w = 1.25 * math.sin(math.pi * min(1, s * 1.05)) + 0.08
            left.append(bm.verts.new(p + side * w - Vector((0, 0, 0.25 * w))))
            right.append(bm.verts.new(p - side * w - Vector((0, 0, 0.25 * w))))
            spine[j] = bm.verts.new(p)
        for j in range(n):
            bm.faces.new((spine[j], spine[j + 1], left[j + 1], left[j]))
            bm.faces.new((spine[j], right[j], right[j + 1], spine[j + 1]))
        f = mesh_obj("Frond", bm, "Frond", root)
        f.location = top
        for p in f.data.polygons:
            p.use_smooth = True
    for k in range(4):
        a = 2 * math.pi * k / 4
        cyl("Coconut", top + Vector((math.cos(a) * 0.25, math.sin(a) * 0.25, -0.25)), 0.14, 0.26, "Trunk", root, segs=8)
    markers(root, 1, height)
    return root


def street_lamp():
    """Art deco lamp post: fluted tapering column, ringed collar, curved arm and a lantern."""
    root = empty("DecoLamp")
    cyl("Base", (0, 0, 0.4), 0.28, 0.8, "Metal", root, segs=8)
    cyl("Column", (0, 0, 3.6), 0.12, 5.6, "Metal", root, segs=8, r2=0.08)
    for z in (0.85, 6.3):
        cyl("Collar", (0, 0, z), 0.18, 0.12, "Trim", root, segs=12)
    box("Arm", (0, 1.1, 6.6), (0.1, 2.2, 0.1), "Metal", root)
    box("ArmBrace", (0, 0.5, 6.25), (0.06, 1.0, 0.06), "Metal", root, rot=(math.radians(-35), 0, 0))
    cyl("Lantern", (0, 2.2, 6.4), 0.32, 0.5, "WindowLit", root, segs=12, r2=0.22)
    cyl("Hood", (0, 2.2, 6.72), 0.4, 0.16, "Metal", root, segs=12, r2=0.1)
    markers(root, 1, 7)
    return root


def bench():
    root = empty("Bench")
    for x in (-0.8, 0.8):
        box("Leg", (x, 0, 0.22), (0.08, 0.5, 0.44), "Metal", root)
    for k in range(3):
        box("Slat", (0, -0.15 + k * 0.15, 0.46), (1.9, 0.11, 0.04), "Accent", root)
    for k in range(2):
        box("Back", (0, -0.27, 0.7 + k * 0.17), (1.9, 0.04, 0.11), "Accent", root)
    markers(root, 0.6, 1)
    return root


def phone_booth():
    root = empty("PhoneBooth")
    box("Frame", (0, 0, 1.15), (0.9, 0.9, 2.3), "Metal", root)
    box("Glass", (0, 0.46, 1.25), (0.75, 0.04, 1.7), "Glass", root)
    box("Header", (0, 0.47, 2.15), (0.8, 0.04, 0.2), "WindowLit", root)
    box("Cap", (0, 0, 2.34), (1.0, 1.0, 0.08), "Accent", root)
    markers(root, 0.9, 2.4)
    return root


def hydrant():
    root = empty("Hydrant")
    cyl("Body", (0, 0, 0.35), 0.13, 0.7, "Awning", root, segs=10)
    cyl("Cap", (0, 0, 0.74), 0.15, 0.1, "Awning", root, segs=10, r2=0.06)
    cyl("Nozzle", (0, 0.13, 0.45), 0.06, 0.12, "Awning", root, segs=8, axis="Y")
    markers(root, 0.3, 0.8)
    return root


def bin_():
    root = empty("Bin")
    cyl("Body", (0, 0, 0.45), 0.28, 0.9, "Accent", root, segs=14)
    cyl("Lid", (0, 0, 0.93), 0.31, 0.08, "Metal", root, segs=14)
    markers(root, 0.6, 1)
    return root


# ---------------------------------------------------------------- export / preview
def export(root, path):
    bpy.ops.object.select_all(action="DESELECT")
    root.select_set(True)
    for c in root.children_recursive:
        c.select_set(True)
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, apply_scale_options="FBX_SCALE_ALL",
                             bake_space_transform=True, object_types={"EMPTY", "MESH"},
                             mesh_smooth_type="FACE", add_leaf_bones=False, use_mesh_modifiers=True)


def preview(objs, path, cam_loc, target, night=False):
    scn = bpy.context.scene
    bpy.ops.mesh.primitive_plane_add(size=300)
    g = bpy.context.active_object
    gm = bpy.data.materials.new("G"); gm.use_nodes = True
    gm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.25, 0.25, 0.27, 1)
    g.data.materials.append(gm)
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); scn.collection.objects.link(cam); scn.camera = cam
    cam.location = cam_loc
    cam.rotation_euler = (Vector(target) - Vector(cam_loc)).to_track_quat("-Z", "Y").to_euler()
    cam.data.lens = 28
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
    sun.data.energy = 0.15 if night else 3.0
    sun.rotation_euler = (math.radians(55), 0, math.radians(-30)); scn.collection.objects.link(sun)
    w = bpy.data.worlds.new("W"); scn.world = w; w.use_nodes = True
    bg = w.node_tree.nodes["Background"]
    bg.inputs["Color"].default_value = (0.05, 0.04, 0.12, 1) if night else (0.6, 0.62, 0.75, 1)
    bg.inputs["Strength"].default_value = 0.6
    scn.render.engine = "CYCLES"; scn.cycles.samples = 24; scn.cycles.device = "CPU"
    scn.render.resolution_x, scn.render.resolution_y = 960, 540
    scn.render.filepath = path
    bpy.ops.render.render(write_still=True)


def build_all(out, render):
    for sub in ("Buildings", "Signs", "Props"):
        os.makedirs(os.path.join(out, sub), exist_ok=True)
    kit = [("StreamlineHotel", streamline_hotel), ("Ziggurat", ziggurat), ("Motel", motel), ("DecoTower", deco_tower)]
    words = ["HOTEL", "MOTEL", "CORAL", "SEABREEZE", "PALM COURT", "SUNSET", "DINER", "CAFE", "LOUNGE",
             "DANCE", "ARCADE", "SURF SHOP", "VIDEO", "RADIO", "CLUB", "BAR", "NEON COAST", "DRIVE IN"]
    vertical = ["HOTEL", "CORAL", "DANCE", "CLUB", "BAR", "CAFE"]
    props = [("Palm", lambda r: palm(r)), ("PalmTall", lambda r: palm(r, "PalmTall", 12.0, 1.2)),
             ("DecoLamp", lambda r: street_lamp()), ("Bench", lambda r: bench()),
             ("PhoneBooth", lambda r: phone_booth()), ("Hydrant", lambda r: hydrant()), ("Bin", lambda r: bin_())]
    for name, fn in kit:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        export(fn(random.Random(name)), os.path.join(out, "Buildings", name + ".fbx"))
    for wd in words:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        export(neon_word(wd), os.path.join(out, "Signs", "Sign_" + wd.replace(" ", "_") + ".fbx"))
    for wd in vertical:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        export(neon_word(wd, vertical=True), os.path.join(out, "Signs", "SignV_" + wd + ".fbx"))
    for name, fn in props:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        export(fn(random.Random(name)), os.path.join(out, "Props", name + ".fbx"))
    if render:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        rng = random.Random(3)
        a = streamline_hotel(rng); a.location = (-24, 0, 0)
        b = ziggurat(rng); b.location = (0, 0, 0)
        c = motel(rng); c.location = (30, 2, 0)
        d = deco_tower(rng); d.location = (0, -30, 0)
        s = neon_word("PALM COURT"); s.location = (-24, 8.6, 5.0); s.scale = (1.6, 1.6, 1.6)
        v = neon_word("HOTEL", vertical=True); v.location = (8, 10.5, 8.0); v.rotation_euler = (0, 0, math.radians(90))
        for i, x in enumerate((-30, -18, -6, 12, 24)):
            p = palm(random.Random(i)); p.location = (x, 14, 0)
            l = street_lamp(); l.location = (x + 6, 13, 0); l.rotation_euler = (0, 0, math.radians(180))
        bn = bench(); bn.location = (-12, 12.5, 0)
        ph = phone_booth(); ph.location = (4, 12.5, 0)
        preview(None, os.path.join(out, "city_day.png"), (-8, 62, 9), (0, 0, 9))
        preview(None, os.path.join(out, "city_night.png"), (-8, 62, 9), (0, 0, 9), night=True)


if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else sys.argv[1:]
    build_all(args[0] if args else ".", "--render" in args)
    print("done")
