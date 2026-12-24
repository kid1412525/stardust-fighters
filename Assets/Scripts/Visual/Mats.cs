using UnityEngine;
using UnityEngine.Rendering;

namespace Star
{
    /// <summary>Shaders, shared materials and procedural meshes.</summary>
    public static class Mats
    {
        public static Shader ShHull, ShGlow, ShSky, ShPlanet, ShBolt, ShParticle, ShShield, ShTrail, ShHolo, ShMirror, ShCurtain, ShGlass, ShSight, ShRock, ShMouth, ShSilhouette;
        // shared per team: [0] Blue, [1] Red
        public static readonly Material[] HullSmall = new Material[2], Dark = new Material[2], Craft = new Material[2], CraftDark = new Material[2],
            Glass = new Material[2], Canopy = new Material[2], GlowPart = new Material[2], Flame = new Material[2], FlameIn = new Material[2], Trail = new Material[2];
        public static Material Wreck, Scrap, Wire, SmokeTrail, TipTrail, Particle;
        /// <summary>The ground of the four asteroids (Tools/rocks), each to its own mesh Asteroid1 … 4.</summary>
        public static readonly Material[] Rock = new Material[4];
        static readonly Vector4[] rockShape = { new Vector4(1f, 0.56f, 0.62f, -0.16f), new Vector4(1f, 0.82f, 0.88f, 0f), new Vector4(1f, 0.70f, 0.54f, 0.10f), new Vector4(1f, 0.88f, 0.80f, 0f) };     // (S, bend in rocks.py)
        public static Texture Detail;                                     // scanned wear, see README
        public static Texture Hall;                                       // the launch hall as a pilot sees it who comes in through its mouth (LaunchBay.Shoot), for Mouth.shader
        public static void SetDetail(Material m, float metresPerTile, float chips, float grime, float brush = 0f) { m.SetVector("_DetK", new Vector4(1f / metresPerTile, chips, grime, brush)); }
        public static readonly Material[,] Bolt = new Material[5, 2];      // [ShotKind, team]
        public static Mesh Quad, SphereHi, SkyCube, BoltQuad, Jet;

