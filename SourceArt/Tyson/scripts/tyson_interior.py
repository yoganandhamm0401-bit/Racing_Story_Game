"""Stage 3 - Interior cockpit (first-person ready).

Driver side follows tyson_common.DRIVE_SIDE (RHD by default -> driver at -X).

Animated parts and their pivots (all built so Unity only needs to rotate
about one local axis):
  Steering_Column (tilted empty) / Steering_Wheel   spin about local Y (Blender)
  Gauge_Speedo_Needle, Gauge_RPM_Needle             spin about local Y (dial faces +Y)
  Pedal_Throttle, Pedal_Brake                       hinge about local X at the top
  Gear_Selector                                     hinge about local X at the base
"""
import math
import bmesh
from mathutils import Vector, Matrix

from tyson_common import (DRIVER_X, mesh_from_bmesh, remove_object, box_bm,
                          lathe, parent_keep, empty, bevel_bm, set_origin,
                          table_interp)
import tyson_materials as M
import tyson_body as B

# key positions
SEAT_X = abs(DRIVER_X)
DASH_Y = -0.42            # rear face of the dashboard
FIREWALL_Y = -0.86
BULKHEAD_Y = 0.92
FLOOR_Z = 0.19
EYE = Vector((DRIVER_X, 0.42, 1.07))
WHEEL_CENTER = Vector((DRIVER_X, -0.12, 0.80))
COLUMN_TILT = math.radians(24)      # wheel plane leans back


def _join(dst, src, mat=None):
    vmap = {v: dst.verts.new(v.co) for v in src.verts}
    for f in src.faces:
        try:
            nf = dst.faces.new([vmap[v] for v in f.verts])
            nf.material_index = f.material_index if mat is None else mat
            nf.smooth = f.smooth
        except ValueError:
            pass
    src.free()
    return dst


def _finish(name, bm, mats, parent, smooth=True):
    remove_object(name)
    ob = mesh_from_bmesh(name, bm, smooth=smooth)
    for m in mats:
        ob.data.materials.append(M.get(m))
    if parent is not None:
        parent_keep(ob, parent)
    return ob


def _bbox(sx, sy, sz, c, bevel=0.0, mat=0):
    bm = box_bm(sx, sy, sz, center=c)
    if bevel:
        bevel_bm(bm, bevel, 2)
    for f in bm.faces:
        f.material_index = mat
    return bm


