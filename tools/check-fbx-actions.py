"""Verify direct action changes in Blender with the MDLVIS_ACTION_FIXTURE export."""
import sys

import bpy
from mathutils import Vector

bpy.ops.wm.read_factory_settings(use_empty=True)
assert bpy.ops.import_scene.fbx(filepath=sys.argv[-1]) == {"FINISHED"}
rig, = [o for o in bpy.context.scene.objects if o.type == "ARMATURE"]
assert bpy.context.scene.render.fps == 30


def delta(name):
    bone = rig.pose.bones[name]
    return rig.matrix_world @ bone.matrix @ bone.bone.matrix_local.inverted() @ rig.matrix_world.inverted()


# Do not reset the pose between actions. An inactive channel must not inherit the previous action.
for name in ("Walk", "Strike", "Walk"):
    action, = [a for a in bpy.data.actions if name in a.name]
    rig.animation_data.action = action
    start, end = action.frame_range
    assert abs(end - start - 30) < 0.01, (start, end)
    bpy.context.scene.frame_set(int(start + 15))
    bpy.context.view_layer.update()
    root = delta("Root")
    arm = delta("Arm")
    if name == "Walk":
        assert (root.translation - Vector((1, 0, 0))).length < 0.002
        assert (arm.translation - root.translation).length < 0.002
        assert (arm.to_3x3() @ Vector((1, 0, 0)) - Vector((1, 0, 0))).length < 0.002
    else:
        assert root.translation.length < 0.002
        assert (arm.translation - Vector((1.207107, 1.87868, -1.207107))).length < 0.002
        assert (arm.to_3x3() @ Vector((1, 0, 0)) - Vector((0.853553, 0.5, 0.146447))).length < 0.002
print("Verified 30 fps, two one-second actions, and Walk / Strike / Walk without resetting pose")
