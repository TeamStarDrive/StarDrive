"""Blender: turns meshes made in Blender the game's way round. Select the new mesh objects only, in Object Mode, and run
this ONCE in Blender's Text Editor or Python console, before joining them into a game model or exporting them.

- StarDrive BlackBox draws the side of a triangle that Blender treats as the back, so a mesh made in Blender shows
  its inside in game. This reverses every face and keeps the shading normals pointing out, as game models have
  them (Blender's Face Orientation overlay then shows red outside, as on every game model).
- Blender counts UV v from the bottom of the image, the game from the top. This flips v, so the texture lands in
  game where it shows in Blender now.
It works on the selected mesh objects, not on the active one only, and changes nothing unless every one of them has a
UV map: unwrap first. Never run it on a model imported from a game FBX: that one is already the game's way round.
Running it twice undoes it. Tested in Blender 3.5; written for 4.x too (Auto Smooth and calc_normals_split are gone
there).
"""
import bpy
import bmesh

meshes = [o for o in bpy.context.selected_objects if o.type == "MESH"]
if not meshes:
    raise RuntimeError("select the mesh objects made in Blender first")
no_uv = [o.name for o in meshes if not o.data.uv_layers.active]
if no_uv:
    raise RuntimeError(f"no UV map on {', '.join(no_uv)}: unwrap them first; nothing was changed")


def corner_normal(me, li):
    return (me.corner_normals[li].vector if hasattr(me, "corner_normals") else me.loops[li].normal).copy()


done = set()
for obj in meshes:
    me = obj.data
    if me.name in done:  # linked duplicates (Alt+D) share one mesh: turn it once
        print(f"{obj.name}: shares its mesh with an object already turned")
        continue
    done.add(me.name)
    if hasattr(me, "use_auto_smooth"):      # Blender up to 4.0: custom normals need Auto Smooth
        me.use_auto_smooth = True
    if hasattr(me, "calc_normals_split"):   # Blender up to 4.0
        me.calc_normals_split()
    keep = {(p.index, me.loops[li].vertex_index): corner_normal(me, li) for p in me.polygons for li in p.loop_indices}
    bm = bmesh.new()
    bm.from_mesh(me)
    bmesh.ops.reverse_faces(bm, faces=bm.faces[:])
    bm.to_mesh(me)
    bm.free()
    custom = [None] * len(me.loops)
    for p in me.polygons:
        for li in p.loop_indices:
            custom[li] = keep[(p.index, me.loops[li].vertex_index)]
    me.normals_split_custom_set(custom)
    for d in me.uv_layers.active.data:
        d.uv.y = 1.0 - d.uv.y
    print(f"{obj.name}: faces reversed for the game, shading normals kept, UVs flipped")
