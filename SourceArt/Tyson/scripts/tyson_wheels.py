"""Stage 2 - Wheels, brakes and suspension.

Rig per corner (all transforms un-rotated so Unity sees identity rotations):

  <Corner>_Wheel            empty at hub centre      -> steers (Z in Blender / Y in Unity)
    <Corner>_Wheel_Spin     tyre + rim + disc mesh   -> spins about local X
    <Corner>_Brake_Caliper  caliper mesh             -> steers, never spins
  Suspension/<Corner>_Lower_Arm   origin at inboard pivot, aims at the hub
  Suspension/<Corner>_Coilover    origin at top mount, stretches to the arm

Corners: FL, FR, RL, RR  (Front/Rear, Left = +X)
"""
import math
import bmesh
from mathutils import Vector, Matrix

from tyson_common import (WHEEL_R, RIM_R, WHEEL_W_F, WHEEL_W_R, wheel_centers,
                          lathe, mesh_from_bmesh, empty, remove_tree, box_bm,
                          parent_keep, remove_object)
import tyson_materials as M

CORNER_NAMES = {"FL": "Front_Left_Wheel", "FR": "Front_Right_Wheel",
                "RL": "Rear_Left_Wheel", "RR": "Rear_Right_Wheel"}

SEG = 40          # radial resolution of tyre / rim (LOD0)
N_SPOKES = 10     # 5 twin spokes


def _tyre_profile(w):
    h = w / 2
    r, R = RIM_R + 0.004, WHEEL_R
    return [(r, -h * 0.80), (r + 0.030, -h * 0.97), (R - 0.040, -h),
            (R - 0.012, -h * 0.93), (R, -h * 0.78), (R, -h * 0.40),
            (R - 0.006, -h * 0.36), (R - 0.006, -h * 0.30), (R, -h * 0.26),
            (R, h * 0.26), (R - 0.006, h * 0.30), (R - 0.006, h * 0.36),
            (R, h * 0.40), (R, h * 0.78), (R - 0.012, h * 0.93),
            (R - 0.040, h), (r + 0.030, h * 0.97), (r, h * 0.80)]


def _rim_barrel(w):
    h = w / 2
    # outer lip -> barrel -> inner lip (axis X, +X = outboard)
    return [(RIM_R - 0.020, h * 0.72), (RIM_R + 0.012, h * 0.80),
            (RIM_R + 0.010, h * 0.86), (RIM_R - 0.004, h * 0.86),
            (RIM_R - 0.012, h * 0.60), (RIM_R - 0.022, -h * 0.60),
            (RIM_R - 0.006, -h * 0.80), (RIM_R + 0.006, -h * 0.82)]


