"""Neon Coast pedestrians, built from code in Blender (original, stylised-realistic low poly).

Run headless:  python make_people.py <out_dir> [--render]
Exports PersonA.fbx (t-shirt and shorts), PersonB.fbx (sun dress, long hair) and PersonC.fbx
(shirt and trousers). Blender axes: X right, Y forward (the way the person faces), Z up.

Hierarchy, so the game can animate a walk without skinning:
  Person (empty)
    Body            torso, hips, neck, head, hair (and a skirt)  -- rigid
    LegL / LegR     empties at the hip joints, mesh children hang down
    ArmL / ArmR     empties at the shoulders, mesh children hang down
    Marker_Front / Marker_Up  empties for orientation in the game
Material slots: Skin, Shirt, Pants, Hair, Shoes (the game recolours Shirt and Pants per person).
"""
import math
import os
import sys

import bpy  # must come first
import bmesh
from mathutils import Vector

COLORS = {"Skin": (0.72, 0.5, 0.38, 1), "Shirt": (0.2, 0.6, 0.65, 1), "Pants": (0.15, 0.17, 0.25, 1),
          "Hair": (0.08, 0.05, 0.03, 1), "Shoes": (0.9, 0.9, 0.9, 1)}


def mat(name):
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name)
        m.use_nodes = True
        b = m.node_tree.nodes["Principled BSDF"]
        b.inputs["Base Color"].default_value = COLORS[name]
        b.inputs["Roughness"].default_value = 0.7
    return m


def link(ob, parent):
    bpy.context.scene.collection.objects.link(ob)
    if parent is not None:
        ob.parent = parent
    return ob


def empty(name, parent, loc):
    e = bpy.data.objects.new(name, None)
    e.location = loc
    return link(e, parent)


def mesh_obj(name, bm, material, parent, loc=(0, 0, 0)):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me); bm.free()
    for p in me.polygons:
        p.use_smooth = True
    ob = bpy.data.objects.new(name, me)
    ob.data.materials.append(mat(material))
    ob.location = loc
    return link(ob, parent)


def limb(name, top, bottom, r_top, r_bottom, material, parent, segs=10):
    """Tapered round limb from z=top down to z=bottom, in the parent's space (x, y from top)."""
    bm = bmesh.new()
    depth = top[2] - bottom[2]
    bmesh.ops.create_cone(bm, cap_ends=True, segments=segs, radius1=r_bottom, radius2=r_top, depth=depth)
    for v in bm.verts:
        v.co.z += (top[2] + bottom[2]) / 2
        v.co.x += top[0]; v.co.y += top[1]
    return mesh_obj(name, bm, material, parent)


def ellipsoid(name, center, radii, material, parent, segs=14, rings=10):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=segs, v_segments=rings, radius=1.0)
    for v in bm.verts:
        v.co = Vector((v.co.x * radii[0] + center[0], v.co.y * radii[1] + center[1], v.co.z * radii[2] + center[2]))
    return mesh_obj(name, bm, material, parent)


def rounded_box(name, center, size, material, parent, cuts=2):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.subdivide_edges(bm, edges=bm.edges[:], cuts=cuts, use_grid_fill=True)
    # push towards a superellipse so it reads as a soft torso, not a crate
    for v in bm.verts:
        x, y, z = v.co.x * 2, v.co.y * 2, v.co.z * 2
        k = (abs(x) ** 3 + abs(y) ** 3) ** (1 / 3)
        if k > 0:
            f = 1.0 / max(k, 1e-6) ** 0.35
            x *= f; y *= f
        v.co = Vector((x * size[0] / 2 + center[0], y * size[1] / 2 + center[1], z * size[2] / 2 + center[2]))
    return mesh_obj(name, bm, material, parent)


