using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Star
{
    /// <summary>Draws everything in G.W: capital ships with their turrets, small craft, missiles, bolts. Reads only.</summary>
    public sealed class Views
    {
        public static Views I;
        public static Ship ShowcaseShip;
        static readonly object Gone = new object();

        class TurretView { public ModelInst inst; public string model; public Transform guns; public Vector3 gunRest; public Hardpoint hp; public float scale; public bool dead, gone; public float burn; public int index; public MeshFilter[] mf; public Mesh[] hi, lo; }
        class Flame { public Transform t; public MeshRenderer r; public float size; public Vector3 pos; }
        /// <summary>A fire on a hull. It stays where it broke out and streams off with the ship's way on her (at, n: in the space of the half of the ship it stands on).</summary>
        class Blaze { public Vector3 at, n; public float size, age, life, seed, rate, heat = 1f, ember; public bool smoky, stern; public int slot = -1; }

        class CapView
        {
            public Ship ship; public Transform root, bow, stern, name;
            public ModelInst hull; public Material hullMat, darkMat, glowMat, shieldMat, gunMat, gunDark;
            public Material hullMat2, darkMat2, glowMat2, wireMat;
            public readonly List<TurretView> turrets = new List<TurretView>();
            public readonly List<Flame> flames = new List<Flame>();
            public ShipLayout lay; public Transform shield; public float lampK = -1f; public Renderer nameR; public MaterialPropertyBlock nameB;
            public readonly Vector4[] hits = new Vector4[8]; public int hitNext; public bool hitsLive;
            public readonly Vector4[] scar = new Vector4[8], scarH = new Vector4[8]; public readonly Vector3[] scarN = new Vector3[8];
            public bool scarLive, scarDirty, scarTest; public float scarFireT; public HullGeo geo; public float maxR;
            public float smokeT, chainT, shownDamage = -1f, splitZ, lastSpawn = 1f, idle;
            public bool dying, split, finished; public int stamp; public Vector3 spinA, spinB;
            public ModelInst det; public bool detOn;                 // the fitting-out (Tools/blender/fitout.py), shown only from near by
            public ModelInst gen; public readonly bool[] subDead = new bool[8]; public readonly float[] subFire = new float[8]; public Material genGlow;
            public readonly List<Blaze> fires = new List<Blaze>(); public int hullFires; public float breakT = -1f, shieldK = 1f, engineK = 1f; public Vector3 breakDir = Vector3.up;
            public readonly List<Mouth> mouths = new List<Mouth>(); public ModelInst sternHull; public int chainN, lastN; public bool blasted, dark; public float burn;
            public List<MeshFilter> solid; public Bounds box;       // hull and main gun houses, for her outline; the room the hull takes up, in her own frame
        }

        /// <summary>The mouth of a launch hall in a ship's side (Mouth.shader).</summary>
        sealed class Mouth { public Transform t; public Material m; public float z; }
        /// <summary>A gun house blown off a breaking ship: it tumbles away on its own.</summary>
        sealed class Stray { public Transform t; public Vector3 pos, vel, drift, axis; public Quaternion rot; public float spin, age, life, run, size; public Material paint, dark; }
        readonly List<Stray> strays = new List<Stray>();

        class CraftView
        {
            public MeshRenderer lamps; public float lampK = 1f;
            public Ship ship; public ModelInst inst, low; public Transform hi; public TrailRenderer[] trails; public Transform[] flames; public Hardpoint[] engines; public int stamp; public bool shown, drawn, far; public float burn, thick, tip; public TrailRenderer[] tips; public Quaternion was;
        }

        class MissileView { public Missile m; public GameObject go; public TrailRenderer trail; public int stamp; public float puff; }

        readonly List<CapView> caps = new List<CapView>();
        readonly List<CraftView> crafts = new List<CraftView>(); readonly MaterialPropertyBlock glowPB = new MaterialPropertyBlock();
        readonly List<MissileView> missiles = new List<MissileView>();
        readonly List<Ship> show = new List<Ship>();
        const int BoltSets = 10;                                  // shot kinds × teams
        readonly Matrix4x4[][] boltM = new Matrix4x4[BoltSets][];
        readonly int[] boltN = new int[BoltSets];
        readonly Rng rng = new Rng(977);
        int frame;
        static readonly int idDamage = Shader.PropertyToID("_Damage"), idHeat = Shader.PropertyToID("_Heat"), idPower = Shader.PropertyToID("_Power"),
            idClipZ = Shader.PropertyToID("_ClipZ"), idClipSign = Shader.PropertyToID("_ClipSign"), idCull = Shader.PropertyToID("_Cull"),
            idBurn = Shader.PropertyToID("_Burn"), idGlow = Shader.PropertyToID("_Glow"), idFire = Shader.PropertyToID("_Fire"),
            idHits = Shader.PropertyToID("_Hits"), idIdle = Shader.PropertyToID("_Idle"), idBreak = Shader.PropertyToID("_Break"), idBreakDir = Shader.PropertyToID("_BreakDir");
        static readonly int[] idScar = new int[8], idScarH = new int[8];
        static readonly int[] idEng = { Shader.PropertyToID("_Eng0"), Shader.PropertyToID("_Eng1"), Shader.PropertyToID("_Eng2") }; static readonly int idEngCol = Shader.PropertyToID("_EngCol");
        /// <summary>Tells a hull material where the engines burn (Hull.shader, StarEngines): pairs count once. origin and scale: of the space the mesh is drawn in.</summary>
        static void EngineLamps(ShipLayout lay, Material m, MaterialPropertyBlock b, Vector3 origin, float scale)
        {
            int n = 0;
            for (int i = 0; i < lay.points.Length && n < 3; i++)
            {
                var p = lay.points[i];
                if (p.kind != HpKind.Engine || p.pos.x < -0.01f) continue;
                Vector3 at = (p.pos - origin) / scale; var e = new Vector4(at.x, at.y, at.z, p.size / scale);
                if (m != null) m.SetVector(idEng[n], e);
                if (b != null) b.SetVector(idEng[n], e);
                n++;
            }
        }

        public Views()
        {
            I = this;
            for (int i = 0; i < BoltSets; i++) boltM[i] = new Matrix4x4[1023];
            for (int i = 0; i < 8; i++) { idScar[i] = Shader.PropertyToID("_Hit" + i); idScarH[i] = Shader.PropertyToID("_HitH" + i); }
        }

        // ───────────────────────── capital ships ─────────────────────────
        CapView MakeCap(Ship s)
        {
            int team = (int)s.team;
            var v = new CapView { ship = s, lay = Layouts.Get(s.team, s.cls) };
            var art = Layouts.Art(s.team, s.cls);
            float L = v.lay.length;
            v.root = new GameObject("Cap " + s.name).transform;
            v.bow = new GameObject("Bow").transform; v.bow.SetParent(v.root, false);
            v.hullMat = Mats.NewHull(team, Mathf.Clamp(L * 0.024f, 5.5f, 19f), 1f, 0.36f, 40f); v.hullMat.SetColor("_Color", Mats.Steel[team]);
            v.hullMat.SetVector("_WinSize", new Vector4(L * 0.0115f, L * 0.0105f, 0, 0));
            v.hullMat.SetFloat("_DmgScale", 14f / L); v.hullMat.SetFloat("_Lift", Mats.ShipLift[team]);
            v.darkMat = Mats.NewHull(team, Mathf.Clamp(L * 0.012f, 3f, 9f), 0.5f, 0.6f, 60f);
            v.darkMat.SetFloat("_DmgScale", 14f / L); v.darkMat.SetFloat("_Lift", Mats.ShipLift[team]);
            Mats.SetDetail(v.hullMat, 38f, 0.09f, 0.24f); Mats.SetDetail(v.darkMat, 18f, 0.06f, 0.32f);
            EngineLamps(v.lay, v.hullMat, null, Vector3.zero, 1f); EngineLamps(v.lay, v.darkMat, null, Vector3.zero, 1f);
            v.glowMat = Mats.NewGlow(Color.white, 2.5f); v.glowMat.SetFloat("_Shape", 6f); v.glowMat.SetColor("_Core", new Color(L * 0.5f, 0f, 0f, 1f));
            v.wireMat = new Material(Mats.Wire);
            v.hull = ModelLib.Spawn(Layouts.Model(s.team, s.cls), v.bow, new MatSet(v.hullMat, v.darkMat, v.glowMat, Mats.Glass[team]));
            Fitting(v, v.hull, false);
            int ti = 0;
            for (int i = 0; i < v.lay.points.Length; i++)
            {
                var hp = v.lay.points[i];
                if (hp.kind == HpKind.MainGun || hp.kind == HpKind.Turret)
                {
                    var tv = new TurretView { hp = hp, index = ti++, scale = art[i].scale };
                    if (!string.IsNullOrEmpty(art[i].model))
                    {
                        if (v.gunMat == null)
                        {
                            // of the ship's own, so that they are scorched with her
                            v.gunMat = new Material(Mats.HullSmall[team]); v.gunDark = new Material(Mats.Dark[team]);
                            v.gunMat.SetFloat("_DmgScale", 34f / L); v.gunDark.SetFloat("_DmgScale", 34f / L);
                            v.gunMat.SetFloat(idClipZ, 1e5f); v.gunDark.SetFloat(idClipZ, 1e5f);                    // (far from where she breaks)
                        }
                        var gs = MatSet.Small(team); gs.hull = v.gunMat; gs.dark = v.gunDark;
                        tv.model = art[i].model; tv.inst = ModelLib.Spawn(art[i].model, v.bow, gs);
                        tv.inst.root.localPosition = hp.pos;
                        tv.inst.root.localRotation = Quaternion.LookRotation(hp.fwd, hp.up);
                        tv.inst.root.localScale = Vector3.one * art[i].scale;
                        tv.guns = tv.inst.Part("Guns");
                        if (tv.guns != null) tv.gunRest = tv.guns.localPosition;
                        // two sets of meshes for the same moving parts: full detail near by, a light copy (<model>_L) far off
                        var far = ModelLib.Load(art[i].model + "_L"); var full = ModelLib.Load(art[i].model);
                        if (far != null && full != null && far.parts.Length == full.parts.Length)
                        {
                            int np = full.parts.Length;
                            tv.mf = new MeshFilter[np]; tv.hi = new Mesh[np]; tv.lo = new Mesh[np];
                            for (int q = 0; q < np; q++) { tv.mf[q] = tv.inst.renderers[q].GetComponent<MeshFilter>(); tv.hi[q] = full.parts[q].mesh; tv.lo[q] = far.parts[q].mesh; tv.mf[q].sharedMesh = tv.lo[q]; }
                        }
                    }
                    v.turrets.Add(tv);
                }
                else if (hp.kind == HpKind.Engine)
                {
                    var g = new GameObject("Flame");
                    g.transform.SetParent(v.bow, false);
                    g.transform.localPosition = hp.pos;
                    g.transform.localRotation = Quaternion.LookRotation(-hp.fwd, hp.up);
                    g.AddComponent<MeshFilter>().sharedMesh = Mats.Jet;
                    var r = g.AddComponent<MeshRenderer>();
                    r.sharedMaterial = Mats.Flame[team]; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
                    v.flames.Add(new Flame { t = g.transform, r = r, size = hp.size, pos = hp.pos });
                }
                else if (hp.kind == HpKind.Hangar) MakeMouth(v, hp, team);
            }
            MakeName(v, team);
            // shield shell around the hull
            float maxR = 0f;
            for (int i = 0; i < v.lay.hull.Length; i++) maxR = Mathf.Max(maxR, v.lay.hull[i].r);
            var sg = new GameObject("Shield");
            sg.transform.SetParent(v.root, false);
            sg.transform.localPosition = new Vector3(0, maxR * 0.25f, 0);
            sg.transform.localScale = new Vector3(maxR * 1.75f, maxR * 2.3f, L * 0.62f);
            sg.AddComponent<MeshFilter>().sharedMesh = Mats.SphereHi;
            var sr = sg.AddComponent<MeshRenderer>();
            v.shieldMat = new Material(Mats.ShShield);
            v.shieldMat.SetColor("_Color", Mats.TeamGlow[team]);
            sr.sharedMaterial = v.shieldMat; sr.shadowCastingMode = ShadowCastingMode.Off; sr.receiveShadows = false; sr.enabled = false;
            v.shield = sg.transform;
            for (int i = 0; i < 8; i++) v.hits[i] = new Vector4(0, 1, 0, -1);
            v.splitZ = rng.Range(-0.08f, 0.06f) * L;
            v.spinA = new Vector3(rng.Range(3f, 7f), rng.Range(-2f, 2f), rng.Range(-5f, 5f));
            v.spinB = new Vector3(-rng.Range(3f, 7f), rng.Range(-2f, 2f), rng.Range(-5f, 5f));
            v.lastSpawn = s.spawn01;
            v.geo = ModelLib.Geo(Layouts.Model(s.team, s.cls));
            v.maxR = maxR;
            v.hullMat.SetFloat(idClipZ, v.splitZ); v.darkMat.SetFloat(idClipZ, v.splitZ);       // (where she would break: the heat starts there)
            // the shield generator stands on the hull as a model of its own
            for (int i = 0; s.subs != null && i < s.subs.Length; i++)
            {
                var sb = s.subs[i];
                if (sb.kind != SubKind.Shield) continue;
                float k = WeakPoints.ModelScale(sb);
                var set = MatSet.Small(team);
                v.genGlow = Mats.NewGlow(Color.white, 4.5f); set.glow = v.genGlow;
                v.gen = ModelLib.Spawn("R_ShieldGen", v.bow, set);
                v.gen.root.localPosition = sb.localPos - sb.localUp * (k * 0.5f);
                v.gen.root.localRotation = Quaternion.LookRotation(Vector3.forward, sb.localUp);
                v.gen.root.localScale = Vector3.one * k;
            }
            return v;
        }

        /// <summary>A pane over the lit box that marks a launch hall on the model; behind it one sees into the hall. Sizes as in Tools/blender/ships.py, hangar().</summary>
        static void MakeMouth(CapView v, Hardpoint hp, int team)
        {
            float k, w = 11f, h = 3.6f;
            switch (Layouts.Model(v.ship.team, v.ship.cls))
            {
                case "B_Battleship": k = 650f / 263f; break;
                case "B_Cruiser": k = 430f / 204f; w = 9f; h = 2.8f; break;
                case "R_Cruiser": k = 430f / 205f; w = 9f; h = 2.8f; break;
                case "R_Dreadnought": k = 1100f / 345f; w = 12f; h = 4f; break;
                default: k = 650f / 251f; break;
            }
            float sg = hp.fwd.x < 0f ? -1f : 1f, W = w * k + 0.5f, H = h * k + 0.4f;
            Vector3 at = hp.pos - hp.fwd.normalized * (3f * k); at.x += sg * (1.55f * k + 0.12f);
            var g = new GameObject("Hall mouth");
            g.transform.SetParent(v.bow, false); g.transform.localPosition = at; g.transform.localRotation = Quaternion.LookRotation(new Vector3(sg, 0f, 0f), Vector3.up);
            var mesh = new Mesh { name = "Mouth" };
            mesh.vertices = new[] { new Vector3(-W * 0.5f, -H * 0.5f, 0f), new Vector3(W * 0.5f, -H * 0.5f, 0f), new Vector3(W * 0.5f, H * 0.5f, 0f), new Vector3(-W * 0.5f, H * 0.5f, 0f) };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };                      // (seen from outside: along -z)
            mesh.RecalculateBounds();
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = g.AddComponent<MeshRenderer>();
            var m = new Material(Mats.ShMouth);
            // where the hall lies behind it: its middle at the hardpoint, its length along the line of launch (as SmallCraft.cs flies it); drawn smaller in the smaller ships
            float unit = v.ship.cls == ShipClass.Battleship ? 1f : 27f / W;
            Matrix4x4 hall = Matrix4x4.TRS(hp.pos, Quaternion.LookRotation(hp.fwd, Vector3.up), Vector3.one / unit), pane = Matrix4x4.TRS(at, g.transform.localRotation, Vector3.one);
            m.SetMatrix("_ToHall", hall.inverse * pane); m.SetTexture("_HallMap", Mats.Hall);
            m.SetVector("_Size", new Vector4(W, H, 0.85f * k, 0f)); m.SetFloat("_Unit", unit); m.SetColor("_Trim", Mats.TeamGlow[team]);
            r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            v.mouths.Add(new Mouth { t = g.transform, m = m, z = at.z });
        }

        /// <summary>Her name in raised letters on the after face of the stern (Tools/blender/names.py). Per hull: how high it stands, how broad that face is, how tall the letters may be (real metres).</summary>
        static void MakeName(CapView v, int team)
        {
            string key;
            switch (v.ship.name)
            {
                case "大和": key = "Yamato"; break;
                case "武蔵": key = "Musashi"; break;
                case "長門": key = "Nagato"; break;
                case "高雄": key = "Takao"; break;
                case "愛宕": key = "Atago"; break;
                case "摩耶": key = "Maya"; break;
                case "鳥海": key = "Chokai"; break;
                case "雪風": key = "Yukikaze"; break;
                case "陽炎": key = "Kagero"; break;
                case "不知火": key = "Shiranui"; break;
                case "島風": key = "Shimakaze"; break;
                case "アイオワ": key = "Iowa"; break;
                case "ミズーリ": key = "Missouri"; break;
                case "モンタナ": key = "Montana"; break;
                case "ボルチモア": key = "Baltimore"; break;
                case "フレッチャー": key = "Fletcher"; break;
                case "ジョンストン": key = "Johnston"; break;
                case "ビスマルク": key = "Bismarck"; break;
                case "ティルピッツ": key = "Tirpitz"; break;
                case "ヒッパー": key = "Hipper"; break;
                case "プリンツ・オイゲン": key = "Eugen"; break;
                default: key = v.ship.name; break;                       // (Z1, Z23, Z25)
            }
            var d = ModelLib.Load("Names");
            if (d == null) return;
            float k, y, wide, high;
            switch (Layouts.Model(v.ship.team, v.ship.cls))
            {
                case "B_Battleship": k = 650f / 263f; y = 5.3f; wide = 6.0f; high = 2.0f; break;
                case "B_Cruiser": k = 430f / 204f; y = 3.7f; wide = 3.2f; high = 1.2f; break;
                case "B_Frigate": k = 230f / 118.5f; y = 2.3f; wide = 2.05f; high = 0.8f; break;
                case "R_Frigate": k = 230f / 114.8f; y = 2.75f; wide = 2.75f; high = 0.9f; break;
                case "R_Cruiser": k = 430f / 205f; y = 4.0f; wide = 4.1f; high = 1.2f; break;
                case "R_Dreadnought": k = 1100f / 345f; y = 7.7f; wide = 12.4f; high = 3.0f; break;
                default: k = 650f / 251f; y = 5.2f; wide = 7.1f; high = 1.9f; break;
            }
            for (int i = 0; i < d.parts.Length; i++)
            {
                if (d.parts[i].name != key) continue;
                var g = new GameObject("Name");
                v.name = g.transform; v.name.SetParent(v.bow, false);
                v.name.localPosition = new Vector3(0f, y * k, -v.lay.length * 0.5f - 0.03f * k);
                v.name.localScale = Vector3.one * (k * Mathf.Min(high, wide * 0.90f / Mathf.Max(0.1f, d.parts[i].mesh.bounds.size.x)));
                g.AddComponent<MeshFilter>().sharedMesh = d.parts[i].mesh;
                var r = g.AddComponent<MeshRenderer>();
                r.sharedMaterial = Mats.HullSmall[team]; r.shadowCastingMode = ShadowCastingMode.Off;
                v.nameR = r; v.nameB = new MaterialPropertyBlock(); EngineLamps(v.lay, null, v.nameB, v.name.localPosition, v.name.localScale.x);
                return;
            }
        }

        /// <summary>Barrels of a gun house: how many, how far apart, how far their mouths lie ahead of the trunnions (Tools/blender/ships.py).</summary>
        static void Bores(string model, out int n, out float gap, out float reach)
        {
            switch (model)
            {
                case "B_Triple": n = 3; gap = 3.05f; reach = 20.9f; break;
                case "R_Triple": n = 3; gap = 3.3f; reach = 21.3f; break;
                case "R_Twin": n = 2; gap = 3.6f; reach = 19.0f; break;
                case "B_Twin": n = 2; gap = 2.2f; reach = 11.1f; break;
                default: n = 1; gap = 0f; reach = 6.6f; break;
            }
        }

        /// <summary>Puts everything drawn for a capital ship on a layer (LaunchBay leaves the flagship out of the picture while the camera is inside her).</summary>
        public void SetLayer(Ship s, int layer)
        {
            var v = s != null ? s.view as CapView : null;
            if (v == null || v.root == null) return;
            foreach (Transform t in v.root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
        }

        /// <summary>Hull and main gun houses of a capital ship as they stand now (Silhouette.cs). False once she breaks up.</summary>
        public bool Shape(Ship s, List<Mesh> mesh, List<Matrix4x4> at)
        {
            mesh.Clear(); at.Clear();
            var v = s != null ? s.view as CapView : null;
            if (v == null || v.root == null || v.split || v.finished || !s.alive) return false;
            if (v.solid == null) Solids(v);
            for (int i = 0; i < v.solid.Count; i++) if (v.solid[i] != null) { mesh.Add(v.solid[i].sharedMesh); at.Add(v.solid[i].transform.localToWorldMatrix); }
            return mesh.Count > 0;
        }
        static void Solids(CapView v)
        {
            v.solid = new List<MeshFilter>();
            Solid(v.hull, v.solid);
            bool first = true; Matrix4x4 home = v.root.worldToLocalMatrix;
            for (int i = 0; i < v.solid.Count; i++)
            {
                Bounds b = v.solid[i].sharedMesh.bounds; Matrix4x4 m = home * v.solid[i].transform.localToWorldMatrix;
                for (int k = 0; k < 8; k++)
                {
                    Vector3 c = m.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, new Vector3((k & 1) == 0 ? -1f : 1f, (k & 2) == 0 ? -1f : 1f, (k & 4) == 0 ? -1f : 1f)));
                    if (first) { v.box = new Bounds(c, Vector3.zero); first = false; } else v.box.Encapsulate(c);
                }
            }
            for (int i = 0; i < v.turrets.Count; i++) if (v.turrets[i].inst != null && v.turrets[i].hp.kind == HpKind.MainGun) Solid(v.turrets[i].inst, v.solid);
        }
        /// <summary>The room a capital ship's hull takes up, in her own frame.</summary>
        public bool Box(Ship s, out Bounds b)
        {
            var v = s != null ? s.view as CapView : null; b = default(Bounds);
            if (v == null || v.root == null || v.hull == null || v.split || v.finished || !s.alive) return false;
            if (v.solid == null) Solids(v);
            b = v.box; return b.size.z > 1f;
        }
        static void Solid(ModelInst m, List<MeshFilter> to)
        {
            for (int i = 0; i < m.renderers.Count; i++) if (m.tags[i] <= 1) { var f = m.renderers[i].GetComponent<MeshFilter>(); if (f != null) to.Add(f); }
        }

        /// <summary>G.HullRay: where a ray first meets a capital's plating (the superstructure included, masts and rails not).</summary>
        public float HullRay(Ship s, Vector3 from, Vector3 dir, float len, out Vector3 normal)
        {
            normal = -dir;
            var v = s != null ? s.view as CapView : null;
            if (v == null || v.geo == null || v.split || !s.alive) return -2f;
            Quaternion inv = Quaternion.Inverse(s.rot);
            Vector3 n;
            float t = v.geo.Ray(inv * (from - s.pos), inv * dir, len, out n);
            normal = s.rot * n;
            return t;
        }

        /// <summary>Weak points: the generator hums while it works; each one burns once it is wrecked.</summary>
        void TickSubs(CapView v, float dt, float camDist)
        {
            var s = v.ship;
            if (s.subs == null) return;
            for (int i = 0; i < s.subs.Length && i < v.subDead.Length; i++)
            {
                var sb = s.subs[i];
                Vector3 wp = s.ToWorld(sb.localPos), up = s.rot * sb.localUp;
                if (sb.alive)
                {
                    if (sb.kind == SubKind.Shield && v.genGlow != null)
                    {
                        float hurt = 1f - Mathf.Clamp01(sb.hp / sb.maxHp);
                        float hum = 0.8f + 0.2f * Mathf.Sin(G.Time * 3.1f + s.id);
                        if (hurt > 0.4f) hum *= 0.45f + 0.55f * Mathf.PerlinNoise(G.Time * 14f, s.id);     // failing: it flickers
                        v.genGlow.SetFloat(idPower, hum);
                        if (camDist < 3800f)
                        {
                            Color c = Mats.TeamGlow[(int)s.team];
                            Fx.I.Sprite(Fx.Glow, wp + up * (sb.radius * 0.5f), Mathf.Max(sb.radius * 1.5f, camDist * 0.006f), new Color(c.r, Mathf.Lerp(c.g, 0.7f, 0.35f), c.b, 1f), 0.55f * hum, 0f);
                        }
                    }
                    continue;
                }
                if (!v.subDead[i])
                {
                    v.subDead[i] = true;
                    if (sb.kind == SubKind.Shield && v.gen != null)
                        for (int r = 0; r < v.gen.renderers.Count; r++) v.gen.renderers[r].sharedMaterial = Mats.Wreck;
                    if (sb.kind == SubKind.Shield) { v.breakT = 0f; v.breakDir = v.shield.InverseTransformPoint(wp).normalized; v.hitsLive = true; }       // the shell comes apart, cell by cell, from the generator outward
                    Vector3 n = up;
                    HullHit(s, wp + up * sb.radius, ref n, sb.radius * (sb.kind == SubKind.Bridge ? 0.9f : 0.7f));
                    if (camDist < 2500f) Gfx.Shake(Mathf.Lerp(0.55f, 0.08f, camDist / 2500f));
                    Fx.I.Debris(wp, s.vel, sb.radius * 3f, sb.radius * 0.10f, 14, 4.5f);
                }
                if (s.alive && v.subFire[i] == 0f)
                {
                    // what is left of it burns for the rest of the battle: one great fire and a smaller one beside it
                    v.subFire[i] = 1f;
                    float w = Mathf.Clamp(sb.radius * 0.95f, 7f, v.maxR * 0.7f);
                    Ignite(v, wp, up, w, 1e9f, false); Ignite(v, wp + s.Forward * (sb.radius * 0.7f) + s.Right * rng.Range(-0.5f, 0.5f) * sb.radius, up, w * 0.6f, 1e9f, true);
                }
            }
        }

        // ───────────── fires on the hull ─────────────
        /// <summary>Starts a fire at a point of the hull. normal: away from the plating there.</summary>
        Blaze Ignite(CapView v, Vector3 worldPos, Vector3 normal, float size, float life, bool smoky, int slot = -1)
        {
            if (v.bow == null || v.fires.Count >= 24) return null;
            bool st = v.split && v.stern != null && v.bow.InverseTransformPoint(worldPos).z < v.splitZ;
            Transform t = st ? v.stern : v.bow;
            var b = new Blaze { at = t.InverseTransformPoint(worldPos), n = t.InverseTransformDirection(normal).normalized, size = size, life = life, smoky = smoky, stern = st, seed = rng.Value, slot = slot,
                                rate = rng.Range(0.85f, 1.15f) * 0.52f / Mathf.Pow(Mathf.Max(size, 2f) / 8f, 0.45f) };          // (great fires billow slowly)
            v.fires.Add(b);
            return b;
        }

        /// <summary>Somewhere on the upper works or the sides that has not burnt yet.</summary>
        void IgniteHull(CapView v)
        {
            var s = v.ship;
            for (int tries = 0; tries < 6; tries++)
            {
                var hs = v.lay.hull[rng.Range(0, v.lay.hull.Length)];
                Vector3 dir = new Vector3(rng.Range(-1f, 1f), rng.Range(0.15f, 1.2f), rng.Range(-0.2f, 0.2f)).normalized;
                Vector3 from = hs.c + dir * (v.maxR * 2.6f) + new Vector3(0f, 0f, rng.Range(-0.5f, 0.5f) * hs.r);
                Vector3 n = dir; float d = v.geo != null ? v.geo.Ray(from, -dir, v.maxR * 2.6f, out n) : -1f;
                if (d < 0f) continue;
                Vector3 at = from - dir * d;
                bool close = false;
                for (int i = 0; i < v.fires.Count && !close; i++) close = (v.fires[i].at - at).sqrMagnitude < v.maxR * v.maxR * 0.20f;
                if (close) continue;
                float sz = Mathf.Clamp(hs.r * rng.Range(0.20f, 0.42f), 4f, v.maxR * 0.42f);
                Vector3 wn = s.rot * n, wp = s.ToWorld(at);
                Ignite(v, wp, wn, sz, 1e9f, rng.Chance(0.45f));
                Vector3 hn = wn; HullHit(s, wp + wn * 2f, ref hn, sz * 1.1f);                       // (the plating round it is burnt black)
                return;
            }
        }

        void TickFires(CapView v, float dt, float camDist)
        {
            var s = v.ship;
            if (v.fires.Count == 0) return;
            bool vis = camDist < 6500f;
            float way = Mathf.Clamp01(s.vel.magnitude / 26f);
            for (int i = 0; i < v.fires.Count; i++)
            {
                var b = v.fires[i];
                b.age += dt;
                if (b.age >= b.life || (b.stern && v.stern == null)) { v.fires[i] = v.fires[v.fires.Count - 1]; v.fires.RemoveAt(v.fires.Count - 1); i--; continue; }
                if (!vis) continue;
                Transform t = b.stern ? v.stern : v.bow;
                Vector3 wp = t.TransformPoint(b.at), wn = t.TransformDirection(b.n);
                // it leaves the plating outward and is swept astern, never quite the same way twice
                float wob = G.Time * 0.55f + b.seed * 40f;
                Vector3 ax = wn * (0.62f + 0.25f * Mathf.PerlinNoise(wob, 3.1f)) - s.Forward * (0.95f * way) + s.Right * (0.34f * (Mathf.PerlinNoise(wob, 7.7f) - 0.5f)) + s.Up * (0.34f * (Mathf.PerlinNoise(wob, 1.3f) - 0.35f));
                float grow = Mathf.SmoothStep(0.15f, 1f, Mathf.Clamp01(b.age / 1.6f)), left = Mathf.Clamp01((b.life - b.age) / Mathf.Max(1f, Mathf.Min(b.life * 0.5f, 6f)));
                float flick = 0.88f + 0.12f * Mathf.PerlinNoise(G.Time * 7f, b.seed * 9f);
                float w = b.size * 1.55f * grow * (0.6f + 0.4f * left), len = w * (b.smoky ? 3.5f : 3.0f) * (0.75f + 0.35f * Mathf.PerlinNoise(G.Time * 0.7f, b.seed * 21f));
                float op = Mathf.Clamp01(0.96f * Mathf.Sqrt(left)) * Mathf.Clamp01((6500f - camDist) / 1500f);
                Fx.I.Burning(wp - wn * (b.size * 0.10f), ax, w, len, G.Time * b.rate + b.seed * 7f, b.seed, b.heat * flick * (0.35f + 0.65f * left), op, b.smoky);
                // its light on the plating round its foot
                Fx.I.Sprite(Fx.Glow, wp + wn * (b.size * 0.45f), b.size * 1.9f, new Color32(255, 128, 48, 255), 0.42f * flick * left * grow * (b.smoky ? 0.6f : 1f));
                // embers
                if (camDist < 1800f)
                {
                    b.ember -= dt;
                    if (b.ember <= 0f)
                    {
                        b.ember = rng.Range(0.05f, 0.30f) * (b.smoky ? 1.8f : 1f);
                        Vector3 an = ax.normalized;
                        Fx.I.Emit(Fx.Glow, wp + an * (len * rng.Range(0.05f, 0.35f)) + rng.OnSphere() * (w * 0.2f), s.vel + an * rng.Range(9f, 30f) + rng.OnSphere() * 6f, Mathf.Clamp(b.size * 0.03f, 0.14f, 0.7f) * rng.Range(0.6f, 1.4f), rng.Range(0.8f, 2.2f), new Color32(255, 140, 56, 255), 3.6f, 0f, 0.4f);
                        if (rng.Chance(0.05f)) for (int q = 0; q < 6; q++) Fx.I.Emit(Fx.Spark, wp, s.vel + (wn + rng.OnSphere() * 0.7f).normalized * rng.Range(20f, 80f), Mathf.Clamp(b.size * 0.018f, 0.10f, 0.4f), rng.Range(0.3f, 0.9f), new Color32(255, 200, 130, 255), 4.5f, 0f, 1.0f, 0f, 0.05f);
                    }
                }
            }
        }

        /// <summary>
        /// An unshielded hit on a capital ship: finds where it really meets the plating, leaves a scar there (breach, soot, glow that cools)
        /// and returns that point so the blast sits on the hull instead of on the hit sphere. normal: in = rough, out = the plating's.
        /// </summary>
        public Vector3 HullHit(Ship s, Vector3 worldPos, ref Vector3 normal, float radius)
        {
            var v = s != null ? s.view as CapView : null;
            if (v == null || v.geo == null || v.split || v.bow == null || !s.alive || x2) return worldPos;
            Vector3 lp = v.bow.InverseTransformPoint(worldPos);
            Vector3 ln = normal.sqrMagnitude > 1e-4f ? v.bow.InverseTransformDirection(normal).normalized : Vector3.zero;
            // from outside the hit sphere straight in; failing that, toward the keel line
            Vector3 hn = ln; float dist = -1f; Vector3 o = lp;
            if (ln != Vector3.zero)
            {
                o = lp + ln * (v.maxR * 0.5f);
                dist = v.geo.Ray(o, -ln, v.maxR * 2.2f, out hn);
            }
            if (dist < 0f)
            {
                float half = v.lay.length * 0.42f;
                Vector3 axis = new Vector3(0f, 0f, Mathf.Clamp(lp.z, -half, half));
                Vector3 dir = lp - axis;
                float dl = dir.magnitude;
                if (dl < 1e-3f) return worldPos;
                dir /= dl;
                o = axis + dir * (v.maxR * 2.4f);
                dist = v.geo.Ray(o, -dir, v.maxR * 2.4f, out hn);
                if (dist < 0f) return worldPos;
                lp = o - dir * dist;
            }
            else lp = o - ln * dist;
            normal = v.bow.TransformDirection(hn);
            Vector3 wp = v.bow.TransformPoint(lp);
            if (radius <= 0f) return wp;
            if (radius > 4f)
            {
                // a large breach lies on the ship's side, not on whatever small thing was struck: it faces as the plating round it does
                Vector3 a = Vector3.Cross(hn, Mathf.Abs(hn.y) < 0.9f ? Vector3.up : Vector3.forward).normalized, b = Vector3.Cross(hn, a), sum = hn;
                for (int i = 0; i < 4; i++)
                {
                    Vector3 from = lp + hn * radius + (i < 2 ? a : b) * ((i & 1) == 0 ? 0.55f : -0.55f) * radius, n2;
                    float d2 = v.geo.Ray(from, -hn, radius * 2f, out n2);
                    if (d2 >= 0f && Vector3.Dot(n2, hn) > 0.2f) sum += n2;
                }
                hn = sum.normalized;
            }
            radius = Mathf.Min(radius, v.maxR * 0.34f);

            // merge with a scar already there, else take a free slot, else evict the smallest one
            int slot = -1; float smallest = float.MaxValue; int smallestI = 0;
            for (int i = 0; i < 8; i++)
            {
                float r = v.scar[i].w;
                if (r <= 0f) { if (slot < 0) slot = i; continue; }
                Vector3 c = new Vector3(v.scar[i].x, v.scar[i].y, v.scar[i].z);
                if ((c - lp).sqrMagnitude < (r + radius) * (r + radius) * 0.30f)
                {
                    float nr = Mathf.Min(Mathf.Sqrt(r * r + radius * radius * 0.55f), v.maxR * 0.55f);
                    Vector3 nc = Vector3.Lerp(c, lp, radius / (r + radius) * 0.5f);
                    v.scar[i] = new Vector4(nc.x, nc.y, nc.z, nr);
                    v.scarH[i].x = Mathf.Max(v.scarH[i].x, Mathf.Clamp01(radius / r + 0.2f));
                    if (radius > r) SetFace(v, i, hn);
                    v.scarLive = v.scarDirty = true;
                    return wp;
                }
                if (r < smallest) { smallest = r; smallestI = i; }
            }
            if (slot < 0)
            {
                if (smallest > radius * 1.25f) return wp;           // only big wounds left: a small one does not replace them
                slot = smallestI;
            }
            v.scar[slot] = new Vector4(lp.x, lp.y, lp.z, radius);
            if (radius >= 5f && !x8)
            {
                // the fire of the wound that was here before goes with it
                for (int i = 0; i < v.fires.Count; i++) if (v.fires[i].slot == slot && v.fires[i].life - v.fires[i].age > 1.5f) v.fires[i].life = v.fires[i].age + 1.5f;
                Ignite(v, wp, normal, radius * rng.Range(0.55f, 0.75f), rng.Range(7f, 12f) + radius * 0.5f, rng.Chance(0.4f), slot);
            }
            v.scarH[slot] = new Vector4(1f, rng.Range(1f, 90f), 0f, 0f);
            SetFace(v, slot, hn);
            v.scarLive = v.scarDirty = true;
            return wp;
        }

        /// <summary>The rigging of a ship (and all small fittings): a shell that strikes beside it takes it away. Hull.shader (StarStand) knows such parts by their rendering layer.</summary>
        static void Fitting(CapView v, ModelInst m, bool all)
        {
            for (int i = 0; i < m.renderers.Count; i++)
            {
                if (m.tags[i] == 4) m.renderers[i].sharedMaterial = v.wireMat;
                if (all || m.tags[i] == 4) m.renderers[i].renderingLayerMask |= 0x100u;
            }
            v.scarDirty = true;
        }

        /// <summary>Which way the plating faced where it was hit, folded into two numbers for Hull.shader (StarOct).</summary>
        static void SetFace(CapView v, int slot, Vector3 n)
        {
            v.scarN[slot] = n;
            float k = 1f / (Mathf.Abs(n.x) + Mathf.Abs(n.y) + Mathf.Abs(n.z) + 1e-9f), x = n.x * k, y = n.y * k;
            if (n.z < 0f) { float ox = x; x = (1f - Mathf.Abs(y)) * (ox >= 0f ? 1f : -1f); y = (1f - Mathf.Abs(ox)) * (y >= 0f ? 1f : -1f); }
            v.scarH[slot].z = x; v.scarH[slot].w = y;
        }

        /// <summary>The k-th wound of a ship (counting round), in world space.</summary>
        public static bool Wound(Ship s, int k, out Vector3 pos, out Vector3 normal, out float radius)
        {
            pos = normal = Vector3.zero; radius = 0f;
            var v = s.view as CapView; if (v == null || v.bow == null) return false;
            int n = 0; for (int i = 0; i < 8; i++) if (v.scar[i].w > 0f) n++;
            if (n == 0) return false;
            k %= n;
            for (int i = 0; i < 8; i++)
            {
                if (v.scar[i].w <= 0f || k-- > 0) continue;
                pos = v.bow.TransformPoint(v.scar[i]); normal = v.bow.TransformDirection(v.scarN[i]); radius = v.scar[i].w;
                return true;
            }
            return false;
        }

        void TickScars(CapView v, float dt, float camDist)
        {
            if (!v.scarLive && !v.scarDirty) return;
            var s = v.ship;
            bool any = false;
            for (int i = 0; i < 8; i++)
            {
                if (v.scar[i].w <= 0f || v.scarH[i].x <= 0f) continue;
                float r = v.scar[i].w;
                v.scarH[i].x = Mathf.Max(0f, v.scarH[i].x - dt / (5f + r * 0.45f));
                any = true;
            }
            for (int i = 0; i < 8; i++)
            {
                v.glowMat.SetVector(idScar[i], v.scar[i]); v.wireMat.SetVector(idScar[i], v.scar[i]); v.wireMat.SetVector(idScarH[i], v.scarH[i]);
                v.hullMat.SetVector(idScar[i], v.scar[i]); v.hullMat.SetVector(idScarH[i], v.scarH[i]);
                v.darkMat.SetVector(idScar[i], v.scar[i]); v.darkMat.SetVector(idScarH[i], v.scarH[i]);
                if (v.hullMat2 != null)
                {
                    v.hullMat2.SetVector(idScar[i], v.scar[i]); v.hullMat2.SetVector(idScarH[i], v.scarH[i]);
                    v.darkMat2.SetVector(idScar[i], v.scar[i]); v.darkMat2.SetVector(idScarH[i], v.scarH[i]);
                }
            }
            v.scarDirty = false;
            v.scarLive = any;
        }

        public void ShieldHit(Ship s, Vector3 worldPos, float strength)
        {
            var v = s.view as CapView;
            if (v == null || v.shield == null) return;
            Vector3 d = v.shield.InverseTransformPoint(worldPos).normalized;
            if (v.breakT >= 0f) return;                                    // (nothing left to strike)
            v.hits[v.hitNext] = new Vector4(d.x, d.y, d.z, strength >= 1f ? 0f : 0.25f);
            v.hitNext = (v.hitNext + 1) % 8;
            v.hitsLive = true;
            v.idle = Mathf.Max(v.idle, 0.02f * strength);
        }

        void TickCap(CapView v, float dt)
        {
            var s = v.ship;
            int team = (int)s.team;
            Color tc = Mats.TeamGlow[team];
            float L = v.lay.length;
            v.root.SetPositionAndRotation(s.pos, s.rot);
            if (s.alive && s.turrets != null)
            {
                // a broadside leans her away from her guns, and she swings back (seen from outside only: the bridge does not move against its own ship)
                float lean = 0f;
                for (int i = 0; i < s.turrets.Length; i++)
                {
                    Turret t = s.turrets[i]; float since = G.Time - t.lastFireTime;
                    if (t.kind == HpKind.MainGun && since >= 0f && since < 4f) lean += Vector3.Dot(t.aimDir, s.Right) * (Vector3.Dot(s.rot * t.localUp, s.Up) >= 0f ? 1f : -1f) * Mathf.Exp(-since * 1.1f) * Mathf.Sin(since * 3.1f);
                }
                lean *= Mathf.Clamp01((Vector3.Distance(Gfx.CamT.position, s.pos) - 170f) / 120f);
                if (Mathf.Abs(lean) > 0.004f) v.root.rotation = s.rot * Quaternion.Euler(0f, 0f, Mathf.Clamp(lean * 0.62f, -1.8f, 1.8f));
            }
            // warp-in: the hull is stretched out behind it and snaps to length
            float sp = Mathf.Clamp01(s.spawn01);
            if (sp < 1f || v.lastSpawn < 1f)
            {
                float k = 1f - sp;
                v.root.localScale = new Vector3(1f, 1f, 1f + k * k * k * 14f);
                const float swell = 1f - 0.9f / Battle.WarpTime;                    // the sound draws in for 0.9 s: its blow falls as she stops
                if (v.lastSpawn < swell && sp >= swell) G.Audio?.SfxAt(Snd.WarpIn, s.pos, 1f, 1f);
                if (v.lastSpawn < 1f && sp >= 1f)
                {
                    Fx.I.Emit(Fx.Flare, s.pos, Vector3.zero, L * 0.62f, 0.40f, new Color32(210, 230, 255, 255), 3f);
                    Fx.I.Emit(Fx.Spark, s.pos - s.Forward * L * 0.6f, s.Forward * L * 3.2f, L * 0.05f, 0.55f, new Color32(214, 232, 255, 255), 3.4f, 0f, 3f, 0f, 1.1f);
                    Fx.I.Shock(s.pos + s.Forward * L * 0.3f, s.Forward, Vector3.zero, L * 0.10f, L * 0.75f, 1.0f, new Color(tc.r, tc.g, tc.b, 1f), 2.2f);
                }
                v.lastSpawn = sp;
            }
            Vector3 camPos = Gfx.CamT.position;
            float camDist = Vector3.Distance(camPos, s.pos), eyeDist = camDist;
            bool filmed = KillCam.I != null && KillCam.I.Subject == s;          // the telescope is on her as well
            if (filmed) eyeDist = Mathf.Min(eyeDist, KillCam.I.Distance);

            // boats, chains, vents, railings and the rest only while they are big enough to see
            bool near = !v.split && (filmed || camDist * Mathf.Tan(Gfx.Cam.fieldOfView * 0.5f * Mathf.Deg2Rad) < (v.detOn ? 0.92f : 0.80f) * L + 90f);
            if (near != v.detOn)
            {
                v.detOn = near;
                if (near && v.det == null)
                {
                    v.det = ModelLib.Spawn(Layouts.Model(s.team, s.cls) + "_D", v.bow, new MatSet(v.hullMat, v.darkMat, v.glowMat, Mats.Glass[team]));
                    for (int i = 0; i < v.det.renderers.Count; i++) if (v.det.tags[i] != 0) v.det.renderers[i].shadowCastingMode = ShadowCastingMode.Off;
                    Fitting(v, v.det, true);
                }
                if (v.det != null) v.det.go.SetActive(near);
                for (int i = 0; i < v.turrets.Count; i++)
                {
                    var tv = v.turrets[i];
                    if (v.split && (filmed || eyeDist < 1600f)) break;                         // (breaking up close by: the gun houses keep their full shape)
                    if (tv.mf != null) for (int q = 0; q < tv.mf.Length; q++) tv.mf[q].sharedMesh = near ? tv.hi[q] : tv.lo[q];
                }
            }

            // damage look
            float dmg = s.maxHull > 0f ? 1f - Mathf.Clamp01(s.hull / s.maxHull) : 0f;
            if (!s.alive) dmg = 1f;
            if (Mathf.Abs(dmg - v.shownDamage) > 0.01f)
            {
                v.shownDamage = dmg;
                float dv = Mathf.Pow(dmg, 1.25f) * 0.92f;
                v.hullMat.SetFloat(idDamage, dv); v.darkMat.SetFloat(idDamage, dv);
                if (v.hullMat2 != null) { v.hullMat2.SetFloat(idDamage, dv); v.darkMat2.SetFloat(idDamage, dv); }
                if (v.gunMat != null) { v.gunMat.SetFloat(idDamage, dv * 0.85f); v.gunDark.SetFloat(idDamage, dv * 0.7f); }
            }

            // turrets
            Quaternion inv = Quaternion.Inverse(s.rot);
            bool hasT = s.turrets != null;
            for (int i = 0; i < v.turrets.Count; i++)
            {
                var tv = v.turrets[i];
                if (tv.inst == null) continue;
                Turret t = hasT && tv.index < s.turrets.Length ? s.turrets[tv.index] : null;
                if (t == null) continue;
                if (!t.alive)
                {
                    if (!tv.dead)
                    {
                        tv.dead = true;
                        for (int r = 0; r < tv.inst.renderers.Count; r++) tv.inst.renderers[r].sharedMaterial = Mats.Wreck;
                        if (tv.guns != null) tv.guns.localRotation = Quaternion.Euler(rng.Range(2f, 9f), rng.Range(-8f, 8f), 0f);
                    }
                    if (s.alive && tv.burn <= 0f) { tv.burn = 1f; Ignite(v, tv.inst.root.position + s.rot * tv.hp.up * (1.6f * tv.scale), s.rot * tv.hp.up, 4.6f * tv.scale, rng.Range(25f, 60f), rng.Chance(0.4f)); }
                    continue;
                }
                if (s.alive)
                {
                    Vector3 aim = inv * t.aimDir;
                    Vector3 up = tv.hp.up;
                    float el = Vector3.Dot(aim, up);
                    Vector3 flat = aim - up * el;
                    if (flat.sqrMagnitude < 1e-4f) flat = tv.hp.fwd;
                    tv.inst.root.localRotation = Quaternion.LookRotation(flat, up);
                    if (tv.guns != null)
                    {
                        float deg = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(el, -1f, 1f)) * Mathf.Rad2Deg, -6f, 82f);
                        tv.guns.localRotation = Quaternion.Euler(-deg, 0f, 0f);
                        float since = G.Time - t.lastFireTime;
                        float kick = since >= 0f && since < 2.2f ? Mathf.Exp(-since * 2.9f) * (1f - Mathf.Exp(-since * 45f)) : 0f;
                        tv.guns.localPosition = tv.gunRest + Quaternion.Euler(-deg, 0f, 0f) * new Vector3(0, 0, -kick * (t.kind == HpKind.MainGun ? 4.3f : 0.9f));
                    }
                    if (t.charge01 > 0.02f && t.kind == HpKind.MainGun && tv.guns != null && !s.powder)
                    {
                        Vector3 muzzle = tv.guns.position + s.rot * (Quaternion.LookRotation(flat, up) * Vector3.forward) * 0f + t.aimDir * (20f * tv.scale);
                        float c = t.charge01;
                        int nb; float gap, mz; Bores(tv.model, out nb, out gap, out mz);
                        for (int b = 0; b < nb; b++)
                        {
                            Vector3 mouth = tv.guns.TransformPoint(new Vector3((b - (nb - 1) * 0.5f) * gap, 0f, mz));
                            Fx.I.Sprite(Fx.Flare, mouth + t.aimDir * (0.6f * tv.scale), Mathf.Max((1.8f + 3.4f * c) * tv.scale, camDist * 0.0022f), new Color(tc.r, tc.g, tc.b, 1f), 0.8f + 2.2f * c * c, 0.4f);
                        }
                        // energy gathering at the muzzles before the salvo
                        if (camDist < 4200f && rng.Chance(Mathf.Min(1f, dt * (10f + 46f * c))))
                        {
                            Vector3 off = rng.OnSphere() * (rng.Range(11f, 19f) * tv.scale);
                            Fx.I.Emit(Fx.Spark, muzzle + off, s.vel - off * 4.2f, 0.35f * tv.scale, 0.21f, new Color(Mathf.Lerp(tc.r, 1f, 0.4f), Mathf.Lerp(tc.g, 1f, 0.4f), Mathf.Lerp(tc.b, 1f, 0.4f), 1f), 3.2f, 0f, 0f, 0f, 0.05f);
                        }
                    }
                }
            }

            // engines
            float thr = s.alive ? Mathf.Clamp01(s.throttle01) : 0f;
            bool lame = false;
            for (int i = 0; s.subs != null && i < s.subs.Length; i++) if (s.subs[i].kind == SubKind.Engine && !s.subs[i].alive) lame = true;
            v.engineK = M.Damp(v.engineK, lame ? (Mathf.PerlinNoise(G.Time * 2.3f, s.id) > 0.62f ? 0.35f : 0.04f) : 1f, lame ? 9f : 2f, dt);
            if (s.alive) v.glowMat.SetFloat(idPower, (0.55f + 0.45f * thr) * (lame ? 0.35f + 0.65f * v.engineK : 1f) * (dmg > 0.7f && Mathf.PerlinNoise(G.Time * 9f, s.id + 3f) > 0.6f ? 0.45f : 1f));
            {
                float k = s.alive || !v.split ? (0.6f + 1.9f * thr) * sp * v.engineK : 0f; Color c = Mats.TeamGlow[(int)s.team];       // (they burn until she breaks in two)
                if (Mathf.Abs(k - v.lampK) > 0.015f || (k == 0f) != (v.lampK == 0f))
                {
                    v.lampK = k; var e = new Vector4(c.r * k, c.g * k, c.b * k, k > 0f ? 1f : 0f);
                    v.hullMat.SetVector(idEngCol, e); v.darkMat.SetVector(idEngCol, e);
                    if (v.nameR != null) { v.nameB.SetVector(idEngCol, e); v.nameR.SetPropertyBlock(v.nameB); }
                }
            }
            for (int i = 0; i < v.flames.Count; i++)
            {
                var f = v.flames[i];
                float flick = 0.92f + 0.08f * Mathf.Sin(G.Time * 31f + i * 2.1f);
                float len = f.size * (2.2f + 7.6f * thr) * flick * sp * v.engineK;
                f.t.localScale = new Vector3(f.size * 0.92f * Mathf.Lerp(0.6f, 1f, v.engineK), f.size * 0.92f * Mathf.Lerp(0.6f, 1f, v.engineK), Mathf.Max(0.01f, len));
                Vector3 q = f.t.InverseTransformPoint(camPos);
                Material fm = q.x * q.x + q.y * q.y < 3.7f && q.z < 0.08f && q.z > -1.04f ? Mats.FlameIn[(int)s.team] : Mats.Flame[(int)s.team];
                if (f.r.sharedMaterial != fm) f.r.sharedMaterial = fm;
                if (s.alive)
                {
                    Vector3 wp = f.t.position;
                    float gs = f.size * (3.2f + 3.2f * thr) * sp;
                    Fx.I.Sprite(Fx.Flare, wp - s.Forward * f.size * 0.6f, Mathf.Max(gs * 0.8f, camDist * 0.004f), new Color(tc.r, tc.g, tc.b, 1f), (0.75f + 0.85f * thr) * v.engineK * Mathf.Lerp(0.34f, 1f, Mathf.InverseLerp(L * 0.8f, L * 5f, camDist)), 0.4f);      // (from near by one sees the flame itself)
                }
            }
            // hangar bays light up at each launch
            if (s.hangarGlow != null)
            {
                int hi = 0;
                for (int i = 0; i < v.lay.points.Length; i++)
                {
                    if (v.lay.points[i].kind != HpKind.Hangar) continue;
                    if (hi < s.hangarGlow.Length && hi < v.mouths.Count) v.mouths[hi].m.SetFloat(idGlow, s.hangarGlow[hi]);
                    if (hi < s.hangarGlow.Length && s.hangarGlow[hi] > 0.03f && !(LaunchBay.I != null && LaunchBay.I.On && s == G.W.flagship))
                        Fx.I.Sprite(Fx.Flare, s.ToWorld(v.lay.points[i].pos), Mathf.Max(L * 0.045f * (0.5f + s.hangarGlow[hi]), camDist * 0.006f), new Color(tc.r, tc.g, tc.b, 1f), Mathf.Lerp(0.35f, 1.5f, Mathf.InverseLerp(L * 0.8f, L * 5f, camDist)) * s.hangarGlow[hi], 0.4f);      // (from near by one sees the room light up)
                    hi++;
                }
            }

            if (x8 && !v.scarTest && sp >= 1f && s.alive)
            {
                // test (-x8): a spread of wounds of every size, to judge the scar shading without waiting for a battle
                v.scarTest = true;
                for (int k = 0; k < 7; k++)
                {
                    Vector3 dir = (s.Right * (k % 2 == 0 ? 1f : -1f) + s.Up * rng.Range(-0.1f, 0.9f) + s.Forward * rng.Range(-0.3f, 0.3f)).normalized;
                    Vector3 from = s.pos + s.Forward * (L * rng.Range(-0.36f, 0.36f)) + dir * v.maxR * 1.1f;
                    Vector3 n = dir;
                    HullHit(s, from, ref n, k < 2 ? 22f : k < 5 ? rng.Range(9f, 14f) : rng.Range(2f, 4f));
                }
            }
            TickScars(v, dt, eyeDist);
            TickSubs(v, dt, eyeDist);
            TickFires(v, dt, eyeDist);

            // shield ripples
            if (v.hitsLive)
            {
                bool any = false;
                for (int i = 0; i < 8; i++)
                {
                    if (v.hits[i].w < 0f) continue;
                    v.hits[i].w += dt;
                    if (v.hits[i].w > 1.6f) v.hits[i].w = -1f; else any = true;
                }
                v.idle = Mathf.Max(0f, v.idle - dt * 0.05f);
                // no shield, no light: beaten down it goes out at once; with its generator gone it comes apart for good
                v.shieldK = M.Damp(v.shieldK, s.shield > 0f || v.breakT >= 0f ? 1f : 0f, 9f, dt);
                if (v.breakT >= 0f)
                {
                    v.breakT += dt / 0.85f; any = v.breakT < 1.15f; v.idle = 0f;
                    if (!any) for (int i = 0; i < 8; i++) v.hits[i].w = -1f;
                    v.shieldMat.SetVector(idBreakDir, v.breakDir);
                }
                v.shieldMat.SetFloat(idBreak, v.breakT);
                v.shieldMat.SetVectorArray(idHits, v.hits);
                v.shieldMat.SetFloat("_Life", v.shieldK);
                v.shieldMat.SetFloat(idIdle, v.idle);
                Vector3 lc = v.shield.InverseTransformPoint(camPos);
                v.shieldMat.SetFloat(idCull, lc.sqrMagnitude < 1f ? 1f : 2f);
                v.hitsLive = any || v.idle > 0.001f;
                var sr = v.shield.GetComponent<MeshRenderer>();
                if (sr.enabled != v.hitsLive) sr.enabled = v.hitsLive;
            }

            if (s.alive)
            {
                // the worse she is hurt, the more of her is on fire
                int want = dmg < 0.30f ? 0 : Mathf.CeilToInt((dmg - 0.30f) / 0.70f * (v.lay.length > 500f ? 9f : v.lay.length > 330f ? 7f : 5f));
                if (v.hullFires < want) { v.smokeT -= dt; if (v.smokeT <= 0f) { v.smokeT = rng.Range(0.5f, 2.0f); v.hullFires++; IgniteHull(v); } }
                return;
            }

            // ── the death of a capital ship ──
            float dT = s.deadT;
            if (!v.dying)
            {
                v.dying = true;
                Fx.I.Explosion(s.pos + s.Up * L * 0.03f, L * 0.11f, s.team, true, s.vel);
                Fx.I.Debris(s.pos, s.vel, L * 0.25f, L * 0.012f, 20, 6f);
                G.Audio?.SfxAt(Snd.Breakup, s.pos, 1f, 1f);
                if (camDist < 4000f) Gfx.Shake(Mathf.Lerp(0.8f, 0.12f, camDist / 4000f));
                var sr = v.shield.GetComponent<MeshRenderer>(); sr.enabled = false; v.hitsLive = false;
                KillCam.I?.Show(s);
            }
            float heat = Mathf.Clamp01(dT / 3.2f);
            v.hullMat.SetFloat(idHeat, heat); v.darkMat.SetFloat(idHeat, heat * 0.6f);
            if (v.hullMat2 != null) { v.hullMat2.SetFloat(idHeat, heat); v.darkMat2.SetFloat(idHeat, heat * 0.6f); }
            if (v.gunMat != null) { v.gunMat.SetFloat(idHeat, heat * 0.6f); v.gunDark.SetFloat(idHeat, heat * 0.4f); v.gunDark.SetFloat(idDamage, Mathf.Lerp(0.65f, 1.05f, heat)); }
            float power = Mathf.Clamp01(1f - dT / 1.6f) * (0.5f + 0.5f * Mathf.Sin(G.Time * 43f) * Mathf.Sin(G.Time * 17f));
            v.glowMat.SetFloat(idPower, Mathf.Max(0f, power));
            if (v.glowMat2 != null) v.glowMat2.SetFloat(idPower, Mathf.Max(0f, power));
            for (int i = 0; i < v.mouths.Count; i++) { v.mouths[i].m.SetFloat("_Power", Mathf.Max(0f, power)); v.mouths[i].m.SetFloat(idFire, Mathf.Clamp01(dT / 1.4f)); }
            v.chainT -= dt;
            if (v.chainT <= 0f && !v.blasted)
            {
                // the fire runs along her from both ends toward the place where she will break, faster and faster; after that it bursts out here and there
                float u = Mathf.Clamp01(dT / 2.3f);
                Sphere hs;
                if (!v.split)
                {
                    v.chainT = Mathf.Lerp(0.30f, 0.08f, u) * rng.Range(0.7f, 1.3f);
                    float end = (v.chainN++ & 1) == 0 ? -L * 0.42f : L * 0.38f;
                    hs = Station(v, Mathf.Lerp(end, v.splitZ, Mathf.Pow(u, 0.85f)) + rng.Range(-0.05f, 0.05f) * L);
                }
                else { v.chainT = rng.Range(0.16f, 0.42f); hs = v.lay.hull[rng.Range(0, v.lay.hull.Length)]; }
                // out through the plating, upward or to a side
                Vector3 dir = new Vector3(rng.Range(-1f, 1f), rng.Range(-0.2f, 1.1f), rng.Range(-0.2f, 0.2f)).normalized;
                Vector3 lp = hs.c + dir * (hs.r * 0.78f);
                Transform grp = v.split && lp.z < v.splitZ ? v.stern : v.bow;
                Vector3 wp = grp.TransformPoint(lp);
                Fx.I.Explosion(wp, hs.r * rng.Range(0.26f, 0.55f), s.team, rng.Chance(0.6f), s.vel, grp.TransformDirection(dir));
                if (rng.Chance(0.4f)) Fx.I.Debris(wp, s.vel + grp.TransformDirection(dir) * (L * 0.05f), L * 0.10f, L * 0.008f, 3, 5f);
            }
            if (!v.split && dT >= 2.4f)
            {
                v.split = true;
                v.lampK = 0f; v.hullMat.SetVector(idEngCol, Vector4.zero); v.darkMat.SetVector(idEngCol, Vector4.zero);
                if (v.nameR != null) { v.nameB.SetVector(idEngCol, Vector4.zero); v.nameR.SetPropertyBlock(v.nameB); }
                v.stern = new GameObject("Stern").transform; v.stern.SetParent(v.root, false);
                v.hullMat2 = new Material(v.hullMat); v.darkMat2 = new Material(v.darkMat); v.glowMat2 = new Material(v.glowMat);
                foreach (var m in new[] { v.hullMat, v.darkMat }) { m.SetFloat(idClipZ, v.splitZ); m.SetFloat(idClipSign, 1f); m.SetFloat(idCull, 0f); m.EnableKeyword("STAR_SPLIT"); }
                foreach (var m in new[] { v.hullMat2, v.darkMat2 }) { m.SetFloat(idClipZ, v.splitZ); m.SetFloat(idClipSign, -1f); m.SetFloat(idCull, 0f); m.EnableKeyword("STAR_SPLIT"); }
                v.glowMat.SetFloat(idClipZ, v.splitZ); v.glowMat.SetFloat(idClipSign, 1f); v.glowMat2.SetFloat(idClipZ, v.splitZ); v.glowMat2.SetFloat(idClipSign, -1f);
                v.sternHull = ModelLib.Spawn(Layouts.Model(s.team, s.cls), v.stern, new MatSet(v.hullMat2, v.darkMat2, v.glowMat2, Mats.Glass[team]));
                for (int i = 0; i < v.mouths.Count; i++) if (v.mouths[i].z < v.splitZ) v.mouths[i].t.SetParent(v.stern, false);
                for (int i = 0; i < v.turrets.Count; i++)
                    if (v.turrets[i].inst != null && v.turrets[i].hp.pos.z < v.splitZ) v.turrets[i].inst.root.SetParent(v.stern, false);
                if (v.gen != null && v.gen.root.localPosition.z < v.splitZ) v.gen.root.SetParent(v.stern, false);
                if (v.name != null) v.name.SetParent(v.stern, false);
                for (int i = 0; i < v.hull.renderers.Count; i++) if (v.hull.tags[i] >= 3) { v.hull.renderers[i].enabled = false; v.sternHull.renderers[i].enabled = false; }      // the rigging is torn away, the panes are blown out
                for (int i = 0; i < v.fires.Count; i++) if (v.fires[i].at.z < v.splitZ) v.fires[i].stern = true;
                for (int i = 0; i < 3; i++) { Ignite(v, s.ToWorld(new Vector3(rng.Range(-0.4f, 0.4f) * v.maxR, rng.Range(-0.3f, 0.5f) * v.maxR, v.splitZ + 2f)), s.Forward * -1f, v.maxR * 0.5f, 1e9f, i == 2); Ignite(v, s.ToWorld(new Vector3(rng.Range(-0.4f, 0.4f) * v.maxR, rng.Range(-0.3f, 0.5f) * v.maxR, v.splitZ - 2f)), s.Forward, v.maxR * 0.5f, 1e9f, i == 2); }
                for (int i = 0; i < v.flames.Count; i++) v.flames[i].t.gameObject.SetActive(false);
                Vector3 c = s.ToWorld(new Vector3(0, 0, v.splitZ));
                Fx.I.Explosion(c, L * 0.2f, s.team, true, s.vel, ring: false);
                Fx.I.Shock(c, s.Forward + rng.OnSphere() * 0.35f, s.vel, L * 0.12f, L * 1.5f, 1.9f, new Color32(255, 206, 140, 255), 2.1f);           // it bursts out through the break, across the keel
                Fx.I.Debris(c, s.vel, L * 0.35f, L * 0.014f, 36, 7f);
                // the magazines: a column of fire out of her deck, a lesser one below, and the gun houses beside it thrown off
                Vector3 mast = (s.Up + rng.OnSphere() * 0.22f).normalized;
                Fx.I.Blast(c + s.Up * (v.maxR * 0.25f), s.vel + mast * (L * 0.018f), L * 0.31f, 3.7f, 0.95f, 0.03f, mast, 0.80f);
                Fx.I.Blast(c + s.Up * (v.maxR * 0.45f), s.vel + mast * (L * 0.040f), L * 0.20f, 3.1f, 1.0f, 0.26f, mast + rng.OnSphere() * 0.3f, 0.80f);
                Fx.I.Blast(c - s.Up * (v.maxR * 0.20f), s.vel - mast * (L * 0.014f), L * 0.20f, 2.9f, 0.9f, 0.10f, -mast, 0.75f);
                Fx.I.Light(c + s.Up * (v.maxR * 0.4f), new Color(1f, 0.56f, 0.24f), 520000f, L * 1.3f, 2.6f);           // it lights both her halves for a while
                for (int i = 0; i < 7; i++) Fx.I.Streamer(c + mast * (v.maxR * 0.5f), s.vel + (mast + rng.OnSphere() * 0.55f).normalized * (L * rng.Range(0.13f, 0.30f)), L * rng.Range(0.006f, 0.012f), rng.Range(2.0f, 3.8f));
                Throw(v, L);
                Fx.I.Flash(new Color(1f, 0.9f, 0.75f), Mathf.Lerp(0.20f, 0.03f, Mathf.Clamp01(camDist / 5000f)), 0.4f);
                if (camDist < 6000f) Gfx.Shake(Mathf.Lerp(1f, 0.2f, camDist / 6000f));
            }
            if (v.split)
            {
                float t = dT - 2.4f;
                Vector3 pivot = new Vector3(0, 0, v.splitZ);
                Quaternion ra = Quaternion.Euler(v.spinA * t), rb = Quaternion.Euler(v.spinB * t);
                v.bow.localRotation = ra; v.bow.localPosition = pivot - ra * pivot + new Vector3(v.spinA.z * 0.4f, -3f, 9f) * t * (L / 650f);
                v.stern.localRotation = rb; v.stern.localPosition = pivot - rb * pivot + new Vector3(v.spinB.z * 0.4f, 2f, -7f) * t * (L / 650f);
                if (dT >= 5.40f) BurnAway(v, dT - 5.40f, L, camDist);
            }
        }

        static Sphere Station(CapView v, float z)
        {
            var h = v.lay.hull; int best = 0;
            for (int i = 1; i < h.Length; i++) if (Mathf.Abs(h[i].c.z - z) < Mathf.Abs(h[best].c.z - z)) best = i;
            Sphere s = h[best]; s.c.z = Mathf.Lerp(s.c.z, z, 0.5f);
            return s;
        }

        /// <summary>The gun houses nearest the break are blown off her and tumble away.</summary>
        void Throw(CapView v, float L)
        {
            var s = v.ship;
            for (int n = 0; n < 2; n++)
            {
                TurretView best = null; float bd = L * 0.22f;
                for (int i = 0; i < v.turrets.Count; i++)
                {
                    var tv = v.turrets[i];
                    if (tv.inst == null || tv.gone || tv.hp.kind != HpKind.MainGun) continue;
                    float d = Mathf.Abs(tv.hp.pos.z - v.splitZ);
                    if (d < bd) { bd = d; best = tv; }
                }
                if (best == null) return;
                best.gone = true;
                Transform t = best.inst.root; Vector3 up = s.rot * best.hp.up;
                t.SetParent(null, true);
                // (she is cleared away while they still fly: they keep a skin of their own)
                Material own = null, ownDark = null;
                foreach (var r in t.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (v.gunMat != null && r.sharedMaterial == v.gunMat) { if (own == null) own = new Material(v.gunMat); r.sharedMaterial = own; }
                    else if (v.gunDark != null && r.sharedMaterial == v.gunDark) { if (ownDark == null) ownDark = new Material(v.gunDark); r.sharedMaterial = ownDark; }
                }
                strays.Add(new Stray { paint = own, dark = ownDark, t = t, pos = t.position, rot = t.rotation, drift = s.vel, vel = up * (L * rng.Range(0.060f, 0.095f)) + rng.OnSphere() * (L * 0.024f), axis = rng.OnSphere(), spin = rng.Range(36f, 88f), size = 5.2f * best.scale, life = rng.Range(9f, 12f) });
                Fx.I.Explosion(t.position, 11f * best.scale, s.team, false, s.vel, up);
            }
        }

        void TickStrays(float dt)
        {
            bool clear = G.W.ships.Count == 0;
            for (int i = strays.Count - 1; i >= 0; i--)
            {
                var q = strays[i];
                q.age += dt;
                if (clear || q.age >= q.life || q.t == null)
                {
                    if (!clear && q.t != null) Fx.I.Explosion(q.pos, q.size * 1.6f, Team.Red, false, q.drift);
                    if (q.t != null) Object.Destroy(q.t.gameObject);
                    if (q.paint != null) Object.Destroy(q.paint);
                    if (q.dark != null) Object.Destroy(q.dark);
                    strays.RemoveAt(i); continue;
                }
                q.pos += (q.vel + q.drift) * dt;
                q.rot = Quaternion.AngleAxis(q.spin * dt, q.axis) * q.rot;
                q.t.SetPositionAndRotation(q.pos, q.rot);
                // it burns for a while and leaves its smoke hanging
                q.run += q.vel.magnitude * dt;
                float k = 1f - q.age / 4.5f, gap = q.size * 0.75f;
                while (q.run > gap)
                {
                    q.run -= gap;
                    if (k <= 0f) continue;
                    Vector3 at = q.pos - q.vel.normalized * q.run + rng.OnSphere() * (q.size * 0.3f);
                    Fx.I.Blast(at, q.drift + rng.OnSphere() * (q.size * 0.3f), q.size * rng.Range(2.0f, 2.8f), rng.Range(1.0f, 1.7f) + q.size * 0.08f, 0.42f + 0.46f * k, 0f, default(Vector3), 0.35f + 0.5f * k, 0.03f);
                }
            }
        }

        /// <summary>The end of her: the blast at the break, then the fire runs out along both halves, bursting from them as it goes, and leaves nothing.</summary>
        void BurnAway(CapView v, float t, float L, float camDist)
        {
            var s = v.ship;
            float fore = L * 0.5f - v.splitZ, aft = L * 0.5f + v.splitZ;
            if (!v.blasted)
            {
                v.blasted = true;
                if (Gfx.Film) Fx.I.SlowMo(0.45f, 1.7f);
                Vector3 c = (v.bow.TransformPoint(new Vector3(0f, 0f, v.splitZ)) + v.stern.TransformPoint(new Vector3(0f, 0f, v.splitZ))) * 0.5f;
                Fx.I.Explosion(c, L * 0.25f, s.team, true, s.vel, ring: false);
                Fx.I.Shock(c, s.Forward + rng.OnSphere() * 0.6f, s.vel, L * 0.2f, L * 2.4f, 2.6f, new Color32(255, 212, 150, 255), 2.3f);
                Fx.I.Debris(c, s.vel, L * 0.5f, L * 0.016f, 48, 9f);
                Fx.I.Flash(new Color(1f, 0.92f, 0.8f), Mathf.Lerp(0.18f, 0.03f, Mathf.Clamp01(camDist / 5000f)), 0.5f);
                if (camDist < 8000f) Gfx.Shake(Mathf.Lerp(1f, 0.25f, camDist / 8000f));
            }
            float burn = M.Ease((t - 0.10f) / 1.30f);
            v.burn = burn;
            var b = new Vector4(burn, 1f / Mathf.Max(fore, aft), 0f, 0f);
            v.hullMat.SetVector(idBurn, b); v.darkMat.SetVector(idBurn, b); v.hullMat2.SetVector(idBurn, b); v.darkMat2.SetVector(idBurn, b);
            if (burn > 0.02f && !v.dark)
            {
                // lamps, panes and mouths go first
                v.dark = true;
                Dark(v.hull); Dark(v.sternHull);
                for (int i = 0; i < v.mouths.Count; i++) v.mouths[i].t.gameObject.SetActive(false);
                if (v.gen != null) v.gen.go.SetActive(false);
                if (v.name != null) v.name.gameObject.SetActive(false);
            }
            for (int i = 0; i < v.turrets.Count; i++)
            {
                var tv = v.turrets[i];
                if (tv.inst == null || tv.gone) continue;
                if (burn * 1.20f > Mathf.Abs(tv.hp.pos.z - v.splitZ) * b.y * 0.62f + 0.24f) { tv.gone = true; tv.inst.go.SetActive(false); }
            }
            for (int i = 0; i < v.fires.Count; i++)
                if (burn * 1.20f > Mathf.Abs(v.fires[i].at.z - v.splitZ) * b.y * 0.62f + 0.30f && v.fires[i].life - v.fires[i].age > 0.8f) v.fires[i].life = v.fires[i].age + 0.8f;
            int pairs = camDist > 3500f && !Gfx.Film ? 2 : 3;
            while (v.lastN < pairs && burn >= (v.lastN + 0.35f) / pairs)
            {
                float f = (v.lastN + 1f) / (pairs + 0.35f); v.lastN++;
                float size = L * Mathf.Lerp(0.135f, 0.080f, f);
                Vector3 a = v.bow.TransformPoint(new Vector3(0f, v.maxR * rng.Range(-0.1f, 0.3f), v.splitZ + fore * f)), z = v.stern.TransformPoint(new Vector3(0f, v.maxR * rng.Range(-0.1f, 0.3f), v.splitZ - aft * f));
                Fx.I.Explosion(a, size * rng.Range(0.9f, 1.1f), s.team, false, s.vel + v.bow.forward * (L * 0.012f)); Fx.I.Explosion(z, size * rng.Range(0.9f, 1.1f), s.team, false, s.vel - v.stern.forward * (L * 0.012f));
                Fx.I.Debris(a, s.vel, L * 0.22f, L * 0.011f, 10, 7f); Fx.I.Debris(z, s.vel, L * 0.22f, L * 0.011f, 10, 7f);
            }
        }

        static void Dark(ModelInst m)
        {
            if (m == null) return;
            for (int i = 0; i < m.renderers.Count; i++) if (m.tags[i] >= 2) m.renderers[i].enabled = false;
        }

        void EndCap(CapView v, bool blast)
        {
            var s = v.ship;
            if (blast && !v.blasted)
            {
                float L = v.lay.length;
                Fx.I.Explosion(s.pos, L * 0.30f, s.team, true, s.vel, ring: false);
                Fx.I.Shock(s.pos, s.Forward + rng.OnSphere() * 0.6f, s.vel, L * 0.2f, L * 2.4f, 2.6f, new Color32(255, 212, 150, 255), 2.3f);
                Fx.I.Debris(s.pos, s.vel, L * 0.5f, L * 0.016f, 60, 9f);
                if (v.split)
                {
                    Fx.I.Explosion(v.bow.TransformPoint(new Vector3(0, 0, L * 0.25f)), L * 0.16f, s.team, false, s.vel);
                    Fx.I.Explosion(v.stern.TransformPoint(new Vector3(0, 0, -L * 0.25f)), L * 0.16f, s.team, false, s.vel);
                }
                float camDist = Vector3.Distance(Gfx.CamT.position, s.pos);
                Fx.I.Flash(new Color(1f, 0.92f, 0.8f), Mathf.Lerp(0.18f, 0.03f, Mathf.Clamp01(camDist / 5000f)), 0.5f);
                if (camDist < 8000f) Gfx.Shake(Mathf.Lerp(1f, 0.25f, camDist / 8000f));
            }
            for (int i = 0; i < v.mouths.Count; i++) { if (v.mouths[i].t != null) Object.Destroy(v.mouths[i].t.GetComponent<MeshFilter>().sharedMesh); Object.Destroy(v.mouths[i].m); }
            Object.Destroy(v.root.gameObject);
            foreach (var m in new[] { v.hullMat, v.darkMat, v.glowMat, v.shieldMat, v.hullMat2, v.darkMat2, v.glowMat2, v.genGlow, v.gunMat, v.gunDark, v.wireMat }) if (m != null) Object.Destroy(m);
            v.finished = true;
        }

        // ───────────────────────── small craft ─────────────────────────
        CraftView MakeCraft(Ship s)
        {
            int team = (int)s.team;
            var lay = Layouts.Get(s.team, s.cls);
            var v = new CraftView { ship = s };
            // two models under one root: the full one, and a light copy for anything more than a few hundred metres off
            string model = Layouts.Model(s.team, s.cls);
            v.inst = new ModelInst { go = new GameObject(model) }; v.inst.root = v.inst.go.transform;
            var set = MatSet.Craft(model, team);
            var hi = ModelLib.Spawn(model, v.inst.root, set); v.hi = hi.root; { Transform lt = hi.Part("Lights"); if (s.isPlayer && lt != null) v.lamps = lt.GetComponent<MeshRenderer>(); }
            if (set.hull.GetVector(idEngCol).w == 0f) { Color c = Mats.TeamGlow[team]; EngineLamps(lay, set.hull, null, Vector3.zero, 1f); set.hull.SetVector(idEngCol, new Vector4(c.r, c.g, c.b, 1f) * 1.7f); }
            v.low = ModelLib.Spawn(model + "_L", v.inst.root, MatSet.CraftFar(model, team)); v.low.go.SetActive(false);
            int n = 0;
            for (int i = 0; i < lay.points.Length; i++) if (lay.points[i].kind == HpKind.Engine) n++;
            v.engines = new Hardpoint[n]; v.trails = new TrailRenderer[n]; v.flames = new Transform[n];
            n = 0;
            for (int i = 0; i < lay.points.Length; i++)
            {
                if (lay.points[i].kind != HpKind.Engine) continue;
                var hp = lay.points[i];
                v.engines[n] = hp;
                // exhaust plume, on the full model only
                var fg = new GameObject("Flame");
                fg.transform.SetParent(v.hi, false); fg.transform.localPosition = hp.pos + new Vector3(0f, 0f, hp.size * 0.25f);
                fg.AddComponent<MeshFilter>().sharedMesh = Mats.Jet;
                var fr = fg.AddComponent<MeshRenderer>();
                fr.sharedMaterial = Mats.Flame[team]; fr.shadowCastingMode = ShadowCastingMode.Off; fr.receiveShadows = false;
                v.flames[n] = fg.transform;
                var g = new GameObject("Trail");
                g.transform.SetParent(v.inst.root, false);
                g.transform.localPosition = hp.pos;
                var tr = g.AddComponent<TrailRenderer>();
                tr.sharedMaterial = Mats.Trail[team];
                tr.time = 0.30f; tr.startWidth = hp.size * 1.5f; tr.endWidth = hp.size * 0.2f; tr.minVertexDistance = s.isPlayer ? 0.25f : 1.2f;
                tr.shadowCastingMode = ShadowCastingMode.Off; tr.receiveShadows = false; tr.textureMode = LineTextureMode.Stretch; tr.alignment = LineAlignment.View;
                tr.numCapVertices = 0; tr.emitting = false;
                v.trails[n++] = tr;
            }
            // threads of light off the wing tips in a hard turn: they draw the path one can follow with the eye
            v.tips = new TrailRenderer[2]; v.was = s.rot;
            for (int i = 0; i < 2; i++)
            {
                Vector3 at = Tip(model); if (i == 1) at.x = -at.x;
                var g = new GameObject("Tip");
                g.transform.SetParent(v.inst.root, false); g.transform.localPosition = at;
                var tr = g.AddComponent<TrailRenderer>();
                tr.sharedMaterial = Mats.TipTrail; tr.time = 0.26f; tr.startWidth = 0.09f; tr.endWidth = 0.02f; tr.minVertexDistance = 0.8f;
                tr.shadowCastingMode = ShadowCastingMode.Off; tr.receiveShadows = false; tr.textureMode = LineTextureMode.Stretch; tr.alignment = LineAlignment.View; tr.numCapVertices = 0; tr.emitting = false;
                v.tips[i] = tr;
            }
            v.inst.go.SetActive(false);
            return v;
        }

        /// <summary>The starboard wing tip of a craft (Tools/blender/craft_shapes.py).</summary>
        static Vector3 Tip(string model)
        {
            switch (model)
            {
                case "B_Interceptor": return new Vector3(6.28f, 0.24f, -4.9f);
                case "B_Bomber": return new Vector3(10.95f, 1.0f, 1.2f);
                case "R_Fighter": return new Vector3(7.05f, 0.0f, 1.1f);
                case "R_Interceptor": return new Vector3(7.55f, 0.26f, -4.4f);
                case "R_Bomber": return new Vector3(10.58f, 0.76f, 0.4f);
                default: return new Vector3(7.86f, 0.22f, 1.6f);
            }
        }

        void TickCraft(CraftView v, float dt)
        {
            var s = v.ship;
            int team = (int)s.team;
            bool jump = s.carrier == null && s.spawn01 < 1f;
            bool hall = s.isPlayer && G.W.hallOn;                                  // the player's own machine stands on its catapult in full view
            bool vis = hall || s.spawn01 > (jump ? 0.02f : 0.3f), seat = s.isPlayer && Cockpit.I != null && Cockpit.I.On;
            v.shown = vis;
            bool draw = vis && !seat;
            if (draw != v.drawn)
            {
                v.drawn = draw; v.inst.go.SetActive(draw);
                if (draw) { for (int i = 0; i < v.trails.Length; i++) v.trails[i].Clear(); v.tips[0].Clear(); v.tips[1].Clear(); }
            }
            if (!draw) return;
            v.inst.root.SetPositionAndRotation(s.pos, s.rot);
            float sc = 1f;
            if (jump)
            {
                // drawn out into a streak of light, snapping to its own length as it arrives
                float k = 1f - s.spawn01;
                v.inst.root.localScale = new Vector3(1f, 1f, 1f + 11f * k * k);
                Color jc = Mats.TeamGlow[team];
                Fx.I.Sprite(Fx.Spark, s.pos - s.Forward * (60f * k), 1.6f, new Color(jc.r, jc.g, jc.b, 1f), 3.4f, 0f, s.Forward * (40f + 260f * k));
                Fx.I.Sprite(Fx.Flare, s.pos, 16f, new Color(jc.r, jc.g, jc.b, 1f), 2.0f, G.Time * 5f);
            }
            else
            {
                sc = hall || s.spawn01 >= 1f ? 1f : Mathf.Lerp(0.45f, 1f, (s.spawn01 - 0.3f) / 0.7f);
                v.inst.root.localScale = new Vector3(sc, sc, sc);
            }
            Color tc = Mats.TeamGlow[team];
            var col = new Color(tc.r, tc.g, tc.b, 1f);
            Vector3 camPos = Gfx.CamT.position;
            float camDist = Vector3.Distance(camPos, s.pos);
            float thr = Mathf.Clamp01(s.throttle01);
            float boost = s.boosting ? 1f : 0f;
            bool far = !s.isPlayer && camDist * Mathf.Tan(Gfx.Cam.fieldOfView * 0.5f * Mathf.Deg2Rad) > (v.far ? 150f : 175f);
            if (far != v.far) { v.far = far; v.hi.gameObject.SetActive(!far); v.low.go.SetActive(far); }
            v.burn = M.Damp(v.burn, thr + 1.3f * boost, 7f, dt);
            // in the hall one looks straight into the motor: idling it only glimmers, and it dies away on the cradle
            float lampK = hall ? Mathf.Clamp01(0.03f + 1.15f * v.burn * v.burn) : 1f;
            if (v.lamps != null && Mathf.Abs(lampK - v.lampK) > 0.002f) { v.lampK = lampK; glowPB.Clear(); glowPB.SetFloat(idPower, lampK); v.lamps.SetPropertyBlock(lampK >= 1f ? null : glowPB); }
            // far away a trail keeps a width of a couple of pixels and dims instead
            float px = 2f * camDist * Mathf.Tan(Gfx.Cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1, Screen.height);
            if (Mathf.Abs(px - v.thick) > v.thick * 0.12f)
            {
                v.thick = px;
                for (int i = 0; i < v.engines.Length; i++)
                {
                    float w0 = v.engines[i].size * (s.isPlayer ? 0.62f : Mathf.Lerp(0.80f, 1.5f, Mathf.InverseLerp(50f, 380f, camDist))), w1 = v.engines[i].size * (s.isPlayer ? 0.08f : 0.2f), h0 = Mathf.Max(w0, px * 2.8f), h1 = Mathf.Max(w1, px * 1.8f);
                    v.trails[i].startWidth = h0; v.trails[i].endWidth = h1;
                    v.trails[i].startColor = new Color(1f, 1f, 1f, Mathf.Pow(w0 / h0, 0.75f)); v.trails[i].endColor = new Color(1f, 1f, 1f, Mathf.Pow(w1 / h1, 0.5f));
                }
            }
            for (int i = 0; i < v.engines.Length; i++)
            {
                var tr = v.trails[i];
                bool emit = s.spawn01 >= 1f && camDist < 4500f;
                if (tr.emitting != emit) tr.emitting = emit;
                // the player's own craft is seen from a few metres behind: short trails and a small glow, or they fill the screen
                bool own = s.isPlayer;
                // (a friend a few lengths away: a flame with a tail, not a beam across the picture)
                tr.time = own ? 0.020f + 0.012f * thr + 0.040f * boost : (0.18f + 0.14f * thr + 0.12f * boost) * Mathf.Lerp(0.34f, 1f, Mathf.InverseLerp(50f, 420f, camDist));
                Vector3 wp = s.ToWorld(v.engines[i].pos * sc);
                float gs = v.engines[i].size * sc * (own ? 2.0f + 1.4f * thr + 2.4f * boost : 4.2f + 4.2f * thr + 6f * boost);
                if (!far)
                {
                    float fl = 0.90f + 0.10f * Mathf.Sin(G.Time * 47f + i * 2.4f + s.id), sz = v.engines[i].size;
                    v.flames[i].localScale = new Vector3(sz * 0.80f, sz * 0.80f, sz * (1.6f + 6.2f * v.burn) * fl);
                }
                // from a few metres away one looks past the glare at the flame itself
                float near = own ? 1f : Mathf.Clamp01((Vector3.Distance(camPos, wp) - 6f) / 70f);
                Fx.I.Sprite(Fx.Flare, wp, gs * (far ? 1f : 0.8f) * (0.35f + 0.65f * near), col, (own ? 0.55f + 0.45f * thr + 0.9f * boost : 1.1f + 0.9f * thr + 1.4f * boost) * (0.25f + 0.75f * near), 0.5f);
            }
            // wing tips: only what a hard turn pulls off them (at full power straight ahead they would be two wires across the picture)
            {
                float turn = dt > 1e-5f ? Quaternion.Angle(v.was, s.rot) / dt : 0f; v.was = s.rot;
                v.tip = M.Damp(v.tip, Mathf.Clamp01((turn - 42f) / 70f) * 0.75f, 6f, dt);
                bool draws = s.spawn01 >= 1f && !hall && camDist < 900f && v.tip > 0.02f;
                for (int i = 0; i < 2; i++)
                {
                    var tr = v.tips[i];
                    if (tr.emitting != draws) tr.emitting = draws;
                    if (!draws) continue;
                    float wt = Mathf.Max(0.09f, px * 1.4f);
                    tr.startWidth = wt; tr.endWidth = wt * 0.35f;
                    tr.startColor = new Color(1f, 1f, 1f, v.tip * Mathf.Sqrt(0.09f / wt)); tr.endColor = new Color(1f, 1f, 1f, 0f);
                }
            }
            // far away a fighter is just a glint: keep it readable
            if (camDist > 500f) Fx.I.Sprite(Fx.Glow, s.pos, camDist * 0.0052f, col, 1.1f);
        }

        // ───────────────────────── missiles ─────────────────────────
        MissileView MakeMissile(Missile m)
        {
            int team = (int)m.team;
            var v = new MissileView { m = m };
            var inst = ModelLib.Spawn((m.team == Team.Blue ? "B_" : "R_") + (m.kind == MissileKind.Torpedo ? "Torpedo" : "Missile"), null, MatSet.Small(team), false);
            v.go = inst.go;
            var g = new GameObject("Trail");
            g.transform.SetParent(inst.root, false);
            g.transform.localPosition = new Vector3(0, 0, m.kind == MissileKind.Torpedo ? -3.6f : -1.6f);
            var tr = g.AddComponent<TrailRenderer>();
            tr.sharedMaterial = Mats.SmokeTrail;
            tr.time = m.kind == MissileKind.Torpedo ? 0.9f : 0.5f;
            tr.startWidth = m.kind == MissileKind.Torpedo ? 3.4f : 1.5f; tr.endWidth = tr.startWidth * 2.6f; tr.minVertexDistance = 2f;
            tr.shadowCastingMode = ShadowCastingMode.Off; tr.receiveShadows = false; tr.textureMode = LineTextureMode.Stretch; tr.alignment = LineAlignment.View;
            v.trail = tr;
            return v;
        }

        // ───────────────────────── title showcase ─────────────────────────
        void EnsureShowcase(bool on)
        {
            if (on && show.Count == 0)
            {
                AddShow(ShipClass.Battleship, new Vector3(0, 0, 0), "大和");
                AddShow(ShipClass.Cruiser, new Vector3(-330, -330, -520), "高雄");
                AddShow(ShipClass.Cruiser, new Vector3(-1090, 60, -190), "愛宕");          // far behind, against the planet (never behind the menu)
                AddShow(ShipClass.Frigate, new Vector3(-300, 50, 420), "雪風");
                AddShow(ShipClass.Frigate, new Vector3(330, -30, 520), "陽炎");
                for (int i = 0; i < 6; i++)
                    AddShow(i < 4 ? ShipClass.Fighter : ShipClass.Bomber, new Vector3(150 + (i % 2) * 22 + (i / 2) * 6, 95 + (i / 2) * 7, 120 - (i / 2) * 34 - (i % 2) * 10), null);
                ShowcaseShip = show[0];
            }
            else if (!on && show.Count > 0)
            {
                for (int i = 0; i < show.Count; i++)
                {
                    var cv = show[i].view as CapView; if (cv != null) { EndCap(cv, false); caps.Remove(cv); }
                    var fv = show[i].view as CraftView; if (fv != null) { Object.Destroy(fv.inst.go); crafts.Remove(fv); }
                    show[i].view = Gone;
                }
                show.Clear();
                ShowcaseShip = null;
            }
        }

        void AddShow(ShipClass cls, Vector3 pos, string name)
        {
            var st = Tables.Stats(cls);
            var s = new Ship { team = Team.Blue, cls = cls, capital = Tables.IsCapital(cls), name = name, pos = pos, rot = Quaternion.identity, radius = st.radius,
                               hull = 1, maxHull = 1, throttle01 = 0.55f, vel = Vector3.forward * (Tables.IsCapital(cls) ? 18f : 18f) };
            if (s.capital) s.radius = Layouts.Get(Team.Blue, cls).radius;
            show.Add(s);
        }

        // ───────────────────────── frame ─────────────────────────
        public void Tick(float dt)
        {
            frame++;
            var w = G.W;
            GameState st = G.Game != null ? G.Game.State : GameState.Title;
            EnsureShowcase(w.ships.Count == 0 && (st == GameState.Title || st == GameState.Briefing));
            for (int i = 0; i < show.Count; i++) { show[i].pos += show[i].vel * dt; Touch(show[i]); }
            for (int i = 0; i < w.ships.Count; i++) Touch(w.ships[i]);

            for (int i = caps.Count - 1; i >= 0; i--)
            {
                var v = caps[i];
                if (v.stamp != frame) { EndCap(v, !v.ship.docked); v.ship.view = Gone; caps.RemoveAt(i); continue; }
                TickCap(v, dt);
            }
            for (int i = crafts.Count - 1; i >= 0; i--)
            {
                var v = crafts[i];
                var s = v.ship;
                if (v.stamp != frame || !s.alive)
                {
                    if (!s.docked && !s.alive && v.shown)
                    {
                        Fx.I.Explosion(s.pos, s.cls == ShipClass.Bomber ? 14f : 11f, s.team, true, s.vel * 0.6f);
                        Fx.I.Debris(s.pos, s.vel * 0.75f, 45f, 1.3f, 9, 3.5f);
                        if (s.isPlayer) { Gfx.Shake(1f); Fx.I.Flash(new Color(1f, 0.8f, 0.6f), 0.6f, 0.6f); }
                    }
                    Object.Destroy(v.inst.go);
                    s.view = Gone;
                    crafts.RemoveAt(i);
                    continue;
                }
                TickCraft(v, dt);
            }

            // missiles
            for (int i = 0; i < w.missiles.Count; i++)
            {
                var m = w.missiles[i];
                if (m.view == Gone) continue;
                var mv = m.view as MissileView;
                if (mv == null) { mv = MakeMissile(m); m.view = mv; missiles.Add(mv); }
                mv.stamp = frame;
            }
            for (int i = missiles.Count - 1; i >= 0; i--)
            {
                var mv = missiles[i];
                var m = mv.m;
                if (mv.stamp != frame || !m.alive)
                {
                    mv.trail.transform.SetParent(null, true);
                    mv.trail.emitting = false;
                    Object.Destroy(mv.trail.gameObject, mv.trail.time);
                    Object.Destroy(mv.go);
                    m.view = Gone;
                    missiles.RemoveAt(i);
                    continue;
                }
                Vector3 dir = m.vel.sqrMagnitude > 1e-3f ? m.vel.normalized : Vector3.forward;
                mv.go.transform.SetPositionAndRotation(m.pos, Quaternion.LookRotation(dir));
                Color tc = Mats.TeamGlow[(int)m.team];
                float camDist = Vector3.Distance(Gfx.CamT.position, m.pos);
                float len = m.kind == MissileKind.Torpedo ? 3.8f : 1.8f;
                float nk = Mathf.Clamp01((camDist - 12f) / 170f);
                bool torp = m.kind == MissileKind.Torpedo;
                mv.trail.time = Mathf.Lerp(torp ? 0.45f : 0.28f, torp ? 2.4f : 1.3f, Mathf.Clamp01((camDist - 900f) / 900f));
                if (camDist < 1800f)
                {
                    // smoke: a string of puffs, set down at even steps whatever the frame rate, wider apart when they are seen from far away
                    float gap = Mathf.Max(torp ? 3.0f : 1.7f, camDist * 0.0045f);
                    mv.puff += m.vel.magnitude * dt;
                    int guard = 0;
                    while (mv.puff > gap && guard++ < 40)
                    {
                        mv.puff -= gap;
                        float nearK = Mathf.Clamp01((camDist - 26f) / 150f);
                        if (nearK <= 0f) continue;
                        float r = Mathf.Max((torp ? 4.6f : 2.5f) * (0.35f + 0.65f * nearK), gap * 1.35f) * rng.Range(0.85f, 1.2f); byte g = (byte)rng.Range(88, 116);
                        Fx.I.SmokePuff(m.pos - dir * (len + mv.puff) + rng.OnSphere() * (r * 0.12f), m.vel * 0.02f + rng.OnSphere() * (r * 0.35f), r, (torp ? 2.5f : 1.5f) * rng.Range(0.8f, 1.2f), new Color32(g, (byte)(g - 2), (byte)(g + 2), (byte)(40 + 100 * nearK)), 0.9f);
                    }
                    if (mv.puff > gap) mv.puff = 0f;
                }
                Fx.I.Sprite(Fx.Flare, m.pos - dir * len, Mathf.Max((torp ? 7.5f : 4.6f) * (0.30f + 0.70f * nk), camDist * 0.0055f), new Color(1f, 0.8f, 0.55f, 1f), 0.9f + 1.3f * nk, 0.3f);
                if (torp) Fx.I.Sprite(Fx.Glow, m.pos - dir * (len + 1f), Mathf.Max(5f, camDist * 0.006f), new Color(tc.r, tc.g, tc.b, 1f), 0.25f + 0.85f * nk);
            }

            DrawShots(dt);
            TickStrays(dt);
        }

        void Touch(Ship s)
        {
            if (s.view == Gone) return;
            if (s.capital)
            {
                var v = s.view as CapView;
                if (v == null) { v = MakeCap(s); s.view = v; caps.Add(v); }
                v.stamp = frame;
            }
            else
            {
                var v = s.view as CraftView;
                if (v == null) { if (!s.alive) { s.view = Gone; return; } v = MakeCraft(s); s.view = v; crafts.Add(v); }
                v.stamp = frame;
            }
        }

        void DrawShots(float dt)
        {
            var w = G.W;
            for (int i = 0; i < BoltSets; i++) boltN[i] = 0;
            Vector3 camPos = Gfx.CamT.position;
            for (int i = 0; i < w.shotCount; i++)
            {
                var sh = w.shots[i];
                int k = (int)sh.kind * 2 + (int)sh.team;
                float speed = sh.vel.magnitude;
                if (speed < 1e-3f) continue;
                Vector3 dir = sh.vel / speed;
                float len, wid;
                if (sh.kind == ShotKind.MainBolt)
                {
                    float sz = Mathf.Clamp(Mathf.Sqrt(Mathf.Max(0.05f, sh.damage / Tables.MainDamage)), 0.4f, 1.5f);
                    // an energy lance: it grows out of the muzzle, then flies as a long streak
                    float flown = Mathf.Max(0f, Tables.MainLife - sh.life) * speed;
                    // the flagship's own are the thickest; the others' vary, so that the sky does not fill with one and the same rod
                    bool mine = sh.owner != null && sh.owner == w.flagship; float vary = sh.owner != null ? Mathf.Repeat(sh.owner.id * 0.37f + sh.damage * 0.013f, 1f) : 0.5f;
                    if (!mine) sz *= 0.62f + 0.22f * vary;
                    len = Mathf.Min((mine ? 430f : Mathf.Lerp(210f, 400f, vary)) * sz, flown + 14f); wid = (mine ? 23f : 17f) * sz;
                    Color tc = Mats.TeamGlow[(int)sh.team];
                    float cd = Vector3.Distance(camPos, sh.pos);
                    Fx.I.Sprite(Fx.Flare, sh.pos, Mathf.Max(15f * sz, cd * 0.007f), new Color(tc.r, tc.g, tc.b, 1f), mine ? 1.7f : 0.9f, 0.4f);
                    // motes of light shed along its path
                    if (cd < 6000f && rng.Chance(Mathf.Min(1f, dt * 16f)))
                    {
                        Vector3 mp = sh.pos - dir * (len * rng.Range(0.05f, 0.9f)) + rng.OnSphere() * (3.5f * sz);
                        Fx.I.Emit(Fx.Glow, mp, sh.vel * rng.Range(0.05f, 0.2f) + rng.OnSphere() * 14f, rng.Range(1.6f, 3.4f) * sz, rng.Range(0.35f, 0.8f), new Color(tc.r, tc.g, tc.b, 1f), 2.6f, 0f, 1.5f);
                    }
                }
                else if (sh.kind == ShotKind.Flak) { len = 13f; wid = 0.75f; }
                else if (sh.kind == ShotKind.Secondary) { len = 34f; wid = 1.9f; }
                else if (sh.kind == ShotKind.Sanshiki)
                {
                    // a real shell: a burning tracer that leaves a thread of smoke
                    len = 46f; wid = 3.0f;
                    float cd = Vector3.Distance(camPos, sh.pos);
                    Fx.I.Sprite(Fx.Flare, sh.pos, Mathf.Max(7f, cd * 0.0055f), new Color(1f, 0.70f, 0.36f, 1f), 1.6f, G.Time * 9f + i);
                    if (cd < 4200f && rng.Chance(Mathf.Min(1f, dt * 48f)))
                        Fx.I.Emit(Fx.Smoke, sh.pos - dir * (len * rng.Range(0.2f, 1f)), sh.vel * 0.03f + rng.OnSphere() * 2f, rng.Range(1.6f, 2.6f), rng.Range(0.7f, 1.3f), new Color32(150, 142, 134, 255), 0.35f, 2.4f, 1f, rng.Range(-0.5f, 0.5f));
                }
                else { len = 24f; wid = 1.0f; }
                if (boltN[k] >= 1023) Flush(k);
                boltM[k][boltN[k]++] = Matrix4x4.TRS(sh.pos - dir * len, Quaternion.LookRotation(dir), new Vector3(wid, wid, len));
            }
            for (int i = 0; i < BoltSets; i++) Flush(i);
        }

        static readonly bool x2 = Fx.X(2), x4 = Fx.X(4), x8 = Fx.X(8);

        void Flush(int k)
        {
            if (boltN[k] <= 0) return;
            if (x4) { boltN[k] = 0; return; }
            Graphics.DrawMeshInstanced(Mats.BoltQuad, 0, Mats.Bolt[k / 2, k % 2], boltM[k], boltN[k], null, ShadowCastingMode.Off, false);
            boltN[k] = 0;
        }
    }
}
