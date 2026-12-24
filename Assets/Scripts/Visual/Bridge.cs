using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Star
{
    /// <summary>
    /// The captain's place on the flagship's bridge: Models/B_Bridge with five of the crew (Models/Crew_*), drawn by the interior camera (SeatCam).
    /// The instruments, the turret lamps, the wheel and the telegraph show the ship's real state, and the plotting table carries the battle as
    /// miniatures of light. Reads only. Room space: the captain's eye is the origin, metres, +Z = the bow (same numbers as Tools/blender/bridge.py).
    /// </summary>
    public sealed class Bridge
    {
        public static Bridge I;
        /// <summary>The HUD state of this frame (set by the UI layer): gun lamps, telegraph.</summary>
        public static HudState Hud;
        /// <summary>Where the captain's eye is on the flagship: forward face of the tower, clear of the hull all round the windows.</summary>
        public static Vector3 Eye(Ship s) { return new Vector3(0f, 72f, 58f) * (s.radius / 347.9f); }
        public bool On { get; private set; }

        const float Floor = -1.97f, TableR = 0.42f, HoloUp = 0.045f;
        static readonly Vector3 Table = new Vector3(0f, -0.66f, 1.30f);

        readonly ModelInst inst; readonly Transform root;
        readonly List<Material> lit = new List<Material>();

        // ── crew ──
        sealed class Figure
        {
            public ModelInst inst; public Transform head, gear; public Vector3 at; public float yaw, turn, nod, body, seed; public byte role; public float gazeT, eyeT, restT, stoop, side = 1f;
        }
        const byte RHelm = 0, RGun = 1, RLook = 2, RExec = 3, RTalk = 4;
        readonly List<Figure> crew = new List<Figure>();

        // ── instruments ──
        sealed class Needle { public Transform t; public Vector3 axis; public float from, sweep, shown; }
        readonly Needle nSpeed, nRudder, nHead, nShield, nHull, nPower;
        readonly Transform[] hand = new Transform[3];
        readonly Transform wheel, lever, card; readonly Vector3 leverAxis, cardAxis;
        float leverA, wheelA, rudder, lastYaw; bool haveYaw;
        readonly MeshRenderer[] gunLamp = new MeshRenderer[5], secLamp = new MeshRenderer[2]; readonly MeshRenderer alarmLamp;
        readonly Material lGreen, lAmber, lBlue, lRed, lWhite, lOff;

        // ── lamps of the room (shader globals) ──
        readonly Vector4[] lampPos = new Vector4[8], lampCol = new Vector4[8];
        static readonly int idLampPos = Shader.PropertyToID("_StarLampPos"), idLampCol = Shader.PropertyToID("_StarLampCol"), idLampN = Shader.PropertyToID("_StarLampN"), idRoom = Shader.PropertyToID("_StarRoomAmb"),
                            idFade = Shader.PropertyToID("_Fade");

        // ── movement of the room ──
        Vector3 jolt, joltV; float lurch; float[] lastFire; Ship lastShip; float lastHull; float hullLoss;

        // ── plotting table ──
        sealed class Mini { public Ship ship; public GameObject go; public Transform t; public MeshRenderer[] r; public int stamp; public Material mat; public float show; }
        readonly List<Mini> minis = new List<Mini>(); int stamp;
        readonly Material hBlue, hRed, hOwn, hFocus, mBlue, mRed, mAmber, mWhite, mGrid;
        readonly Transform holo;
        float range = 5200f;
        static Mesh box, dart, ring;
        readonly Matrix4x4[] mx = new Matrix4x4[512];
        MaterialPropertyBlock mpb;

        struct Spk { public Vector3 p, v; public float age, life; }
        readonly Spk[] sparks = new Spk[72]; int sparkN;
        readonly Rng rng = new Rng(3131);

        public Bridge()
        {
            I = this;
            // painted steel, linoleum, fittings, brass
            Material shell = Lit(0.62f, 0.10f, 0.20f, 24f, 0f), deck = Lit(0.80f, 0.05f, 0.30f, 30f, 0f), metal = Lit(0.40f, 0.02f, 0.24f, 40f, 0.04f, 0.10f), brass = Lit(0.60f, 0f, 1.15f, 70f, 0.92f);
            var glow = Mats.NewGlow(Color.white, 1.05f);
            var glass = Mats.NewGlow(new Color(0.62f, 0.80f, 1f), 1f, 3);
            inst = ModelLib.Spawn("B_Bridge", null, new MatSet(shell, metal, glow, glass));
            root = inst.root; root.name = "Bridge";
            Object.DontDestroyOnLoad(inst.go);
            Paint("Deck", deck);
            Paint("Brass", brass); Paint("Wheel", brass); Paint("Telegraph", brass);
            for (int i = 0; i < inst.renderers.Count; i++)
            {
                inst.renderers[i].gameObject.layer = SeatCam.Layer;
                if (inst.tags[i] == 3 || inst.renderers[i].name == "Metal" || inst.renderers[i].name == "Deck" || inst.renderers[i].name == "Card") inst.renderers[i].shadowCastingMode = ShadowCastingMode.Off;
            }

            // boards the needles sit on (the layout functions of bridge.py)
            Vector3 r0 = Vector3.right, r1 = new Vector3(1.20f, 0f, -0.50f).normalized, r2 = new Vector3(1.20f, 0f, 0.50f).normalized;
            Vector3 a0 = BoardN(r0, 20f), a1 = BoardN(r1, 20f), a2 = BoardN(r2, 20f);
            nSpeed = Dial("N_Speed", a0, -135f, 270f); nRudder = Dial("N_Rudder", a0, -70f, 140f);
            nShield = Dial("N_Shield", a0, -135f, 270f); nHull = Dial("N_Hull", a0, -135f, 270f);
            for (int i = 0; i < 3; i++) hand[i] = inst.Part(i == 0 ? "N_ClockH" : i == 1 ? "N_ClockM" : "N_ClockS");
            nPower = Dial("N_Power", a1, -135f, 270f); nHead = Dial("N_Head", a2, 0f, 360f);
            wheel = inst.Part("Wheel"); lever = inst.Part("Telegraph"); card = inst.Part("Card");
            leverAxis = -Vector3.Cross(new Vector3(0.966f, 0f, -0.259f).normalized, new Vector3(0f, 1f, 0.22f).normalized).normalized;
            cardAxis = new Vector3(0f, 0.907f, -0.42f).normalized;
            for (int i = 0; i < 5; i++) gunLamp[i] = Rend("L_G" + i);
            for (int i = 0; i < 2; i++) secLamp[i] = Rend("L_S" + i);
            alarmLamp = Rend("L_Alarm");
            lGreen = Mats.NewGlow(new Color(0.22f, 1f, 0.42f), 1.9f); lAmber = Mats.NewGlow(new Color(1f, 0.62f, 0.14f), 1.9f); lBlue = Mats.NewGlow(new Color(0.28f, 0.66f, 1f), 1.9f);
            lRed = Mats.NewGlow(new Color(1f, 0.10f, 0.05f), 2.4f); lWhite = Mats.NewGlow(new Color(1f, 0.95f, 0.85f), 3.2f); lOff = Mats.NewGlow(new Color(0.10f, 0.11f, 0.12f), 0.5f);

            // the crew at their stations
            Add("Crew_Helm", RHelm, new Vector3(-0.94f, Floor, 1.06f), 0f);
            Add("Crew_Gun", RGun, new Vector3(1.04f, Floor, 1.20f), 24f);
            Add("Crew_Look", RLook, new Vector3(-2.16f, Floor, 0.42f), -62f);
            Add("Crew_XO", RExec, new Vector3(1.62f, Floor, -0.10f), 12f);
            Add("Crew_Talk", RTalk, new Vector3(-2.38f, Floor, -2.06f), -90f);

            // the table's picture
            var ho = new GameObject("Plot"); holo = ho.transform; holo.SetParent(root, false); holo.localPosition = Table + Vector3.up * HoloUp;
            hBlue = Holo(new Color(0.16f, 0.62f, 1f), 1.0f, false); hRed = Holo(new Color(1f, 0.20f, 0.08f), 1.35f, false);
            hOwn = Holo(new Color(0.42f, 0.90f, 1f), 1.5f, false); hFocus = Holo(new Color(1f, 0.58f, 0.12f), 1.6f, false);
            mBlue = Holo(new Color(0.20f, 0.68f, 1f), 1.4f, true); mRed = Holo(new Color(1f, 0.24f, 0.10f), 1.8f, true);
            mAmber = Holo(new Color(1f, 0.62f, 0.16f), 1.0f, true); mWhite = Holo(new Color(1f, 0.90f, 0.72f), 2.6f, true); mGrid = Holo(new Color(0.12f, 0.52f, 0.70f), 0.34f, true);
            Meshes();
            mpb = new MaterialPropertyBlock();
            inst.go.SetActive(false);
        }

        // the window wall in plan (bridge.py: WALL), sill and head of the glass
        static readonly Vector2[] Wall = { new Vector2(0.85f, 2.30f), new Vector2(2.05f, 1.80f), new Vector2(2.92f, 0.80f), new Vector2(3.16f, -0.50f), new Vector2(3.16f, -1.50f) };
        const float Sill = -0.95f, Head = 0.72f;
        /// <summary>Can the captain see this world direction through the windows? (Posts and crew are not counted.)</summary>
        public bool SeesOut(Ship s, Vector3 worldDir)
        {
            Vector3 d = Quaternion.Inverse(s.rot) * worldDir;
            float x = Mathf.Abs(d.x), z = d.z, r = -1f;
            if (z > 0f && x / z <= Wall[0].x / Wall[0].y) r = Wall[0].y / z;                     // centre bay
            else
                for (int i = 0; i + 1 < Wall.Length; i++)
                {
                    Vector2 a = Wall[i], e = Wall[i + 1] - a;
                    float det = x * e.y - z * e.x;
                    if (Mathf.Abs(det) < 1e-6f) continue;
                    float t = (a.x * e.y - a.y * e.x) / det, u = (a.x * z - a.y * x) / det;
                    if (t > 0f && u >= 0f && u <= 1f) { r = t; break; }
                }
            if (r < 0f) return false;
            float y = d.y * r;
            return y > Sill && y < Head;
        }

        // what stands between the panes, in plan (bridge.py): the posts at the corners of the wall with the frames of the panes on either side, and the
        // slim bar in the middle of every side bay. z: half the width
        static readonly Vector3[] Bars = MakeBars();
        static Vector3[] MakeBars()
        {
            var l = new List<Vector3>();
            for (int i = 0; i + 1 < Wall.Length; i++)
                for (int sg = -1; sg <= 1; sg += 2)
                {
                    Vector2 m = (Wall[i] + Wall[i + 1]) * 0.5f;
                    l.Add(new Vector3(Wall[i].x * sg, Wall[i].y, 0.058f)); l.Add(new Vector3(m.x * sg, m.y, 0.015f));
                }
            return l.ToArray();
        }
        float lean, leanV, leanSide = 1f, leanRate, leanYaw; int leanBar = -1;
        /// <summary>Nobody takes aim through a window post: while the captain's look rests, he moves his head aside just as far as it takes to
        /// have the sight clear of whatever stands between the panes. yaw: of his look, from the bow (deg). Returns the way to move the eye.</summary>
        Vector3 Lean(float yaw, float fov, float dt)
        {
            float a = yaw * Mathf.Deg2Rad, sn = Mathf.Sin(a), cs = Mathf.Cos(a), clear = 0.112f * Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad);      // (the ring of the sight, as the tangent of its angle)
            if (dt > 1e-4f) leanRate = M.Damp(leanRate, Mathf.Abs(Signed(yaw - leanYaw)) / dt, 7f, dt);
            leanYaw = yaw;
            int bar = -1; float off = 0f, need = 0f, worst = 0f;
            for (int i = 0; i < Bars.Length; i++)
            {
                float along = Bars[i].x * sn + Bars[i].y * cs, side = Bars[i].x * cs - Bars[i].y * sn;
                if (along < 0.8f) continue;
                float n = Bars[i].z + clear * along, into = n - Mathf.Abs(side);
                if (into > worst) { worst = into; bar = i; off = side; need = n; }
            }
            float want = 0f;
            if (bar >= 0)
            {
                // past it on the nearer side; the other way round only when he has turned well across it
                if (bar != leanBar) leanSide = off >= 0f ? 1f : -1f;
                else if (off * leanSide < -0.35f * need) leanSide = -leanSide;
                want = off - need * leanSide;
            }
            leanBar = bar;
            lean = Mathf.SmoothDamp(lean, want * (1f - Mathf.InverseLerp(25f, 75f, leanRate)), ref leanV, 0.17f, 2.5f, Mathf.Max(dt, 1e-4f));
            return new Vector3(cs * lean, 0f, -sn * lean);
        }

        // ───────────── building ─────────────
        Material Lit(float panel, float amt, float gloss, float shine, float metal, float wear = 0.45f)
        {
            var m = Mats.NewHull(0, panel, amt, gloss, shine);
            m.SetFloat("_Local", 0f); m.SetFloat("_Wear", wear); m.SetFloat("_Bump", 0.35f); m.SetFloat("_Wood", 0f); m.SetFloat("_Room", 1f); m.SetFloat("_Metal", metal);
            m.SetFloat("_Rim", 0.06f);
            if (wear > 0f) Mats.SetDetail(m, 1.35f, metal > 0.5f ? 0f : wear * 0.05f, 0.26f, metal);
            lit.Add(m);
            return m;
        }
        static Material Holo(Color c, float intensity, bool solid)
        {
            var m = new Material(Mats.ShHolo) { enableInstancing = true };
            m.SetColor("_Color", c); m.SetFloat("_Intensity", intensity); m.SetFloat("_Solid", solid ? 1f : 0f);
            return m;
        }
        void Paint(string part, Material m) { var r = Rend(part); if (r != null) r.sharedMaterial = m; }
        MeshRenderer Rend(string part) { var t = inst.Part(part); return t != null ? t.GetComponent<MeshRenderer>() : null; }

        /// <summary>Normal (toward the viewer) of a board on the window wall: r along the wall, leaning in by tilt degrees.</summary>
        static Vector3 BoardN(Vector3 r, float tilt)
        {
            var n0 = new Vector3(r.z, 0f, -r.x);
            float t = tilt * Mathf.Deg2Rad;
            Vector3 u = Vector3.up * Mathf.Cos(t) + n0 * Mathf.Sin(t);
            return -Vector3.Cross(r, u).normalized;
        }
        Needle Dial(string part, Vector3 axis, float from, float sweep) { return new Needle { t = inst.Part(part), axis = axis, from = from, sweep = sweep }; }
        static void Set(Needle n, float want01, float dt, float speed = 7f)
        {
            n.shown = M.Damp(n.shown, want01, speed, dt);
            if (n.t != null) n.t.localRotation = Quaternion.AngleAxis(n.from + n.sweep * n.shown, n.axis);
        }

        static Material cloth, skin, leather;
        void Add(string model, byte role, Vector3 at, float yaw)
        {
            if (cloth == null)
            {
                cloth = Lit(20f, 0f, 0.05f, 9f, 0f, 0f); cloth.SetFloat("_Room", 0f); cloth.SetFloat("_Rim", 0.16f);
                skin = Lit(20f, 0f, 0.13f, 15f, 0f, 0f); skin.SetFloat("_Room", 0f); skin.SetFloat("_Rim", 0.14f);
                leather = Lit(20f, 0f, 0.55f, 40f, 0.05f, 0f);
            }
            var f = new Figure { role = role, at = at, yaw = yaw, seed = crew.Count * 7.31f + 1.7f };
            f.inst = ModelLib.Spawn(model, root, new MatSet(cloth, leather, leather, leather));
            f.head = f.inst.Part("Head"); f.gear = f.inst.Part("HeadGear");
            if (f.head != null) f.head.GetComponent<MeshRenderer>().sharedMaterial = skin;
            for (int i = 0; i < f.inst.renderers.Count; i++)
            {
                f.inst.renderers[i].gameObject.layer = SeatCam.Layer;
                if (f.inst.renderers[i].name == "Gear") f.inst.renderers[i].shadowCastingMode = ShadowCastingMode.Off;
            }
            f.inst.root.localPosition = at; f.inst.root.localRotation = Quaternion.Euler(0f, yaw, 0f);
            crew.Add(f);
        }

        static void Meshes()
        {
            if (box != null) return;
            box = new Mesh { name = "Box" };
            var v = new Vector3[8];
            for (int i = 0; i < 8; i++) v[i] = new Vector3((i & 1) - 0.5f, ((i >> 1) & 1) - 0.5f, ((i >> 2) & 1) - 0.5f);
            box.vertices = v;
            var nn = new Vector3[8]; for (int i = 0; i < 8; i++) nn[i] = v[i].normalized;
            box.normals = nn;
            box.triangles = new[] { 0, 2, 1, 1, 2, 3, 4, 5, 6, 5, 7, 6, 0, 1, 4, 1, 5, 4, 2, 6, 3, 3, 6, 7, 0, 4, 2, 2, 4, 6, 1, 3, 5, 3, 7, 5 };
            box.RecalculateBounds();
            // a small craft: a flat arrowhead, one unit long
            dart = new Mesh { name = "Dart" };
            var p = new[] { new Vector3(0, 0, 0.6f), new Vector3(0.42f, 0, -0.4f), new Vector3(0, 0.16f, -0.22f), new Vector3(-0.42f, 0, -0.4f), new Vector3(0, -0.10f, -0.22f) };
            int[] f = { 0, 1, 2, 0, 2, 3, 0, 4, 1, 0, 3, 4, 1, 4, 2, 4, 3, 2 };
            var dv = new Vector3[f.Length]; var dn = new Vector3[f.Length]; var di = new int[f.Length];
            for (int i = 0; i < f.Length; i += 3)
            {
                Vector3 n = Vector3.Cross(p[f[i + 1]] - p[f[i]], p[f[i + 2]] - p[f[i]]).normalized;
                for (int k = 0; k < 3; k++) { dv[i + k] = p[f[i + k]]; dn[i + k] = n; di[i + k] = i + k; }
            }
            dart.vertices = dv; dart.normals = dn; dart.triangles = di; dart.RecalculateBounds();
            // flat ring, radius 1
            const int S = 40;
            ring = new Mesh { name = "Ring" };
            var rv = new Vector3[S * 2]; var rn = new Vector3[S * 2]; var ri = new int[S * 6];
            for (int i = 0; i < S; i++)
            {
                float a = i * Mathf.PI * 2f / S; var d = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                rv[i * 2] = d; rv[i * 2 + 1] = d * 0.86f; rn[i * 2] = rn[i * 2 + 1] = Vector3.up;
                int b = i * 2, c = ((i + 1) % S) * 2, q = i * 6;
                ri[q] = b; ri[q + 1] = c; ri[q + 2] = b + 1; ri[q + 3] = c; ri[q + 4] = c + 1; ri[q + 5] = b + 1;
            }
            ring.vertices = rv; ring.normals = rn; ring.triangles = ri; ring.RecalculateBounds();
        }

        // ───────────── per frame ─────────────
        static float Signed(float deg) { return Mathf.Repeat(deg + 180f, 360f) - 180f; }

        /// <summary>Called by the camera rig every frame. on = the captain's view is up; look = the camera's rotation; shake = 0..1.</summary>
        public void Tick(bool on, Ship s, Quaternion look, float fov, float shake, float dt)
        {
            if (s == null || !s.alive) on = false;
            if (on != On)
            {
                On = on;
                inst.go.SetActive(on);
                SeatCam.Use(this, on);
                if (!on) { Shader.SetGlobalFloat(idLampN, 0f); return; }
                haveYaw = false; sparkN = 0; jolt = joltV = Vector3.zero; lean = leanV = leanRate = 0f; leanBar = -1; lurch = 0f; lastHull = s.hull; hullLoss = 0f;
            }
            if (!on) return;
            float now = Time.unscaledTime;
            if (s != lastShip || lastFire == null || (s.turrets != null && lastFire.Length != s.turrets.Length))
            {
                lastShip = s; lastFire = new float[s.turrets != null ? s.turrets.Length : 0];
                for (int i = 0; i < lastFire.Length; i++) lastFire[i] = s.turrets[i].lastFireTime;
            }

            // ── the room: recoil of the main guns, heavy hits, the hum of the engines ──
            Quaternion inv = Quaternion.Inverse(s.rot);
            for (int i = 0; i < lastFire.Length; i++)
            {
                Turret t = s.turrets[i];
                if (t.lastFireTime <= lastFire[i]) continue;
                lastFire[i] = t.lastFireTime;
                if (t.kind != HpKind.MainGun) continue;
                bool below = t.localUp.y < 0f;
                joltV -= inv * t.aimDir * (below ? 0.10f : 0.17f); joltV.y += below ? 0.05f : -0.03f;
                lurch = Mathf.Min(1f, lurch + (below ? 0.22f : 0.38f));
            }
            float lost = Mathf.Max(0f, lastHull - s.hull) / Mathf.Max(1f, s.maxHull); lastHull = s.hull;
            hullLoss = Mathf.Max(0f, hullLoss - dt * 0.02f) + lost;
            if (lost > 0.0035f)
            {
                joltV += new Vector3(rng.Range(-1f, 1f), rng.Range(-0.6f, 0.6f), rng.Range(-1f, 1f)) * Mathf.Min(0.5f, 14f * lost);
                lurch = Mathf.Min(1f, lurch + 12f * lost);
            }
            if (hullLoss > 0.016f) { hullLoss = 0f; Sparks(rng.Range(14, 26)); }
            float jdt = Mathf.Min(dt, 0.033f);
            joltV += (-jolt * 210f - joltV * 15f) * jdt; jolt += joltV * jdt; jolt = Vector3.ClampMagnitude(jolt, 0.045f);
            lurch = Mathf.Max(0f, lurch - dt * 1.5f);
            float hum = 0.00022f + 0.0016f * lurch + 0.002f * shake;
            var buzz = new Vector3(Mathf.PerlinNoise(now * 31f, 0.3f) - 0.5f, Mathf.PerlinNoise(0.8f, now * 35f) - 0.5f, 0f) * hum;
            Quaternion local = inv * look;
            Vector3 lf = local * Vector3.forward;
            float aimYaw = Mathf.Atan2(lf.x, lf.z) * Mathf.Rad2Deg, aimPitch = Mathf.Asin(Mathf.Clamp(lf.y, -1f, 1f)) * Mathf.Rad2Deg;
            var neck = new Vector3(0f, 0.07f, 0.10f);                                        // turning the head swings the eye round the neck
            Vector3 eye = local * neck - neck + new Vector3(0f, Mathf.Sin(now * 1.1f) * 0.0022f, 0f) + Lean(aimYaw, fov, dt);
            SeatCam.Aim(look, fov);
            root.SetPositionAndRotation(s.rot * (jolt + buzz - eye), s.rot);

            Instruments(s, dt, now);
            Crew(aimYaw, aimPitch, shake, dt, now);
            Plot(s, inv, dt, now);
            Lamps(s, now, dt);
        }

        void Instruments(Ship s, float dt, float now)
        {
            // the ship's clock keeps the time of the player's own room
            double sec = System.DateTime.Now.TimeOfDay.TotalSeconds;
            float tick = (float)(sec % 60.0), whole = Mathf.Floor(tick), ease = Mathf.Clamp01((tick - whole) * 9f);
            for (int i = 0; i < 3; i++)
                if (hand[i] != null) hand[i].localRotation = Quaternion.AngleAxis(i == 0 ? (float)(sec / 43200.0 % 1.0) * 360f : i == 1 ? (float)(sec / 3600.0 % 1.0) * 360f : (whole - 1f + ease) * 6f, Vector3.left);
            HudState h = Hud;
            float yaw = Mathf.Atan2(s.Forward.x, s.Forward.z) * Mathf.Rad2Deg;
            ClassStats st = Tables.Stats(s.cls);
            if (haveYaw && dt > 1e-4f) rudder = M.Damp(rudder, Mathf.Clamp(Signed(yaw - lastYaw) / (dt * st.turnDeg), -1f, 1f), 3f, dt);
            lastYaw = yaw; haveYaw = true;
            Set(nSpeed, Mathf.Clamp01(s.vel.magnitude / (st.speed * 1.12f)), dt, 4f);
            Set(nRudder, 0.5f + 0.5f * rudder, dt);
            Set(nShield, s.maxShield > 0f ? Mathf.Clamp01(s.shield / s.maxShield) : 0f, dt);
            Set(nHull, Mathf.Clamp01(s.hull / Mathf.Max(1f, s.maxHull)), dt);
            Set(nPower, h != null ? h.salvo01 : 1f, dt);
            if (nHead.t != null) nHead.t.localRotation = Quaternion.AngleAxis(yaw, nHead.axis);
            if (card != null) card.localRotation = Quaternion.AngleAxis(-yaw, cardAxis);
            wheelA = M.Damp(wheelA, rudder * 11f, 4f, dt);
            if (wheel != null) wheel.localRotation = Quaternion.AngleAxis(wheelA, Vector3.back);
            leverA = M.Damp(leverA, -120f + 40f * (h != null ? h.telegraph : 3), 9f, dt);
            if (lever != null) lever.localRotation = Quaternion.AngleAxis(leverA, leverAxis);

            // turret lamps: green ready, amber loading, blue training, dark cannot bear, red out of action; white at the moment of firing
            bool blink = Mathf.Repeat(now, 0.5f) < 0.28f;
            int g = 0, q = 0;
            for (int i = 0; s.turrets != null && i < s.turrets.Length; i++)
            {
                Turret t = s.turrets[i];
                bool fired = G.Time - t.lastFireTime < 0.12f;
                if (t.kind == HpKind.MainGun)
                {
                    if (g >= 5) continue;
                    byte k = h != null && g < h.guns ? h.gunState[g] : (byte)1;
                    Lamp(gunLamp[g++], fired ? lWhite : k == 4 ? lGreen : k == 3 ? lAmber : k == 2 ? (blink ? lBlue : lOff) : k == 0 ? lRed : lOff);
                }
                else if (t.kind == HpKind.Turret && t.size >= 2f && q < 2) Lamp(secLamp[q++], !t.alive ? lRed : fired ? lWhite : t.cooldown > 0f ? lAmber : lGreen);
            }
            Lamp(alarmLamp, Danger(s) && blink ? lRed : lOff);
        }
        static void Lamp(MeshRenderer r, Material m) { if (r != null && r.sharedMaterial != m) r.sharedMaterial = m; }
        static bool Danger(Ship s) { return s.maxHull > 0f && s.hull / s.maxHull < 0.35f; }

        // ───────────── crew ─────────────
        void Crew(float aimYaw, float aimPitch, float shake, float dt, float now)
        {
            for (int i = 0; i < crew.Count; i++)
            {
                Figure f = crew[i];
                float n = now * 0.31f + f.seed;
                float idleY = (Mathf.PerlinNoise(n, 0.4f) - 0.5f) * 7f, idleP = (Mathf.PerlinNoise(0.9f, n * 1.2f) - 0.5f) * 4f;
                float turn = idleY, nod = idleP, body = 0f;
                float dir = Mathf.Atan2(f.at.x, f.at.z) * Mathf.Rad2Deg;                    // where he stands, from the captain
                // eye contact: look straight at someone and he looks back — for a few seconds, then he is on watch again
                f.restT = Mathf.Max(0f, f.restT - dt);
                bool watched = Mathf.Abs(Signed(aimYaw - dir)) < 11f && f.restT <= 0f;
                f.gazeT = Mathf.Clamp(f.gazeT + (watched ? dt : -dt * 2f), 0f, 1.1f);
                f.eyeT = f.gazeT > 0.45f ? f.eyeT + dt : 0f;
                if (f.eyeT > 2.6f + 1.2f * Mathf.PerlinNoise(f.seed, now * 0.1f)) { f.eyeT = 0f; f.gazeT = 0f; f.restT = 9f + 8f * Mathf.PerlinNoise(now * 0.13f, f.seed); }
                switch (f.role)
                {
                    case RHelm:
                        turn += rudder * 16f; nod += 2f;
                        if (Mathf.Repeat(now * 0.09f + 0.3f, 1f) < 0.13f) { turn += 26f; nod += 9f; }         // a glance at the telegraph
                        break;
                    case RGun:
                        body = Mathf.Clamp(Signed(aimYaw - f.yaw), -40f, 36f) * 0.85f; turn = idleY * 0.2f; nod = idleP * 0.3f;    // his glasses follow the captain's aim
                        break;
                    case RLook: turn = nod = 0f; break;                                                        // eyes on the big glasses
                    case RExec:
                        if (f.gazeT > 0.45f) { turn = Mathf.Clamp(Signed(dir + 180f - f.yaw), -72f, 72f); nod = 2f; body = Mathf.Sign(turn) * 14f; }
                        else turn += Mathf.Clamp(Signed(aimYaw - f.yaw), -58f, 58f) * 0.8f;
                        break;
                    case RTalk:
                        nod += 5f;
                        if (f.gazeT > 0.5f) turn = Mathf.Clamp(Signed(dir + 180f - f.yaw), -60f, 60f);
                        break;
                }
                f.turn = M.Damp(f.turn, turn, f.role == RExec && f.gazeT > 0.45f ? 5f : 2.6f, dt);
                f.nod = M.Damp(f.nod, nod, 3f, dt);
                f.body = M.Damp(f.body, body, 1.9f, dt);
                // weight shifts slowly; a salvo or a hit throws everyone a little, each in his own time
                float sh = Mathf.Max(lurch, shake);
                float sx = (Mathf.PerlinNoise(now * 0.23f, f.seed) - 0.5f) * 1.3f + (Mathf.PerlinNoise(now * 5.1f, f.seed + 3f) - 0.5f) * 9f * sh;
                float sz = (Mathf.PerlinNoise(f.seed + 6f, now * 0.19f) - 0.5f) * 1.5f + (Mathf.PerlinNoise(f.seed + 9f, now * 4.6f) - 0.5f) * 9f * sh;
                // whoever stands in the captain's line of sight clears it: the officers take a step aside, the helmsman bends over his wheel
                float off = Signed(dir - aimYaw);
                if (f.stoop < 0.05f) f.side = off >= 0f ? 1f : -1f;
                bool inWay = f.role != RLook && f.role != RTalk && Mathf.Abs(off) < (f.stoop > 0.5f ? 23f : 15f) && aimPitch < 7f && aimPitch > -17f;
                f.stoop = M.Damp(f.stoop, inWay ? 1f : 0f, inWay ? 4.2f : 1.8f, dt);
                float st = f.stoop, aside = f.role == RHelm ? 0.10f : f.role == RGun ? 0.22f : 0.46f, low = f.role == RExec ? 0.02f : 0.14f, step = Mathf.Sin(st * Mathf.PI);
                f.inst.root.localPosition = f.at + new Vector3(f.at.z, 0f, -f.at.x).normalized * (f.side * aside * st) + Vector3.up * (0.016f * step - low * st);
                f.inst.root.localRotation = Quaternion.Euler(sx, 0f, sz - f.side * (f.role == RExec ? 3f * step : 5f * st)) * Quaternion.Euler(0f, f.yaw + f.body, 0f);
                var hr = Quaternion.Euler(f.nod, f.turn, 0f);
                if (f.head != null) f.head.localRotation = hr;
                if (f.gear != null) f.gear.localRotation = hr;
            }
        }

        // ───────────── plotting table ─────────────
        void Plot(Ship own, Quaternion inv, float dt, float now)
        {
            stamp++;
            List<Ship> ships = G.W.ships;
            float far = 2400f;
            for (int i = 0; i < ships.Count; i++)
                if (ships[i].capital && ships[i].alive && ships[i] != own) far = Mathf.Max(far, (ships[i].pos - own.pos).magnitude);
            range = M.Damp(range, Mathf.Clamp(far * 1.12f, 2600f, 7600f), 0.7f, dt);
            float k = TableR * 0.94f / range, size = Mathf.Max(k, 2.1e-4f);
            Ship focus = Hud != null ? Hud.focus : null;
            float flick = 0.97f + 0.03f * Mathf.Sin(now * 53f);

            int stems = 0;
            for (int i = 0; i < ships.Count; i++)
            {
                Ship s = ships[i];
                if (!s.capital || s.spawn01 < 0.2f) continue;
                Mini m = null;
                for (int j = 0; j < minis.Count; j++) if (minis[j].ship == s) { m = minis[j]; break; }
                if (m == null) { m = MakeMini(s); minis.Add(m); }
                m.stamp = stamp;
                Vector3 p; float edge;
                Place(inv * (s.pos - own.pos) * k, out p, out edge);
                m.t.localPosition = p; m.t.localRotation = inv * s.rot; m.t.localScale = Vector3.one * size;
                // sinking ships break up into flicker and go out
                float want = !s.alive ? Mathf.Clamp01(1f - s.deadT / 3.5f) * (Mathf.PerlinNoise(now * 23f, s.id) > 0.42f ? 1f : 0.15f) : 1f;
                if (s.alive && s.lastHitTime > G.Time - 0.10f) want = 1.5f;
                if (s.alive && s.maxHull > 0f && s.hull / s.maxHull < 0.3f) want *= 0.65f + 0.35f * Mathf.PerlinNoise(now * 9f, s.id * 3.1f);
                m.show = M.Damp(m.show, want * edge * flick, 22f, dt);
                Material mat = s == own ? hOwn : s == focus ? hFocus : s.team == Team.Blue ? hBlue : hRed;
                mpb.SetFloat(idFade, m.show);
                for (int r = 0; r < m.r.Length; r++) { if (m.r[r].sharedMaterial != mat) m.r[r].sharedMaterial = mat; m.r[r].SetPropertyBlock(mpb); }
                if (s.alive && s != own && stems < 60)
                {
                    float h = p.y + HoloUp;
                    if (Mathf.Abs(h) > 0.004f) mx[stems++] = Matrix4x4.TRS(new Vector3(p.x, p.y - h * 0.5f, p.z), Quaternion.identity, new Vector3(0.0008f, Mathf.Abs(h), 0.0008f));
                }
            }
            for (int i = minis.Count - 1; i >= 0; i--)
                if (minis[i].stamp != stamp) { Object.Destroy(minis[i].go); minis.RemoveAt(i); }
            Batch(box, mGrid, stems);

            // footprints on the glass: a ring under every ship, a bright one under the designated target
            int n = 0;
            for (int i = 0; i < minis.Count; i++)
            {
                if (!minis[i].ship.alive || minis[i].ship == focus) continue;
                Vector3 p = minis[i].t.localPosition;
                float r = Mathf.Clamp(minis[i].ship.radius * size * 0.35f, 0.006f, 0.022f);
                mx[n++] = Matrix4x4.TRS(new Vector3(p.x, -HoloUp + 0.002f, p.z), Quaternion.identity, new Vector3(r, 1f, r));
            }
            Batch(ring, mGrid, n);
            n = 0;
            if (focus != null && focus.alive)
            {
                Vector3 p; float edge; Place(inv * (focus.pos - own.pos) * k, out p, out edge);
                float r = 0.026f + 0.004f * Mathf.Sin(now * 5f);
                mx[n++] = Matrix4x4.TRS(new Vector3(p.x, -HoloUp + 0.003f, p.z), Quaternion.identity, new Vector3(r, 1f, r));
                mx[n++] = Matrix4x4.TRS(p, Quaternion.identity, new Vector3(r * 1.5f, 1f, r * 1.5f));
            }
            Batch(ring, mAmber, n);

            // the line of the captain's sight
            n = 0;
            Vector3 aim = inv * (G.W.aimPoint - own.pos) * k;
            if (aim.sqrMagnitude > 1e-6f)
            {
                aim = Vector3.ClampMagnitude(aim, TableR * 0.93f);
                Quaternion q = Quaternion.LookRotation(aim.normalized);
                float len = aim.magnitude, step = 0.030f, off = Mathf.Repeat(now * 0.05f, step);
                for (float t = 0.045f + off; t < len && n < 24; t += step) mx[n++] = Matrix4x4.TRS(aim * (t / len), q, new Vector3(0.0011f, 0.0011f, 0.014f));
            }
            Batch(box, mAmber, n);

            // small craft and torpedoes
            for (int team = 0; team < 2; team++)
            {
                n = 0;
                for (int i = 0; i < ships.Count && n < 200; i++)
                {
                    Ship c = ships[i];
                    if (c.capital || !c.alive || (int)c.team != team || c.spawn01 < 0.6f) continue;
                    Vector3 p; float edge; Place(inv * (c.pos - own.pos) * k, out p, out edge);
                    if (edge < 1f) continue;
                    float z = c.cls == ShipClass.Bomber ? 0.0125f : 0.0095f;
                    mx[n++] = Matrix4x4.TRS(p, inv * c.rot, new Vector3(z, z, z));
                }
                Batch(dart, team == 0 ? mBlue : mRed, n);
            }
            // gunfire crossing the table
            var shots = G.W.shots;
            for (int team = 0; team < 2; team++)
            {
                n = 0;
                for (int i = 0; i < G.W.shotCount && n < 160; i++)
                {
                    ShotKind sk = shots[i].kind;
                    if ((sk != ShotKind.MainBolt && sk != ShotKind.Sanshiki) || (int)shots[i].team != team) continue;
                    Vector3 p; float edge; Place(inv * (shots[i].pos - own.pos) * k, out p, out edge);
                    if (edge < 1f) continue;
                    mx[n++] = Matrix4x4.TRS(p, Quaternion.LookRotation(inv * shots[i].vel), new Vector3(0.0013f, 0.0013f, 0.020f));
                }
                Batch(box, team == 0 ? mBlue : mRed, n);
            }

            // sparks inside after a heavy hit
            n = 0;
            for (int i = 0; i < sparkN; i++)
            {
                sparks[i].age += dt;
                if (sparks[i].age >= sparks[i].life) { sparks[i] = sparks[--sparkN]; i--; continue; }
                sparks[i].v += Vector3.down * (5.5f * dt); sparks[i].v *= Mathf.Exp(-0.8f * dt);
                sparks[i].p += sparks[i].v * dt;
                if (sparks[i].p.y < Floor + 0.02f) { sparks[i].p.y = Floor + 0.02f; sparks[i].v.y *= -0.35f; sparks[i].v.x *= 0.6f; sparks[i].v.z *= 0.6f; }
                float kk = 1f - sparks[i].age / sparks[i].life, sp = sparks[i].v.magnitude;
                if (sp < 1e-3f) continue;
                mx[n++] = holo.localToWorldMatrix.inverse * root.localToWorldMatrix * Matrix4x4.TRS(sparks[i].p, Quaternion.LookRotation(sparks[i].v / sp), new Vector3(0.0028f * kk, 0.0028f * kk, 0.004f + sp * 0.022f));
            }
            Batch(box, mWhite, n);
        }

        /// <summary>Clamps a point of the picture to the glass; edge = 1 inside, less when it had to be drawn in from beyond the rim.</summary>
        static void Place(Vector3 q, out Vector3 p, out float edge)
        {
            float m = Mathf.Sqrt(q.x * q.x + q.z * q.z), lim = TableR * 0.96f;
            edge = 1f;
            if (m > lim) { float f = lim / m; q.x *= f; q.z *= f; edge = 0.4f; }
            q.y = Mathf.Clamp(q.y, -HoloUp + 0.014f, 0.20f);
            p = q;
        }

        Mini MakeMini(Ship s)
        {
            var d = ModelLib.Load(Layouts.Model(s.team, s.cls));
            var m = new Mini { ship = s, go = new GameObject("Mini") };
            m.t = m.go.transform; m.t.SetParent(holo, false); m.go.layer = SeatCam.Layer;
            int n = d != null ? Mathf.Min(2, d.parts.Length) : 0;                               // plating and fittings; no lights
            m.r = new MeshRenderer[n];
            for (int i = 0; i < n; i++)
            {
                var g = new GameObject(d.parts[i].name) { layer = SeatCam.Layer };
                g.transform.SetParent(m.t, false); g.transform.localPosition = d.parts[i].pivot;
                g.AddComponent<MeshFilter>().sharedMesh = d.parts[i].mesh;
                var r = g.AddComponent<MeshRenderer>();
                r.sharedMaterial = hBlue; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                m.r[i] = r;
            }
            return m;
        }

        /// <summary>Draws the first n matrices of mx (given in the picture's own space).</summary>
        void Batch(Mesh mesh, Material mat, int n)
        {
            if (n <= 0) return;
            Matrix4x4 w = holo.localToWorldMatrix;
            for (int i = 0; i < n; i++) mx[i] = w * mx[i];
            Graphics.DrawMeshInstanced(mesh, 0, mat, mx, n, null, ShadowCastingMode.Off, false, SeatCam.Layer);
        }

        void Sparks(int n)
        {
            // from the overhead cables, the header or a console
            Vector3 at = rng.Chance(0.6f) ? new Vector3(rng.Range(-1.3f, 1.3f), 0.92f, rng.Range(0.6f, 1.9f)) : new Vector3(rng.Chance(0.5f) ? 1.9f : -1.9f, rng.Range(-0.9f, 0.8f), rng.Range(0.9f, 1.7f));
            Vector3 away = new Vector3(-at.x * 0.6f, -0.4f, -0.8f).normalized;
            for (int i = 0; i < n && sparkN < sparks.Length; i++)
                sparks[sparkN++] = new Spk { p = at, v = (away + rng.OnSphere() * 0.9f) * rng.Range(0.8f, 3.4f), life = rng.Range(0.35f, 1.1f) };
            sparkAt = at; sparkL = 1f;
        }
        Vector3 sparkAt; float sparkL;

        // ───────────── light ─────────────
        void Lamps(Ship s, float now, float dt)
        {
            int n = 0;
            bool danger = Danger(s);
            float beat = danger ? 0.35f + 0.65f * Mathf.Pow(0.5f + 0.5f * Mathf.Sin(now * 5.2f), 2f) : 1f;
            float cut = lurch > 0.55f ? 0.55f + 0.45f * Mathf.PerlinNoise(now * 19f, 4.4f) : 1f;       // the lamps dip when she takes a heavy blow
            // battle lighting: dim warm lamps with a little red forward, the table's cyan from below, whatever comes in through the glass
            LampAt(ref n, new Vector3(0f, -0.40f, 1.26f), 2.1f, new Color(0.24f, 0.72f, 1f) * (1.5f * cut));
            Color fwd = danger ? new Color(1f, 0.13f, 0.06f) * 2.6f : new Color(1f, 0.82f, 0.66f) * 1.8f;
            LampAt(ref n, new Vector3(-1.05f, 0.86f, 0.90f), 3.4f, fwd * (beat * cut));
            LampAt(ref n, new Vector3(1.05f, 0.86f, 0.90f), 3.4f, fwd * (beat * cut));
            // the lamp over the captain's shoulder: it is what shows the backs of the crew and the fronts of their consoles
            LampAt(ref n, new Vector3(0f, 0.90f, -1.10f), 5.4f, new Color(0.96f, 0.90f, 0.80f) * (3.6f * cut));
            LampAt(ref n, new Vector3(2.66f, -0.62f, -2.20f), 1.7f, new Color(1f, 0.78f, 0.50f) * 2.4f);
            LampAt(ref n, new Vector3(-2.50f, -0.70f, -1.95f), 1.8f, new Color(0.46f, 0.95f, 0.72f) * 0.9f);
            LampAt(ref n, new Vector3(0f, 0.42f, -2.46f), 2.4f, new Color(1f, 0.80f, 0.56f) * (2.2f * cut));                // the caged lamp over the door aft
            Backdrop bd = Gfx.Cur;
            Color amb = bd != null ? bd.ambSky * 1.1f + Shader.GetGlobalColor("_StarFillCol") * 0.35f : Color.gray * 0.1f;
            Shader.SetGlobalColor(idRoom, amb + new Color(0.170f, 0.184f, 0.206f));
            sparkL = Mathf.Max(0f, sparkL - dt * 4.5f);
            if (sparkL > 0f) LampAt(ref n, sparkAt, 2.6f, new Color(1f, 0.82f, 0.55f) * (5f * sparkL * Mathf.PerlinNoise(now * 41f, 1.1f)));
            Shader.SetGlobalVectorArray(idLampPos, lampPos); Shader.SetGlobalVectorArray(idLampCol, lampCol); Shader.SetGlobalFloat(idLampN, n);
            for (int i = 0; i < lit.Count; i++) { lit[i].SetVector(SeatCam.IdBlastDir, SeatCam.BlastDir); lit[i].SetColor(SeatCam.IdBlastCol, SeatCam.BlastCol); }
        }
        void LampAt(ref int n, Vector3 at, float reach, Color c)
        {
            Vector3 w = root.TransformPoint(at);
            lampPos[n] = new Vector4(w.x, w.y, w.z, reach); lampCol[n] = new Vector4(c.r, c.g, c.b, 1f); n++;
        }
    }
}
