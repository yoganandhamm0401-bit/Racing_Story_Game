"""Stage 1b - Exterior details: lights, face (eyes + smile), aero, mirrors,
decals ("03", WO) and exhaust.

Most details are 2D outlines projected onto the body surface with a BVH
ray-cast, so they follow the paint exactly and stay cheap (no booleans).
"""
import math
import bpy
import bmesh
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree
from mathutils.geometry import delaunay_2d_cdt

from tyson_common import (mesh_from_bmesh, remove_object, remove_tree, box_bm,
                          lathe, parent_keep, empty, get_collection, AXLE_F,
                          AXLE_R, WHEEL_R)
import tyson_materials as M

BODY_PARTS = ("Body_Shell", "Hood", "Trunk", "Door_L", "Door_R",
              "Bumper_Front", "Bumper_Rear")
GLASS_PARTS = ("Glass_Windshield",)


# ------------------------------------------------------------ projection
def bvh_for(names):
    dg = bpy.context.evaluated_depsgraph_get()
    verts, polys = [], []
    for n in names:
        ob = bpy.data.objects.get(n)
        if ob is None:
            continue
        me = ob.evaluated_get(dg).to_mesh()
        mw = ob.matrix_world
        off = len(verts)
        verts += [mw @ v.co for v in me.vertices]
        polys += [[off + i for i in p.vertices] for p in me.polygons]
        ob.evaluated_get(dg).to_mesh_clear()
    return BVHTree.FromPolygons(verts, polys)


class Frame:
    """2D frame: world = origin + u*U + v*V, projected along -N."""

    def __init__(self, origin, U, V, N):
        self.o, self.U, self.V, self.N = (Vector(origin), Vector(U).normalized(),
                                          Vector(V).normalized(), Vector(N).normalized())

    def world(self, u, v):
        return self.o + self.U * u + self.V * v


FRONT = Frame((0, -3.0, 0), (1, 0, 0), (0, 0, 1), (0, -1, 0))
REAR = Frame((0, 3.0, 0), (-1, 0, 0), (0, 0, 1), (0, 1, 0))
HOOD = Frame((0, 0, 3.0), (1, 0, 0), (0, 1, 0), (0, 0, 1))
SIDE_L = Frame((3.0, 0, 0), (0, 1, 0), (0, 0, 1), (1, 0, 0))
SIDE_R = Frame((-3.0, 0, 0), (0, -1, 0), (0, 0, 1), (-1, 0, 0))


def windshield_frame():
    t = Vector((0, 0.70, 0.35)).normalized()      # up the glass
    n = Vector((0, -0.35, 0.70)).normalized()     # outward normal
    return Frame(Vector((0, -0.45, 1.00)) + n * 2.0, (1, 0, 0), t, n)


def _project_point(bvh, frame, u, v, offset):
    start = frame.world(u, v)
    hit = bvh.ray_cast(start, -frame.N, 10.0)
    if hit[0] is None:
        return None, None
    co, nrm = hit[0], hit[1].normalized()
    if nrm.dot(frame.N) < 0:
        nrm = -nrm
    if nrm.dot(frame.N) < 0.2:
        return None, None          # glancing hit: a decal here would smear into shards
    return co + nrm * offset, nrm


def _inside(poly, x, y):
    c = False
    n = len(poly)
    for i in range(n):
        a, b = poly[i], poly[(i + 1) % n]
        if (a.y > y) != (b.y > y):
            if x < a.x + (y - a.y) * (b.x - a.x) / (b.y - a.y):
                c = not c
    return c


def fill_polygon(outline, holes=(), grid=0.03):
    """Constrained triangulation of a 2D polygon with interior grid points."""
    pts = [Vector(p) for p in outline]
    edges, faces = [], [list(range(len(pts)))]
    for h in holes:
        s = len(pts)
        pts += [Vector(p) for p in h]
        faces.append(list(range(s, s + len(h))))
    outline = [Vector(p) for p in outline]
    xs, ys = [p.x for p in outline], [p.y for p in outline]
    if grid:
        x = min(xs) + grid / 2
        while x < max(xs):
            y = min(ys) + grid / 2
            while y < max(ys):
                if _inside(outline, x, y) and not any(_inside([Vector(q) for q in h], x, y) for h in holes):
                    pts.append(Vector((x, y)))
                y += grid
            x += grid
    out = delaunay_2d_cdt([p.to_2d() for p in pts], edges, faces, 2, 1e-6)
    verts, tris = out[0], out[2]
    return [Vector(v) for v in verts], tris


