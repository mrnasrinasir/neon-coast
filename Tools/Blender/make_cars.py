"""Neon Coast car models, built from code in Blender (original 1980s-inspired designs).

Run headless:  python make_cars.py <out_dir> [--render]
(with the `bpy` module from PyPI, or: blender -b -P make_cars.py -- <out_dir>)

Exports Coupe.fbx, Convertible.fbx, Saloon.fbx and Wheel.fbx. Blender axes: X right, Y forward, Z up.
Each export has two empties so the game can orient it whatever the FBX axis conversion does:
cars: "Marker_Front" (ahead of the car) and "Marker_Up" (above it);
wheel: "Marker_Axle" (along the axle, outward) and "Marker_Up".
Material slot names are mapped to game materials by the Unity scene builder:
Paint, Glass, Trim, Chrome, Head, Tail, Reverse, Interior, Tyre, Rim, Grille.
Lights are separate objects named HeadLight_*, TailLight_*, ReverseLight_* so the game can switch them.
"""
import math
import os
import sys

import bpy  # must come first: the bpy module provides bmesh and mathutils
import bmesh
from mathutils import Vector

# wheel layout shared with the game (CarController / scene builder)
WHEEL_R = 0.33
WHEEL_W = 0.24
TRACK_X = 0.82
AXLE_Y = 1.35

COLORS = {
    "Paint": (0.05, 0.55, 0.58, 1), "Glass": (0.03, 0.05, 0.07, 1), "Trim": (0.04, 0.04, 0.045, 1),
    "Chrome": (0.8, 0.8, 0.82, 1), "Head": (1, 0.97, 0.9, 1), "Tail": (0.6, 0.02, 0.02, 1),
    "Reverse": (0.85, 0.85, 0.85, 1), "Interior": (0.08, 0.08, 0.09, 1), "Tyre": (0.03, 0.03, 0.03, 1),
    "Rim": (0.7, 0.72, 0.75, 1), "Grille": (0.02, 0.02, 0.02, 1),
}


def mat(name):
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name)
        m.use_nodes = True
        bsdf = m.node_tree.nodes.get("Principled BSDF")
        if bsdf:
            bsdf.inputs["Base Color"].default_value = COLORS[name]
            bsdf.inputs["Roughness"].default_value = 0.25 if name in ("Paint", "Glass", "Chrome", "Rim") else 0.6
            bsdf.inputs["Metallic"].default_value = 0.9 if name in ("Chrome", "Rim") else 0.0
            if name in ("Head", "Tail"):
                bsdf.inputs["Emission Color"].default_value = COLORS[name]
                bsdf.inputs["Emission Strength"].default_value = 2.0
    return m


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def obj_from_bm(name, bm, material, parent=None):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    if isinstance(material, (list, tuple)):
        for m in material:
            ob.data.materials.append(mat(m))
    else:
        ob.data.materials.append(mat(material))
    if parent:
        ob.parent = parent
    return ob


def smooth(ob, angle=40):
    for p in ob.data.polygons:
        p.use_smooth = True
    bpy.context.view_layer.objects.active = ob
    ob.select_set(True)
    try:
        bpy.ops.object.shade_smooth_by_angle(angle=math.radians(angle))
    except Exception:
        pass
    ob.select_set(False)


def superellipse(t, n):
    c, s = math.cos(t), math.sin(t)
    return math.copysign(abs(c) ** (2 / n), c), math.copysign(abs(s) ** (2 / n), s)


def loft(name, stations, ring=28, material="Paint", parent=None):
    """stations: list of (y, half_width, z_bottom, z_top, exponent, tumblehome). Closed with end caps."""
    bm = bmesh.new()
    rings = []
    for (y, w, zb, zt, n, tumble) in stations:
        zc, h = (zb + zt) / 2, max((zt - zb) / 2, 1e-4)
        verts = []
        for k in range(ring):
            t = 2 * math.pi * k / ring
            cx, cy = superellipse(t, n)
            z = zc + h * cy
            x = w * cx * (1 - tumble * max(0.0, cy))
            verts.append(bm.verts.new((x, y, z)))
        rings.append(verts)
    for a, b in zip(rings, rings[1:]):
        for k in range(ring):
            bm.faces.new((a[k], a[(k + 1) % ring], b[(k + 1) % ring], b[k]))
    # caps
    for verts, rev in ((rings[0], True), (rings[-1], False)):
        c = sum((v.co for v in verts), Vector()) / len(verts)
        cv = bm.verts.new(c)
        for k in range(ring):
            f = (verts[k], verts[(k + 1) % ring], cv)
            bm.faces.new(f[::-1] if rev else f)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return obj_from_bm(name, bm, material, parent)


