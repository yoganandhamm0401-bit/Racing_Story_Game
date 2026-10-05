"""Stage 1 - Exterior body of Tyson WO-03.

The body is a loft of cross-sections along Y.  Every section has the same
number of points, and each point index has a fixed meaning (rocker, belt,
glass, roof...), so panels (doors, hood, trunk, glass) can be split out
cleanly along real edge loops.
"""
import math
import bmesh
import bpy
from mathutils import Vector, Matrix

from tyson_common import (Y_FRONT, Y_REAR, AXLE_F, AXLE_R, ARCH_R, WHEEL_R,
                          ARCH_CZ, ARCH_SY,
                          table_interp, catmull, smoothstep, mesh_from_bmesh,
                          get_collection, remove_object, mat_index, new_object)
import tyson_materials as M

# ----------------------------------------------------------- profile tables
# centre-line top surface (bumper -> hood -> windshield -> roof -> deck)
T_ZTOP = [(-2.22, 0.47), (-2.16, 0.560), (-2.02, 0.650), (-1.70, 0.735),
          (-1.30, 0.792), (-1.00, 0.806), (-0.80, 0.812), (-0.55, 0.940),
          (-0.30, 1.085), (-0.10, 1.180), (0.10, 1.215), (0.40, 1.220),
          (0.70, 1.190), (1.00, 1.110), (1.30, 1.020), (1.55, 0.965),
          (1.85, 0.950), (2.05, 0.945), (2.16, 0.930), (2.23, 0.880)]
# underside
T_ZBOT = [(-2.22, 0.24), (-2.12, 0.15), (-1.95, 0.125), (-1.0, 0.12),
          (1.6, 0.12), (1.95, 0.15), (2.15, 0.22), (2.23, 0.30)]
# max half width of the lower body (wide-body flares at the axles)
T_W = [(-2.22, 0.66), (-2.15, 0.82), (-2.00, 0.925), (-1.75, 0.990),
       (-1.33, 1.010), (-1.00, 0.985), (-0.60, 0.940), (0.00, 0.930),
       (0.50, 0.950), (0.95, 0.995), (1.32, 1.010), (1.70, 0.990),
       (2.00, 0.955), (2.16, 0.905), (2.23, 0.850)]
# belt / shoulder height at the side
# front fender crest sits well above the arch top (0.77) so the wheels are covered
T_ZBELT = [(-2.22, 0.47), (-2.10, 0.600), (-1.90, 0.690), (-1.55, 0.805),
           (-1.33, 0.870), (-1.05, 0.850), (-0.80, 0.832), (-0.30, 0.840),
           (0.30, 0.870), (0.90, 0.905), (1.32, 0.935), (1.75, 0.930),
           (2.05, 0.915), (2.23, 0.850)]
# half width of the top "flat" (hood between fenders / roof / deck)
T_WT = [(-2.22, 0.36), (-2.00, 0.43), (-1.40, 0.47), (-0.80, 0.52),
        (-0.40, 0.55), (0.20, 0.555), (0.80, 0.55), (1.30, 0.56),
        (1.80, 0.58), (2.23, 0.56)]
# how far the shoulder steps in from the max width (greenhouse tumblehome)
T_INSET = [(-2.22, 0.05), (-1.33, 0.07), (-0.80, 0.09), (-0.40, 0.15),
           (0.30, 0.17), (0.90, 0.17), (1.32, 0.15), (1.70, 0.10),
           (2.23, 0.06)]

# points per segment of the half section P0..P8
SEGS = [5, 2, 4, 4, 2, 6, 4, 3]
N_HALF = sum(SEGS)            # 30 segments -> 31 points per half
# segment index landmarks (s = index of the segment between point s and s+1)
S_ROCKER_TOP = 7              # s < 7  : underside / rocker
S_BELT = 17                   # s 7..16: body side   s 17..22: greenhouse side
S_ROOF = 23                   # s >= 23: roof / hood / deck top

# panel boundary stations (grid lines are forced here)
Y_HOOD_FRONT = -1.98
Y_COWL = -0.80
Y_DOOR_FRONT = -0.88
Y_DOOR_REAR = 0.52
Y_TRUNK_FRONT = 1.58
Y_TRUNK_REAR = 2.10
Y_WS_TOP = -0.08
Y_RW_BOTTOM = 1.45
Y_RW_TOP = 0.78


