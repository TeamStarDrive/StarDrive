"""Blender: shows the selected models as StarDrive BlackBox draws them. Run in Blender's Text Editor or Python console.

The game reads only each mesh's own points and ignores the object's location, rotation and scale. Blender applies
them, so a model imported from a game FBX can look mirrored, upside down or scaled in Blender. This sets every
selected mesh object to rotation X 90, Y 0, Z 0, scale 1, location 0, WITHOUT applying it: the mesh data is not
touched, so the exported file reads in game exactly as before. Afterwards Blender shows the ship as the game does:
nose toward +Y, top toward +Z, right side toward +X, 1 Blender unit = 1 game unit.
Keep this transform while you edit, never apply it (Ctrl+A), and export with Apply Transform OFF.
"""
import math

import bpy

for obj in bpy.context.selected_objects:
    if obj.type != "MESH":
        continue
    was = (tuple(round(math.degrees(v), 1) for v in obj.rotation_euler), tuple(round(v, 3) for v in obj.scale),
           tuple(round(v, 3) for v in obj.location))
    obj.rotation_mode = "XYZ"
    obj.rotation_euler = (math.radians(90.0), 0.0, 0.0)
    obj.scale = (1.0, 1.0, 1.0)
    obj.location = (0.0, 0.0, 0.0)
    print(f"{obj.name}: rotation {was[0]} scale {was[1]} location {was[2]} -> rotation (90, 0, 0), scale 1, location 0")
