using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xna.Framework;

namespace UnitTests.Graphics
{
    // writes <cut> with the bones, weights, material and animation of <original>: env SKIN_ORIG, SKIN_CUT, SKIN_OUT, SKIN_LOG
    [TestClass]
    public class ZzSkinTransplant : Ship_Game.Data.Mesh.MeshInterface
    {
        public ZzSkinTransplant() : base(null) { }

        [DllImport("SDNative.dll", EntryPoint = "SDMeshAddBoneTRS")]
        static extern unsafe void AddBoneTRS(SdMesh* mesh, [MarshalAs(UnmanagedType.LPWStr)] string name, int boneIndex, int parentBone, in SdBonePoseInfo pose);

        [DllImport("SDNative.dll", EntryPoint = "SDMeshAddSkinnedBone")]
        static extern unsafe void AddSkinnedBone(SdMesh* mesh, [MarshalAs(UnmanagedType.LPWStr)] string name, int boneIndex, int parentBone, in SdBonePoseInfo pose, in Matrix inverseBind);

        [DllImport("SDNative.dll", EntryPoint = "SDMeshAddAnimationKeyFrame")]
        static extern unsafe void AddKeyFrame(SdMesh* mesh, SdAnimationClip clip, SdBoneAnimation anim, in SdAnimationKeyFrameInfo key);

        sealed class Bone { public string Name; public int Parent; public SdBonePoseInfo Pose; }
        sealed class Track { public int Bone; public SdAnimationKeyFrameInfo[] Keys; }

        static string LogPath;
        static readonly StringBuilder Sb = new();
        static void Log(string line) { Sb.AppendLine(line); File.AppendAllText(LogPath, line + Environment.NewLine); }

        static unsafe int Offset(SdVertexData d, int usage)
        {
            for (int i = 0; i < d.LayoutCount; ++i)
                if (d.Layout[i].NativeUsage == usage) return d.Layout[i].Offset;
            return -1;
        }

        static (int, int, int) Cell(Vector3 p) => ((int)MathF.Floor(p.X * 4f), (int)MathF.Floor(p.Y * 4f), (int)MathF.Floor(p.Z * 4f));

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        struct OutVertex
        {
            public Vector3 Pos;
            public Vector3 Normal;
            public Vector2 Uv;
            public uint Indices;
            public Vector4 Weights;
        }