def box(name, center, size, material, parent=None, bevel=0.0):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    for v in bm.verts:
        v.co = Vector((v.co.x * size[0], v.co.y * size[1], v.co.z * size[2]))
    if bevel > 0:
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=2, affect="EDGES", profile=0.5)
    ob = obj_from_bm(name, bm, material, parent)
    ob.location = center
    return ob


def cylinder_x(name, center, radius, width, material, parent=None, segs=32):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, segments=segs, radius1=radius, radius2=radius, depth=width)
    for v in bm.verts:
        x, y, z = v.co
        v.co = Vector((z + center[0], y + center[1], -x + center[2]))  # axis Z -> X
    return obj_from_bm(name, bm, material, parent)


def boolean_cut(target, cutter, material_mode="TRANSFER"):
    mod = target.modifiers.new("cut", "BOOLEAN")
    mod.operation = "DIFFERENCE"
    mod.object = cutter
    mod.solver = "EXACT"
    try:
        mod.material_mode = material_mode
    except Exception:
        pass
    bpy.context.view_layer.objects.active = target
    bpy.ops.object.modifier_apply(modifier=mod.name)
    bpy.data.objects.remove(cutter, do_unlink=True)


def subdivide(ob, levels=1):
    mod = ob.modifiers.new("subd", "SUBSURF")
    mod.levels = levels
    mod.render_levels = levels
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.modifier_apply(modifier=mod.name)


def arches(body, radius=0.39):
    """Cut wheel arches; the arch faces get the Trim material (dark wheel wells)."""
    for y in (AXLE_Y, -AXLE_Y):
        c = cylinder_x("arch", (0, y, WHEEL_R), radius, 2.4, "Trim")
        boolean_cut(body, c)


def paint_roof(ob, threshold=0.8):
    """Faces of a greenhouse loft that face up become body paint (the roof); the rest stay glass."""
    if "Paint" not in [m.name for m in ob.data.materials]:
        ob.data.materials.append(mat("Paint"))
    idx = [m.name for m in ob.data.materials].index("Paint")
    for p in ob.data.polygons:
        if p.normal.z > threshold:
            p.material_index = idx


def markers(root, front_y, top_z):
    for name, loc in (("Marker_Front", (0, front_y + 1.0, 0.5)), ("Marker_Up", (0, 0, top_z + 1.0))):
        e = bpy.data.objects.new(name, None)
        e.location = loc
        bpy.context.scene.collection.objects.link(e)
        e.parent = root


def lamp_pair(prefix, y, z, x, size, material, root, rot_back=False):
    for side, sx in (("L", -1), ("R", 1)):
        box(f"{prefix}_{side}", (sx * x, y, z), size, material, root)


def common_details(root, L, rear_light_z, head_z, head_x, tail_x, head_size, tail_size, mirror=(0.9, 0.7, 0.9)):
    """Mirrors, exhaust and lamps."""
    mx, my, mz = mirror
    for sx in (-1, 1):
        box("Mirror", (sx * mx, my, mz), (0.07, 0.05, 0.035), "Paint", root, bevel=0.012)
        box("MirrorStalk", (sx * (mx - 0.06), my, mz - 0.03), (0.05, 0.015, 0.012), "Trim", root)
    box("Exhaust", (0.55, -L / 2 - 0.02, 0.3), (0.06, 0.06, 0.04), "Chrome", root)
    lamp_pair("HeadLight", L / 2 - 0.01, head_z, head_x, head_size, "Head", root)
    lamp_pair("TailLight", -L / 2 + 0.01, rear_light_z, tail_x, tail_size, "Tail", root)
    lamp_pair("ReverseLight", -L / 2 + 0.005, rear_light_z, tail_x - tail_size[0] - 0.08, (0.06, 0.02, tail_size[2]), "Reverse", root)