def loft(name, rings, material, parent, segs=16):
    """Closed tube through elliptical rings [(z, rx, ry, y_offset)], capped at both ends."""
    bm = bmesh.new()
    loops = []
    for z, rx, ry, yo in rings:
        loop = []
        for i in range(segs):
            a = 2 * math.pi * i / segs
            loop.append(bm.verts.new((math.cos(a) * rx, math.sin(a) * ry + yo, z)))
        loops.append(loop)
    for a, b in zip(loops, loops[1:]):
        for i in range(segs):
            j = (i + 1) % segs
            bm.faces.new((a[i], a[j], b[j], b[i]))
    bm.faces.new(list(reversed(loops[0])))
    bm.faces.new(loops[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    return mesh_obj(name, bm, material, parent)


def person(name, sleeves="short", legs="shorts", hair="short", skirt=False, build=1.0):
    root = bpy.data.objects.new(name, None); link(root, None)
    body = bpy.data.objects.new("Body", None); link(body, root)
    w = build
    # torso and hips
    # tapered torso: waist, chest, rounded shoulders (reads as a person, not a box)
    loft("Torso", [(0.99, 0.15 * w, 0.095 * w, 0.0), (1.08, 0.142 * w, 0.092 * w, 0.0),
                   (1.2, 0.152 * w, 0.1 * w, 0.008), (1.3, 0.168 * w, 0.108 * w, 0.012),
                   (1.4, 0.172 * w, 0.1 * w, 0.0), (1.46, 0.13 * w, 0.08 * w, -0.005),
                   (1.5, 0.06, 0.05, 0.0)], "Shirt", body)
    loft("Hips", [(0.84, 0.13 * w, 0.09 * w, 0.0), (0.92, 0.158 * w, 0.1 * w, -0.005),
                  (1.0, 0.152 * w, 0.097 * w, 0.0)], "Pants" if not skirt else "Shirt", body)
    limb("Neck", (0, 0, 1.52), (0, 0, 1.43), 0.048, 0.055, "Skin", body)
    ellipsoid("Head", (0, 0.005, 1.63), (0.088, 0.105, 0.118), "Skin", body)
    ellipsoid("Nose", (0, 0.1, 1.62), (0.014, 0.02, 0.022), "Skin", body, 8, 6)
    if hair == "short":
        ellipsoid("Hair", (0, -0.012, 1.67), (0.095, 0.112, 0.09), "Hair", body)
    else:
        ellipsoid("Hair", (0, -0.015, 1.665), (0.1, 0.116, 0.1), "Hair", body)
        rounded_box("HairBack", (0, -0.07, 1.5), (0.2, 0.07, 0.3), "Hair", body)
    if skirt:
        bm = bmesh.new()
        bmesh.ops.create_cone(bm, cap_ends=True, segments=14, radius1=0.25, radius2=0.17, depth=0.42)
        for v in bm.verts:
            v.co.z += 0.72
            v.co.y *= 0.8
        mesh_obj("Skirt", bm, "Shirt", body)

    for side, sx in (("L", -1), ("R", 1)):
        # legs: pivot at the hip joint
        leg = empty("Leg" + side, root, (sx * 0.095 * w, 0, 0.92))
        thigh = "Skin" if skirt else "Pants"
        shin = "Skin" if (legs == "shorts" or skirt) else "Pants"
        if legs == "shorts" and not skirt:
            limb("Thigh", (0, 0, 0.0), (0, 0, -0.32), 0.085, 0.07, "Pants", leg)
            limb("Knee", (0, 0, -0.32), (0, 0, -0.44), 0.058, 0.052, "Skin", leg)
        else:
            limb("Thigh", (0, 0, 0.0), (0, 0, -0.44), 0.075, 0.055, thigh, leg)
        limb("Shin", (0, 0, -0.44), (0, 0, -0.85), 0.052, 0.04, shin, leg)
        bm = bmesh.new(); bmesh.ops.create_cube(bm, size=1.0)
        for v in bm.verts:
            v.co = Vector((v.co.x * 0.1, v.co.y * 0.25 + 0.045, v.co.z * 0.08 - 0.88))
        mesh_obj("Shoe", bm, "Shoes", leg)
        # arms: pivot at the shoulder
        arm = empty("Arm" + side, root, (sx * 0.215 * w, 0, 1.41))
        if sleeves == "short":
            limb("Sleeve", (0, 0, 0.02), (0, 0, -0.14), 0.058, 0.052, "Shirt", arm)
            limb("UpperArm", (0, 0, -0.14), (0, 0, -0.27), 0.043, 0.038, "Skin", arm)
        else:
            limb("UpperArm", (0, 0, 0.02), (0, 0, -0.27), 0.05, 0.043, "Shirt", arm)
        limb("Forearm", (0, 0, -0.27), (0, 0, -0.52), 0.038, 0.032, "Skin" if sleeves == "short" else "Shirt", arm)
        ellipsoid("Hand", (0, 0.005, -0.57), (0.03, 0.045, 0.06), "Skin", arm, 8, 6)
        ellipsoid("Shoulder", (0, 0, -0.025), (0.056, 0.056, 0.05), "Shirt", arm, 10, 8)

    empty("Marker_Front", root, (0, 2.0, 1.0))
    empty("Marker_Up", root, (0, 0, 3.0))
    return root


def export(root, path):
    bpy.ops.object.select_all(action="DESELECT")
    root.select_set(True)
    for c in root.children_recursive:
        c.select_set(True)
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, apply_scale_options="FBX_SCALE_ALL",
                             bake_space_transform=True, object_types={"EMPTY", "MESH"},
                             mesh_smooth_type="FACE", add_leaf_bones=False)


def render(path):
    scn = bpy.context.scene
    bpy.ops.mesh.primitive_plane_add(size=20)
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); scn.collection.objects.link(cam); scn.camera = cam
    cam.location = (2.2, 4.2, 1.5)
    cam.rotation_euler = (Vector((0, 0, 0.95)) - cam.location).to_track_quat("-Z", "Y").to_euler()
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN")); sun.data.energy = 3
    sun.rotation_euler = (math.radians(50), 0, math.radians(30)); scn.collection.objects.link(sun)
    world = bpy.data.worlds.new("W"); scn.world = world; world.use_nodes = True
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.6, 0.62, 0.7, 1)
    scn.render.engine = "CYCLES"; scn.cycles.samples = 24
    scn.render.resolution_x, scn.render.resolution_y = 640, 400
    scn.render.filepath = path
    bpy.ops.render.render(write_still=True)


if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else sys.argv[1:]
    out = args[0] if args else "."
    os.makedirs(out, exist_ok=True)
    specs = [("PersonA", dict(sleeves="short", legs="shorts", hair="short", build=1.05)),
             ("PersonB", dict(sleeves="short", legs="shorts", hair="long", skirt=True, build=0.92)),
             ("PersonC", dict(sleeves="long", legs="long", hair="short", build=1.0))]
    for name, kw in specs:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        export(person(name, **kw), os.path.join(out, name + ".fbx"))
    if "--render" in args:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        for i, (name, kw) in enumerate(specs):
            r = person(name, **kw); r.location.x = (i - 1) * 0.8
            if i == 1:
                bpy.data.objects["LegL.001" if "LegL.001" in bpy.data.objects else "LegL"].rotation_euler.x = 0.0
        render(os.path.join(out, "people_preview.png"))
    print("done")
