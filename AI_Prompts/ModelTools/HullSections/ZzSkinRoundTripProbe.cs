using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xna.Framework;
using Ship_Game.Data.Mesh;

namespace UnitTests.Graphics
{
    [TestClass]
    public class ZzSkinRoundTripProbe : MeshInterface
    {
        public ZzSkinRoundTripProbe() : base(null) { }

        sealed class Skinned
        {
            public readonly List<Vector3> Pos = new();
            public readonly List<Vector2> Uv = new();
            public readonly List<int[]> Idx = new();
            public readonly List<float[]> W = new();
            public readonly List<(int, int, int)> Tris = new();
            public readonly List<string> GroupNames = new();
            public readonly List<int> GroupEnd = new();
            public SkinnedBoneData[] Bones = Array.Empty<SkinnedBoneData>();
            public AnimationClipData[] Clips = Array.Empty<AnimationClipData>();
            public Vector3 Min = new(float.MaxValue), Max = new(float.MinValue);
        }

        static unsafe int Offset(SdVertexData d, int usage, out int format)
        {
            for (int i = 0; i < d.LayoutCount; ++i)
                if (d.Layout[i].NativeUsage == usage) { format = d.Layout[i].NativeFormat; return d.Layout[i].Offset; }
            format = -1;
            return -1;
        }

        static string LogPath;
        static void Flush(StringBuilder sb) { File.AppendAllText(LogPath, sb.ToString()); sb.Clear(); }