        public static readonly Color[] TeamGlow = { new Color(0.30f, 0.74f, 1f), new Color(1f, 0.30f, 0.12f) };
        /// <summary>How much more of the planet's and the sky's light the shaded sides of ships take: the dark paint of Red needs more to be read.</summary>
        public static readonly float[] ShipLift = { 1.45f, 2.2f };
        /// <summary>The cast of the ships' grey: a cold naval grey for Blue.</summary>
        public static readonly Color[] Steel = { new Color(0.80f, 0.86f, 0.94f), new Color(0.98f, 0.97f, 0.98f) };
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
            ShBolt = Load("Bolt"); ShParticle = Load("Particle"); ShShield = Load("Shield"); ShTrail = Load("Trail"); ShHolo = Load("Holo"); ShMirror = Load("Mirror"); ShCurtain = Load("Curtain"); ShGlass = Load("Glass"); ShSight = Load("Sight"); ShRock = Load("Rock"); ShMouth = Load("Mouth"); ShSilhouette = Load("Silhouette");
            Detail = Resources.Load<Texture2D>("Space/Detail"); Hall = Resources.Load<Texture2D>("Space/Hall");
            // battle damage (Tools/damage): four breaches, what lies behind them, burnt paint
            string[] four = { "1", "2", "3", "4" };
            Shader.SetGlobalTexture("_StarBreachA", Stack("Damage/Breach{0}a", four, 4)); Shader.SetGlobalTexture("_StarBreachB", Stack("Damage/Breach{0}b", four, 4));
            Shader.SetGlobalTexture("_StarInside", Stack("Damage/Inside{0}", four, 2)); Shader.SetGlobalFloat("_StarNaN", float.NaN); Shader.SetGlobalTexture("_StarScorch", Resources.Load<Texture2D>("Damage/Scorch"));
            BuildMeshes();
            for (int t = 0; t < 2; t++)
            {
                HullSmall[t] = NewHull(t, 3.2f, 0.9f, 0.42f, 44f); HullSmall[t].SetColor("_Color", Steel[t]);
                Dark[t] = NewHull(t, 2.4f, 0.5f, 0.6f, 60f);
                HullSmall[t].SetFloat("_Lift", ShipLift[t]); Dark[t].SetFloat("_Lift", ShipLift[t]);
                Craft[t] = NewHull(t, 1.7f, 0.8f, 0.45f, 50f);
                Craft[t].SetFloat("_Lift", 1.4f);
                Craft[t].SetFloat("_Rim", 1.15f); Craft[t].SetColor("_Color", new Color(0.70f, 0.72f, 0.76f));
                CraftDark[t] = NewHull(t, 1.2f, 0f, 0.7f, 58f); CraftDark[t].SetFloat("_Wear", 0.4f); CraftDark[t].SetFloat("_Rim", 0.24f);
                SetDetail(Craft[t], 4.2f, 0.36f, 0.30f); SetDetail(CraftDark[t], 2.4f, 0.17f, 0.35f); SetDetail(HullSmall[t], 7f, 0.13f, 0.35f); SetDetail(Dark[t], 5f, 0.07f, 0.30f);
                Glass[t] = NewHull(t, 9f, 0f, 1.3f, 110f);
                Glass[t].SetFloat("_Glass", 1f);
                Canopy[t] = new Material(ShGlass);                         // clear, over the pilots of the full models
                Canopy[t].SetColor("_Tint", t == 0 ? new Color(0.62f, 0.80f, 0.88f) : new Color(0.86f, 0.70f, 0.62f)); Canopy[t].SetFloat("_Dense", t == 0 ? 0.13f : 0.20f);
                GlowPart[t] = NewGlow(Color.white, 4.5f);
                Flame[t] = NewGlow(t == 0 ? new Color(0.10f, 0.54f, 1f) : new Color(1f, 0.18f, 0.045f), 5f, 1); Flame[t].SetFloat("_Cull", (float)CullMode.Back);
                Flame[t].SetColor("_Core", Color.Lerp(TeamGlow[t], Color.white, 0.6f));
                FlameIn[t] = new Material(Flame[t]); FlameIn[t].SetFloat("_Cull", (float)CullMode.Front); FlameIn[t].SetFloat("_ZTest", (float)CompareFunction.Always);      // for an eye inside it
                Trail[t] = new Material(ShTrail);
                Trail[t].SetColor("_Color", TeamGlow[t]);
                Trail[t].SetFloat("_Intensity", 2.3f);
            }
            Wire = NewHull(0, 3f, 0f, 0.25f, 24f); Wire.SetFloat("_Lift", 1.6f); Wire.SetFloat("_Rim", 0.5f); Wire.SetFloat("_Wire", 1f); Wire.SetFloat("_Wear", 0f); Wire.SetFloat("_Wood", 0f);
            Wreck = NewHull(0, 3f, 0.6f, 0.05f, 20f);
            Wreck.SetColor("_Color", new Color(0.16f, 0.15f, 0.15f));
            Wreck.SetFloat("_Damage", 0.8f); Wreck.SetFloat("_DmgScale", 0.35f); Wreck.SetFloat("_Heat", 0.12f); Wreck.SetFloat("_ClipZ", 1e5f);
            Scrap = NewHull(0, 3f, 0f, 0.35f, 26f);                                          // torn pieces (wreck.py): sooty paint and steel, hot along the tears
            Scrap.SetColor("_Color", new Color(0.62f, 0.60f, 0.59f)); Scrap.SetFloat("_Lift", 1.5f); Scrap.SetFloat("_Emission", 7f); Scrap.SetFloat("_Wood", 0f);
            Scrap.SetFloat("_Damage", 0.42f); Scrap.SetFloat("_DmgScale", 1.3f);
            for (int i = 0; i < Rock.Length; i++)
            {
                var m = Rock[i] = new Material(ShRock) { enableInstancing = true };
                m.SetTexture("_Skin", Resources.Load<Texture2D>("Space/Rock" + (i + 1))); m.SetTexture("_Relief", Resources.Load<Texture2D>("Space/Rock" + (i + 1) + "_h"));
                m.SetVector("_Squash", rockShape[i]);
            }
            SmokeTrail = new Material(ShTrail);
            SmokeTrail.SetColor("_Color", new Color(1f, 0.6f, 0.3f, 0.5f)); SmokeTrail.SetFloat("_Intensity", 3f); SmokeTrail.SetFloat("_Smoke", 1f);
            TipTrail = new Material(ShTrail);
            TipTrail.SetColor("_Color", new Color(0.72f, 0.84f, 1f)); TipTrail.SetFloat("_Intensity", 0.8f); TipTrail.SetVector("_Near", new Vector4(11f, 32f));
            Particle = new Material(ShParticle);
            var va = Flipbooks("0"); var vb = Flipbooks("1");
            if (va != null && vb != null) { Particle.SetTexture("_VfxA", va); Particle.SetTexture("_VfxB", vb); }
            for (int t = 0; t < 2; t++)
            {
                Bolt[0, t] = NewBolt(TeamGlow[t], Color.white, 5.5f);
                Bolt[1, t] = NewBolt(Color.Lerp(new Color(1f, 0.72f, 0.28f), TeamGlow[t], 0.35f), new Color(1f, 0.95f, 0.8f), 4.2f);
                Bolt[2, t] = NewBolt(Color.Lerp(TeamGlow[t], t == 0 ? new Color(0.5f, 0.6f, 1f) : new Color(1f, 0.5f, 0.2f), 0.3f), Color.Lerp(TeamGlow[t], Color.white, 0.7f), 5.2f);
                Bolt[2, t].SetFloat("_Beam", 1f);
                // secondary battery: tracers in the team's own colour, hotter at the head; Type 3 shells: a burning tracer
                Bolt[3, t] = NewBolt(Color.Lerp(new Color(1f, 0.66f, 0.30f), TeamGlow[t], t == 0 ? 0.55f : 0.65f), new Color(1f, 0.97f, 0.88f), 5.0f);
                Bolt[4, t] = NewBolt(new Color(1f, 0.52f, 0.18f), new Color(1f, 0.92f, 0.72f), 5.0f);
            }
        }