# ------------------------------------------------------------- shell
def build_tub(parent):
    """Inward-facing cabin skin: floor, tunnel, door cards, headliner,
    firewall and rear bulkhead.  Built from the exterior sections pushed
    2.5cm inwards so it always matches the body."""
    bm = bmesh.new()
    ys = [y for y in B.stations() if FIREWALL_Y <= y <= BULKHEAD_Y]
    rings = []
    for y in ys:
        half = B.section(y)
        pts = []
        for i, p in enumerate(half):
            a = half[max(i - 1, 0)]
            b = half[min(i + 1, len(half) - 1)]
            t = (b - a)
            n = Vector((t.y, -t.x)).normalized()          # outward (right side)
            q = p - n * 0.028
            pts.append(q)
        loop = [(p.x, p.y) for p in pts] + [(-p.x, p.y) for p in reversed(pts[1:-1])]
        rings.append([bm.verts.new((x, y, max(z, FLOOR_Z))) for x, z in loop])
    L = len(rings[0])
    for i in range(len(rings) - 1):
        ym = 0.5 * (ys[i] + ys[i + 1])
        for j in range(L):
            s = j if j < B.N_HALF else (2 * B.N_HALF - 1 - j)
            # skip the glass openings (keep pillars / roof / door cards)
            if 17 <= s <= 22:
                if B.Y_COWL < ym < B.Y_WS_TOP + 0.02:
                    continue                                  # windshield
                if s >= 18 and ym < B.Y_DOOR_REAR + 0.5:
                    cz = 0.5 * (rings[i][j].co.z + rings[i][(j + 1) % L].co.z)
                    if B._side_of("win_front", ym, cz) < 0.02 and B._side_of("win_rear", ym, cz) > -0.02:
                        continue                              # side windows
            if s >= 21 and B.Y_COWL < ym < B.Y_WS_TOP + 0.02:
                continue
            if s >= 24 and B.Y_RW_TOP - 0.02 < ym < B.Y_RW_BOTTOM:
                continue                                      # rear window
            r0, r1 = rings[i], rings[i + 1]
            jn = (j + 1) % L
            f = bm.faces.new((r0[j], r0[jn], r1[jn], r1[j]))  # inward winding
            f.material_index = 0 if s <= 6 else (1 if s >= 23 else 2)
            f.smooth = True
    # firewall and rear bulkhead (flat caps up to the belt)
    for y, flip in ((FIREWALL_Y, False), (BULKHEAD_Y, True)):
        zb = table_interp(B.T_ZBELT, y)
        w = table_interp(B.T_W, y) - 0.05
        cap = [bm.verts.new(c) for c in ((-w, y, FLOOR_Z), (w, y, FLOOR_Z),
                                          (w, y, zb), (-w, y, zb))]
        f = bm.faces.new(cap if flip else list(reversed(cap)))
        f.material_index = 2
    # face every skin polygon towards the cabin centre
    for f in bm.faces:
        c = f.calc_center_median()
        f.normal_update()
        if f.normal.dot(Vector((0, 0.0, 0.65)) - Vector((c.x, c.y if abs(c.y) > 0.8 else 0, c.z))) < 0:
            f.normal_flip()
    # transmission tunnel
    _join(bm, _bbox(0.24, BULKHEAD_Y - FIREWALL_Y, 0.20,
                    (0, (BULKHEAD_Y + FIREWALL_Y) / 2, FLOOR_Z + 0.10), 0.03, 2))
    return _finish("Interior_Tub", bm, ["M_Int_Alcantara", "M_Int_Alcantara",
                                        "M_Int_Plastic"], parent)


# ------------------------------------------------------------- dashboard
def build_dash(parent):
    bm = bmesh.new()
    # dashboard: YZ profile lofted across X
    prof = [(FIREWALL_Y, 0.55), (FIREWALL_Y, 0.735), (-0.66, 0.765),
            (DASH_Y - 0.01, 0.765), (DASH_Y, 0.72), (DASH_Y + 0.03, 0.62),
            (DASH_Y - 0.04, 0.50), (FIREWALL_Y + 0.05, 0.45)]
    xs = [-0.84, -0.6, -0.2, 0.2, 0.6, 0.84]
    rings = [[bm.verts.new((x, y, z)) for y, z in prof] for x in xs]
    n = len(prof)
    for i in range(len(xs) - 1):
        for j in range(n):
            bm.faces.new((rings[i][j], rings[i][(j + 1) % n],
                          rings[i + 1][(j + 1) % n], rings[i + 1][j]))
    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[-1])
    for f in bm.faces:
        f.material_index = 0
    # instrument binnacle in front of the driver
    bin_ = _bbox(0.36, 0.16, 0.04, (DRIVER_X, DASH_Y - 0.02, 0.835), 0.018, 1)
    _join(bm, bin_)
    # centre console + infotainment
    _join(bm, _bbox(0.26, 0.90, 0.28, (0, -0.22, 0.42), 0.03, 0))
    _join(bm, _bbox(0.22, 0.012, 0.13, (0, DASH_Y + 0.025, 0.70), 0.004, 2))
    # air vents
    for x in (-0.68, -0.1, 0.1, 0.68):
        _join(bm, _bbox(0.12, 0.02, 0.05, (x, DASH_Y + 0.02, 0.77), 0.005, 3))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    dash = _finish("Dashboard", bm, ["M_Int_Leather", "M_Int_Alcantara",
                                     "M_Gauge_Face", "M_Chrome"], parent)
    # ambient dash light strip (gold)
    bm = _bbox(1.5, 0.006, 0.006, (0, DASH_Y + 0.005, 0.79), 0.0, 0)
    _finish("Dash_Ambient_Light", bm, ["M_Gold_Accent"], dash)
    return dash


