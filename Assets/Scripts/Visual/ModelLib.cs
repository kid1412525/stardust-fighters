using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace Star
{
    /// <summary>Loads the .bytes models written by Tools/blender (Resources/Models/*).</summary>
    public class ModelData
    {
        public struct Part { public string name; public int parent; public int mat; public Vector3 pivot; public Mesh mesh; }
        public Part[] parts;
        public Bounds bounds;
        public Vector3[] hullV; public int[] hullI;      // CPU copy of the hull plating (material 0), model space — for placing battle damage
        public HullGeo geo;
    }

    /// <summary>Hull triangles binned along the ship's length, so a short ray only tests the slice it crosses.</summary>
    public sealed class HullGeo
    {
        public Vector3[] v; public int[] idx; public float z0, dz; public int[][] slab;

        public HullGeo(Vector3[] v, int[] idx)
        {
            this.v = v; this.idx = idx;
            const int N = 48;
            float zmin = float.MaxValue, zmax = float.MinValue;
            for (int i = 0; i < v.Length; i++) { if (v[i].z < zmin) zmin = v[i].z; if (v[i].z > zmax) zmax = v[i].z; }
            z0 = zmin; dz = Mathf.Max(0.01f, (zmax - zmin) / N);
            var count = new int[N];
            int tn = idx.Length / 3;
            for (int pass = 0; pass < 2; pass++)
            {
                if (pass == 1) { slab = new int[N][]; for (int i = 0; i < N; i++) { slab[i] = new int[count[i]]; count[i] = 0; } }
                for (int t = 0; t < tn; t++)
                {
                    float a = v[idx[t * 3]].z, b = v[idx[t * 3 + 1]].z, c = v[idx[t * 3 + 2]].z;
                    int s0 = Mathf.Clamp((int)((Mathf.Min(a, Mathf.Min(b, c)) - z0) / dz), 0, N - 1);
                    int s1 = Mathf.Clamp((int)((Mathf.Max(a, Mathf.Max(b, c)) - z0) / dz), 0, N - 1);
                    for (int k = s0; k <= s1; k++) { if (pass == 1) slab[k][count[k]] = t; count[k]++; }
                }
            }
        }

        /// <summary>Nearest hit of the segment o → o + d·len (d normalised). Returns the distance, or -1.</summary>
        public float Ray(Vector3 o, Vector3 d, float len, out Vector3 normal)
        {
            normal = -d;
            float best = len; int bestT = -1;
            float za = o.z, zb = o.z + d.z * len;
            int s0 = Mathf.Clamp((int)((Mathf.Min(za, zb) - z0) / dz), 0, slab.Length - 1);
            int s1 = Mathf.Clamp((int)((Mathf.Max(za, zb) - z0) / dz), 0, slab.Length - 1);
            for (int k = s0; k <= s1; k++)
            {
                var list = slab[k];
                for (int j = 0; j < list.Length; j++)
                {
                    int t = list[j] * 3;
                    Vector3 p0 = v[idx[t]];
                    Vector3 e1 = v[idx[t + 1]] - p0, e2 = v[idx[t + 2]] - p0;
                    Vector3 pv = Vector3.Cross(d, e2);
                    float det = Vector3.Dot(e1, pv);
                    if (det > -1e-7f && det < 1e-7f) continue;
                    float inv = 1f / det;
                    Vector3 tv = o - p0;
                    float u = Vector3.Dot(tv, pv) * inv;
                    if (u < 0f || u > 1f) continue;
                    Vector3 qv = Vector3.Cross(tv, e1);
                    float w = Vector3.Dot(d, qv) * inv;
                    if (w < 0f || u + w > 1f) continue;
                    float dist = Vector3.Dot(e2, qv) * inv;
                    if (dist > 0f && dist < best) { best = dist; bestT = t; }
                }
            }
            if (bestT < 0) return -1f;
            Vector3 n = Vector3.Cross(v[idx[bestT + 1]] - v[idx[bestT]], v[idx[bestT + 2]] - v[idx[bestT]]).normalized;
            normal = Vector3.Dot(n, d) > 0f ? -n : n;
            return best;
        }
    }

    /// <summary>Materials by part tag: 0 hull, 1 dark metal, 2 lights, 3 glass (4, rails and wires, is the same for everybody: Mats.Wire).</summary>
    public struct MatSet
    {
        public Material hull, dark, glow, glass;
        public MatSet(Material h, Material d, Material g, Material gl) { hull = h; dark = d; glow = g; glass = gl; }
        public static MatSet Small(int team) { return new MatSet(Mats.HullSmall[team], Mats.Dark[team], Mats.GlowPart[team], Mats.Glass[team]); }
        public static MatSet Craft(string model, int team) { return new MatSet(Mats.CraftPaint(model, team), Mats.CraftDark[team], Mats.GlowPart[team], Mats.Canopy[team]); }
        /// <summary>The light copy for the distance: nobody inside, dark glass.</summary>
        public static MatSet CraftFar(string model, int team) { return new MatSet(Mats.CraftPaint(model, team), Mats.CraftDark[team], Mats.GlowPart[team], Mats.Glass[team]); }
    }

    public class ModelInst
    {
        public GameObject go;
        public Transform root;
        public readonly Dictionary<string, Transform> parts = new Dictionary<string, Transform>();
        public readonly List<MeshRenderer> renderers = new List<MeshRenderer>();
        public readonly List<int> tags = new List<int>();
        public Transform Part(string n) { Transform t; return parts.TryGetValue(n, out t) ? t : null; }
    }

    public static class ModelLib
    {
        static readonly Dictionary<string, ModelData> cache = new Dictionary<string, ModelData>();

        public static ModelData Load(string path)
        {
            ModelData d;
            if (cache.TryGetValue(path, out d)) return d;
            var ta = Resources.Load<TextAsset>("Models/" + path);
            if (ta == null) { Debug.LogWarning("[Star] model missing: " + path); cache[path] = null; return null; }
            try { d = Parse(ta.bytes, path); if (began) Debug.Log("[Star] model read on the spot: " + path); }
            catch (System.Exception e) { Debug.LogError("[Star] model parse failed: " + path + " " + e.Message); d = null; }
            cache[path] = d;
            return d;
        }

        // ── read ahead: the numbers on a worker thread, the meshes one a frame, so that no ship has to be read when she comes near ──
        static readonly Queue<string> ahead = new Queue<string>();
        static ResourceRequest req; static string reqName; static System.Threading.Tasks.Task<Raw> reading; static Raw raw; static ModelData made; static int madeN; static Vector3[] madeW;
        static bool began;
        public static void Ahead()
        {
            foreach (ShipClass c in System.Enum.GetValues(typeof(ShipClass)))
                for (int t = 0; t < 2; t++)
                {
                    string m = Layouts.Model((Team)t, c);
                    bool small = c < ShipClass.Frigate;
                    ahead.Enqueue(m); ahead.Enqueue(m + (small ? "_L" : "_D"));
                }
            foreach (string s in new[] { "B_Missile", "R_Missile", "B_Torpedo", "R_Torpedo", "R_ShieldGen" }) ahead.Enqueue(s);
            began = true;
        }
        public static void Tick()
        {
            if (raw != null)
            {
                if (cache.ContainsKey(reqName)) { raw = null; made = null; return; }       // (wanted meanwhile, and read on the spot)
                if (made == null) { made = new ModelData { parts = new ModelData.Part[raw.parts.Length] }; madeN = 0; madeW = new Vector3[raw.parts.Length]; }
                if (madeN < raw.parts.Length) { Make(made, raw, madeN++, madeW, reqName); return; }
                cache[reqName] = made; raw = null; made = null;
                return;
            }
            if (reading != null)
            {
                if (!reading.IsCompleted) return;
                if (reading.IsFaulted) Debug.LogWarning("[Star] model not read ahead: " + reqName + " " + reading.Exception.GetBaseException().Message); else raw = reading.Result;
                reading = null; return;
            }
            if (req != null)
            {
                if (!req.isDone) return;
                var ta = req.asset as TextAsset; req = null;
                if (ta == null) return;
                byte[] bytes = ta.bytes;
                reading = System.Threading.Tasks.Task.Run(() => Read(bytes));
                return;
            }
            while (ahead.Count > 0)
            {
                reqName = ahead.Dequeue();
                if (cache.ContainsKey(reqName)) continue;
                req = Resources.LoadAsync<TextAsset>("Models/" + reqName);
                return;
            }
        }

        sealed class RawPart { public string name; public int parent, mat; public Vector3 pivot; public Vector3[] v, nr; public Color32[] c; public int[] idx; }
        sealed class Raw { public RawPart[] parts; }
        static ModelData Parse(byte[] bytes, string name)
        {
            var r = Read(bytes); var d = new ModelData { parts = new ModelData.Part[r.parts.Length] }; var world = new Vector3[r.parts.Length];
            for (int i = 0; i < r.parts.Length; i++) Make(d, r, i, world, name);
            return d;
        }
        static void Make(ModelData d, Raw r, int i, Vector3[] world, string name)
        {
            var p = r.parts[i];
            var m = new Mesh { name = name + "/" + p.name };
            if (p.v.Length >= 65536) m.indexFormat = IndexFormat.UInt32;
            m.vertices = p.v; m.normals = p.nr; m.colors32 = p.c; m.triangles = p.idx;
            m.RecalculateBounds();
            m.UploadMeshData(true);
            d.parts[i] = new ModelData.Part { name = p.name, parent = p.parent, mat = p.mat, pivot = p.pivot, mesh = m };
            world[i] = p.pivot + (p.parent >= 0 ? world[p.parent] : Vector3.zero);
            if (p.mat == 0 && d.hullV == null && p.v.Length > 4000 && world[i].sqrMagnitude < 1e-4f) { d.hullV = p.v; d.hullI = p.idx; }
            var wb = new Bounds(m.bounds.center + world[i], m.bounds.size);
            if (i == 0) d.bounds = wb; else d.bounds.Encapsulate(wb);
        }
        static Raw Read(byte[] bytes)
        {
            using (var br = new BinaryReader(new MemoryStream(bytes)))
            {
                if (br.ReadByte() != 'F' || br.ReadByte() != 'B' || br.ReadByte() != 'L' || br.ReadByte() != 'M') throw new System.Exception("bad magic");
                br.ReadUInt16();
                int n = br.ReadUInt16();
                var d = new Raw { parts = new RawPart[n] };
                for (int i = 0; i < n; i++)
                {
                    int len = br.ReadByte();
                    string pn = System.Text.Encoding.UTF8.GetString(br.ReadBytes(len));
                    int dot = pn.LastIndexOf('.');
                    if (dot > 0 && dot < pn.Length - 1)
                    {
                        bool digits = true;
                        for (int q = dot + 1; q < pn.Length; q++) if (pn[q] < '0' || pn[q] > '9') { digits = false; break; }
                        if (digits) pn = pn.Substring(0, dot);
                    }
                    int parent = br.ReadInt16();
                    int mat = br.ReadByte();
                    var pivot = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                    int vc = (int)br.ReadUInt32(), ic = (int)br.ReadUInt32();
                    var v = new Vector3[vc]; var nr = new Vector3[vc]; var c = new Color32[vc];
                    for (int k = 0; k < vc; k++)
                    {
                        v[k] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                        nr[k] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                        byte r = br.ReadByte(), g = br.ReadByte(), b = br.ReadByte(), e = br.ReadByte();
                        c[k] = new Color32(r, g, b, (byte)(255 - e));
                    }
                    var idx = new int[ic];
                    if (vc < 65536) for (int k = 0; k < ic; k++) idx[k] = br.ReadUInt16();
                    else for (int k = 0; k < ic; k++) idx[k] = (int)br.ReadUInt32();
                    d.parts[i] = new RawPart { name = pn, parent = parent, mat = mat, pivot = pivot, v = v, nr = nr, c = c, idx = idx };
                }
                return d;
            }
        }

        public static ModelInst Spawn(string path, Transform parent, MatSet mats, bool shadows = true)
        {
            var d = Load(path);
            var inst = new ModelInst { go = new GameObject(path) };
            inst.root = inst.go.transform;
            if (parent != null) inst.root.SetParent(parent, false);
            if (d == null) return inst;
            var ts = new Transform[d.parts.Length];
            for (int i = 0; i < d.parts.Length; i++)
            {
                var p = d.parts[i];
                var g = new GameObject(p.name);
                var t = g.transform;
                t.SetParent(p.parent >= 0 ? ts[p.parent] : inst.root, false);
                t.localPosition = p.pivot;
                ts[i] = t;
                g.AddComponent<MeshFilter>().sharedMesh = p.mesh;
                var r = g.AddComponent<MeshRenderer>();
                r.sharedMaterial = p.mat == 1 ? mats.dark : p.mat == 2 ? mats.glow : p.mat == 3 ? mats.glass : p.mat == 4 ? Mats.Wire : mats.hull;
                r.shadowCastingMode = (p.mat == 2 || p.mat == 4 || !shadows || (p.mat == 3 && mats.glass != null && mats.glass.renderQueue > 2900)) ? ShadowCastingMode.Off : ShadowCastingMode.On;
                r.lightProbeUsage = LightProbeUsage.Off;
                r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                inst.renderers.Add(r);
                inst.tags.Add(p.mat);
                inst.parts[p.name] = t;
            }
            return inst;
        }

        /// <summary>Ray-testable hull of a capital ship model (null for small models).</summary>
        public static HullGeo Geo(string path)
        {
            var d = Load(path);
            if (d == null || d.hullV == null) return null;
            if (d.geo == null) d.geo = new HullGeo(d.hullV, d.hullI);
            return d.geo;
        }

        public static Mesh MeshOf(string path, int part = 0)
        {
            var d = Load(path);
            return d != null && d.parts.Length > part ? d.parts[part].mesh : Mats.SphereHi;
        }
    }
}