def doors(root, panels, x, z0, z1):
    """Door shut lines, handles and a lower crease on each side. panels: (y_front, y_rear) per door."""
    for sx in (-1, 1):
        for yf, yr in panels:
            for y in (yf, yr):
                box("DoorSeam", (sx * x, y, (z0 + z1) / 2), (0.012, 0.012, z1 - z0), "Grille", root)
            box("DoorSeamLow", (sx * x, (yf + yr) / 2, z0), (0.012, yf - yr, 0.012), "Grille", root)
            box("DoorHandle", (sx * (x + 0.006), yr + 0.16, z1 - 0.07), (0.02, 0.15, 0.028), "Chrome", root, bevel=0.006)
            box("DoorHandleRecess", (sx * (x + 0.001), yr + 0.16, z1 - 0.07), (0.012, 0.19, 0.05), "Grille", root)


def root_empty(name):
    e = bpy.data.objects.new(name, None)
    bpy.context.scene.collection.objects.link(e)
    return e


# ---------------------------------------------------------------- cars
def coupe():
    """Teal wedge sports coupe: knife-edge nose with pop-up lamp lids, straight rising beltline,
    fastback glasshouse with rear louvres, black bumpers and side strakes."""
    root = root_empty("Coupe")
    L = 4.4
    st = []
    for i in range(25):
        u = i / 24                         # 0 rear .. 1 front
        y = -L / 2 + u * L
        nose = max(0.0, (u - 0.78) / 0.22)
        tail = max(0.0, (0.06 - u) / 0.06)
        w = 0.9 * (1 - 0.14 * nose ** 2 - 0.08 * tail)
        zt = 0.84 - 0.12 * u - 0.18 * nose ** 1.6   # wedge: high tail, low nose
        zb = 0.24 + 0.08 * nose + 0.06 * tail
        st.append((y, w, zb, zt, 5.0, 0.1))
    body = loft("Body", st, material="Paint", parent=root)
    subdivide(body)
    arches(body)
    smooth(body)
    # glasshouse: fastback from the rear deck to the steep, raked windscreen
    gs = []
    for i in range(15):
        u = i / 14
        y = -1.75 + u * 2.75
        ztop = 1.17 - (max(0, u - 0.6) / 0.4) ** 1.15 * 0.44 - (max(0, 0.42 - u) / 0.42) ** 1.3 * 0.36
        w = 0.76 - 0.1 * abs(u - 0.5)
        gs.append((y, w, 0.66, max(ztop, 0.76), 3.4, 0.28))
    cab = loft("Glasshouse", gs, material="Glass", parent=root)
    paint_roof(cab, 0.93)
    smooth(cab, 25)
    for k in range(6):  # rear window louvres following the fastback
        u = (k + 0.5) / 6 * 0.4
        ztop = 1.17 - (max(0, 0.42 - u) / 0.42) ** 1.3 * 0.36
        box("Louvre", (0, -1.75 + u * 2.75, ztop + 0.012), (0.62, 0.035, 0.01), "Trim", root)
    box("BumperF", (0, L / 2 - 0.03, 0.34), (0.88, 0.07, 0.07), "Trim", root, bevel=0.02)
    box("BumperR", (0, -L / 2 + 0.02, 0.38), (0.9, 0.07, 0.08), "Trim", root, bevel=0.02)
    for sx in (-1, 1):
        for dz in (0.0, 0.05):
            box("Strake", (sx * 0.9, -0.6, 0.56 + dz), (0.012, 0.5, 0.01), "Trim", root)
        box("Sill", (sx * 0.86, 0, 0.3), (0.06, 0.95, 0.05), "Trim", root)
        box("LampLid", (sx * 0.55, 1.75, 0.6), (0.2, 0.16, 0.008), "Trim", root)  # pop-up lamp seams
        box("SpoilerPost", (sx * 0.55, -2.0, 0.78), (0.025, 0.05, 0.06), "Trim", root)
    box("Grille", (0, L / 2 - 0.04, 0.44), (0.5, 0.02, 0.025), "Grille", root)
    box("Spoiler", (0, -2.0, 0.85), (0.75, 0.12, 0.015), "Trim", root, bevel=0.008)
    doors(root, [(0.78, -0.42)], 0.905, 0.34, 0.74)
    common_details(root, L, 0.7, 0.46, 0.62, 0.55, (0.16, 0.02, 0.035), (0.26, 0.02, 0.055), mirror=(0.88, 0.85, 0.8))
    markers(root, L / 2, 1.2)
    return root


