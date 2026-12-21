"""Blender: makes the FBX exporter write the spec map where StarDrive BlackBox reads it. Run once per Blender session,
before exporting, in Blender's Text Editor or Python console.

Blender's FBX exporter wires a texture on the Principled BSDF's Specular input to the FBX property SpecularFactor.
The game reads the spec map only from SpecularColor, so without this the spec map is ignored. The model's shine
strength still comes from the Specular value: the FBX SpecularFactor is Specular / 2.
Tested in Blender 3.5. A newer Blender may name this entry differently; then it stops with an error instead of
exporting the wrong way, and fix_blender_fbx.py can rewire the exported file instead.
"""
import io_scene_fbx.export_fbx_bin as fbx_bin

table = fbx_bin.PRINCIPLED_TEXTURE_SOCKETS_TO_FBX
if not any(sock == "specular_texture" for sock, _ in table):
    raise RuntimeError("this Blender's FBX exporter has no specular_texture entry: check how it wires the spec map")
fbx_bin.PRINCIPLED_TEXTURE_SOCKETS_TO_FBX = tuple(
    (sock, b"SpecularColor" if sock == "specular_texture" else prop) for sock, prop in table)
print("Spec map now exports to SpecularColor")