        /// <summary>The computed explosions and fires (Tools/vfx): one texture array for each of the two sets of channels, one layer per film.</summary>
        static Texture2DArray Flipbooks(string set) { return Stack("Vfx/{0}" + set, new[] { "A", "B", "C", "H", "F", "G" }, 1); }

        /// <summary>Pictures of one size as the layers of one texture. path: {0} stands for the name.</summary>
        static Texture2DArray Stack(string path, string[] names, int aniso)
        {
            Texture2DArray arr = null;
            for (int i = 0; i < names.Length; i++)
            {
                string file = string.Format(path, names[i]);
                var t = Resources.Load<Texture2D>(file);
                if (t == null) { Debug.LogWarning("[Star] picture missing: " + file); return null; }
                if (arr == null)
                {
                    arr = new Texture2DArray(t.width, t.height, names.Length, t.format, t.mipmapCount, true) { name = path, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = aniso };
                    arr.Apply(false, true);                       // (the copies below stay on the graphics card)
                }
                for (int m = 0; m < t.mipmapCount; m++) Graphics.CopyTexture(t, 0, m, arr, i, m);
                Resources.UnloadAsset(t);
            }
            return arr;
        }

        /// <summary>Hull material. panel = plate size in model metres.</summary>
        public static Material NewHull(int team, float panel, float panelAmt, float gloss, float shine)
        {
            var m = new Material(ShHull);
            m.SetFloat("_PanelScale", panel); m.SetFloat("_PanelAmt", panelAmt); m.SetFloat("_Gloss", gloss); m.SetFloat("_Shine", shine);
            m.SetColor("_WinColor", TeamWin[team]);
            if (Detail != null) m.SetTexture("_Detail", Detail);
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

        static readonly System.Collections.Generic.Dictionary<string, Material> paint = new System.Collections.Generic.Dictionary<string, Material>();
        /// <summary>Metres covered by one tile of a craft's paint atlas (craft_shapes.py: ext).</summary>
        static float LiveryExt(string model)
        {
            switch (model) { case "B_Fighter": return 17f; case "B_Interceptor": return 15f; case "B_Bomber": return 23.5f; case "R_Bomber": return 22.5f; default: return 16f; }
        }
        /// <summary>The painted skin of a small craft type (Resources/Livery). offset = the model's origin in the craft's own space.</summary>
        public static Material CraftPaint(string model, int team, Vector3 offset = default(Vector3))
        {
            string key = model + offset.y;
            Material m;
            if (paint.TryGetValue(key, out m)) return m;
            m = NewHull(team, 2f, 0f, 0.42f, 44f);
            m.SetFloat("_Rim", 0.26f); m.SetFloat("_Wear", 0f); m.SetFloat("_Wood", 0f); m.SetFloat("_Bump", 1f);
            var t = Resources.Load<Texture2D>("Livery/" + model);
            if (t != null)
            {
                m.SetTexture("_Livery", t); m.SetVector("_LivK", new Vector4(1f / LiveryExt(model), 1f, 1f / t.width, 1.6f)); m.SetVector("_LivO", offset);
                m.SetColor("_Color", new Color(0.78f, 0.79f, 0.80f));
            }
            else Debug.LogWarning("[Star] livery missing: " + model);
            SetDetail(m, 3.1f, 0f, 0.22f);
            paint[key] = m;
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

            // the room an engine's jet takes up (Glow.shader, shape 1): a closed tube along -Z from the nozzle's mouth, radius 1.78 nozzles
            const int seg = 16;
            var fv = new Vector3[seg * 4 + 2]; var fn = new Vector3[fv.Length]; var ft = new System.Collections.Generic.List<int>();
            for (int s = 0; s < seg; s++)
            {
                float a = s / (float)seg * Mathf.PI * 2f; var o = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                for (int e = 0; e < 2; e++)
                {
                    Vector3 z = new Vector3(0f, 0f, e == 0 ? 0.03f : -1f);
                    fv[s * 4 + e] = fv[s * 4 + 2 + e] = o * 1.78f + z; fn[s * 4 + e] = o; fn[s * 4 + 2 + e] = e == 0 ? Vector3.forward : Vector3.back;
                }
            }
            fv[seg * 4] = new Vector3(0f, 0f, 0.03f); fn[seg * 4] = Vector3.forward; fv[seg * 4 + 1] = new Vector3(0f, 0f, -1f); fn[seg * 4 + 1] = Vector3.back;
            System.Action<int, int, int> tri = (x, y, z) =>
            {
                bool turn = Vector3.Dot(Vector3.Cross(fv[y] - fv[x], fv[z] - fv[x]), fn[x] + fn[y] + fn[z]) < 0f;            // (its faces look outward)
                ft.Add(x); ft.Add(turn ? z : y); ft.Add(turn ? y : z);
            };
            for (int s = 0; s < seg; s++)
            {
                int m = s * 4, n = (s + 1) % seg * 4;
                tri(m, n, m + 1); tri(n, n + 1, m + 1); tri(m + 2, n + 2, seg * 4); tri(m + 3, n + 3, seg * 4 + 1);
            }
            Jet = new Mesh { name = "Jet" };
            Jet.vertices = fv; Jet.normals = fn; Jet.triangles = ft.ToArray();
            Jet.RecalculateBounds();
        }
    }
}