def convertible():
    """Coral convertible grand tourer: long bonnet, rounded flanks, open two-seat cockpit with a
    raked windscreen frame, twin roll hoops and a short rear deck."""
    root = root_empty("Convertible")
    L = 4.6
    st = []
    for i in range(25):
        u = i / 24
        y = -L / 2 + u * L
        nose = max(0.0, (u - 0.85) / 0.15)
        tail = max(0.0, (0.1 - u) / 0.1)
        w = 0.91 * (1 - 0.12 * nose ** 2 - 0.12 * tail ** 2)
        zt = 0.86 + 0.03 * math.sin(u * math.pi) - 0.24 * nose ** 1.8 - 0.06 * tail
        zb = 0.25 + 0.07 * nose + 0.07 * tail
        st.append((y, w, zb, zt, 4.2, 0.12))
    body = loft("Body", st, material="Paint", parent=root)
    subdivide(body)
    arches(body, 0.4)
    # open cockpit: cut a tub into the body top
    tub = box("tub", (0, -0.3, 1.0), (0.74, 0.78, 0.3), "Interior")
    boolean_cut(body, tub)
    smooth(body)
    box("Floor", (0, -0.35, 0.62), (0.72, 0.75, 0.02), "Interior", root)
    for sx in (-1, 1):
        box("Seat", (sx * 0.38, -0.45, 0.72), (0.22, 0.22, 0.08), "Interior", root, bevel=0.03)
        box("SeatBack", (sx * 0.38, -0.72, 0.95), (0.22, 0.06, 0.25), "Interior", root, bevel=0.03)
        box("Headrest", (sx * 0.38, -0.76, 1.25), (0.13, 0.05, 0.08), "Interior", root, bevel=0.03)
        # roll hoop behind each seat: two posts and a top bar
        for px in (-0.15, 0.15):
            box("HoopPost", (sx * 0.38 + px, -0.88, 1.02), (0.018, 0.018, 0.14), "Chrome", root)
        box("HoopBar", (sx * 0.38, -0.88, 1.16), (0.168, 0.018, 0.018), "Chrome", root)
    box("Dash", (0, 0.32, 0.86), (0.72, 0.12, 0.06), "Interior", root, bevel=0.02)
    # windscreen: raked glass in a chrome frame, pivoting on its base at the scuttle
    frame = root_empty("WindscreenFrame"); frame.parent = root
    frame.location = (0, 0.45, 0.9); frame.rotation_euler = (math.radians(-38), 0, 0)
    box("Windscreen", (0, 0, 0.17), (0.72, 0.008, 0.17), "Glass", frame)
    box("ScreenTop", (0, 0, 0.345), (0.74, 0.02, 0.012), "Chrome", frame)
    for sx in (-1, 1):
        box("ScreenPost", (sx * 0.73, 0, 0.17), (0.015, 0.02, 0.18), "Chrome", frame)
    box("BumperF", (0, L / 2 - 0.03, 0.38), (0.86, 0.05, 0.05), "Chrome", root, bevel=0.02)
    box("BumperR", (0, -L / 2 + 0.03, 0.42), (0.86, 0.05, 0.05), "Chrome", root, bevel=0.02)
    for sx in (-1, 1):
        box("Trim", (sx * 0.905, 0.1, 0.64), (0.012, 1.5, 0.01), "Chrome", root)
    box("Grille", (0, L / 2 - 0.02, 0.5), (0.42, 0.02, 0.07), "Grille", root)
    doors(root, [(0.35, -0.75)], 0.915, 0.34, 0.8)
    common_details(root, L, 0.66, 0.6, 0.6, 0.6, (0.14, 0.02, 0.07), (0.2, 0.02, 0.07), mirror=(0.9, 0.42, 0.95))
    markers(root, L / 2, 1.2)
    return root


