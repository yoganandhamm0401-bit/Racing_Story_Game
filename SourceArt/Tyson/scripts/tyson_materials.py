"""PBR materials for Tyson WO-03 (Principled BSDF -> FBX -> Unity URP/Lit).

Kept deliberately small: one material per surface type so the whole car
renders in ~14 draw calls at LOD0 (fewer at LOD1/LOD2 where interior and
small parts are dropped).
"""
import bpy

SPECS = {
    # name:            (base rgb,               metal, rough, emission rgb, strength, alpha)
    "M_Paint_White":   ((0.86, 0.85, 0.82),     0.0, 0.22, None, 0, 1),
    "M_Paint_Black":   ((0.010, 0.010, 0.012),  0.0, 0.18, None, 0, 1),
    "M_Gold_Accent":   ((0.80, 0.56, 0.28),     1.0, 0.30, None, 0, 1),
    "M_Carbon_Matte":  ((0.025, 0.025, 0.028),  0.0, 0.55, None, 0, 1),
    "M_Glass":         ((0.04, 0.05, 0.06),     0.0, 0.03, None, 0, 0.35),
    "M_Glass_Light":   ((0.85, 0.85, 0.88),     0.0, 0.02, None, 0, 0.25),
    "M_Tyre":          ((0.030, 0.030, 0.030),  0.0, 0.85, None, 0, 1),
    "M_Rim_Black":     ((0.020, 0.020, 0.022),  0.6, 0.30, None, 0, 1),
    "M_Brake_Disc":    ((0.35, 0.35, 0.36),     1.0, 0.42, None, 0, 1),
    "M_Caliper_Gold":  ((0.72, 0.50, 0.20),     0.8, 0.35, None, 0, 1),
    "M_Chrome":        ((0.80, 0.80, 0.82),     1.0, 0.08, None, 0, 1),
    "M_Light_DRL":     ((0.90, 0.95, 1.00),     0.0, 0.10, (0.85, 0.92, 1.0), 6, 1),
    "M_Light_Head":    ((0.60, 0.62, 0.65),     0.9, 0.10, None, 0, 1),
    "M_Light_Tail":    ((0.35, 0.01, 0.01),     0.0, 0.15, (1.0, 0.04, 0.02), 3, 1),
    "M_Light_Brake":   ((0.30, 0.01, 0.01),     0.0, 0.15, (1.0, 0.02, 0.01), 0, 1),
    "M_Light_Reverse": ((0.75, 0.75, 0.78),     0.0, 0.10, (1.0, 1.0, 1.0), 0, 1),
    "M_Light_Indicator": ((0.60, 0.30, 0.02),   0.0, 0.15, (1.0, 0.45, 0.02), 0, 1),
    "M_Eye_White":     ((0.92, 0.92, 0.90),     0.0, 0.30, None, 0, 1),
    "M_Eye_Iris":      ((0.36, 0.19, 0.07),     0.0, 0.25, None, 0, 1),
    "M_Eye_Pupil":     ((0.005, 0.004, 0.003),  0.0, 0.10, None, 0, 1),
    "M_Mouth":         ((0.45, 0.04, 0.05),     0.0, 0.40, None, 0, 1),
    "M_Decal_Black":   ((0.012, 0.012, 0.014),  0.0, 0.30, None, 0, 1),
    "M_Int_Leather":   ((0.020, 0.020, 0.022),  0.0, 0.55, None, 0, 1),
    "M_Int_Alcantara": ((0.045, 0.045, 0.048),  0.0, 0.90, None, 0, 1),
    "M_Int_Plastic":   ((0.030, 0.030, 0.032),  0.0, 0.65, None, 0, 1),
    "M_Int_Stitch_Gold": ((0.75, 0.52, 0.22),   0.3, 0.50, None, 0, 1),
    "M_Gauge_Face":    ((0.01, 0.01, 0.012),    0.0, 0.30, (0.05, 0.06, 0.08), 1, 1),
    "M_Gauge_Needle":  ((1.0, 0.25, 0.05),      0.0, 0.30, (1.0, 0.25, 0.05), 4, 1),
    "M_Gauge_Marks":   ((0.9, 0.9, 0.9),        0.0, 0.30, (0.9, 0.9, 0.95), 2, 1),
    "M_Underbody":     ((0.02, 0.02, 0.02),     0.0, 0.80, None, 0, 1),
    "M_Exhaust":       ((0.25, 0.22, 0.20),     1.0, 0.35, None, 0, 1),
    "M_Suspension":    ((0.25, 0.25, 0.27),     0.9, 0.40, None, 0, 1),
    "M_Spring_Gold":   ((0.70, 0.48, 0.18),     0.7, 0.40, None, 0, 1),
}


def get(name):
    mat = bpy.data.materials.get(name)
    if mat is None:
        mat = bpy.data.materials.new(name)
    rgb, metal, rough, emis, strength, alpha = SPECS[name]
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*rgb, 1)
    bsdf.inputs["Metallic"].default_value = metal
    bsdf.inputs["Roughness"].default_value = rough
    if "Coat Weight" in bsdf.inputs and name.startswith("M_Paint"):
        bsdf.inputs["Coat Weight"].default_value = 1.0
        bsdf.inputs["Coat Roughness"].default_value = 0.03
    if emis:
        bsdf.inputs["Emission Color"].default_value = (*emis, 1)
        bsdf.inputs["Emission Strength"].default_value = strength
    bsdf.inputs["Alpha"].default_value = alpha
    if alpha < 1:
        try:
            mat.surface_render_method = "BLENDED"
        except AttributeError:
            mat.blend_method = "BLEND"
    # one-sided like Unity's URP Lit (Cull Back): the windshield eyes and decals are
    # invisible from the cockpit, body panels are covered inside by the cabin trim
    mat.use_backface_culling = alpha >= 1
    mat.diffuse_color = (*rgb, alpha)          # solid-view colour
    mat.metallic = metal
    mat.roughness = rough
    return mat


def build_all():
    return {n: get(n) for n in SPECS}
