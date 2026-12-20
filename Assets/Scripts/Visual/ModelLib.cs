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
    }

    /// <summary>Materials by part tag: 0 hull, 1 dark metal, 2 lights, 3 glass.</summary>
    public struct MatSet
    {
        public Material hull, dark, glow, glass;
        public MatSet(Material h, Material d, Material g, Material gl) { hull = h; dark = d; glow = g; glass = gl; }
        public static MatSet Small(int team) { return new MatSet(Mats.HullSmall[team], Mats.Dark[team], Mats.GlowPart[team], Mats.Glass[team]); }
        public static MatSet Craft(int team) { return new MatSet(Mats.Craft[team], Mats.CraftDark[team], Mats.GlowPart[team], Mats.Glass[team]); }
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
            try { d = Parse(ta.bytes, path); }
            catch (System.Exception e) { Debug.LogError("[Star] model parse failed: " + path + " " + e.Message); d = null; }
            cache[path] = d;
            return d;
        }

        static ModelData Parse(byte[] bytes, string name)
        {
            using (var br = new BinaryReader(new MemoryStream(bytes)))
            {
                if (br.ReadByte() != 'F' || br.ReadByte() != 'B' || br.ReadByte() != 'L' || br.ReadByte() != 'M') throw new System.Exception("bad magic");
                br.ReadUInt16();
                int n = br.ReadUInt16();
                var d = new ModelData { parts = new ModelData.Part[n] };
                bool first = true;
                var world = new Vector3[n];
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
                    var m = new Mesh { name = name + "/" + pn };
                    if (vc >= 65536) m.indexFormat = IndexFormat.UInt32;
                    m.vertices = v; m.normals = nr; m.colors32 = c; m.triangles = idx;
                    m.RecalculateBounds();
                    m.UploadMeshData(true);
                    d.parts[i] = new ModelData.Part { name = pn, parent = parent, mat = mat, pivot = pivot, mesh = m };
                    world[i] = pivot + (parent >= 0 ? world[parent] : Vector3.zero);
                    var wb = new Bounds(m.bounds.center + world[i], m.bounds.size);
                    if (first) { d.bounds = wb; first = false; } else d.bounds.Encapsulate(wb);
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
                r.sharedMaterial = p.mat == 1 ? mats.dark : p.mat == 2 ? mats.glow : p.mat == 3 ? mats.glass : mats.hull;
                r.shadowCastingMode = (p.mat == 2 || !shadows) ? ShadowCastingMode.Off : ShadowCastingMode.On;
                r.lightProbeUsage = LightProbeUsage.Off;
                r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                inst.renderers.Add(r);
                inst.tags.Add(p.mat);
                inst.parts[p.name] = t;
            }
            return inst;
        }

        public static Mesh MeshOf(string path, int part = 0)
        {
            var d = Load(path);
            return d != null && d.parts.Length > part ? d.parts[part].mesh : Mats.SphereHi;
        }
    }
}