def saloon():
    """White performance saloon: three-box, flat flanks with box flares, upright glasshouse with
    thick C-pillars, quad square headlamps and a rear wing."""
    root = root_empty("Saloon")
    L = 4.6
    st = []
    for i in range(25):
        u = i / 24
        y = -L / 2 + u * L
        nose = max(0.0, (u - 0.9) / 0.1)
        tail = max(0.0, (0.08 - u) / 0.08)
        boot = 1.0 if u < 0.28 else 0.0
        w = 0.9 * (1 - 0.06 * nose ** 2 - 0.05 * tail ** 2)
        zt = 0.92 - 0.05 * nose ** 1.5 - 0.02 * tail + 0.03 * boot
        zb = 0.26 + 0.06 * nose + 0.05 * tail
        st.append((y, w, zb, zt, 7.0, 0.05))
    body = loft("Body", st, material="Paint", parent=root)
    subdivide(body)
    # box flares
    for y in (AXLE_Y, -AXLE_Y):
        for sx in (-1, 1):
            box("Flare", (sx * 0.9, y, 0.58), (0.04, 0.55, 0.06), "Paint", root, bevel=0.03)
    arches(body, 0.4)
    smooth(body, 30)
    gs = []
    for i in range(13):
        u = i / 12
        y = -1.45 + u * 2.55
        ztop = 1.4 - (max(0, u - 0.7) / 0.3) ** 1.1 * 0.48 - (max(0, 0.22 - u) / 0.22) ** 1.2 * 0.4
        gs.append((y, 0.8 - 0.03 * abs(u - 0.5), 0.88, max(ztop, 0.92), 6.0, 0.18))
    cab = loft("Glasshouse", gs, material="Glass", parent=root)
    paint_roof(cab, 0.85)
    smooth(cab, 25)
    for sx in (-1, 1):  # B and C pillars
        box("BPillar", (sx * 0.74, -0.15, 1.15), (0.05, 0.06, 0.24), "Trim", root)
        box("CPillar", (sx * 0.72, -1.2, 1.08), (0.06, 0.2, 0.2), "Paint", root)
    box("Wing", (0, -2.05, 1.08), (0.82, 0.14, 0.02), "Trim", root, bevel=0.01)
    for sx in (-1, 1):
        box("WingPost", (sx * 0.6, -2.05, 1.0), (0.025, 0.06, 0.08), "Trim", root)
    box("BumperF", (0, L / 2 - 0.02, 0.37), (0.9, 0.06, 0.09), "Trim", root, bevel=0.02)
    box("BumperR", (0, -L / 2 + 0.02, 0.4), (0.9, 0.06, 0.09), "Trim", root, bevel=0.02)
    box("Grille", (0, L / 2 - 0.01, 0.66), (0.3, 0.02, 0.07), "Grille", root)
    for sx in (-1, 1):
        box("HeadLight_Inner", (sx * 0.43, L / 2 - 0.01, 0.66), (0.09, 0.02, 0.06), "Head", root)
    doors(root, [(0.85, -0.12), (-0.18, -1.05)], 0.905, 0.36, 0.86)
    common_details(root, L, 0.74, 0.66, 0.66, 0.6, (0.1, 0.02, 0.06), (0.24, 0.02, 0.08), mirror=(0.9, 0.82, 1.0))
    markers(root, L / 2, 1.4)
    return root


