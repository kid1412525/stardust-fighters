using UnityEngine;
using UnityEngine.Rendering;

namespace Star
{
    /// <summary>Shaders, shared materials and procedural meshes.</summary>
    public static class Mats
    {
        public static Shader ShHull, ShGlow, ShSky, ShPlanet, ShBolt, ShParticle, ShShield, ShTrail;
        // shared per team: [0] Blue, [1] Red
        public static readonly Material[] HullSmall = new Material[2], Dark = new Material[2], Craft = new Material[2], CraftDark = new Material[2],
            Glass = new Material[2], GlowPart = new Material[2], Flame = new Material[2], Trail = new Material[2];
        public static Material Wreck, Rock, SmokeTrail, Particle;
        public static readonly Material[,] Bolt = new Material[3, 2];      // [ShotKind, team]
        public static Mesh Quad, SphereHi, SkyCube, BoltQuad, FlameCone;

        public static readonly Color[] TeamGlow = { new Color(0.30f, 0.74f, 1f), new Color(1f, 0.30f, 0.12f) };
        public static readonly Color[] TeamWin = { new Color(1f, 0.86f, 0.62f), new Color(1f, 0.56f, 0.30f) };

        static Shader Load(string n)
        {
            var s = Resources.Load<Shader>("Shaders/" + n);
            if (s == null) s = Shader.Find("Star/" + n);
            if (s == null) { Debug.LogError("[Star] shader missing: " + n); s = Shader.Find("Universal Render Pipeline/Unlit"); }
            return s;
        }

        public static void Init()
        {
            ShHull = Load("Hull"); ShGlow = Load("Glow"); ShSky = Load("Sky"); ShPlanet = Load("Planet");
            ShBolt = Load("Bolt"); ShParticle = Load("Particle"); ShShield = Load("Shield"); ShTrail = Load("Trail");
            BuildMeshes();
            for (int t = 0; t < 2; t++)
            {
                HullSmall[t] = NewHull(t, 3.2f, 0.9f, 0.28f, 36f);
                Dark[t] = NewHull(t, 2.4f, 0.5f, 0.6f, 60f);
                Craft[t] = NewHull(t, 1.7f, 0.8f, 0.45f, 50f);
                Craft[t].SetFloat("_Rim", 1.15f); Craft[t].SetColor("_Color", new Color(0.70f, 0.72f, 0.76f));
                CraftDark[t] = NewHull(t, 1.2f, 0.4f, 0.7f, 70f);
                Glass[t] = NewHull(t, 9f, 0f, 1.3f, 110f);
                Glass[t].SetFloat("_Glass", 1f);
                GlowPart[t] = NewGlow(Color.white, 4.5f);
                Flame[t] = NewGlow(TeamGlow[t], 5f, 1);
                Flame[t].SetColor("_Core", Color.Lerp(TeamGlow[t], Color.white, 0.8f));
                Trail[t] = new Material(ShTrail);
                Trail[t].SetColor("_Color", TeamGlow[t]);
                Trail[t].SetFloat("_Intensity", 2.3f);
            }
            Wreck = NewHull(0, 3f, 0.6f, 0.05f, 20f);
            Wreck.SetColor("_Color", new Color(0.16f, 0.15f, 0.15f));
            Wreck.SetFloat("_Damage", 0.8f); Wreck.SetFloat("_DmgScale", 0.35f); Wreck.SetFloat("_Heat", 0.12f);
            Rock = NewHull(0, 30f, 0f, 0.02f, 10f);
            Rock.SetFloat("_Rim", 0.5f);
            SmokeTrail = new Material(ShTrail);
            SmokeTrail.SetColor("_Color", new Color(1f, 0.6f, 0.3f, 0.5f)); SmokeTrail.SetFloat("_Intensity", 3f); SmokeTrail.SetFloat("_Smoke", 1f);
            Particle = new Material(ShParticle);
            for (int t = 0; t < 2; t++)
            {
                Bolt[0, t] = NewBolt(TeamGlow[t], Color.white, 5.5f);
                Bolt[1, t] = NewBolt(Color.Lerp(new Color(1f, 0.72f, 0.28f), TeamGlow[t], 0.35f), new Color(1f, 0.95f, 0.8f), 4.2f);
                Bolt[2, t] = NewBolt(Color.Lerp(TeamGlow[t], t == 0 ? new Color(0.5f, 0.6f, 1f) : new Color(1f, 0.5f, 0.2f), 0.3f), Color.Lerp(TeamGlow[t], Color.white, 0.7f), 5.2f);
                Bolt[2, t].SetFloat("_Beam", 1f);
            }
        }

        /// <summary>Hull material. panel = plate size in model metres.</summary>
        public static Material NewHull(int team, float panel, float panelAmt, float gloss, float shine)
        {
            var m = new Material(ShHull);
            m.SetFloat("_PanelScale", panel); m.SetFloat("_PanelAmt", panelAmt); m.SetFloat("_Gloss", gloss); m.SetFloat("_Shine", shine);
            m.SetColor("_WinColor", TeamWin[team]);
            m.enableInstancing = true;
            return m;
        }