def project_shape(bvh, frame, outline, offset=0.003, holes=(), grid=0.03,
                  thickness=0.0, bm=None, mat=0):
    """Project a 2D outline onto the body.  Returns a bmesh."""
    bm = bm or bmesh.new()
    verts2d, tris = fill_polygon(outline, holes, grid)
    vs, ns = [], []
    for p in verts2d:
        co, n = _project_point(bvh, frame, p.x, p.y, offset)
        vs.append(co)
        ns.append(n)
    bmv = [bm.verts.new(c) if c is not None else None for c in vs]
    top = []
    for t in tris:
        if any(bmv[i] is None for i in t):
            continue
        try:
            f = bm.faces.new([bmv[i] for i in t])
        except ValueError:
            continue
        f.material_index = mat
        f.smooth = True
        top.append(f)
    _orient(bm, top, frame.N)
    if thickness:
        ret = bmesh.ops.extrude_face_region(bm, geom=top)
        nv = [e for e in ret["geom"] if isinstance(e, bmesh.types.BMVert)]
        for v in nv:
            v.co -= frame.N * thickness
    return bm


def _orient(bm, faces, out_dir):
    for f in faces:
        f.normal_update()
        if f.normal.dot(out_dir) < 0:
            f.normal_flip()


def circle(cx, cy, rx, ry=None, n=32, a0=0.0, a1=2 * math.pi):
    ry = ry or rx
    full = abs((a1 - a0) - 2 * math.pi) < 1e-6
    cnt = n if full else n + 1
    return [(cx + rx * math.cos(a0 + (a1 - a0) * i / n),
             cy + ry * math.sin(a0 + (a1 - a0) * i / n)) for i in range(cnt)]


def mirror_u(poly):
    return [(-u, v) for u, v in reversed(poly)]


def _finish(name, bm, mats, parent=None):
    remove_object(name)
    ob = mesh_from_bmesh(name, bm)
    for m in mats:
        ob.data.materials.append(M.get(m))
    if parent is not None:
        parent_keep(ob, parent)
    return ob


# ------------------------------------------------------------ text decals
def text_outline_mesh(text, size, bold=0.006):
    """Return list of 2D triangles (as polygons) for a text string."""
    cu = bpy.data.curves.new("tmp_text", "FONT")
    cu.body = text
    cu.size = size
    cu.offset = bold
    cu.align_x = "CENTER"
    cu.align_y = "CENTER"
    cu.resolution_u = 4
    ob = bpy.data.objects.new("tmp_text", cu)
    bpy.context.scene.collection.objects.link(ob)
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg))
    polys = [[me.vertices[i].co.to_2d() for i in p.vertices] for p in me.polygons]
    bpy.data.objects.remove(ob)
    bpy.data.curves.remove(cu)
    bpy.data.meshes.remove(me)
    return polys


def project_text(bvh, frame, text, center, size, offset=0.002, bm=None,
                 rot=0.0, mat=0, bold=0.006):
    """Project text; every glyph polygon is re-triangulated with interior
    points so the decal follows curved panels instead of cutting into them."""
    bm = bm or bmesh.new()
    c, s = math.cos(rot), math.sin(rot)
    grid = size * 0.07
    faces = []
    for poly in text_outline_mesh(text, size, bold):
        pts = [(center[0] + p.x * c - p.y * s, center[1] + p.x * s + p.y * c)
               for p in poly]
        verts2d, tris = fill_polygon(pts, (), grid)
        bmv = []
        for p in verts2d:
            co, _ = _project_point(bvh, frame, p.x, p.y, offset)
            bmv.append(bm.verts.new(co) if co is not None else None)
        for t in tris:
            if any(bmv[i] is None for i in t):
                continue
            try:
                f = bm.faces.new([bmv[i] for i in t])
                f.material_index = mat
                faces.append(f)
            except ValueError:
                pass
    _orient(bm, faces, frame.N)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    return bm