def _dial(center, radius, name, parent, start_deg=-45, sweep_deg=270, ticks=11):
    """Gauge face (+Y facing) with tick marks and a separate needle."""
    bm = lathe([(0.0, 0.0), (radius, 0.0), (radius, -0.008), (radius + 0.008, -0.008),
                (radius + 0.008, 0.004), (0.0, 0.004)], 32, "Y")
    for f in bm.faces:
        f.material_index = 0
    for k in range(ticks):
        # dial faces +Y, so the driver sees X mirrored: increasing angle
        # here = clockwise for the driver
        a = math.radians(start_deg + sweep_deg * k / (ticks - 1))
        r0, r1 = radius * 0.78, radius * 0.95
        mid = (r0 + r1) / 2
        t = _bbox(0.004, 0.002, r1 - r0, (mid * math.cos(a), 0.005, mid * math.sin(a)), 0, 1)
        bmesh.ops.rotate(t, verts=t.verts, cent=(mid * math.cos(a), 0.005, mid * math.sin(a)),
                         matrix=Matrix.Rotation(-(a - math.pi / 2), 3, "Y"))
        _join(bm, t)
    bmesh.ops.translate(bm, verts=bm.verts, vec=center)
    face = _finish(name, bm, ["M_Gauge_Face", "M_Gauge_Marks"], parent)
    # needle points to +Z at rest; Unity rotates it about local Y
    nb = bmesh.new()
    v = [nb.verts.new(c) for c in ((-0.004, 0.009, -0.012), (0.004, 0.009, -0.012),
                                    (0.0015, 0.009, radius * 0.9), (-0.0015, 0.009, radius * 0.9))]
    nb.faces.new(v)
    _join(nb, lathe([(0.0, 0.006), (0.010, 0.006), (0.010, 0.014), (0.0, 0.014)], 12, "Y"), 0)
    needle = _finish(name + "_Needle", nb, ["M_Gauge_Needle"], None)
    needle.location = center
    # rest pose = gauge minimum (start angle); rotation lives in mesh so the
    # object rotation stays identity
    rest = Matrix.Rotation(-(math.radians(start_deg) - math.pi / 2), 4, "Y")
    needle.data.transform(rest)
    parent_keep(needle, face)
    return face, needle


def build_gauges(dash):
    cy = DASH_Y + 0.004
    _dial(Vector((DRIVER_X - 0.08, cy, 0.765)), 0.056, "Gauge_Speedo", dash)
    _dial(Vector((DRIVER_X + 0.08, cy, 0.765)), 0.056, "Gauge_RPM", dash, ticks=9)
    # small digital centre screen (gear / speed readout point)
    e = empty("Gauge_Digital_Point", (DRIVER_X, cy + 0.005, 0.78), size=0.03)
    parent_keep(e, dash)