        unsafe Skinned Read(string path, StringBuilder sb)
        {
            SdMesh* mesh = SDMeshOpen(path);
            Assert.IsTrue(mesh != null, $"SDMeshOpen failed: {path}");
            var m = new Skinned();
            try
            {
                sb.AppendLine($"{path}"); Flush(sb);
                sb.AppendLine($"  groups={mesh->NumGroups} faces={mesh->NumFaces} modelBones={mesh->NumModelBones} skinnedBones={mesh->NumSkinnedBones} clips={mesh->NumAnimClips}");
                for (int gi = 0; gi < mesh->NumGroups; ++gi)
                {
                    SdMeshGroup* g = SDMeshGetGroup(mesh, gi);
                    sb.AppendLine($"  group {gi} ptr={(long)g:X}"); Flush(sb);
                    if (g == null) continue;
                    SdVertexData d = SDMeshGroupGetData(g);
                    var lay = new StringBuilder();
                    for (int li = 0; li < d.LayoutCount; ++li)
                        lay.Append($" u{d.Layout[li].NativeUsage}:f{d.Layout[li].NativeFormat}@{d.Layout[li].Offset}");
                    sb.AppendLine($"  group '{g->Name.AsString}' verts={d.VertexCount} tris={d.IndexCount / 3} stride={d.VertexStride} identity={g->Transform == Matrix.Identity} layout={lay}");
                    int pOff = Offset(d, 0, out int pFmt), wOff = Offset(d, 1, out int wFmt), iOff = Offset(d, 2, out int iFmt), uOff = Offset(d, 5, out int uFmt);
                    int baseVertex = m.Pos.Count;
                    for (int t = 0; t + 2 < d.IndexCount; t += 3)
                        m.Tris.Add((baseVertex + d.IndexData[t], baseVertex + d.IndexData[t + 1], baseVertex + d.IndexData[t + 2]));
                    for (int v = 0; v < d.VertexCount; ++v)
                    {
                        byte* b = d.VertexData + v * d.VertexStride;
                        Vector3 p = *(Vector3*)(b + pOff);
                        m.Pos.Add(p);
                        m.Min = Vector3.Min(m.Min, p);
                        m.Max = Vector3.Max(m.Max, p);
                        m.Uv.Add(uOff >= 0 && uFmt == 1 ? *(Vector2*)(b + uOff) : Vector2.Zero);
                        var idx = new int[4];
                        var w = new float[4];
                        for (int k = 0; k < 4; ++k)
                        {
                            if (iOff >= 0)
                                idx[k] = iFmt switch { 7 => ((short*)(b + iOff))[k], 3 => (int)((float*)(b + iOff))[k], _ => (b + iOff)[k] };
                            if (wOff >= 0)
                                w[k] = wFmt switch
                                {
                                    3 => ((float*)(b + wOff))[k],
                                    2 => k < 3 ? ((float*)(b + wOff))[k] : 0f,
                                    _ => (b + wOff)[k] / 255f,
                                };
                        }
                        m.Idx.Add(idx);
                        m.W.Add(w);
                    }
                    m.GroupNames.Add(g->Name.AsString);
                    m.GroupEnd.Add(m.Pos.Count);
                }

                m.Bones = new SkinnedBoneData[mesh->NumSkinnedBones];
                for (int i = 0; i < m.Bones.Length; ++i)
                {
                    SdSkinnedBoneInfo info = SDMeshGetSkinnedBone(mesh, i);
                    m.Bones[i] = new SkinnedBoneData
                    {
                        Name = info.Name.AsString, BoneIndex = info.BoneIndex, ParentIndex = info.ParentBone,
                        BindPoseTranslation = info.BindPose.Translation, BindPoseRotation = info.BindPose.Rotation,
                        BindPoseScale = info.BindPose.Scale, InverseBindPoseTransform = info.InverseBindPoseTransform,
                    };
                }
                m.Clips = new AnimationClipData[mesh->NumAnimClips];
                for (int c = 0; c < m.Clips.Length; ++c)
                {
                    SdAnimationClipInfo ci = SDMeshGetAnimationClip(mesh, c);
                    var clip = new AnimationClipData { Name = ci.Name.AsString, Duration = ci.Duration, Animations = new BoneAnimationData[ci.NumAnimations] };
                    int keys = 0;
                    for (int a = 0; a < ci.NumAnimations; ++a)
                    {
                        SdBoneAnimationInfo bai = SDMeshGetBoneAnimation(mesh, c, a);
                        var ba = new BoneAnimationData { SkinnedBoneIndex = bai.SkinnedBoneIndex, Frames = new KeyFrameData[bai.NumFrames] };
                        for (int f = 0; f < bai.NumFrames; ++f)
                        {
                            SdAnimationKeyFrameInfo kf = SDMeshGetAnimationKeyFrame(mesh, c, a, f);
                            ba.Frames[f] = new KeyFrameData { Time = kf.Time, Translation = kf.Pose.Translation, Rotation = kf.Pose.Rotation, Scale = kf.Pose.Scale };
                        }
                        keys += bai.NumFrames;
                        clip.Animations[a] = ba;
                    }
                    m.Clips[c] = clip;
                    sb.AppendLine($"  clip[{c}] '{clip.Name}' duration={clip.Duration:F3}s tracks={clip.Animations.Length} keys={keys}");
                }
                sb.AppendLine($"  vertices={m.Pos.Count} bounds min={m.Min} max={m.Max}");
            }
            finally
            {
                SDMeshClose(mesh);
            }
            return m;
        }

        static Vector3[] Skin(Skinned m, BoneAnimationPlayer p)
        {
            Matrix[] pal = p.SkinningPalette;
            var res = new Vector3[m.Pos.Count];
            for (int i = 0; i < res.Length; ++i)
            {
                Vector3 acc = Vector3.Zero;
                for (int k = 0; k < 4; ++k)
                    if (m.W[i][k] != 0f)
                        acc += m.W[i][k] * Vector3.Transform(m.Pos[i], pal[m.Idx[i][k]]);
                res[i] = acc;
            }
            return res;
        }

        static (int, int, int) Cell(Vector3 p) => ((int)MathF.Floor(p.X * 4f), (int)MathF.Floor(p.Y * 4f), (int)MathF.Floor(p.Z * 4f));