# ------------------------------------------------------------ lights
# all front lamps sit inside the forward-facing part of the corner (x<0.80, z<0.57)
HEAD_L = [(0.605, 0.505), (0.785, 0.515), (0.800, 0.562), (0.665, 0.570),
          (0.615, 0.548)]
DRL_L = [(0.625, 0.513), (0.775, 0.522), (0.788, 0.556), (0.772, 0.550),
         (0.635, 0.530)]
IND_F_L = [(0.665, 0.478), (0.790, 0.488), (0.790, 0.498), (0.665, 0.490)]
DRL_VERT_L = [(0.765, 0.26), (0.790, 0.26), (0.792, 0.44), (0.767, 0.44)]

TAIL_L = [(0.40, 0.735), (0.86, 0.740), (0.90, 0.790), (0.86, 0.820),
          (0.40, 0.800)]
TAIL_RUN_L = [(0.43, 0.742), (0.84, 0.746), (0.87, 0.785), (0.84, 0.808),
              (0.43, 0.803), (0.43, 0.790), (0.82, 0.792), (0.845, 0.776),
              (0.82, 0.758), (0.43, 0.755)]
BRAKE_L = [(0.47, 0.762), (0.80, 0.764), (0.82, 0.775), (0.80, 0.786),
           (0.47, 0.786)]
IND_R_L = [(0.40, 0.712), (0.62, 0.714), (0.62, 0.728), (0.40, 0.726)]
REV_L = [(0.55, 0.30), (0.72, 0.30), (0.72, 0.33), (0.55, 0.33)]


def build_lights(bvh, parents):
    hl, tl = parents["Headlights"], parents["Taillights"]
    for side, sx in (("L", 1), ("R", -1)):
        f = lambda poly: poly if sx > 0 else mirror_u(poly)
        r = lambda poly: mirror_u(poly) if sx > 0 else poly   # rear frame U = -X
        _finish(f"Headlight_{side}", project_shape(bvh, FRONT, f(HEAD_L), 0.004, grid=0.012),
                ["M_Light_Head"], hl)
        _finish(f"Headlight_DRL_{side}", bmesh_join(
            project_shape(bvh, FRONT, f(DRL_L), 0.008, grid=0.0),
            project_shape(bvh, FRONT, f(DRL_VERT_L), 0.004, grid=0.0)),
            ["M_Light_DRL"], hl)
        _finish(f"Indicator_Front_{side}", project_shape(bvh, FRONT, f(IND_F_L), 0.005, grid=0.0),
                ["M_Light_Indicator"], hl)
        _finish(f"Taillight_{side}", project_shape(bvh, REAR, r(TAIL_L), 0.004, grid=0.02,
                                                   thickness=0.01), ["M_Carbon_Matte"], tl)
        _finish(f"Taillight_Running_{side}", project_shape(bvh, REAR, r(TAIL_RUN_L), 0.007, grid=0.0),
                ["M_Light_Tail"], tl)
        _finish(f"Brake_Light_{side}", project_shape(bvh, REAR, r(BRAKE_L), 0.007, grid=0.0),
                ["M_Light_Brake"], tl)
        _finish(f"Indicator_Rear_{side}", project_shape(bvh, REAR, r(IND_R_L), 0.005, grid=0.0),
                ["M_Light_Indicator"], tl)
        _finish(f"Reverse_Light_{side}", project_shape(bvh, REAR, r(REV_L), 0.005, grid=0.0),
                ["M_Light_Reverse"], tl)


def bmesh_join(a, b):
    vmap = {}
    for v in b.verts:
        vmap[v] = a.verts.new(v.co)
    for f in b.faces:
        try:
            nf = a.faces.new([vmap[v] for v in f.verts])
            nf.material_index = f.material_index
            nf.smooth = f.smooth
        except ValueError:
            pass
    b.free()
    return a


# ------------------------------------------------------------ face
EYE_CU, EYE_CV, EYE_RX, EYE_RY = 0.285, 0.0, 0.255, 0.255