# ------------------------------------------------------------- steering
def build_steering(steer_group):
    col = empty("Steering_Column", WHEEL_CENTER, size=0.08, kind="SINGLE_ARROW")
    # column axis = local Y; lean the wheel back towards the driver
    col.rotation_euler = (COLUMN_TILT, 0, 0)
    parent_keep(col, steer_group)
    # wheel built around local origin, rim in XZ plane, axis Y
    bm = bmesh.new()
    R, r = 0.175, 0.016
    seg, ring_seg = 40, 10
    rings = []
    for i in range(seg):
        a = 2 * math.pi * i / seg
        # D-shape: flatten the bottom
        x, z = R * math.cos(a), R * math.sin(a)
        if z < -R * 0.72:
            z = -R * 0.72
        c = Vector((x, 0, z))
        nrm = Vector((x, 0, z)).normalized()
        ring = []
        for k in range(ring_seg):
            b = 2 * math.pi * k / ring_seg
            off = nrm * math.cos(b) * r + Vector((0, 1, 0)) * math.sin(b) * r * 1.2
            ring.append(bm.verts.new(c + off))
        rings.append(ring)
    for i in range(seg):
        a, b = rings[i], rings[(i + 1) % seg]
        top = abs(math.atan2(rings[i][0].co.z, rings[i][0].co.x) - math.pi / 2) < 0.12
        for k in range(ring_seg):
            f = bm.faces.new((a[k], b[k], b[(k + 1) % ring_seg], a[(k + 1) % ring_seg]))
            f.material_index = 2 if top else 0
            f.smooth = True
    # spokes (3 o'clock, 9 o'clock, 6 o'clock) + hub
    for ang in (0, 180, 270):
        a = math.radians(ang)
        mid = Vector((math.cos(a), 0, math.sin(a))) * R * 0.55
        sp = _bbox(R * 0.80 if ang != 270 else 0.022, 0.016,
                   0.024 if ang != 270 else R * 0.72, mid + Vector((0, -0.01, 0)), 0.005, 1)
        _join(bm, sp)
    _join(bm, _bbox(0.085, 0.045, 0.065, (0, -0.02, 0), 0.015, 1))
    # paddle shifters (fixed to wheel)
    for sx in (1, -1):
        _join(bm, _bbox(0.06, 0.006, 0.09, (sx * 0.10, -0.06, 0.03), 0.004, 3))
    sw = _finish("Steering_Wheel", bm, ["M_Int_Alcantara", "M_Int_Leather",
                                        "M_Int_Stitch_Gold", "M_Carbon_Matte"], None)
    sw.location = WHEEL_CENTER
    sw.rotation_euler = (COLUMN_TILT, 0, 0)
    parent_keep(sw, col)
    # column shroud (static)
    cb = lathe([(0.0, -0.05), (0.035, -0.05), (0.04, -0.30), (0.0, -0.30)], 12, "Y")
    shroud = _finish("Steering_Column_Shroud", cb, ["M_Int_Plastic"], None)
    shroud.location = WHEEL_CENTER
    shroud.rotation_euler = (COLUMN_TILT, 0, 0)
    parent_keep(shroud, col)
    # marks the spin axis (towards the driver) for the Unity cockpit script
    axis = Matrix.Rotation(COLUMN_TILT, 3, "X") @ Vector((0, 1, 0))
    tip = empty("Steering_Axis_Tip", WHEEL_CENTER + axis * 0.15, size=0.02)
    parent_keep(tip, col)
    return col, sw


# ------------------------------------------------------------- seats
def _seat(x, name, parent):
    bm = bmesh.new()
    # cushion
    _join(bm, _bbox(0.44, 0.48, 0.10, (0, 0.24, 0.30), 0.04, 0))
    _join(bm, _bbox(0.26, 0.40, 0.03, (0, 0.24, 0.355), 0.012, 1))
    for sx in (1, -1):
        _join(bm, _bbox(0.08, 0.46, 0.16, (sx * 0.20, 0.24, 0.36), 0.035, 0))
    # backrest (built upright, then leaned back)
    back = bmesh.new()
    _join(back, _bbox(0.48, 0.10, 0.70, (0, 0, 0.35), 0.04, 0))
    _join(back, _bbox(0.28, 0.02, 0.48, (0, -0.055, 0.30), 0.01, 1))
    for sx in (1, -1):
        _join(back, _bbox(0.08, 0.18, 0.50, (sx * 0.22, -0.05, 0.28), 0.035, 0))
        _join(back, _bbox(0.03, 0.03, 0.06, (sx * 0.08, -0.03, 0.62), 0.01, 3))  # harness slot
    # gold stitch lines
    for sx in (1, -1):
        _join(back, _bbox(0.006, 0.004, 0.46, (sx * 0.14, -0.067, 0.30), 0.0, 2))
    bmesh.ops.rotate(back, verts=back.verts, cent=(0, 0, 0),
                     matrix=Matrix.Rotation(math.radians(-18), 3, "X"))
    bmesh.ops.translate(back, verts=back.verts, vec=(0, 0.50, 0.32))
    _join(bm, back)
    # rails
    for sx in (1, -1):
        _join(bm, _bbox(0.03, 0.55, 0.06, (sx * 0.17, 0.25, FLOOR_Z + 0.04), 0.0, 4))
    bmesh.ops.translate(bm, verts=bm.verts, vec=(x, -0.05, 0))
    return _finish(name, bm, ["M_Int_Leather", "M_Int_Alcantara", "M_Int_Stitch_Gold",
                              "M_Carbon_Matte", "M_Suspension"], parent)