        [TestMethod]
        public unsafe void Transplant()
        {
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
            string origPath = Environment.GetEnvironmentVariable("SKIN_ORIG");
            string cutPath = Environment.GetEnvironmentVariable("SKIN_CUT");
            string outPath = Environment.GetEnvironmentVariable("SKIN_OUT");
            LogPath = Environment.GetEnvironmentVariable("SKIN_LOG");
            if (string.IsNullOrEmpty(origPath) || string.IsNullOrEmpty(cutPath) || string.IsNullOrEmpty(outPath) || string.IsNullOrEmpty(LogPath))
                Assert.Inconclusive("set SKIN_ORIG, SKIN_CUT, SKIN_OUT and SKIN_LOG");
            File.WriteAllText(LogPath, "");

            SdMesh* orig = SDMeshOpen(origPath);
            Assert.IsTrue(orig != null, $"cannot open {origPath}");
            SdMesh* cut = null, dst = null;
            try
            {
                Log($"original {origPath}: groups={orig->NumGroups} skinnedBones={orig->NumSkinnedBones} clips={orig->NumAnimClips}");
                Assert.IsTrue(orig->NumSkinnedBones > 0, "the original has no skinned bones");

                var bones = new Bone[orig->NumSkinnedBones];
                for (int i = 0; i < bones.Length; ++i)
                {
                    SdSkinnedBoneInfo b = SDMeshGetSkinnedBone(orig, i);
                    Assert.AreEqual(i, b.BoneIndex, $"bone {i} has BoneIndex {b.BoneIndex}");
                    bones[i] = new Bone { Name = b.Name.AsString, Parent = b.ParentBone, Pose = b.BindPose };
                }
                var clips = new List<(string Name, float Duration, Track[] Tracks)>();
                for (int c = 0; c < orig->NumAnimClips; ++c)
                {
                    SdAnimationClipInfo ci = SDMeshGetAnimationClip(orig, c);
                    var tracks = new Track[ci.NumAnimations];
                    for (int a = 0; a < tracks.Length; ++a)
                    {
                        SdBoneAnimationInfo bai = SDMeshGetBoneAnimation(orig, c, a);
                        var keys = new SdAnimationKeyFrameInfo[bai.NumFrames];
                        for (int f = 0; f < keys.Length; ++f)
                            keys[f] = SDMeshGetAnimationKeyFrame(orig, c, a, f);
                        tracks[a] = new Track { Bone = bai.SkinnedBoneIndex, Keys = keys };
                    }
                    clips.Add((ci.Name.AsString, ci.Duration, tracks));
                    Log($"  clip '{ci.Name.AsString}' {ci.Duration:F3}s tracks={tracks.Length}");
                }

                var oPos = new List<Vector3>();
                var oUv = new List<Vector2>();
                var oIdx = new List<uint>();
                var oW = new List<Vector4>();
                SdMaterial* oMat = null;
                var materials = new HashSet<IntPtr>();
                for (int gi = 0; gi < orig->NumGroups; ++gi)
                {
                    SdMeshGroup* g = SDMeshGetGroup(orig, gi);
                    if (oMat == null) oMat = g->Mat;
                    if (g->Mat != null) materials.Add((IntPtr)g->Mat);
                    SdVertexData d = SDMeshGroupGetData(g);
                    int p = Offset(d, 0), u = Offset(d, 5), bi = Offset(d, 2), bw = Offset(d, 1);
                    Assert.IsTrue(p >= 0 && u >= 0 && bi >= 0 && bw >= 0, $"original group {gi} lacks position, UV or skin data");
                    for (int v = 0; v < d.VertexCount; ++v)
                    {
                        byte* b = d.VertexData + v * d.VertexStride;
                        oPos.Add(*(Vector3*)(b + p));
                        oUv.Add(*(Vector2*)(b + u));
                        oIdx.Add(*(uint*)(b + bi));
                        oW.Add(*(Vector4*)(b + bw));
                    }
                }
                Assert.IsTrue(oMat != null, "the original has no material");
                // every section of the result takes the original's one material, so a model of several cannot be done
                if (materials.Count > 1)
                    Assert.Fail($"the original has {materials.Count} materials; the transplant gives every section one, so it takes models of one material only: nothing written");
                // the result names its textures by file name, so they must sit next to the original, as next to the result
                string origDir = Path.GetDirectoryName(Path.GetFullPath(origPath));
                foreach (string tex in new[] { oMat->DiffusePath.AsString, oMat->AlphaPath.AsString, oMat->SpecularPath.AsString,
                                               oMat->NormalPath.AsString, oMat->EmissivePath.AsString })
                {
                    if (!string.IsNullOrEmpty(tex) && !string.Equals(Path.GetDirectoryName(Path.GetFullPath(tex)), origDir, StringComparison.OrdinalIgnoreCase))
                        Assert.Fail($"texture '{tex}' is not in the original's folder: the result names textures by file name only and would load it untextured. Keep the textures next to the original: nothing written");
                }
                var grid = new Dictionary<(int, int, int), List<int>>();
                for (int i = 0; i < oPos.Count; ++i)
                {
                    var c = Cell(oPos[i]);
                    if (!grid.TryGetValue(c, out var list)) grid[c] = list = new List<int>();
                    list.Add(i);
                }
                Log($"  vertices={oPos.Count} material '{oMat->Name.AsString}' diffuse='{oMat->DiffusePath.AsString}' specular='{oMat->SpecularPath.AsString}' normal='{oMat->NormalPath.AsString}' emissive='{oMat->EmissivePath.AsString}' alpha='{oMat->AlphaPath.AsString}' spec={oMat->Specular} a={oMat->Alpha}");

                cut = SDMeshOpen(cutPath);
                Assert.IsTrue(cut != null, $"cannot open {cutPath}");
                Log($"cut {cutPath}: groups={cut->NumGroups} faces={cut->NumFaces} skinnedBones={cut->NumSkinnedBones}");

                string name = Path.GetFileNameWithoutExtension(outPath);
                dst = SDMeshCreateEmpty(name);
                SdMaterial* mat = SDMeshCreateMaterial(dst, oMat->Name.AsString,
                    Path.GetFileName(oMat->DiffusePath.AsString), Path.GetFileName(oMat->AlphaPath.AsString),
                    Path.GetFileName(oMat->SpecularPath.AsString), Path.GetFileName(oMat->NormalPath.AsString),
                    Path.GetFileName(oMat->EmissivePath.AsString),
                    oMat->AmbientColor, oMat->DiffuseColor, oMat->SpecularColor, oMat->EmissiveColor, oMat->Specular, oMat->Alpha);

                var order = new List<int>();
                var placed = new bool[bones.Length];
                while (order.Count < bones.Length)
                {
                    int before = order.Count;
                    for (int i = 0; i < bones.Length; ++i)
                        if (!placed[i] && (bones[i].Parent < 0 || placed[bones[i].Parent])) { placed[i] = true; order.Add(i); }
                    Assert.IsTrue(order.Count > before, "bone parents form a cycle");
                }
                var modelIndex = new int[bones.Length];
                for (int k = 0; k < order.Count; ++k) modelIndex[order[k]] = k;
                foreach (int i in order)
                    AddBoneTRS(dst, bones[i].Name, modelIndex[i], bones[i].Parent < 0 ? -1 : modelIndex[bones[i].Parent], in bones[i].Pose);
                Matrix identity = Matrix.Identity;
                for (int i = 0; i < bones.Length; ++i)
                    AddSkinnedBone(dst, bones[i].Name, i, bones[i].Parent, in bones[i].Pose, in identity);

                var layout = new SdVertexElement[]
                {
                    new() { Offset = 0,  Size = 12, NativeFormat = 2, NativeUsage = 0 },
                    new() { Offset = 12, Size = 12, NativeFormat = 2, NativeUsage = 3 },
                    new() { Offset = 24, Size = 8,  NativeFormat = 1, NativeUsage = 5 },
                    new() { Offset = 32, Size = 4,  NativeFormat = 5, NativeUsage = 2 },
                    new() { Offset = 36, Size = 16, NativeFormat = 3, NativeUsage = 1 },
                };
                int missing = 0, uvOff = 0, total = 0, mixed = 0;
                float worst = 0f;
                for (int gi = 0; gi < cut->NumGroups; ++gi)
                {
                    SdMeshGroup* g = SDMeshGetGroup(cut, gi);
                    string gName = g->Name.AsString;
                    SdVertexData d = SDMeshGroupGetData(g);
                    if (d.VertexCount == 0 || d.IndexCount == 0) { Log($"  cut group '{gName}' is empty, skipped"); continue; }
                    int p = Offset(d, 0), u = Offset(d, 5), n = Offset(d, 3);
                    Assert.IsTrue(p >= 0 && u >= 0 && n >= 0, $"cut group '{gName}' lacks position, UV or normal");
                    var verts = new OutVertex[d.VertexCount];
                    int gMissing = 0;
                    for (int v = 0; v < d.VertexCount; ++v)
                    {
                        byte* b = d.VertexData + v * d.VertexStride;
                        Vector3 pos = *(Vector3*)(b + p);
                        Vector2 uv = *(Vector2*)(b + u);
                        var c = Cell(pos);
                        int best = -1;
                        float bestD = float.MaxValue;
                        bool bestUv = false;
                        uint firstIdx = 0; Vector4 firstW = default; bool seen = false, differ = false;
                        for (int dx = -1; dx <= 1; ++dx)
                        for (int dy = -1; dy <= 1; ++dy)
                        for (int dz = -1; dz <= 1; ++dz)
                        {
                            if (!grid.TryGetValue((c.Item1 + dx, c.Item2 + dy, c.Item3 + dz), out var list)) continue;
                            foreach (int j in list)
                            {
                                float dist = Vector3.Distance(pos, oPos[j]);
                                if (dist <= 0.05f)
                                {
                                    if (!seen) { seen = true; firstIdx = oIdx[j]; firstW = oW[j]; }
                                    else if (oIdx[j] != firstIdx || Vector4.Distance(oW[j], firstW) > 1e-4f) differ = true;
                                }
                                bool uvSame = Vector2.Distance(uv, oUv[j]) < 0.002f;
                                if ((uvSame && !bestUv) || (uvSame == bestUv && dist < bestD)) { best = j; bestD = dist; bestUv = uvSame; }
                            }
                        }
                        ++total;
                        if (best < 0 || bestD > 0.05f) { ++missing; ++gMissing; continue; }
                        if (!bestUv) ++uvOff;
                        if (differ) ++mixed;
                        worst = MathF.Max(worst, bestD);
                        verts[v] = new OutVertex { Pos = pos, Normal = *(Vector3*)(b + n), Uv = uv, Indices = oIdx[best], Weights = oW[best] };
                    }
                    var indices = new ushort[d.IndexCount];
                    for (int i = 0; i < indices.Length; ++i) indices[i] = d.IndexData[i];
                    Log($"  cut group '{gName}' verts={d.VertexCount} tris={d.IndexCount / 3} not on the original={gMissing}");

                    SDGraphics.Matrix groupTransform = SDGraphics.Matrix.Identity;
                    SdMeshGroup* og = SDMeshNewGroup(dst, gName, &groupTransform);
                    SdVertexData od;
                    od.VertexStride = sizeof(OutVertex);
                    od.LayoutCount = layout.Length;
                    od.IndexCount = indices.Length;
                    od.VertexCount = verts.Length;
                    fixed (ushort* pi = indices)
                    fixed (OutVertex* pv = verts)
                    fixed (SdVertexElement* pl = layout)
                    {
                        od.IndexData = pi;
                        od.VertexData = (byte*)pv;
                        od.Layout = pl;
                        SDMeshGroupSetData(og, od);
                    }
                    SDMeshGroupSetMaterial(og, mat);
                }
                Log($"weights: {total - missing}/{total} cut vertices found on the original (worst {worst:F4}), {uvOff} matched with another UV, {mixed} where original vertices at one spot disagree");
                Assert.AreEqual(52, sizeof(OutVertex), "vertex layout size");
                if (missing > 0)
                    Assert.Fail($"{missing} cut vertices are not on the original: nothing written");

                foreach (var (clipName, duration, tracks) in clips)
                {
                    SdAnimationClip clip = SDMeshCreateAnimationClip(dst, clipName, duration);
                    foreach (Track t in tracks)
                    {
                        SdBoneAnimation anim = SDMeshAddBoneAnimation(dst, clip, t.Bone);
                        foreach (SdAnimationKeyFrameInfo k in t.Keys)
                            AddKeyFrame(dst, clip, anim, in k);
                    }
                }

                string folder = Path.GetDirectoryName(Path.GetFullPath(outPath));
                Directory.CreateDirectory(folder);
                bool saved = SDMeshSave(dst, outPath);
                Log($"saved={saved} {outPath}");
                Assert.IsTrue(saved, "SDMeshSave failed");
            }
            finally
            {
                if (dst != null) SDMeshClose(dst);
                if (cut != null) SDMeshClose(cut);
                SDMeshClose(orig);
            }
        }
    }
}
