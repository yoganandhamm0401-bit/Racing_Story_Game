"""Stage 5 + 7 - Rig points, physics proxies, LODs and FBX export.

Adds:
  FPP_Camera_Point, TPP_Camera_Point, TPP_LookAt_Point, COM_Point,
  Engine_Sound_Point, Headlight_Beam_L/R (spot light mounts),
  Collider_Body (convex hull, hidden), LOD1_Body / LOD2_Body merged meshes.
"""
import os
import math
import bpy
import bmesh
from mathutils import Vector, Matrix

from tyson_common import (empty, parent_keep, remove_object, mesh_from_bmesh,
                          apply_modifiers, ROOT_NAME)
import tyson_materials as M
import tyson_interior as I

LOD_SOURCES = ("Exterior_Body", "Headlights", "Taillights", "Spoiler",
               "Mirrors", "Face", "Chassis")
# small parts that disappear completely at LOD2
LOD2_SKIP = ("Decal_WO", "Spoiler_Logo", "Mirror_L_Glass", "Mirror_R_Glass",
             "Indicator_", "Reverse_Light_", "Side_Skirt_Accent",
             "Front_Splitter_Accent", "Exhaust_Tips", "Eye_L_Lid", "Eye_R_Lid")
# keep the lights that must still switch on at distance as separate objects
LOD_KEEP_SEPARATE = ()


def build_points(root, g):
    pts = {
        "FPP_Camera_Point": I.EYE,
        "TPP_Camera_Point": Vector((0.0, 5.6, 1.85)),
        "TPP_LookAt_Point": Vector((0.0, -0.4, 0.95)),
        "COM_Point": Vector((0.0, -0.08, 0.40)),
        "Engine_Sound_Point": Vector((0.0, -1.20, 0.55)),
    }
    for name, loc in pts.items():
        remove_object(name)
        e = empty(name, loc, size=0.12, kind="SPHERE" if "COM" in name else "ARROWS")
        parent_keep(e, root)
    for side, sx in (("L", 1), ("R", -1)):
        n = f"Headlight_Beam_{side}"
        remove_object(n)
        e = empty(n, (sx * 0.72, -2.12, 0.56), size=0.1, kind="SINGLE_ARROW")
        parent_keep(e, g["Headlights"])


def _collect(names, skip=()):
    out = []
    for gname in names:
        grp = bpy.data.objects.get(gname)
        if grp is None:
            continue
        for ob in grp.children_recursive:
            if ob.type != "MESH" or ob.hide_render:
                continue
            if any(ob.name.startswith(s) for s in skip):
                continue
            out.append(ob)
    return out


def merge_objects(name, objs, parent):
    """Join evaluated copies of objs into one mesh (world space)."""
    dg = bpy.context.evaluated_depsgraph_get()
    bm = bmesh.new()
    mats = []
    for ob in objs:
        me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg))
        me.transform(ob.matrix_world)
        start = len(bm.faces)
        bm.from_mesh(me)
        bm.faces.ensure_lookup_table()
        remap = []
        for m in me.materials:
            if m not in mats:
                mats.append(m)
            remap.append(mats.index(m))
        for f in bm.faces[start:]:
            if remap:
                f.material_index = remap[f.material_index]
        bpy.data.meshes.remove(me)
    remove_object(name)
    ob = mesh_from_bmesh(name, bm)
    for m in mats:
        ob.data.materials.append(m)
    parent_keep(ob, parent)
    return ob


def decimate(ob, ratio):
    mod = ob.modifiers.new("Decimate", "DECIMATE")
    mod.ratio = ratio
    mod.use_collapse_triangulate = True
    apply_modifiers(ob)


def build_lods(root):
    lod1 = merge_objects("LOD1_Body", _collect(LOD_SOURCES), root)
    decimate(lod1, 0.45)
    lod2 = merge_objects("LOD2_Body", _collect(LOD_SOURCES, LOD2_SKIP), root)
    decimate(lod2, 0.14)
    for ob in (lod1, lod2):
        for p in ob.data.polygons:
            p.use_smooth = True
    return lod1, lod2


def build_collider(root):
    src = _collect(("Exterior_Body",), ("Decal", "Glass_Door", "Spoiler"))
    pts = []
    for ob in src:
        if ob.name.startswith(("Body_Shell", "Hood", "Trunk", "Bumper", "Door_", "Glass_W", "Glass_R")):
            mw = ob.matrix_world
            pts += [mw @ v.co for i, v in enumerate(ob.data.vertices) if i % 3 == 0]
    bm = bmesh.new()
    vs = [bm.verts.new(p) for p in pts]
    bmesh.ops.convex_hull(bm, input=vs)
    loose = [v for v in bm.verts if not v.link_faces]
    bmesh.ops.delete(bm, geom=loose, context="VERTS")
    remove_object("Collider_Body")
    ob = mesh_from_bmesh("Collider_Body", bm, smooth=False)
    decimate(ob, min(1.0, 240 / max(1, len(ob.data.polygons))))
    ob.display_type = "WIRE"
    ob.hide_render = True
    parent_keep(ob, root)
    return ob


def tri_count(objs):
    dg = bpy.context.evaluated_depsgraph_get()
    n = 0
    for ob in objs:
        me = ob.evaluated_get(dg).to_mesh()
        n += sum(len(p.vertices) - 2 for p in me.polygons)
        ob.evaluated_get(dg).to_mesh_clear()
    return n