def _spokes(bm, w, mat_idx):
    """Five twin concave spokes + hub + 5 lug nuts, outboard = +X."""
    h = w / 2
    face_x = h * 0.70           # spoke face plane
    for k in range(N_SPOKES):
        a = 2 * math.pi * (k // 2) / 5 + (0.13 if k % 2 else -0.13)
        res = bmesh.ops.create_cube(bm, size=1.0)
        vs = res["verts"]
        # spoke runs along local +Y (radial), tapered towards the rim
        for v in vs:
            t = v.co.y + 0.5                       # 0 hub .. 1 rim
            r = 0.060 + t * (RIM_R - 0.075)
            width = 0.030 - 0.010 * t
            depth = 0.030 - 0.008 * t
            dish = -0.045 * math.sin(t * math.pi * 0.85)   # concave face
            v.co = Vector((face_x + dish + v.co.x * depth, r, v.co.z * width * 2))
        bmesh.ops.rotate(bm, verts=vs, cent=(0, 0, 0),
                         matrix=Matrix.Rotation(a, 3, "X"))
        for f in {f for v in vs for f in v.link_faces}:
            f.material_index = mat_idx
    hub = bmesh.ops.create_cone(bm, cap_ends=True, segments=20, radius1=0.075,
                                radius2=0.060, depth=0.05)
    bmesh.ops.transform(bm, matrix=Matrix.Translation((face_x - 0.005, 0, 0))
                        @ Matrix.Rotation(math.radians(90), 4, "Y"), verts=hub["verts"])
    for k in range(5):
        a = 2 * math.pi * k / 5 + math.pi / 5
        nut = bmesh.ops.create_cone(bm, cap_ends=True, segments=6, radius1=0.011,
                                    radius2=0.009, depth=0.02)
        bmesh.ops.transform(bm, matrix=Matrix.Translation(
            (face_x + 0.022, 0.050 * math.cos(a), 0.050 * math.sin(a)))
            @ Matrix.Rotation(math.radians(90), 4, "Y"), verts=nut["verts"])


def _merge_into(dst, src, mat_idx):
    tmp = src
    vmap = {}
    for v in tmp.verts:
        vmap[v] = dst.verts.new(v.co)
    for f in tmp.faces:
        nf = dst.faces.new([vmap[v] for v in f.verts])
        nf.material_index = mat_idx
        nf.smooth = True
    tmp.free()


def build_wheel_mesh(name, w, outboard_sign, seg=SEG, lod=0):
    """Tyre (0) + rim (1) + disc (2) as one spinning object.
    lod 0: full detail, lod 1: fewer segments, lod 2: flat rim face."""
    bm = lathe(_tyre_profile(w), seg, "X")
    for f in bm.faces:
        f.material_index = 0
        f.smooth = True
    _merge_into(bm, lathe(_rim_barrel(w), seg, "X"), 1)
    if lod < 2:
        # brake disc + hat (spins with the wheel)
        disc = lathe([(0.075, -0.02), (0.185, -0.02), (0.185, 0.012),
                      (0.075, 0.012)], 36 if lod == 0 else 18, "X")
        bmesh.ops.translate(disc, verts=disc.verts, vec=(-w * 0.05, 0, 0))
        _merge_into(bm, disc, 2)
        nb = bmesh.new()
        _spokes(nb, w, 1)
        _merge_into(bm, nb, 1)
    else:
        face = lathe([(0.0, w * 0.30), (RIM_R - 0.01, w * 0.30)], seg, "X")
        _merge_into(bm, face, 1)
    if outboard_sign < 0:
        bmesh.ops.scale(bm, vec=(-1, 1, 1), verts=bm.verts)
        bmesh.ops.reverse_faces(bm, faces=bm.faces)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    ob = mesh_from_bmesh(name, bm)
    for m in ("M_Tyre", "M_Rim_Black", "M_Brake_Disc"):
        ob.data.materials.append(M.get(m))
    return ob


def build_caliper(name, outboard_sign, w):
    """Gold 4-pot caliper hugging the disc at the rear-top of the wheel."""
    bm = bmesh.new()
    arc = math.radians(55)
    n = 8
    r_in, r_out = 0.150, 0.205
    hx = 0.045
    rings = []
    for i in range(n + 1):
        a = math.radians(115) - arc / 2 + arc * i / n          # rear-top
        ca, sa = math.cos(a), math.sin(a)
        ring = []
        for (r, x) in ((r_in, -hx), (r_out, -hx), (r_out, hx), (r_in, hx)):
            ring.append(bm.verts.new((x - w * 0.05, -r * ca, r * sa)))
        rings.append(ring)
    for i in range(n):
        a, b = rings[i], rings[i + 1]
        for j in range(4):
            bm.faces.new((a[j], b[j], b[(j + 1) % 4], a[(j + 1) % 4]))
    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bmesh.ops.bevel(bm, geom=list(bm.edges), offset=0.006, segments=1, affect="EDGES")
    if outboard_sign < 0:
        bmesh.ops.scale(bm, vec=(-1, 1, 1), verts=bm.verts)
        bmesh.ops.reverse_faces(bm, faces=bm.faces)
    ob = mesh_from_bmesh(name, bm)
    ob.data.materials.append(M.get("M_Caliper_Gold"))
    return ob


def build_suspension(corner, hub, parent):
    """Lower wishbone + coilover, pivots set for runtime aiming."""
    side = 1 if hub.x > 0 else -1
    inner = Vector((side * 0.42, hub.y, hub.z - 0.10))
    outer = Vector((hub.x - side * 0.10, hub.y, hub.z - 0.10))
    top = Vector((side * 0.55, hub.y + (0.04 if hub.y > 0 else -0.04), hub.z + 0.32))
    # lower arm: box from inner pivot (origin) along +/-X to the hub
    L = (outer - inner).length
    bm = box_bm(L, 0.05, 0.025, center=(side * L / 2, 0, 0))
    bm2 = box_bm(0.03, 0.30, 0.025, center=(0, 0, 0))   # A-arm base
    _merge_into(bm, bm2, 0)
    arm = mesh_from_bmesh(f"{corner}_Lower_Arm", bm, smooth=False)
    arm.location = inner
    arm.data.materials.append(M.get("M_Suspension"))
    parent_keep(arm, parent)
    # coilover: origin at top mount, built along -Z then tilted to the arm
    target = outer.lerp(inner, 0.25)
    d = target - top
    length = d.length
    bm = lathe([(0.0, 0), (0.022, 0), (0.022, -length), (0.0, -length)], 12, "Z")
    # spring coil
    turns, coil_r, wire = 7, 0.050, 0.009
    steps = turns * 16
    sp = bmesh.new()
    pts = []
    for i in range(steps + 1):
        t = i / steps
        a = t * turns * 2 * math.pi
        pts.append(Vector((coil_r * math.cos(a), coil_r * math.sin(a),
                           -0.06 - t * (length - 0.12))))
    ring_prev = None
    for i, p in enumerate(pts):
        tdir = (pts[min(i + 1, steps)] - pts[max(i - 1, 0)]).normalized()
        nrm = Vector((p.x, p.y, 0)).normalized()
        bin_ = tdir.cross(nrm)
        ring = [sp.verts.new(p + wire * (math.cos(b) * nrm + math.sin(b) * bin_))
                for b in (0, math.pi / 2, math.pi, 1.5 * math.pi)]
        if ring_prev:
            for j in range(4):
                sp.faces.new((ring_prev[j], ring[j], ring[(j + 1) % 4], ring_prev[(j + 1) % 4]))
        ring_prev = ring
    _merge_into(bm, sp, 1)
    rot = Vector((0, 0, -1)).rotation_difference(d.normalized()).to_matrix().to_4x4()
    bmesh.ops.transform(bm, matrix=rot, verts=bm.verts)
    co = mesh_from_bmesh(f"{corner}_Coilover", bm)
    co.location = top
    co.data.materials.append(M.get("M_Suspension"))
    co.data.materials.append(M.get("M_Spring_Gold"))
    parent_keep(co, parent)
    # marker the coilover aims at
    e = empty(f"{corner}_Coilover_Target", target, parent=None, size=0.03)
    parent_keep(e, arm)
    return arm, co


def build(root=None, chassis=None, susp_parent=None):
    out = {}
    for corner, hub in wheel_centers().items():
        name = CORNER_NAMES[corner]
        remove_tree(name)
        side = 1 if hub.x > 0 else -1
        w = WHEEL_W_F if corner[0] == "F" else WHEEL_W_R
        pivot = empty(name, hub, size=0.38, kind="CIRCLE")
        rotor = empty(f"{corner}_Wheel_Rotor", hub, size=0.30, kind="SINGLE_ARROW")
        parent_keep(rotor, pivot)
        for lod, seg in ((0, SEG), (1, 24), (2, 14)):
            spin = build_wheel_mesh(f"{corner}_Wheel_Mesh{lod}", w, side, seg, lod)
            spin.location = hub
            parent_keep(spin, rotor)
        cal = build_caliper(f"{corner}_Brake_Caliper", side, w)
        cal.location = hub
        parent_keep(cal, pivot)
        if root is not None:
            parent_keep(pivot, root)
        if susp_parent is not None:
            for n in (f"{corner}_Lower_Arm", f"{corner}_Coilover"):
                remove_tree(n)
            build_suspension(corner, hub, susp_parent)
        out[corner] = pivot
    return out
