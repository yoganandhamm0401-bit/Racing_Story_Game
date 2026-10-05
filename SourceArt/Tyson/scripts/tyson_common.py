"""Shared constants and helpers for the Tyson WO-03 build scripts.

Conventions
-----------
* Metric units, 1 BU = 1 m.
* Car faces -Y in Blender, +Z up.  Car's LEFT side is +X.
  FBX export (Forward -Z, Up Y) turns this into Unity +Z forward, +Y up.
* All objects live in the "Tyson_WO03" collection and are parented under
  the root empty "Tyson_WO03".
"""
import bpy
import bmesh
import math
from mathutils import Vector, Matrix

# ---------------------------------------------------------------- dimensions
LENGTH = 4.45
Y_FRONT = -2.22
Y_REAR = 2.23
WHEELBASE = 2.65
AXLE_F = -1.33
AXLE_R = AXLE_F + WHEELBASE          # 1.32
TRACK_F = 1.68                        # centre-to-centre of tyres
TRACK_R = 1.70
WHEEL_R = 0.345                       # tyre outer radius
WHEEL_W_F = 0.255                     # tyre width
WHEEL_W_R = 0.285
RIM_R = 0.254                         # 20" rim
ARCH_R = 0.405                        # wheel arch cut radius (vertical)
ARCH_CZ = WHEEL_R + 0.045             # arch centre height (above the hub for bump travel)
ARCH_SY = 1.12                        # arch is 12% longer than tall: clears full lock + bump

DRIVE_SIDE = "RHD"                    # "RHD" (driver on right, -X) or "LHD"
DRIVER_X = -0.37 if DRIVE_SIDE == "RHD" else 0.37

COLL_NAME = "Tyson_WO03"
ROOT_NAME = "Tyson_WO03"


def wheel_centers():
    hx_f, hx_r = TRACK_F / 2, TRACK_R / 2
    return {
        "FL": Vector((hx_f, AXLE_F, WHEEL_R)),
        "FR": Vector((-hx_f, AXLE_F, WHEEL_R)),
        "RL": Vector((hx_r, AXLE_R, WHEEL_R)),
        "RR": Vector((-hx_r, AXLE_R, WHEEL_R)),
    }


# ---------------------------------------------------------------- scene utils
def get_collection(name=COLL_NAME, parent=None):
    coll = bpy.data.collections.get(name)
    if coll is None:
        coll = bpy.data.collections.new(name)
        (parent or bpy.context.scene.collection).children.link(coll)
    return coll


def remove_object(name):
    ob = bpy.data.objects.get(name)
    if ob is None:
        return
    data = ob.data
    bpy.data.objects.remove(ob, do_unlink=True)
    if data is not None and data.users == 0:
        if isinstance(data, bpy.types.Mesh):
            bpy.data.meshes.remove(data)
        elif isinstance(data, bpy.types.Curve):
            bpy.data.curves.remove(data)


def remove_tree(name):
    ob = bpy.data.objects.get(name)
    if ob is None:
        return
    for child in list(ob.children_recursive):
        remove_object(child.name)
    remove_object(name)


def new_object(name, data=None, coll=None, parent=None):
    remove_object(name)
    ob = bpy.data.objects.new(name, data)
    (coll or get_collection()).objects.link(ob)
    if parent is not None:
        ob.parent = parent
    return ob


def empty(name, loc=(0, 0, 0), parent=None, size=0.1, kind="PLAIN_AXES", coll=None):
    ob = new_object(name, None, coll, None)
    ob.empty_display_type = kind
    ob.empty_display_size = size
    set_world_location(ob, Vector(loc), parent)
    return ob


def set_world_location(ob, loc, parent=None):
    """Place ob at world loc; optionally parent keeping that world position."""
    ob.location = loc
    if parent is not None:
        parent_keep(ob, parent)


def parent_keep(child, parent):
    bpy.context.view_layer.update()
    mw = child.matrix_world.copy()
    child.parent = parent
    # identity parent-inverse keeps local transforms clean for FBX/Unity
    child.matrix_parent_inverse = Matrix.Identity(4)
    child.matrix_basis = parent.matrix_world.inverted() @ mw


def mesh_from_bmesh(name, bm, coll=None, parent=None, smooth=True):
    me = bpy.data.meshes.get(name)
    if me is not None and me.users == 0:
        bpy.data.meshes.remove(me)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    if smooth:
        for p in me.polygons:
            p.use_smooth = True
    return new_object(name, me, coll, parent)