def section(y):
    zb = table_interp(T_ZBOT, y)
    zt = table_interp(T_ZTOP, y)
    w = table_interp(T_W, y)
    zbelt = table_interp(T_ZBELT, y)
    wt = table_interp(T_WT, y)
    wsh = w - table_interp(T_INSET, y)
    # where the hood is lower than the shoulder we still want a fender crown
    p = [
        (0.0, zb),
        (w * 0.86, zb),
        (w - 0.035, zb + 0.10),
        (w, zb + 0.42 * (zbelt - zb)),
        (w - 0.025, zbelt - 0.055),
        (wsh, zbelt),
        (wt + (wsh - wt) * 0.28, zt - 0.10 * (zt - zbelt) + 0.012),
        (wt * 0.55, zt - 0.006),
        (0.0, zt),
    ]
    pts = [Vector(q) for q in p]
    ext = [Vector((-pts[1].x, pts[1].y))] + pts + [Vector((-pts[7].x, pts[7].y))]
    out = []
    for k, n in enumerate(SEGS):
        a, b, c, d = ext[k], ext[k + 1], ext[k + 2], ext[k + 3]
        for i in range(n):
            t = i / n
            out.append(catmull(a, b, c, d, t))
    out.append(pts[-1].copy())
    return out                         # N_HALF + 1 points (x, z)


def stations():
    ys = set()
    n = 96
    for i in range(n + 1):
        t = i / n
        # denser at the ends
        u = 0.5 - 0.5 * math.cos(math.pi * t)
        u = 0.6 * t + 0.4 * u
        ys.add(round(Y_FRONT + (Y_REAR - Y_FRONT) * u, 4))
    for y in (Y_HOOD_FRONT, Y_COWL, Y_DOOR_FRONT, Y_DOOR_REAR, Y_TRUNK_FRONT,
              Y_TRUNK_REAR, Y_WS_TOP, Y_RW_BOTTOM, Y_RW_TOP, -1.90, 2.05):
        ys.add(y)
    ys = sorted(ys)
    # drop stations closer than 1cm to a forced one
    out = []
    for y in ys:
        if out and y - out[-1] < 0.012:
            if y in (Y_HOOD_FRONT, Y_COWL, Y_DOOR_FRONT, Y_DOOR_REAR,
                     Y_TRUNK_FRONT, Y_TRUNK_REAR, Y_WS_TOP, Y_RW_BOTTOM, Y_RW_TOP):
                out[-1] = y
            continue
        out.append(y)
    return out


def build_loft():
    bm = bmesh.new()
    lay_s = bm.faces.layers.int.new("seg")
    lay_y = bm.faces.layers.float.new("ymid")
    ys = stations()
    rings = []
    for y in ys:
        half = section(y)
        loop = [(p.x, p.y) for p in half] + [(-p.x, p.y) for p in reversed(half[1:-1])]
        rings.append([bm.verts.new((x, y, z)) for x, z in loop])
    L = len(rings[0])
    for i in range(len(rings) - 1):
        r0, r1 = rings[i], rings[i + 1]
        ym = 0.5 * (ys[i] + ys[i + 1])
        for j in range(L):
            jn = (j + 1) % L
            f = bm.faces.new((r0[j], r1[j], r1[jn], r0[jn]))
            s = j if j < N_HALF else (2 * N_HALF - 1 - j)
            f[lay_s] = s
            f[lay_y] = ym
    # caps (front fascia / rear panel) - centre fans
    for ring, y, flip in ((rings[0], ys[0], True), (rings[-1], ys[-1], False)):
        c = Vector((0, 0, 0))
        for v in ring:
            c += v.co
        c /= len(ring)
        c.y = y + (-0.012 if flip else 0.012)
        cv = bm.verts.new(c)
        for j in range(L):
            a, b = ring[j], ring[(j + 1) % L]
            f = bm.faces.new((cv, b, a) if flip else (cv, a, b))
            f[lay_s] = 99
            f[lay_y] = y
    bm.normal_update()
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm


def build_raw():
    remove_object("Body_Raw")
    ob = mesh_from_bmesh("Body_Raw", build_loft())
    return ob


ARCH_X_IN = 0.60          # inner end of the arch cylinder (keeps the hood edge intact)
POCKET_X_IN = 0.46        # front steering pocket reaches further in, below the hood
POCKET_TOP = 0.70