        [TestMethod]
        public void CompareSkinnedModels()
        {
            // the report's numbers are read back by skin_transplant.ps1, so they are written the same way on every Windows
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
            string a = Environment.GetEnvironmentVariable("SKIN_A");
            string b = Environment.GetEnvironmentVariable("SKIN_B");
            string outPath = Environment.GetEnvironmentVariable("SKIN_OUT");
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b) || string.IsNullOrEmpty(outPath))
                Assert.Inconclusive("set SKIN_A, SKIN_B and SKIN_OUT");
            var sb = new StringBuilder();
            LogPath = outPath;
            File.WriteAllText(outPath, "");
            try
            {
                Skinned A = Read(a, sb), B = Read(b, sb);

                var byName = new Dictionary<string, int>();
                for (int i = 0; i < B.Bones.Length; ++i) byName[B.Bones[i].Name] = i;
                sb.AppendLine("bones (A name / parent -> B):");
                for (int i = 0; i < A.Bones.Length; ++i)
                {
                    SkinnedBoneData x = A.Bones[i];
                    string pa = x.ParentIndex >= 0 ? A.Bones[x.ParentIndex].Name : "-";
                    if (byName.TryGetValue(x.Name, out int j))
                    {
                        SkinnedBoneData y = B.Bones[j];
                        string pb = y.ParentIndex >= 0 ? B.Bones[y.ParentIndex].Name : "-";
                        sb.AppendLine($"  [{i}] '{x.Name}' parent '{pa}' -> [{j}] parent '{pb}'{(pa != pb ? "  PARENT DIFFERS" : "")}");
                    }
                    else sb.AppendLine($"  [{i}] '{x.Name}' parent '{pa}' -> MISSING in B");
                }
                var aNames = new HashSet<string>();
                foreach (SkinnedBoneData x in A.Bones) aNames.Add(x.Name);
                foreach (SkinnedBoneData y in B.Bones)
                    if (!aNames.Contains(y.Name)) sb.AppendLine($"  B only: '{y.Name}'");

                var grid = new Dictionary<(int, int, int), List<int>>();
                for (int i = 0; i < B.Pos.Count; ++i)
                {
                    var c = Cell(B.Pos[i]);
                    if (!grid.TryGetValue(c, out var list)) grid[c] = list = new List<int>();
                    list.Add(i);
                }
                var match = new int[A.Pos.Count];
                int unmatched = 0, uvOff = 0;
                float worstBind = 0f;
                for (int i = 0; i < A.Pos.Count; ++i)
                {
                    var c = Cell(A.Pos[i]);
                    int best = -1;
                    float bestD = float.MaxValue;
                    bool bestUv = false;
                    for (int dx = -1; dx <= 1; ++dx)
                    for (int dy = -1; dy <= 1; ++dy)
                    for (int dz = -1; dz <= 1; ++dz)
                    {
                        if (!grid.TryGetValue((c.Item1 + dx, c.Item2 + dy, c.Item3 + dz), out var list)) continue;
                        foreach (int j in list)
                        {
                            float d = Vector3.Distance(A.Pos[i], B.Pos[j]);
                            bool uv = Vector2.Distance(A.Uv[i], B.Uv[j]) < 0.002f;
                            if ((uv && !bestUv) || (uv == bestUv && d < bestD)) { best = j; bestD = d; bestUv = uv; }
                        }
                    }
                    match[i] = best;
                    if (best < 0 || bestD > 0.05f) { ++unmatched; match[i] = -1; continue; }
                    if (!bestUv) ++uvOff;
                    worstBind = MathF.Max(worstBind, bestD);
                }
                sb.AppendLine($"vertex match: {A.Pos.Count - unmatched}/{A.Pos.Count} A vertices found in B within 0.05 (worst {worstBind:F4}), {uvOff} of them with a different UV");
                var gridA = new Dictionary<(int, int, int), List<int>>();
                for (int i = 0; i < A.Pos.Count; ++i)
                {
                    var c = Cell(A.Pos[i]);
                    if (!gridA.TryGetValue(c, out var list)) gridA[c] = list = new List<int>();
                    list.Add(i);
                }
                int bOnly = 0;
                for (int j = 0; j < B.Pos.Count; ++j)
                {
                    var c = Cell(B.Pos[j]);
                    bool found = false;
                    for (int dx = -1; dx <= 1 && !found; ++dx)
                    for (int dy = -1; dy <= 1 && !found; ++dy)
                    for (int dz = -1; dz <= 1 && !found; ++dz)
                        if (gridA.TryGetValue((c.Item1 + dx, c.Item2 + dy, c.Item3 + dz), out var list))
                            foreach (int i in list)
                                if (Vector3.Distance(A.Pos[i], B.Pos[j]) <= 0.05f) { found = true; break; }
                    if (!found) ++bOnly;
                }
                sb.AppendLine($"B vertices not on A: {bOnly}/{B.Pos.Count}");

                static (long, long, long) Key(Vector3 p) => ((long)MathF.Round(p.X * 100f), (long)MathF.Round(p.Y * 100f), (long)MathF.Round(p.Z * 100f));
                static string TriKey((long, long, long) a, (long, long, long) b, (long, long, long) c)
                {
                    var r = new[] { a, b, c };
                    int k = 0;
                    for (int i = 1; i < 3; ++i) if (r[i].CompareTo(r[k]) < 0) k = i;
                    return $"{r[k]}{r[(k + 1) % 3]}{r[(k + 2) % 3]}";
                }
                var trisB = new Dictionary<string, int>();
                foreach (var (x, y, z) in B.Tris)
                {
                    string key = TriKey(Key(B.Pos[x]), Key(B.Pos[y]), Key(B.Pos[z]));
                    trisB[key] = trisB.TryGetValue(key, out int n0) ? n0 + 1 : 1;
                }
                var trisA = new HashSet<string>();
                foreach (var (x, y, z) in A.Tris)
                {
                    trisA.Add(TriKey(Key(A.Pos[x]), Key(A.Pos[y]), Key(A.Pos[z])));
                    trisA.Add(TriKey(Key(A.Pos[x]), Key(A.Pos[z]), Key(A.Pos[y])));
                }
                int same = 0, flipped = 0;
                var goneA = new List<Vector3[]>();
                foreach (var (x, y, z) in A.Tris)
                {
                    if (trisB.ContainsKey(TriKey(Key(A.Pos[x]), Key(A.Pos[y]), Key(A.Pos[z])))) ++same;
                    else if (trisB.ContainsKey(TriKey(Key(A.Pos[x]), Key(A.Pos[z]), Key(A.Pos[y])))) ++flipped;
                    else goneA.Add(new[] { A.Pos[x], A.Pos[y], A.Pos[z] });
                }
                var extraB = new List<Vector3[]>();
                foreach (var (x, y, z) in B.Tris)
                    if (!trisA.Contains(TriKey(Key(B.Pos[x]), Key(B.Pos[y]), Key(B.Pos[z]))))
                        extraB.Add(new[] { B.Pos[x], B.Pos[y], B.Pos[z] });
                static string QuadKey(Vector3[] t, Vector3[] u)
                {
                    var keys = new SortedSet<(long, long, long)>();
                    foreach (Vector3 p in t) keys.Add(Key(p));
                    foreach (Vector3 p in u) keys.Add(Key(p));
                    return keys.Count == 4 ? string.Join("", keys) : null;
                }
                static Vector3 Normal(Vector3[] t) => Vector3.Cross(t[1] - t[0], t[2] - t[0]);
                var quadsB = new Dictionary<string, Vector3>();
                for (int i = 0; i < extraB.Count; ++i)
                    for (int j = i + 1; j < extraB.Count; ++j)
                        if (QuadKey(extraB[i], extraB[j]) is string q) quadsB[q] = Normal(extraB[i]) + Normal(extraB[j]);
                int resplit = 0, resplitFlipped = 0;
                var paired = new bool[goneA.Count];
                for (int i = 0; i < goneA.Count; ++i)
                    for (int j = i + 1; j < goneA.Count && !paired[i]; ++j)
                    {
                        if (paired[j] || QuadKey(goneA[i], goneA[j]) is not string q || !quadsB.TryGetValue(q, out Vector3 nb)) continue;
                        paired[i] = paired[j] = true;
                        resplit += 2;
                        if (Vector3.Dot(Normal(goneA[i]) + Normal(goneA[j]), nb) < 0f) resplitFlipped += 2;
                    }
                int gone = goneA.Count - resplit;
                sb.AppendLine($"triangles: A {A.Tris.Count}, B {B.Tris.Count}; A's in B same winding {same}, flipped {flipped + resplitFlipped}, missing {gone}");
                sb.AppendLine($"  of A's triangles, {resplit} are quads B splits along the other diagonal ({resplitFlipped} of them facing the other way); B has {extraB.Count} triangles not in A");

                int badW = 0;
                for (int i = 0; i < B.W.Count; ++i)
                {
                    float s = B.W[i][0] + B.W[i][1] + B.W[i][2] + B.W[i][3];
                    if (MathF.Abs(s - 1f) > 0.01f) ++badW;
                }
                sb.AppendLine($"B vertices whose weights do not sum to 1: {badW}");

                if (A.Clips.Length == 0 || B.Clips.Length == 0)
                {
                    sb.AppendLine("no clip in one of them: animation not compared");
                    return;
                }
                var pa2 = new BoneAnimationPlayer(A.Bones, A.Clips);
                var pb2 = new BoneAnimationPlayer(B.Bones, B.Clips);
                float size = Vector3.Distance(A.Min, A.Max);
                float dur = A.Clips[0].Duration;
                sb.AppendLine($"model diagonal {size:F2}; A clip {dur:F3}s, B clip {B.Clips[0].Duration:F3}s");
                var fWorld = typeof(BoneAnimationPlayer).GetField("WorldPose", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                var fBindInv = typeof(BoneAnimationPlayer).GetField("BindWorldInverse", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                Matrix[] biA = (Matrix[])fBindInv.GetValue(pa2), biB = (Matrix[])fBindInv.GetValue(pb2);
                sb.AppendLine("per bone: bind world pos A | B, then world pos at 30% of the clip A | B, and the first key of each (T R S)");
                pa2.StartClip(0); pa2.Update(0.3f * dur);
                pb2.StartClip(0); pb2.Update(0.3f * dur);
                Matrix[] wA = (Matrix[])fWorld.GetValue(pa2), wB = (Matrix[])fWorld.GetValue(pb2);
                for (int i = 0; i < A.Bones.Length; ++i)
                {
                    if (!byName.TryGetValue(A.Bones[i].Name, out int j)) continue;
                    Vector3 bA = Matrix.Invert(biA[i]).Translation, bB = Matrix.Invert(biB[j]).Translation;
                    Vector3 lA = Matrix.Invert(A.Bones[i].InverseBindPoseTransform).Translation, lB = Matrix.Invert(B.Bones[j].InverseBindPoseTransform).Translation;
                    sb.AppendLine($"  '{A.Bones[i].Name}' bind {bA} | {bB}   t30 {wA[i].Translation} | {wB[j].Translation}");
                    sb.AppendLine($"     cluster link pos A {lA} | B {lB}");
                    sb.AppendLine($"     bindTRS A {A.Bones[i].BindPoseTranslation} {A.Bones[i].BindPoseRotation} {A.Bones[i].BindPoseScale}");
                    sb.AppendLine($"     bindTRS B {B.Bones[j].BindPoseTranslation} {B.Bones[j].BindPoseRotation} {B.Bones[j].BindPoseScale}");
                    foreach ((string tag, Skinned M, int k) in new[] { ("A", A, A.Bones[i].BoneIndex), ("B", B, B.Bones[j].BoneIndex) })
                    {
                        BoneAnimationData tr = null;
                        foreach (BoneAnimationData x in M.Clips[0].Animations) if (x.SkinnedBoneIndex == k) tr = x;
                        if (tr == null || tr.Frames.Length == 0) { sb.AppendLine($"     key0 {tag}: no track"); continue; }
                        KeyFrameData f0 = tr.Frames[0], fl = tr.Frames[tr.Frames.Length - 1];
                        sb.AppendLine($"     key0 {tag} t={f0.Time:F3} {f0.Translation} {f0.Rotation} {f0.Scale}   last t={fl.Time:F3} n={tr.Frames.Length}");
                    }
                }
                for (int j = 0; j < B.Bones.Length; ++j)
                    if (!aNames.Contains(B.Bones[j].Name))
                        sb.AppendLine($"  B only [{j}] '{B.Bones[j].Name}' BoneIndex={B.Bones[j].BoneIndex} parent={B.Bones[j].ParentIndex} bindTRS {B.Bones[j].BindPoseTranslation} {B.Bones[j].BindPoseRotation} {B.Bones[j].BindPoseScale}");
                var used = new int[B.Bones.Length];
                foreach (int[] ix in B.Idx) foreach (int q in ix) if (q < used.Length) used[q]++;
                var usedSb = new StringBuilder("  B blend index use:");
                for (int q = 0; q < used.Length; ++q) if (used[q] > 0) usedSb.Append($" {q}:{used[q]}");
                sb.AppendLine(usedSb.ToString());
                for (int i = 0; i < B.Bones.Length; ++i)
                    if (B.Bones[i].BoneIndex != i) { sb.AppendLine($"  NOTE B bone [{i}] has BoneIndex {B.Bones[i].BoneIndex}"); break; }
                for (int i = 0; i < A.Bones.Length; ++i)
                    if (A.Bones[i].BoneIndex != i) { sb.AppendLine($"  NOTE A bone [{i}] has BoneIndex {A.Bones[i].BoneIndex}"); break; }
                Flush(sb);

                pa2.ResetToBindPose();
                Vector3[] bindA = Skin(A, pa2);
                pb2.ResetToBindPose();
                Vector3[] bindB = Skin(B, pb2);
                var partMove = new float[B.GroupNames.Count];
                var partStart = new int[B.GroupNames.Count + 1];
                for (int g = 0; g < B.GroupNames.Count; ++g) partStart[g + 1] = B.GroupEnd[g];
                for (int k = 0; k <= 40; ++k)
                {
                    pb2.StartClip(0); pb2.Update(k / 40f * 0.999f * B.Clips[0].Duration);
                    Vector3[] s = Skin(B, pb2);
                    for (int g = 0; g < partMove.Length; ++g)
                        for (int j = partStart[g]; j < partStart[g + 1]; ++j)
                            partMove[g] = MathF.Max(partMove[g], Vector3.Distance(s[j], bindB[j]));
                }
                sb.AppendLine("B parts, the most any vertex moves from rest over the clip (41 samples):");
                for (int g = 0; g < partMove.Length; ++g)
                    sb.AppendLine($"  part move {B.GroupNames[g],-24} {partMove[g],8:F1}");
                foreach (float share in new[] { 0f, 0.1f, 0.2f, 0.3f, 0.4f, 0.5f, 0.6f, 0.7f, 0.8f, 0.9f, 0.99f })
                {
                    float t = share * dur;
                    pa2.StartClip(0); pa2.Update(t);
                    pb2.StartClip(0); pb2.Update(t);
                    Vector3[] sa = Skin(A, pa2), sbp = Skin(B, pb2);
                    float maxErr = 0f, sumErr = 0f, maxMove = 0f;
                    int n = 0, worst = -1;
                    for (int i = 0; i < sa.Length; ++i)
                    {
                        maxMove = MathF.Max(maxMove, Vector3.Distance(sa[i], bindA[i]));
                        if (match[i] < 0) continue;
                        float e = Vector3.Distance(sa[i], sbp[match[i]]);
                        if (!float.IsNaN(maxErr) && (float.IsNaN(e) || e > maxErr)) { maxErr = e; worst = i; }  // a NaN stays and fails the check
                        sumErr += e; ++n;
                    }
                    sb.AppendLine($"  t={t,7:F3}s  A moves up to {maxMove,8:F3} from rest   A vs B: max {maxErr,8:F4} mean {sumErr / Math.Max(1, n),8:F5}" +
                                  (worst >= 0 ? $"   worst at rest {A.Pos[worst]}" : ""));
                }
            }
            finally
            {
                Flush(sb);
            }
        }
    }
}
