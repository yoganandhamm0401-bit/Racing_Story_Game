"""Build Tyson WO-03 end to end and assemble the Unity-ready hierarchy.

Run inside Blender:
    import sys; sys.path.insert(0, r"<repo>/SourceArt/Tyson/scripts")
    import tyson_build; tyson_build.run()
"""
import importlib
import bpy
from mathutils import Vector

import tyson_common as C
import tyson_materials as M
import tyson_body
import tyson_wheels
import tyson_details

GROUPS = ["Chassis", "Exterior_Body", "Face", "Interior", "Steering_System",
          "Suspension", "Brake_System", "Headlights", "Taillights", "Spoiler",
          "Mirrors"]

# hinge pivots (world) for opening panels
PIVOTS = {
    "Door_L": (0.93, tyson_body.Y_DOOR_FRONT + 0.02, 0.55),
    "Door_R": (-0.93, tyson_body.Y_DOOR_FRONT + 0.02, 0.55),
    "Hood": (0.0, tyson_body.Y_COWL - 0.02, 0.83),
    "Trunk": (0.0, tyson_body.Y_TRUNK_FRONT, 0.96),
}


def reload_all():
    for m in (C, M, tyson_body, tyson_wheels, tyson_details):
        importlib.reload(m)


def clear_previous():
    root = bpy.data.objects.get(C.ROOT_NAME)
    if root:
        C.remove_tree(C.ROOT_NAME)
    coll = bpy.data.collections.get(C.COLL_NAME)
    if coll:
        for ob in list(coll.all_objects):
            C.remove_object(ob.name)
    for me in list(bpy.data.meshes):
        if me.users == 0:
            bpy.data.meshes.remove(me)


def make_groups(root):
    g = {}
    for name in GROUPS:
        g[name] = C.empty(name, (0, 0, 0), parent=root, size=0.15)
    return g


def run(stages=("body", "wheels", "details", "interior", "rig")):
    reload_all()
    clear_previous()
    C.get_collection()
    root = C.empty(C.ROOT_NAME, (0, 0, 0), size=1.0, kind="ARROWS")
    g = make_groups(root)

    parts = tyson_body.build()
    for name, ob in parts.items():
        if name in ("Underbody", "Wheel_Wells"):
            C.parent_keep(ob, g["Chassis"])
        elif name.startswith("Glass_Door_"):
            continue
        else:
            C.parent_keep(ob, g["Exterior_Body"])
    for name, piv in PIVOTS.items():
        C.set_origin(parts[name], piv)
    for side in "LR":
        C.parent_keep(parts[f"Glass_Door_{side}"], parts[f"Door_{side}"])

    if "wheels" in stages:
        wheels = tyson_wheels.build(susp_parent=g["Suspension"])
        for piv in wheels.values():
            C.parent_keep(piv, root)

    if "details" in stages:
        tyson_details.build(g)

    if "interior" in stages:
        import tyson_interior
        importlib.reload(tyson_interior)
        tyson_interior.build(g)

    if "rig" in stages:
        import tyson_rig
        importlib.reload(tyson_rig)
        tyson_rig.build(root, g)
    return root