def build_face(bvh_body, bvh_glass, parent):
    """Smile on the front fascia and cartoon eyes on the windshield."""
    # ---- smile: dark-red mouth with black lip outline
    mouth = []
    n = 24
    for i in range(n + 1):                         # upper lip: gentle smile
        t = i / n
        u = -0.56 + 1.12 * t
        mouth.append((u, 0.405 + 0.06 * (2 * t - 1) ** 2))
    for i in range(1, n):                          # lower lip: deep U
        t = 1 - i / n
        u = -0.56 + 1.12 * t
        mouth.append((u * 0.96, 0.415 - 0.115 * math.sin(math.pi * t) ** 0.8))
    lip = [(u * 1.045, (v - 0.40) * 1.25 + 0.40) for u, v in mouth]
    bm = project_shape(bvh_body, FRONT, lip, 0.004, grid=0.025, mat=0)
    bm = bmesh_join(bm, project_shape(bvh_body, FRONT, mouth, 0.008, grid=0.025, mat=1))
    _finish("Face_Smile", bm, ["M_Decal_Black", "M_Mouth"], parent)

    # ---- eyes on the windshield
    wf = windshield_frame()
    eyes = []
    for side, sx in (("L", 1), ("R", -1)):
        cu, cv = sx * EYE_CU, EYE_CV
        sclera = circle(cu, cv, EYE_RX, EYE_RY, 40)
        rim = circle(cu, cv, EYE_RX + 0.02, EYE_RY + 0.02, 40)
        bm = project_shape(bvh_glass, wf, rim, 0.004, grid=0.04, mat=0)
        bm = bmesh_join(bm, project_shape(bvh_glass, wf, sclera, 0.007, grid=0.04, mat=1))
        _finish(f"Eye_{side}_Sclera", bm, ["M_Decal_Black", "M_Eye_White"], parent)
        # iris + pupil + highlight, pivot at the iris centre so it can 'look'
        ic = (cu - sx * 0.035, cv - 0.03)
        bm = project_shape(bvh_glass, wf, circle(*ic, 0.105, 0.110, 28), 0.010, grid=0.03, mat=0)
        bm = bmesh_join(bm, project_shape(bvh_glass, wf, circle(*ic, 0.058, 0.060, 24), 0.012, grid=0.0, mat=1))
        bm = bmesh_join(bm, project_shape(bvh_glass, wf, circle(ic[0] + 0.035, ic[1] + 0.04, 0.022, 0.022, 12), 0.014, grid=0.0, mat=2))
        iris = _finish(f"Eye_{side}_Iris", bm, ["M_Eye_Iris", "M_Eye_Pupil", "M_Eye_White"], None)
        c, _ = _project_point(bvh_glass, wf, ic[0], ic[1], 0.010)
        from tyson_common import set_origin
        set_origin(iris, c)
        parent_keep(iris, parent)
        # upper eyelid (black) with a 'Blink' shape key
        rx, ry = EYE_RX + 0.02, EYE_RY + 0.02
        lid_open = [(cu + rx * math.cos(a), cv + ry * math.sin(a))
                    for a in [math.radians(20 + 140 * i / 20) for i in range(21)]]
        lid_open += [(cu - rx * math.cos(math.radians(20)) * (1 - 2 * i / 20),
                      cv + ry * math.sin(math.radians(20)) + 0.035 * math.sin(math.pi * i / 20))
                     for i in range(1, 20)]
        bm = project_shape(bvh_glass, wf, lid_open, 0.016, grid=0.0)
        lid = _finish(f"Eye_{side}_Lid", bm, ["M_Paint_Black"], parent)
        _add_blink_key(lid, wf, cu, cv, bvh_glass)
        eyes.append(iris)
    return eyes


def _add_blink_key(lid, wf, cu, cv, bvh):
    """Shape key 'Blink' drops the lid's lower edge over the eye
    (Unity imports it as a BlendShape driven by TysonFaceController)."""
    lid.shape_key_add(name="Basis")
    key = lid.shape_key_add(name="Blink")
    key.value = 0.0                     # open by default (new keys start at 1 in 5.x)
    mw = lid.matrix_world
    inv = mw.inverted()
    for i, v in enumerate(lid.data.vertices):
        rel = (mw @ v.co) - wf.o
        u, vv = rel.dot(wf.U), rel.dot(wf.V)
        rx, ry = EYE_RX + 0.02, EYE_RY + 0.02
        if vv < cv + ry * 0.62:                 # lower edge of the lid band
            k = max(0.0, 1 - ((u - cu) / rx) ** 2)
            target = cv - ry * math.sqrt(k) - 0.004
            co, _ = _project_point(bvh, wf, u, target, 0.016)
            if co is not None:
                key.data[i].co = inv @ co