        public static Material NewGlow(Color c, float intensity, int shape = 0)
        {
            var m = new Material(ShGlow);
            m.SetColor("_Color", c); m.SetFloat("_Intensity", intensity); m.SetFloat("_Shape", shape);
            if (shape != 0)
            {
                m.SetFloat("_Src", (float)BlendMode.One); m.SetFloat("_Dst", (float)BlendMode.One); m.SetFloat("_ZWrite", 0f);
                m.SetFloat("_Cull", (float)CullMode.Off);
                m.renderQueue = (int)RenderQueue.Transparent;
            }
            return m;
        }

        static Material NewBolt(Color c, Color core, float intensity)
        {
            var m = new Material(ShBolt);
            m.SetColor("_Color", c); m.SetColor("_Core", core); m.SetFloat("_Intensity", intensity);
            m.enableInstancing = true;
            return m;
        }

        static void BuildMeshes()
        {
            Quad = new Mesh { name = "Quad" };
            Quad.vertices = new[] { new Vector3(-0.5f, -0.5f, 0), new Vector3(0.5f, -0.5f, 0), new Vector3(0.5f, 0.5f, 0), new Vector3(-0.5f, 0.5f, 0) };
            Quad.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            Quad.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
            Quad.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            Quad.RecalculateBounds();

            // bolt: x across (-0.5..0.5), z along (0..1); uv.x across, uv.y along
            BoltQuad = new Mesh { name = "Bolt" };
            BoltQuad.vertices = new[] { new Vector3(-0.5f, 0, 0), new Vector3(0.5f, 0, 0), new Vector3(0.5f, 0, 1), new Vector3(-0.5f, 0, 1) };
            BoltQuad.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            BoltQuad.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            BoltQuad.bounds = new Bounds(Vector3.zero, Vector3.one * 4f);

            SkyCube = new Mesh { name = "Sky" };
            var cv = new Vector3[8];
            for (int i = 0; i < 8; i++) cv[i] = new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1);
            SkyCube.vertices = cv;
            SkyCube.triangles = new[] { 0, 2, 1, 1, 2, 3, 4, 5, 6, 5, 7, 6, 0, 1, 4, 1, 5, 4, 2, 6, 3, 3, 6, 7, 0, 4, 2, 2, 4, 6, 1, 3, 5, 3, 7, 5 };
            SkyCube.bounds = new Bounds(Vector3.zero, Vector3.one * 1e7f);

            // sphere, 64 x 32
            int lon = 64, lat = 32;
            var sv = new Vector3[(lon + 1) * (lat + 1)]; var sn = new Vector3[sv.Length]; var su = new Vector2[sv.Length];
            for (int y = 0; y <= lat; y++)
                for (int x = 0; x <= lon; x++)
                {
                    float a = x / (float)lon * Mathf.PI * 2f, b = y / (float)lat * Mathf.PI;
                    var n = new Vector3(Mathf.Sin(b) * Mathf.Cos(a), Mathf.Cos(b), Mathf.Sin(b) * Mathf.Sin(a));
                    int k = y * (lon + 1) + x;
                    sv[k] = n; sn[k] = n; su[k] = new Vector2(x / (float)lon, y / (float)lat);
                }
            var st = new int[lon * lat * 6]; int q = 0;
            for (int y = 0; y < lat; y++)
                for (int x = 0; x < lon; x++)
                {
                    int k = y * (lon + 1) + x;
                    st[q++] = k; st[q++] = k + 1; st[q++] = k + lon + 1;
                    st[q++] = k + 1; st[q++] = k + lon + 2; st[q++] = k + lon + 1;
                }
            SphereHi = new Mesh { name = "SphereHi" };
            SphereHi.vertices = sv; SphereHi.normals = sn; SphereHi.uv = su; SphereHi.triangles = st;
            SphereHi.RecalculateBounds();

            // engine flame: cone along -Z from radius 1 at z = 0 to a point at z = -1; uv.y 0 → 1 along
            int seg = 14, rings = 5;
            var fv = new Vector3[(seg + 1) * (rings + 1)]; var fn = new Vector3[fv.Length]; var fu = new Vector2[fv.Length];
            for (int r = 0; r <= rings; r++)
                for (int s = 0; s <= seg; s++)
                {
                    float t = r / (float)rings, a = s / (float)seg * Mathf.PI * 2f;
                    float rad = (1f - t) * (1f - t * 0.35f) * (1f + 0.18f * Mathf.Sin(t * Mathf.PI));
                    int k = r * (seg + 1) + s;
                    fv[k] = new Vector3(Mathf.Cos(a) * rad, Mathf.Sin(a) * rad, -t);
                    fn[k] = new Vector3(Mathf.Cos(a), Mathf.Sin(a), -0.4f).normalized;
                    fu[k] = new Vector2(s / (float)seg, t);
                }
            var ft = new int[seg * rings * 6]; q = 0;
            for (int r = 0; r < rings; r++)
                for (int s = 0; s < seg; s++)
                {
                    int k = r * (seg + 1) + s;
                    ft[q++] = k; ft[q++] = k + seg + 1; ft[q++] = k + 1;
                    ft[q++] = k + 1; ft[q++] = k + seg + 1; ft[q++] = k + seg + 2;
                }
            FlameCone = new Mesh { name = "Flame" };
            FlameCone.vertices = fv; FlameCone.normals = fn; FlameCone.uv = fu; FlameCone.triangles = ft;
            FlameCone.RecalculateBounds();
        }
    }
}