# ------------------------------------------------------------- controls
def build_pedals(parent):
    out = []
    for name, dx, w in (("Pedal_Brake", 0.05, 0.08), ("Pedal_Throttle", -0.10, 0.05)):
        # pivot at the top of the pedal arm (hinge)
        px = DRIVER_X - dx          # car's right is -X
        pivot = Vector((px, -0.70, 0.55))
        bm = bmesh.new()
        _join(bm, _bbox(0.015, 0.015, 0.25, (0, 0, -0.125), 0.0, 1))
        _join(bm, _bbox(w, 0.015, 0.10 if "Brake" in name else 0.16,
                        (0, -0.02, -0.27), 0.004, 0))
        bmesh.ops.rotate(bm, verts=bm.verts, cent=(0, 0, 0),
                         matrix=Matrix.Rotation(math.radians(-15), 3, "X"))
        ob = _finish(name, bm, ["M_Chrome", "M_Suspension"], None)
        ob.location = pivot
        parent_keep(ob, parent)
        out.append(ob)
    # footrest
    bm = _bbox(0.08, 0.02, 0.18, (DRIVER_X + 0.20, -0.78, 0.30), 0.01, 0)
    _finish("Footrest", bm, ["M_Chrome"], parent)
    return out


def build_gear_selector(parent):
    base = Vector((0, 0.02, 0.565))
    bm = bmesh.new()
    _join(bm, lathe([(0.0, 0.0), (0.008, 0.0), (0.008, 0.12), (0.0, 0.12)], 10, "Z"), 1)
    knob = lathe([(0.0, 0.10), (0.022, 0.11), (0.026, 0.14), (0.018, 0.165), (0.0, 0.17)], 14, "Z")
    _join(bm, knob, 0)
    sel = _finish("Gear_Selector", bm, ["M_Int_Leather", "M_Chrome"], None)
    sel.location = base
    parent_keep(sel, parent)
    gate = _bbox(0.10, 0.16, 0.012, (0, 0.02, 0.565), 0.004, 0)
    _finish("Gear_Gate", gate, ["M_Carbon_Matte"], parent)
    return sel


def build_mirror_interior(parent):
    bm = bmesh.new()
    _join(bm, _bbox(0.19, 0.022, 0.055, (0, -0.06, 1.115), 0.01, 0))
    _join(bm, _bbox(0.02, 0.05, 0.04, (0, -0.08, 1.155), 0.005, 0))
    ob = _finish("Rear_View_Mirror", bm, ["M_Int_Plastic"], parent)
    g = bmesh.new()
    v = [g.verts.new(c) for c in ((-0.088, -0.0485, 1.092), (0.088, -0.0485, 1.092),
                                  (0.088, -0.0485, 1.138), (-0.088, -0.0485, 1.138))]
    g.faces.new(v)
    g.normal_update()
    for f in g.faces:
        if f.normal.y < 0:
            f.normal_flip()
    _finish("Rear_View_Mirror_Glass", g, ["M_Chrome"], ob)
    return ob


def build_door_cards(parent):
    """Armrest + gold trim on both door cards (static decoration)."""
    bm = bmesh.new()
    for sx in (1, -1):
        _join(bm, _bbox(0.06, 0.70, 0.05, (sx * 0.84, -0.20, 0.62), 0.015, 0))
        _join(bm, _bbox(0.006, 0.90, 0.006, (sx * 0.865, -0.20, 0.74), 0.0, 1))
    _finish("Door_Cards_Trim", bm, ["M_Int_Leather", "M_Gold_Accent"], parent)


# ------------------------------------------------------------- main
def build(g):
    interior = g["Interior"]
    build_tub(interior)
    dash = build_dash(interior)
    build_gauges(dash)
    _seat(DRIVER_X, "Seat_Driver", interior)
    _seat(-DRIVER_X, "Seat_Passenger", interior)
    build_pedals(interior)
    build_gear_selector(interior)
    build_mirror_interior(interior)
    build_door_cards(interior)
    build_steering(g["Steering_System"])