def arch_cutters():
    """Wheel-well cavities: an X-axis cylinder under each fender plus, at the
    front, a lower box pocket so the steered tyre's inner edge clears the liner
    at full lock and full bump."""
    bm = bmesh.new()
    x_out = 1.40
    for y in (AXLE_F, AXLE_R):
        for sx in (1, -1):
            depth = x_out - ARCH_X_IN
            res = bmesh.ops.create_cone(bm, cap_ends=True, segments=48,
                                        radius1=ARCH_R, radius2=ARCH_R, depth=depth)
            m = (Matrix.Translation((sx * (ARCH_X_IN + depth / 2), y, ARCH_CZ))
                 @ Matrix.Diagonal((1, ARCH_SY, 1, 1))
                 @ Matrix.Rotation(math.radians(90), 4, "Y"))
            bmesh.ops.transform(bm, matrix=m, verts=res["verts"])
            if y == AXLE_F:
                w = ARCH_X_IN + 0.05 - POCKET_X_IN
                res = bmesh.ops.create_cube(bm, size=1.0)
                m = (Matrix.Translation((sx * (POCKET_X_IN + w / 2), y, POCKET_TOP / 2))
                     @ Matrix.Diagonal((w, 0.86, POCKET_TOP, 1)))
                bmesh.ops.transform(bm, matrix=m, verts=res["verts"])
    return bm


def cut_arches(body):
    cut = mesh_from_bmesh("Body_ArchCutter", arch_cutters(), smooth=False)
    cut.display_type = "WIRE"
    cut.hide_render = True
    mod = body.modifiers.new("Arches", "BOOLEAN")
    mod.operation = "DIFFERENCE"
    mod.solver = "EXACT"
    mod.use_self = True            # cylinder + steering pocket overlap
    mod.object = cut
    from tyson_common import apply_modifiers
    apply_modifiers(body)
    remove_object(cut.name)
    return body


# ----------------------------------------------------------- livery cuts
# Straight livery / window edges that do not follow grid lines are cut into
# the mesh with bisect planes so material borders stay crisp.
#   (point, normal)  - in world space; normal has no X so it cuts both sides
def _plane_yz(y0, z0, y1, z1):
    d = Vector((0, y1 - y0, z1 - z0)).normalized()
    n = Vector((0, -d.z, d.y))
    return Vector((0, y0, z0)), n


FACE_HALF_W = 0.60     # half width of the white "face" on the front fascia

# name: (plane point, plane normal, face filter(seg, centre) limiting the cut)
LIVERY_LINES = {
    # side: black front fender/door-front -> white door, slanted forward
    "door_split": (*_plane_yz(-0.42, 0.20, -0.70, 0.86),
                   lambda s, c: 5 <= s <= 16 and -1.0 < c.y < 0.0),
    # rear quarter: white upper / black lower kick behind the rear wheel
    "quarter_kick": (*_plane_yz(1.72, 0.30, 2.15, 0.78),
                     lambda s, c: 5 <= s <= 16 and c.y > 1.5),
    # side window front edge (A-pillar) and rear edge (C-pillar sweep)
    "win_front": (*_plane_yz(-0.70, 0.86, -0.16, 1.15),
                  lambda s, c: 17 <= s <= 22 and c.y < 0.2),
    "win_rear": (*_plane_yz(1.20, 0.92, 0.66, 1.17),
                 lambda s, c: 17 <= s <= 22 and c.y > 0.4),
    # horizontal split for the front fascia (white face / black chin)
    "fascia_low": (*_plane_yz(-2.40, 0.29, -1.98, 0.29),
                   lambda s, c: c.y < -1.9),
    # vertical splits: white face between the headlights
    "face_l": (Vector((FACE_HALF_W, 0, 0)), Vector((1, 0, 0)),
               lambda s, c: c.y < -1.9),
    "face_r": (Vector((-FACE_HALF_W, 0, 0)), Vector((-1, 0, 0)),
               lambda s, c: c.y < -1.9),
}


def bisect_lines(body):
    bm = bmesh.new()
    bm.from_mesh(body.data)
    lay_s = bm.faces.layers.int.get("seg")
    for name, (co, no, flt) in LIVERY_LINES.items():
        faces = [f for f in bm.faces if flt(f[lay_s], f.calc_center_median())]
        edges = {e for f in faces for e in f.edges}
        verts = {v for f in faces for v in f.verts}
        bmesh.ops.bisect_plane(bm, geom=list(verts) + list(edges) + faces,
                               dist=1e-4, plane_co=co, plane_no=no)
    bm.to_mesh(body.data)
    bm.free()


def _side_of(name, y, z, x=0.0):
    co, no = LIVERY_LINES[name][:2]
    return (Vector((x, y, z)) - co).dot(no)