def stats(root):
    meshes = [o for o in root.children_recursive if o.type == "MESH" and not o.hide_render]
    lod0 = [o for o in meshes if not o.name.startswith(("LOD1_", "LOD2_"))
            and "_Wheel_Mesh1" not in o.name and "_Wheel_Mesh2" not in o.name]
    lod1 = [o for o in meshes if o.name.startswith("LOD1_") or "_Wheel_Mesh1" in o.name]
    lod2 = [o for o in meshes if o.name.startswith("LOD2_") or "_Wheel_Mesh2" in o.name]
    return {"LOD0_tris": tri_count(lod0), "LOD1_tris": tri_count(lod1),
            "LOD2_tris": tri_count(lod2), "LOD0_objects": len(lod0),
            "materials": len({m.name for o in lod0 for m in o.data.materials if m})}


VIEWPORT_HIDDEN = ("LOD1_Body", "LOD2_Body", "Collider_Body")


def tidy_viewport():
    """LOD1/LOD2 duplicates and the physics hull overlap the LOD0 model; keep them
    exported but hidden in the viewport so the car doesn't z-fight."""
    for ob in bpy.data.objects:
        if ob.name in VIEWPORT_HIDDEN or ob.name.endswith(("_Wheel_Mesh1", "_Wheel_Mesh2")):
            ob.hide_set(True)


def check_wheel_coverage():
    """Cast rays straight up from each tyre's top (at full bump) and from the
    fender lip region; every ray must hit bodywork, never open sky."""
    from mathutils.bvhtree import BVHTree
    from tyson_common import wheel_centers, WHEEL_R, WHEEL_W_F, WHEEL_W_R
    dg = bpy.context.evaluated_depsgraph_get()
    verts, polys = [], []
    body = _collect(("Exterior_Body", "Chassis"))
    for ob in body:
        me = ob.evaluated_get(dg).to_mesh()
        off = len(verts)
        verts += [ob.matrix_world @ v.co for v in me.vertices]
        polys += [[off + i for i in p.vertices] for p in me.polygons]
        ob.evaluated_get(dg).to_mesh_clear()
    bvh = BVHTree.FromPolygons(verts, polys)
    bump = 0.075
    report = {}
    for corner, hub in wheel_centers().items():
        w = WHEEL_W_F if corner[0] == "F" else WHEEL_W_R
        misses, total = 0, 0
        for i in range(7):
            x = hub.x + (i / 6 - 0.5) * w
            for j in range(-6, 7):
                dy = j * 0.045
                if abs(dy) >= WHEEL_R:
                    continue
                z = hub.z + bump + math.sqrt(WHEEL_R ** 2 - dy ** 2)
                hit = bvh.ray_cast(Vector((x, hub.y + dy, z + 0.002)), Vector((0, 0, 1)), 3.0)
                total += 1
                if hit[0] is None:
                    misses += 1
        # clearance between tyre top at full bump and the arch skin above it
        hit = bvh.ray_cast(Vector((hub.x, hub.y, hub.z + bump + WHEEL_R + 0.002)), Vector((0, 0, 1)), 3.0)
        report[corner] = {"rays": total, "open": misses,
                          "bump_clearance_mm": round((hit[3] if hit[0] else -1) * 1000, 1)}
    return report


def _body_bvh():
    from mathutils.bvhtree import BVHTree
    dg = bpy.context.evaluated_depsgraph_get()
    verts, polys = [], []
    for ob in _collect(("Exterior_Body", "Chassis")):
        me = ob.evaluated_get(dg).to_mesh()
        off = len(verts)
        verts += [ob.matrix_world @ v.co for v in me.vertices]
        polys += [[off + i for i in p.vertices] for p in me.polygons]
        ob.evaluated_get(dg).to_mesh_clear()
    return BVHTree.FromPolygons(verts, polys)


def check_steer_clearance(max_lock=38, bump=0.075):
    """Sweep each front tyre through +/-max_lock at rest and full bump; report
    any tyre surface point whose segment from the hub crosses bodywork/liners."""
    from tyson_common import wheel_centers, WHEEL_R, WHEEL_W_F
    bvh = _body_bvh()
    out = {}
    for corner in ("FL", "FR"):
        hub0 = wheel_centers()[corner]
        clips = 0
        for steer in range(-max_lock, max_lock + 1, 2):
            R = Matrix.Rotation(math.radians(steer), 3, "Z")
            for b in (0.0, bump):
                hub = hub0 + Vector((0, 0, b))
                for k in range(48):
                    a = 2 * math.pi * k / 48
                    for xs in (-0.5, -0.25, 0.0, 0.25, 0.5):
                        d = R @ Vector((xs * WHEEL_W_F, WHEEL_R * math.cos(a), WHEEL_R * math.sin(a)))
                        if bvh.ray_cast(hub, d.normalized(), d.length)[0] is not None:
                            clips += 1
        out[corner] = clips
    return out


def build(root, g):
    build_points(root, g)
    build_collider(root)
    build_lods(root)
    tidy_viewport()


def export_fbx(path):
    root = bpy.data.objects[ROOT_NAME]
    bpy.ops.object.select_all(action="DESELECT")
    objs = [root] + list(root.children_recursive)
    for o in objs:
        o.hide_set(False)
        o.select_set(True)
    bpy.context.view_layer.objects.active = root
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.export_scene.fbx(
        filepath=path,
        use_selection=True,
        object_types={"EMPTY", "MESH"},
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z",
        axis_up="Y",
        # Unity: import with Bake Axis Conversion OFF. (Apply Transform + Bake Axis
        # Conversion leaves every mesh rotated 270 deg on X - verified in Unity 2022.3.)
        bake_space_transform=False,
        use_mesh_modifiers=True,
        mesh_smooth_type="FACE",
        use_tspace=False,
        add_leaf_bones=False,
        bake_anim=False,
        path_mode="STRIP",
    )
    tidy_viewport()
    return path