def set_origin(ob, world_point):
    """Move object origin to world_point without moving geometry."""
    mw = ob.matrix_world
    local = mw.inverted() @ Vector(world_point)
    ob.data.transform(Matrix.Translation(-local))
    ob.matrix_world = mw @ Matrix.Translation(local)


def smooth_by_angle(ob, angle_deg=35):
    """Add (or update) the Smooth-by-Angle modifier to get hard panel edges."""
    for p in ob.data.polygons:
        p.use_smooth = True
    mod = ob.modifiers.get("SmoothByAngle")
    if mod is None:
        try:
            with bpy.context.temp_override(object=ob, active_object=ob,
                                           selected_objects=[ob],
                                           selected_editable_objects=[ob]):
                bpy.ops.object.shade_smooth_by_angle(angle=math.radians(angle_deg),
                                                     keep_sharp_edges=True)
            return
        except Exception:
            pass


def apply_modifiers(ob):
    dg = bpy.context.evaluated_depsgraph_get()
    ob_eval = ob.evaluated_get(dg)
    me = bpy.data.meshes.new_from_object(ob_eval)
    old = ob.data
    ob.modifiers.clear()
    ob.data = me
    if old.users == 0:
        bpy.data.meshes.remove(old)
    me.name = ob.name


def assign_material(ob, mat):
    if mat.name not in [m.name for m in ob.data.materials if m]:
        ob.data.materials.append(mat)
    idx = [m.name if m else None for m in ob.data.materials].index(mat.name)
    for p in ob.data.polygons:
        p.material_index = idx
    return idx


def mat_index(ob, mat):
    names = [m.name if m else None for m in ob.data.materials]
    if mat.name not in names:
        ob.data.materials.append(mat)
        names.append(mat.name)
    return names.index(mat.name)


# ---------------------------------------------------------------- curves
def catmull(p0, p1, p2, p3, t):
    t2, t3 = t * t, t * t * t
    return 0.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2
                  + (-p0 + 3 * p1 - 3 * p2 + p3) * t3)


def table_interp(table, x):
    """Smooth (Catmull-Rom) interpolation through sorted (x, y) pairs."""
    xs = [a for a, _ in table]
    ys = [b for _, b in table]
    if x <= xs[0]:
        return ys[0]
    if x >= xs[-1]:
        return ys[-1]
    i = 0
    while xs[i + 1] < x:
        i += 1
    t = (x - xs[i]) / (xs[i + 1] - xs[i])
    y0 = ys[i - 1] if i > 0 else 2 * ys[i] - ys[i + 1]
    y3 = ys[i + 2] if i + 2 < len(ys) else 2 * ys[i + 1] - ys[i]
    # Catmull-Rom on non-uniform knots is acceptable for these smooth tables;
    # clamp overshoot to neighbouring range for stability.
    v = catmull(y0, ys[i], ys[i + 1], y3, t)
    lo, hi = min(ys[i], ys[i + 1]), max(ys[i], ys[i + 1])
    pad = (hi - lo) * 0.35 + 1e-4
    return max(lo - pad, min(hi + pad, v))


def smoothstep(e0, e1, x):
    t = max(0.0, min(1.0, (x - e0) / (e1 - e0)))
    return t * t * (3 - 2 * t)


def lathe(profile, segments, axis="X", cap=False):
    """Revolve a list of (radius, axial) points around an axis -> bmesh."""
    bm = bmesh.new()
    rings = []
    for k in range(segments):
        a = 2 * math.pi * k / segments
        ca, sa = math.cos(a), math.sin(a)
        ring = []
        for r, h in profile:
            if axis == "X":
                co = (h, r * ca, r * sa)
            elif axis == "Y":
                co = (r * ca, h, r * sa)
            else:
                co = (r * ca, r * sa, h)
            ring.append(bm.verts.new(co))
        rings.append(ring)
    n = len(profile)
    for k in range(segments):
        r0, r1 = rings[k], rings[(k + 1) % segments]
        for i in range(n - 1):
            bm.faces.new((r0[i], r0[i + 1], r1[i + 1], r1[i]))
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    bm.normal_update()
    return bm


def box_bm(sx, sy, sz, center=(0, 0, 0), bm=None):
    bm = bm or bmesh.new()
    res = bmesh.ops.create_cube(bm, size=1.0)
    m = Matrix.Translation(center) @ Matrix.Diagonal((sx, sy, sz, 1))
    bmesh.ops.transform(bm, matrix=m, verts=res["verts"])
    return bm


def bevel_bm(bm, width, segments=2):
    bmesh.ops.bevel(bm, geom=list(bm.edges), offset=width, segments=segments,
                    affect="EDGES", profile=0.5)
    return bm