# ----------------------------------------------------------- classification
def classify(s, y, c, w_at):
    """Return part name for a face (s = section segment, y = station mid,
    c = face centre)."""
    x, z = c.x, c.z
    ax = abs(x)
    side = "L" if x > 0 else "R"
    # wheel-well liners: faces created by the cutters keep the default attributes
    if s == 0 and y == 0.0:
        return "Wheel_Wells"
    if s == 99:
        return "Bumper_Front" if y < 0 else "Bumper_Rear"
    if s <= 4:
        return "Underbody"
    if y < Y_HOOD_FRONT or (y < AXLE_F and s <= 12):
        return "Bumper_Front"
    if y > Y_TRUNK_REAR or (y > AXLE_R and s <= 12):
        return "Bumper_Rear"
    if Y_COWL < y < Y_WS_TOP and s >= 21:
        return "Glass_Windshield"
    if Y_RW_TOP < y < Y_RW_BOTTOM and s >= 24:
        return "Glass_Rear"
    if 18 <= s <= 21 and _side_of("win_front", c.y, z) < 0 and _side_of("win_rear", c.y, z) > 0:
        if y < Y_DOOR_REAR:
            return "Glass_Door_" + side
        return "Glass_Quarter_" + side
    if Y_HOOD_FRONT < y < Y_COWL and s >= S_ROOF:
        return "Hood"
    if Y_TRUNK_FRONT < y < Y_TRUNK_REAR and s >= S_ROOF:
        return "Trunk"
    if Y_DOOR_FRONT < y < Y_DOOR_REAR and S_ROCKER_TOP + 1 <= s <= S_BELT - 1:
        return "Door_" + side
    return "Body_Shell"


def livery(part, s, c):
    """'W' white, 'K' gloss black, 'C' carbon for a paint face."""
    x, y, z = c
    ax = abs(x)
    if part in ("Underbody", "Wheel_Wells"):
        return "U"
    # rocker / sills and lower bumper lips
    if s <= 8 and part != "Bumper_Front":
        return "C"
    if part == "Bumper_Front":
        if s <= 12 and s != 99:
            return "C"
        if ax < FACE_HALF_W and (z > 0.29 or s != 99):
            return "W"           # white face band between the headlights
        return "K"               # corners around the headlights + chin
    if part == "Bumper_Rear":
        return "K"
    # greenhouse frame + roof
    if 17 <= s <= 22:
        return "K"
    if s >= S_ROOF and -0.20 < y < 0.80:
        return "K"
    if part == "Hood":
        if ax < 0.035:
            return "K"           # centre stripe
        if s == S_ROOF:
            return "K"           # black hood edges next to the fenders
        return "W"
    if part == "Trunk":
        if ax < 0.06:
            return "K"
        return "W"
    if s >= S_ROOF:
        return "W" if y > 0 else "K"
    # body sides
    if _side_of("door_split", y, z) > 0:
        return "K"               # front fender / door nose: black
    if _side_of("quarter_kick", y, z) < 0:
        return "K"
    if y > AXLE_R - 0.2 and s <= 11:
        return "K"
    return "W"


PART_PARENT = {"Door_L": "Door_L", "Door_R": "Door_R"}


def split_parts(body):
    mats = {
        "W": M.get("M_Paint_White"), "K": M.get("M_Paint_Black"),
        "C": M.get("M_Carbon_Matte"), "U": M.get("M_Underbody"),
        "G": M.get("M_Glass"),
    }
    bm = bmesh.new()
    bm.from_mesh(body.data)
    lay_s = bm.faces.layers.int.get("seg")
    lay_y = bm.faces.layers.float.get("ymid")
    w_at = lambda yy: table_interp(T_W, yy)
    groups = {}
    for f in bm.faces:
        c = f.calc_center_median()
        s, y = f[lay_s], f[lay_y]
        part = classify(s, y, c, w_at)
        groups.setdefault(part, []).append(f)
    objs = {}
    for part, faces in groups.items():
        nb = bmesh.new()
        vmap = {}
        lay_m = None
        for f in faces:
            vs = []
            for v in f.verts:
                nv = vmap.get(v)
                if nv is None:
                    nv = vmap[v] = nb.verts.new(v.co)
                vs.append(nv)
            try:
                nf = nb.faces.new(vs)
            except ValueError:
                continue
            c = f.calc_center_median()
            key = "G" if part.startswith("Glass") else livery(part, f[lay_s], c)
            nf.material_index = "WKCUG".index(key)
        ob = mesh_from_bmesh(part, nb)
        for k in "WKCUG":
            ob.data.materials.append(mats[k])
        # drop unused slots
        used = {p.material_index for p in ob.data.polygons}
        for i in reversed(range(len(ob.data.materials))):
            if i not in used:
                for p in ob.data.polygons:
                    if p.material_index > i:
                        p.material_index -= 1
                ob.data.materials.pop(index=i)
        objs[part] = ob
    bm.free()
    return objs


def build():
    ob = build_raw()
    cut_arches(ob)
    bisect_lines(ob)
    parts = split_parts(ob)
    remove_object(ob.name)
    from tyson_common import smooth_by_angle
    for ob in parts.values():
        smooth_by_angle(ob, 40)
    return parts