# ------------------------------------------------------------ decals
def build_decals(bvh, parent):
    bm = bmesh.new()
    # 03 on both doors (side frames: u runs front->rear on each side)
    project_text(bvh, SIDE_L, "03", (0.10, 0.52), 0.42, bm=bm, bold=0.012)
    project_text(bvh, SIDE_R, "03", (-0.10, 0.52), 0.42, bm=bm, bold=0.012)
    # 03 on the hood (readable from the front)
    project_text(bvh, HOOD, "03", (0.0, -1.70), 0.28, bm=bm, bold=0.010)
    _finish("Decal_03", bm, ["M_Decal_Black"], parent)
    bm = bmesh.new()
    project_text(bvh, FRONT, "WO", (0.0, 0.505), 0.07, bm=bm, bold=0.002)
    project_text(bvh, REAR, "WO", (0.0, 0.78), 0.075, bm=bm, bold=0.002)
    _finish("Decal_WO", bm, ["M_Gold_Accent"], parent)


# ------------------------------------------------------------ aero
def _loft_xz(profile_xz, y0, y1):
    """Extrude a closed XZ polygon along Y."""
    bm = bmesh.new()
    a = [bm.verts.new((x, y0, z)) for x, z in profile_xz]
    b = [bm.verts.new((x, y1, z)) for x, z in profile_xz]
    n = len(a)
    for i in range(n):
        bm.faces.new((a[i], a[(i + 1) % n], b[(i + 1) % n], b[i]))
    bm.faces.new(list(reversed(a)))
    bm.faces.new(b)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm


