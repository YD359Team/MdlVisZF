"""Run with blender -b --factory-startup --python-exit-code 1 --python tools/check-fbx-rig.py -- Rig.fbx."""
import sys

import bpy
from mathutils import Vector

bpy.ops.wm.read_factory_settings(use_empty=True)
assert bpy.ops.import_scene.fbx(filepath=sys.argv[-1]) == {"FINISHED"}
mesh, = [o for o in bpy.context.scene.objects if o.type == "MESH"]
rig, = [o for o in bpy.context.scene.objects if o.type == "ARMATURE"]
assert mesh.find_armature() == rig
assert rig.data.bones["Cube"].parent == rig.data.bones["Root"]
assert (rig.matrix_world @ rig.data.bones["Root"].head_local - Vector((0, 0, -16))).length < 0.001
assert (rig.matrix_world @ rig.data.bones["Cube"].head_local).length < 0.001
assert len(mesh.data.vertices) == 24
assert abs(mesh.vertex_groups["Root"].weight(0) - 0.5) < 0.0001
assert abs(mesh.vertex_groups["Cube"].weight(0) - 0.5) < 0.0001


def evaluated():
    bpy.context.view_layer.update()
    obj = mesh.evaluated_get(bpy.context.evaluated_depsgraph_get())
    return [obj.matrix_world @ v.co for v in obj.data.vertices]


rest = evaluated()
for v, p in zip(mesh.data.vertices, rest):
    assert (mesh.matrix_world @ v.co - p).length < 0.001
# Connected bones cannot translate independently. Rotate the child around its own pivot.
child = rig.pose.bones["Cube"]
child.rotation_mode = "XYZ"
child.rotation_euler.x += 0.7
posed = evaluated()
transform = rig.matrix_world @ child.matrix @ child.bone.matrix_local.inverted() @ rig.matrix_world.inverted()
assert (posed[1] - rest[1]).length > 1
for i, (before, after) in enumerate(zip(rest, posed)):
    expected = before.lerp(transform @ before, 0.5 if i == 0 else 1.0)
    assert (after - expected).length < 0.001, (i, after, expected)
print("Verified Blender armature, bone hierarchy, rest pivots, normalized weights and deformation")