def wheel():
    """Tyre with a five-spoke rim. Axle along X."""
    root = root_empty("Wheel")
    tyre = cylinder_x("Tyre", (0, 0, 0), WHEEL_R, WHEEL_W, "Tyre", root, segs=40)
    mod = tyre.modifiers.new("bev", "BEVEL"); mod.width = 0.05; mod.segments = 3
    bpy.context.view_layer.objects.active = tyre; bpy.ops.object.modifier_apply(modifier="bev")
    smooth(tyre, 50)
    for side in (-1, 1):
        cylinder_x("RimDisc", (side * (WHEEL_W / 2 + 0.004), 0, 0), WHEEL_R * 0.68, 0.012, "Trim", root, segs=32)
        cylinder_x("RimLip", (side * (WHEEL_W / 2 + 0.006), 0, 0), WHEEL_R * 0.71, 0.006, "Rim", root, segs=32)
        cylinder_x("RimDish", (side * (WHEEL_W / 2 + 0.008), 0, 0), WHEEL_R * 0.62, 0.006, "Trim", root, segs=32)
        cylinder_x("Hub", (side * (WHEEL_W / 2 + 0.02), 0, 0), 0.06, 0.03, "Chrome", root, segs=16)
        for k in range(5):
            a = 2 * math.pi * k / 5
            s = box("Spoke", (side * (WHEEL_W / 2 + 0.016), 0, 0), (0.014, 0.045, WHEEL_R * 0.66), "Rim", root)
            s.rotation_euler = (a, 0, 0)
    for name, loc in (("Marker_Axle", (1.0, 0, 0)), ("Marker_Up", (0, 0, 1.0))):
        e = bpy.data.objects.new(name, None); e.location = loc
        bpy.context.scene.collection.objects.link(e); e.parent = root
    return root


def export(root, path):
    bpy.ops.object.select_all(action="DESELECT")
    root.select_set(True)
    for c in root.children_recursive:
        c.select_set(True)
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, apply_scale_options="FBX_SCALE_ALL",
                             bake_space_transform=True, object_types={"EMPTY", "MESH"},
                             mesh_smooth_type="FACE", add_leaf_bones=False, use_mesh_modifiers=True)


def render_preview(root, path, paint):
    scn = bpy.context.scene
    mat("Paint").node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = paint
    for ob in list(scn.objects):
        if ob.type in ("CAMERA", "LIGHT") or ob.name.startswith("Ground"):
            bpy.data.objects.remove(ob, do_unlink=True)
    bpy.ops.mesh.primitive_plane_add(size=40)
    g = bpy.context.active_object; g.name = "Ground"
    gm = bpy.data.materials.new("GroundMat"); gm.use_nodes = True
    gm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.35, 0.35, 0.37, 1)
    g.data.materials.append(gm)
    # wheels for the preview
    w = wheel()
    parts = [w] + list(w.children_recursive)
    for sx in (-1, 1):
        for y in (AXLE_Y, -AXLE_Y):
            for p in parts:
                if p.type != "MESH":
                    continue
                c = p.copy(); c.data = p.data; c.parent = None
                c.matrix_world = p.matrix_world.copy()
                c.location = c.location + Vector((sx * TRACK_X, y, WHEEL_R))
                if sx < 0:
                    c.location.x = sx * TRACK_X - (p.location.x)
                scn.collection.objects.link(c)
    for p in parts:
        bpy.data.objects.remove(p, do_unlink=True)
    cam_data = bpy.data.cameras.new("Cam"); cam = bpy.data.objects.new("Cam", cam_data)
    scn.collection.objects.link(cam); scn.camera = cam
    cam.location = (4.6, 5.4, 2.1)
    direction = Vector((0, 0, 0.6)) - cam.location
    cam.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
    cam_data.lens = 40
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
    sun.data.energy = 3.0; sun.rotation_euler = (math.radians(50), 0, math.radians(35))
    scn.collection.objects.link(sun)
    world = bpy.data.worlds.new("W"); scn.world = world; world.use_nodes = True
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.55, 0.6, 0.7, 1)
    world.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.8
    scn.render.engine = "CYCLES"; scn.cycles.samples = 24; scn.cycles.device = "CPU"
    scn.render.resolution_x, scn.render.resolution_y = 640, 400
    scn.render.filepath = path
    bpy.ops.render.render(write_still=True)


if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else sys.argv[1:]
    out = args[0] if args else "."
    do_render = "--render" in args
    os.makedirs(out, exist_ok=True)
    paints = {"Coupe": (0.02, 0.45, 0.48, 1), "Convertible": (0.85, 0.22, 0.16, 1), "Saloon": (0.85, 0.85, 0.82, 1)}
    for name, fn in (("Coupe", coupe), ("Convertible", convertible), ("Saloon", saloon)):
        reset()
        r = fn()
        export(r, os.path.join(out, name + ".fbx"))
        if do_render:
            render_preview(r, os.path.join(out, name + "_preview.png"), paints[name])
    reset()
    export(wheel(), os.path.join(out, "Wheel.fbx"))
    print("done")