def build_splitter(parent):
    bm = bmesh.new()
    outline = []
    for i in range(25):
        t = i / 24
        x = -0.98 + 1.96 * t
        y = -2.33 + 0.10 * (abs(2 * t - 1) ** 3)
        outline.append((x, y))
    outline += [(0.98, -1.92), (-0.98, -1.92)]
    top = [bm.verts.new((x, y, 0.115)) for x, y in outline]
    bot = [bm.verts.new((x, y, 0.095)) for x, y in outline]
    n = len(top)
    bm.faces.new(top)
    bm.faces.new(list(reversed(bot)))
    for i in range(n):
        bm.faces.new((top[i], bot[i], bot[(i + 1) % n], top[(i + 1) % n]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    # winglets / canards at the corners
    for sx in (1, -1):
        c = box_bm(0.04, 0.22, 0.10, center=(sx * 0.93, -2.10, 0.20))
        bmesh_join(bm, c)
    _finish("Front_Splitter", bm, ["M_Carbon_Matte"], parent)
    # gold accent lip
    bm = bmesh.new()
    lip = [bm.verts.new((x, y - 0.004, 0.106)) for x, y in outline[:25]]
    lip2 = [bm.verts.new((x, y - 0.004, 0.100)) for x, y in outline[:25]]
    for i in range(24):
        bm.faces.new((lip[i], lip[i + 1], lip2[i + 1], lip2[i]))
    _finish("Front_Splitter_Accent", bm, ["M_Gold_Accent"], parent)


def build_side_skirts(parent):
    bm = bmesh.new()
    for sx in (1, -1):
        y0, y1 = AXLE_F + 0.42, AXLE_R - 0.42
        prof = [(sx * 0.90, 0.11), (sx * 1.005, 0.12), (sx * 1.01, 0.165),
                (sx * 0.92, 0.19)]
        bmesh_join(bm, _loft_xz(prof, y0, y1))
    _finish("Side_Skirts", bm, ["M_Carbon_Matte"], parent)
    bm = bmesh.new()
    for sx in (1, -1):
        prof = [(sx * 1.008, 0.150), (sx * 1.013, 0.150), (sx * 1.013, 0.156),
                (sx * 1.008, 0.156)]
        bmesh_join(bm, _loft_xz(prof, AXLE_F + 0.45, AXLE_R - 0.45))
    _finish("Side_Skirt_Accent", bm, ["M_Gold_Accent"], parent)


def build_diffuser(parent):
    bm = bmesh.new()
    # sloping floor
    pts = [(-0.80, 1.85, 0.13), (0.80, 1.85, 0.13), (0.80, 2.34, 0.30),
           (-0.80, 2.34, 0.30)]
    vs = [bm.verts.new(p) for p in pts]
    bm.faces.new(vs)
    bmesh.ops.solidify(bm, geom=list(bm.faces), thickness=0.012)
    for i in range(6):
        x = -0.70 + 1.40 * i / 5
        if abs(x) < 0.30:
            continue  # leave room for the exhaust tips
        fin = bmesh.new()
        fv = [fin.verts.new(p) for p in ((x, 1.88, 0.14), (x, 2.36, 0.31),
                                          (x, 2.36, 0.12), (x, 2.05, 0.11))]
        fin.faces.new(fv)
        bmesh.ops.solidify(fin, geom=list(fin.faces), thickness=0.012)
        bmesh_join(bm, fin)
    _finish("Rear_Diffuser", bm, ["M_Carbon_Matte"], parent)


def build_exhaust(parent):
    bm = bmesh.new()
    for sx in (1, -1):
        tip = lathe([(0.0, -0.20), (0.050, -0.20), (0.050, 0.0), (0.056, 0.004),
                     (0.058, 0.010), (0.046, 0.012), (0.043, -0.10), (0.0, -0.10)], 24, "Y")
        bmesh.ops.translate(tip, verts=tip.verts, vec=(sx * 0.095, 2.30, 0.27))
        bmesh_join(bm, tip)
    _finish("Exhaust_Tips", bm, ["M_Exhaust"], parent)
    e = empty("Exhaust_Point", (0, 2.32, 0.27), size=0.08)
    parent_keep(e, parent)


def build_spoiler(parent):
    """GT wing on twin swan-neck pylons with WO end plates."""
    bm = bmesh.new()
    chord, span, z, y = 0.30, 0.86, 1.20, 2.03
    # airfoil (XZ section along Y) extruded across X
    foil = []
    for i in range(16):
        t = i / 15
        foil.append((y - chord / 2 + chord * t, z + 0.025 * math.sin(math.pi * t) + 0.04 * t * t))
    for i in range(15, -1, -1):
        t = i / 15
        foil.append((y - chord / 2 + chord * t, z - 0.012 * math.sin(math.pi * t) + 0.035 * t * t))
    a = [bm.verts.new((-span, yy, zz)) for yy, zz in foil[:-1]]
    b = [bm.verts.new((span, yy, zz)) for yy, zz in foil[:-1]]
    n = len(a)
    for i in range(n):
        bm.faces.new((a[i], a[(i + 1) % n], b[(i + 1) % n], b[i]))
    bm.faces.new(list(reversed(a)))
    bm.faces.new(b)
    # gurney flap
    bmesh_join(bm, box_bm(2 * span, 0.008, 0.035, center=(0, y + chord / 2, z + 0.055)))
    # end plates
    for sx in (1, -1):
        plate = [(y - 0.20, z - 0.10), (y + 0.20, z - 0.06), (y + 0.21, z + 0.13),
                 (y - 0.12, z + 0.08)]
        pb = bmesh.new()
        pv = [pb.verts.new((sx * (span + 0.005), yy, zz)) for yy, zz in plate]
        pb.faces.new(pv)
        bmesh.ops.solidify(pb, geom=list(pb.faces), thickness=0.012)
        bmesh_join(bm, pb)
    # pylons (deck -> wing)
    for sx in (1, -1):
        p = bmesh.new()
        prof = [(y - 0.10, 0.93), (y + 0.12, 0.93), (y + 0.02, z - 0.01), (y - 0.08, z - 0.01)]
        pv = [p.verts.new((sx * 0.38, yy, zz)) for yy, zz in prof]
        p.faces.new(pv)
        bmesh.ops.solidify(p, geom=list(p.faces), thickness=0.022)
        bmesh_join(bm, p)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    ob = _finish("Spoiler_Wing", bm, ["M_Paint_Black"], parent)
    # WO on the end plates
    bm = bmesh.new()
    for fr, sx in ((SIDE_L, 1), (SIDE_R, -1)):
        bvh = bvh_for(["Spoiler_Wing"])
        project_text(bvh, fr, "WO", (sx * (y + 0.03), z + 0.02), 0.07, bm=bm,
                     offset=0.002, bold=0.002)
    _finish("Spoiler_Logo", bm, ["M_Gold_Accent"], ob)
    return ob


def build_mirrors(parent):
    out = []
    for side, sx in (("L", 1), ("R", -1)):
        bm = bmesh.new()
        # housing: squashed sphere
        res = bmesh.ops.create_uvsphere(bm, u_segments=16, v_segments=10, radius=1.0)
        m = (Matrix.Translation((sx * 0.99, -0.56, 0.945))
             @ Matrix.Diagonal((0.11, 0.075, 0.055, 1)))
        bmesh.ops.transform(bm, matrix=m, verts=res["verts"])
        # flatten the back where the glass sits
        for v in res["verts"]:
            if v.co.y > -0.56 + 0.035:
                v.co.y = -0.56 + 0.035
        stalk = box_bm(0.16, 0.035, 0.016, center=(sx * 0.86, -0.55, 0.905))
        bmesh_join(bm, stalk)
        ob = _finish(f"Mirror_{side}", bm, ["M_Paint_Black"], parent)
        gb = bmesh.new()
        g = [gb.verts.new((sx * 0.99 + sx * dx, -0.56 + 0.036, 0.945 + dz))
             for dx, dz in ((-0.095, -0.042), (0.095, -0.042), (0.095, 0.042), (-0.095, 0.042))]
        gb.faces.new(g if sx > 0 else list(reversed(g)))
        _orient(gb, gb.faces, Vector((0, 1, 0)))
        _finish(f"Mirror_{side}_Glass", gb, ["M_Chrome"], ob)
        out.append(ob)
    return out


def build_arch_flares(parent):
    """Black flare lips around the four arches (wide-body look)."""
    bm = bmesh.new()
    from tyson_common import ARCH_R
    for y in (AXLE_F, AXLE_R):
        for sx in (1, -1):
            n = 28
            a0, a1 = math.radians(-12), math.radians(192)
            ring_o, ring_i = [], []
            for i in range(n + 1):
                a = a0 + (a1 - a0) * i / n
                from tyson_common import ARCH_CZ, ARCH_SY
                yy = y - math.cos(a) * (ARCH_R + 0.012) * ARCH_SY
                zz = ARCH_CZ + math.sin(a) * (ARCH_R + 0.012)
                # outer face of flare follows body width (approx.)
                from tyson_body import T_W
                from tyson_common import table_interp
                wx = table_interp(T_W, yy) + 0.012
                ring_o.append(bm.verts.new((sx * wx, yy, zz)))
                yy2 = y - math.cos(a) * (ARCH_R + 0.05) * ARCH_SY
                zz2 = ARCH_CZ + math.sin(a) * (ARCH_R + 0.05)
                # lip folds 4cm inwards so it overhangs the tyre shoulder
                ring_i.append(bm.verts.new((sx * (table_interp(T_W, yy2) - 0.04), yy2, zz2)))
            for i in range(n):
                f = bm.faces.new((ring_o[i], ring_o[i + 1], ring_i[i + 1], ring_i[i]))
                f.normal_update()
                if f.normal.x * sx < 0:
                    f.normal_flip()
    _finish("Arch_Flares", bm, ["M_Carbon_Matte"], parent)


# ------------------------------------------------------------ main
def build(parents):
    bvh = bvh_for(BODY_PARTS)
    bvh_glass = bvh_for(GLASS_PARTS)
    build_lights(bvh, parents)
    build_face(bvh, bvh_glass, parents["Face"])
    build_decals(bvh, parents["Exterior_Body"])
    build_splitter(parents["Exterior_Body"])
    build_side_skirts(parents["Exterior_Body"])
    build_diffuser(parents["Exterior_Body"])
    build_exhaust(parents["Exterior_Body"])
    build_arch_flares(parents["Exterior_Body"])
    build_spoiler(parents["Spoiler"])
    build_mirrors(parents["Mirrors"])
