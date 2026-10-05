"""Quick multi-angle Workbench preview renders for iteration."""
import math
import os
import bpy
from mathutils import Vector

VIEWS = {
    "front34": (Vector((5.2, -6.2, 2.2)), Vector((0, 0, 0.55)), 32),
    "side":    (Vector((9.0, 0.0, 0.75)), Vector((0, 0, 0.6)), 50),
    "front":   (Vector((0.0, -9.0, 0.85)), Vector((0, 0, 0.6)), 50),
    "rear34":  (Vector((-5.0, 6.0, 2.4)), Vector((0, 0, 0.55)), 32),
    "top":     (Vector((0.0, 0.0, 12.0)), Vector((0, 0.0, 0)), 30),
    "back":    (Vector((0.0, 9.0, 0.85)), Vector((0, 0, 0.6)), 50),
    "face":    (Vector((1.2, -4.6, 1.5)), Vector((0, -1.3, 0.75)), 40),
    "door":    (Vector((4.0, 0.2, 0.8)), Vector((0, 0.2, 0.55)), 45),
    "cockpit": (Vector((0.9, 0.9, 1.9)), Vector((-0.2, -0.6, 0.85)), 22),
}


def _cam():
    cam = bpy.data.objects.get("PreviewCam")
    if cam is None:
        cam = bpy.data.objects.new("PreviewCam", bpy.data.cameras.new("PreviewCam"))
        bpy.context.scene.collection.objects.link(cam)
    return cam


def render(out_dir, views=None, res=(900, 560), engine="BLENDER_WORKBENCH",
           hide=()):
    sc = bpy.context.scene
    cam = _cam()
    old_cam, old_engine = sc.camera, sc.render.engine
    old_res = (sc.render.resolution_x, sc.render.resolution_y, sc.render.resolution_percentage)
    sc.camera = cam
    sc.render.engine = engine
    sc.render.resolution_x, sc.render.resolution_y = res
    sc.render.resolution_percentage = 100
    if engine == "BLENDER_WORKBENCH":
        sh = sc.display.shading
        sh.light = "STUDIO"
        sh.color_type = "MATERIAL"
        sh.show_cavity = True
        sh.show_specular_highlight = True
        sh.show_backface_culling = True
    hidden = []
    for ob in bpy.data.objects:
        if any(ob.name.startswith(h) for h in hide) and not ob.hide_render:
            ob.hide_render = True
            hidden.append(ob)
    paths = []
    for name in (views or VIEWS.keys()):
        loc, tgt, lens = VIEWS[name]
        cam.location = loc
        d = tgt - loc
        cam.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()
        cam.data.lens = lens
        if name == "top":
            cam.rotation_euler = (0, 0, math.radians(90))
        p = os.path.join(out_dir, f"prev_{name}.png")
        sc.render.filepath = p
        bpy.ops.render.render(write_still=True)
        paths.append(p)
    for ob in hidden:
        ob.hide_render = False
    sc.camera, sc.render.engine = old_cam, old_engine
    sc.render.resolution_x, sc.render.resolution_y, sc.render.resolution_percentage = old_res
    return paths
