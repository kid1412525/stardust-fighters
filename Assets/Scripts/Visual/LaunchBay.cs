using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Star
{
    /// <summary>
    /// The hall inside the flagship from which the player's fighter is shot out: Models/B_Bay put together from its parts, with parked machines, the
    /// cradle on its rails, signals, steam. The logic says where the hall is and where on the rails the fighter stands (World.hall…); this draws it while
    /// the camera is inside. Meanwhile the flagship's own hull is left out of the picture (it would stand in the way) and the light that casts shadows
    /// plays the part of the lamps. Hall space: x right, y up, z outward, origin in the middle of the mouth (same numbers as Tools/blender/launchbay.py).
    /// </summary>
    public sealed class LaunchBay
    {
        public static LaunchBay I;
        /// <summary>The flagship is drawn on this layer, so that she can be left out while the camera is inside her.</summary>
        public const int ShipLayer = 21;
        /// <summary>The camera is in the hall.</summary>
        public bool On { get; private set; }

        const float Deck = -2.4f, Side = 27f, Lane = 10.5f, LampY = 5.62f, Stop = 1.05f, Haze = 0.0052f;
        const int Cells = 14;
        static readonly string[] Suffix = { "Deck", "Lines", "Metal", "Cool", "Warm", "Guide", "Signal", "Name" };
        static readonly int idM = Shader.PropertyToID("_StarBayM"), idA = Shader.PropertyToID("_StarBayA"), idB = Shader.PropertyToID("_StarBayB"), idSun = Shader.PropertyToID("_StarBaySun"),
                            idSky = Shader.PropertyToID("_StarBaySky"), idPierce = Shader.PropertyToID("_Pierce"), idColor = Shader.PropertyToID("_Color");

        readonly GameObject go; readonly Transform root, cradle;
        readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();
        readonly Material ring, curtain;
        readonly Rng rng = new Rng(515);
        sealed class Man { public Transform root, head, gear; public Vector3 at; public float yaw, look, seed; public bool waves; }
        readonly List<Man> men = new List<Man>();
        float wave, go01, lamp = 1f, burner, pierce, steam, prevZ, idle;
        bool stopped, settled;

        public LaunchBay()
        {
            I = this;
            go = new GameObject("Launch hall"); root = go.transform;
            Object.DontDestroyOnLoad(go);
            Material paint = Mats.NewHull(0, 3.2f, 0f, 0.42f, 34f), deck = Mats.NewHull(0, 3.0f, 0.55f, 1.05f, 74f), lines = Mats.NewHull(0, 3f, 0f, 0.50f, 40f), metal = Mats.NewHull(0, 1.2f, 0f, 0.95f, 62f);
            Mats.SetDetail(paint, 2.6f, 0.09f, 0.34f); Mats.SetDetail(deck, 3.4f, 0.06f, 0.62f, 0.3f); Mats.SetDetail(lines, 1.9f, 0.32f, 0.55f); Mats.SetDetail(metal, 1.6f, 0.06f, 0.34f);
            foreach (var m in new[] { paint, deck, lines, metal }) { m.SetFloat("_Wood", 0f); m.SetFloat("_Rim", 0f); m.SetFloat("_Wear", m == deck ? 0.5f : 0.35f); }
            deck.SetFloat("_Bump", 0.5f);
            mats[""] = paint; mats["Deck"] = deck; mats["Lines"] = lines; mats["Metal"] = metal;
            mats["Cool"] = Mats.NewGlow(new Color(0.86f, 0.95f, 1f), 6.5f); mats["Warm"] = Mats.NewGlow(new Color(1f, 0.80f, 0.55f), 5.5f);
            mats["Guide"] = Mats.NewGlow(new Color(0.55f, 0.84f, 1f), 6f, 4); mats["Guide"].SetFloat("_ZWrite", 1f);
            mats["Signal"] = Mats.NewGlow(Color.white, 6f, 5); mats["Name"] = Mats.NewGlow(new Color(1f, 0.86f, 0.62f), 1.7f);
            foreach (string k in new[] { "Guide", "Signal" })                       // solid lamps, not flames
            {
                Material m = mats[k];
                m.SetFloat("_Src", (float)BlendMode.One); m.SetFloat("_Dst", (float)BlendMode.Zero); m.SetFloat("_ZWrite", 1f); m.SetFloat("_Cull", (float)CullMode.Back); m.renderQueue = (int)RenderQueue.Geometry;
            }
            ring = Mats.NewGlow(new Color(1f, 0.10f, 0.05f), 4.5f);

            for (int k = 0; k < Cells; k++) Put("Cell", root, new Vector3(0f, 0f, -8f * k - 4f), 0f, false);
            for (int k = 0; k < 7; k++)
            {
                float z = -16f * k - 12f;
                Put("Pillar", root, new Vector3(Lane, 0f, z), 0f, true); Put("Pillar", root, new Vector3(-Lane, 0f, z), 180f, true);
                Put("No" + (k + 1), root, new Vector3(Lane, 0f, z), 0f, false); Put("No" + (k + 1), root, new Vector3(-Lane, 0f, z), 0f, false);
            }
            Put("Mouth", root, Vector3.zero, 0f, false); Put("Back", root, new Vector3(0f, 0f, -8f * Cells), 0f, false);
            Put("Bridge", root, new Vector3(0f, 0f, -20f), 0f, false); Put("Deckmark", root, new Vector3(0f, 0f, -58f), 0f, false);
            string[] kit = { "KitA", "KitB", "KitC", "KitD", "KitC", "KitD", "KitA", "KitB" };
            for (int i = 0; i < 8; i++) Put(kit[i], root, new Vector3(i < 4 ? Side : -Side, 0f, i < 4 ? -20f - 16f * i : -28f - 16f * (i - 4)), i < 4 ? 0f : 180f, true);
            Put("Trolley", root, new Vector3(12.4f, 0f, -58f), -14f, true); Put("Steps", root, new Vector3(-13f, 0f, -52f), 60f, true); Put("Tractor", root, new Vector3(12.8f, 0f, -40f), 24f, true);
            var cold = MatSet.Small(0); cold.glow = Mats.NewGlow(Color.white, 0.02f);                 // (its motor is not lit)
            Model("B_Torpedo", new Vector3(12.4f, Deck + 1.02f, -58f), -14f, cold);
            for (int i = 0; i < 6; i++)
            {
                string m = i < 2 ? "B_Fighter" : i < 4 ? "B_Interceptor" : "B_Bomber";
                float s = (i & 1) == 0 ? 1f : -1f, yaw = (i < 4 ? -32f : -24f) * s;
                var at = new Vector3((i < 2 ? 18.8f : i < 4 ? 18.6f : 19.5f) * s, 0f, new[] { -60f, -58f, -42f, -40f, -22f, -20f }[i]);
                Put("Trestle", root, at, yaw, true);
                at.y = Deck + (i < 2 ? 2.32f : i < 4 ? 2.07f : 3.05f);
                var parked = MatSet.Craft(m, 0); parked.glow = cold.glow;   // (nor are the motors of the parked machines)
                Model(m, at, yaw, parked);
            }
            // the deck hands (Tools/blender/crew.py): the launching officer down on one knee, the others clear of the wings
            Hand("Crew_DeckShoot", -5.6f, -60.5f, 4f, false); Hand("Crew_DeckEars", 9.3f, -65f, -66f, false); Hand("Crew_DeckWand", -9.2f, -45f, 158f, true);
            Hand("Crew_DeckBoard", 9.6f, -47.5f, -128f, false); Hand("Crew_DeckEars", -9.4f, -27f, 118f, false); Hand("Crew_DeckBoard", -14.6f, -62f, 62f, false);
            cradle = new GameObject("Cradle").transform; cradle.SetParent(root, false);
            Put("Cradle", cradle, Vector3.zero, 0f, true);

            curtain = new Material(Mats.ShCurtain); curtain.SetColor(idColor, Mats.TeamGlow[0]);
            var q = new Mesh { name = "Curtain" };
            q.vertices = new[] { new Vector3(-14.6f, -2.5f, 0f), new Vector3(14.6f, -2.5f, 0f), new Vector3(14.6f, 5.4f, 0f), new Vector3(-14.6f, 5.4f, 0f) };
            q.uv = new[] { new Vector2(-14.6f, -2.5f), new Vector2(14.6f, -2.5f), new Vector2(14.6f, 5.4f), new Vector2(-14.6f, 5.4f) };
            q.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            q.RecalculateBounds();
            Add("Curtain", q, curtain, root, new Vector3(0f, 0f, 0.12f), 0f, false);
            go.SetActive(false);
            Shader.SetGlobalVector(idA, Vector4.zero); Shader.SetGlobalVector(idB, Vector4.zero);
        }

        static MeshRenderer Add(string name, Mesh mesh, Material mat, Transform under, Vector3 at, float yaw, bool shadow)
        {
            var g = new GameObject(name);
            g.transform.SetParent(under, false); g.transform.localPosition = at; g.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = g.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat; r.shadowCastingMode = shadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
            r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return r;
        }

        /// <summary>Places a part of the model: the piece of that name and those called name + suffix, each in the material the suffix stands for.</summary>
        void Put(string name, Transform under, Vector3 at, float yaw, bool shadow)
        {
            ModelData d = ModelLib.Load("B_Bay");
            if (d == null) return;
            for (int i = 0; i < d.parts.Length; i++)
            {
                string n = d.parts[i].name;
                if (!n.StartsWith(name, System.StringComparison.Ordinal)) continue;
                string s = n.Substring(name.Length);
                if (s.Length > 0 && System.Array.IndexOf(Suffix, s) < 0) continue;
                Material m = s == "Signal" && name == "Mouth" ? ring : mats[s];
                Add(n, d.parts[i].mesh, m, under, at, yaw, shadow && d.parts[i].mat != 2);
            }
        }

        void Model(string name, Vector3 at, float yaw, MatSet set)
        {
            ModelInst m = ModelLib.Spawn(name, root, set);
            m.root.localPosition = at; m.root.localRotation = Quaternion.Euler(0f, yaw, 0f);
            var pilot = m.Part("Pilot"); if (pilot != null) pilot.gameObject.SetActive(false);
        }

        static Material cloth, skin, kit;
        void Hand(string model, float x, float z, float yaw, bool waves)
        {
            if (cloth == null)
            {
                cloth = Mats.NewHull(0, 20f, 0f, 0.06f, 10f); skin = Mats.NewHull(0, 20f, 0f, 0.16f, 16f); kit = Mats.NewHull(0, 20f, 0f, 0.45f, 36f);
                foreach (var m in new[] { cloth, skin, kit }) { m.SetFloat("_Wood", 0f); m.SetFloat("_Wear", 0f); m.SetFloat("_Bump", 0f); m.SetFloat("_Rim", 0f); m.SetFloat("_Local", 0f); }
            }
            ModelInst i = ModelLib.Spawn(model, root, new MatSet(cloth, kit, kit, kit));
            if (i == null || i.go == null) return;
            var a = new Man { root = i.root, head = i.Part("Head"), gear = i.Part("HeadGear"), at = new Vector3(x, Deck, z), yaw = yaw, waves = waves, seed = men.Count * 3.7f };
            if (a.head != null) a.head.GetComponent<MeshRenderer>().sharedMaterial = skin;
            a.root.localPosition = a.at; a.root.localRotation = Quaternion.Euler(0f, yaw, 0f);
            men.Add(a);
        }
        /// <summary>They follow the machine with their eyes; the man with the wands never quite stands still.</summary>
        void Watch(float z, float dt)
        {
            for (int i = 0; i < men.Count; i++)
            {
                Man m = men[i];
                float yaw = m.waves && G.W.landing ? 14f : m.yaw;                    // (he faces the machine he brings in)
                float want = Mathf.DeltaAngle(yaw, Mathf.Atan2(-m.at.x, z + 2f - m.at.z) * Mathf.Rad2Deg);
                want = Mathf.Abs(want) > 128f ? 0f : Mathf.Clamp(want, -58f, 58f);
                m.look = M.Damp(m.look, want, 5f, dt);
                Quaternion q = Quaternion.Euler(Mathf.Sin(G.Time * 0.9f + m.seed) * 2f, m.look, 0f);
                if (m.head != null) m.head.localRotation = q;
                if (m.gear != null) m.gear.localRotation = q;
                float sway = m.waves ? Mathf.Sin(G.Time * 4.6f) * 6f : Mathf.Sin(G.Time * 0.7f + m.seed) * 0.8f;
                m.root.localRotation = Quaternion.Euler(0f, yaw + sway, 0f);
            }
        }

        void Switch(bool on, Ship flagship)
        {
            On = on;
            go.SetActive(on);
            if (on)
            {
                Views.I?.SetLayer(flagship, ShipLayer);
                wave = go01 = burner = steam = idle = 0f; lamp = 1f; pierce = -1f; stopped = G.W.landing; settled = false; prevZ = G.W.hallZ;
            }
            else { Shader.SetGlobalVector(idA, Vector4.zero); Shader.SetGlobalVector(idB, Vector4.zero); }
            Gfx.HallLight(on, G.W.hallRot);
        }

        /// <summary>Called by the camera rig when the camera of this frame stands. riding = the shot follows the fighter down the rails, seat = from its cockpit.</summary>
        public void Tick(bool riding, bool seat, Vector3 cam, Ship craft, float dt)
        {
            World w = G.W;
            bool want = riding && w.hallOn && craft != null && craft.alive;
            if (want) want = (Quaternion.Inverse(w.hallRot) * (cam - w.hallPos)).z < (seat ? 3f : 0.4f);
            if (want != On) Switch(want, w.flagship);
            if (!want) return;
            float z = w.hallZ, speed = (z - prevZ) / Mathf.Max(dt, 1e-4f); prevZ = z;
            bool land = w.landing, away = !land && w.hallHold >= 1f;
            root.SetPositionAndRotation(w.hallPos, w.hallRot);
            Gfx.HallLight(true, w.hallRot);

            // the cradle carries the fighter to the end of the rails and runs into the buffers
            cradle.localPosition = new Vector3(0f, 0f, land ? -50f : Mathf.Min(z, Stop));
            Watch(z, dt);
            Vector3 drift = w.flagship != null ? w.flagship.vel : Vector3.zero;
            if (!stopped && z > Stop)
            {
                stopped = true;
                // a spray of steel sparks off the buffers: many, fine, each its own length
                for (int i = 0; i < 90; i++)
                {
                    float v_ = Mathf.Pow(rng.Value, 1.8f);
                    Fx.I.Emit(Fx.Spark, w.hallPos + w.hallRot * new Vector3((i & 1) == 0 ? 1.25f : -1.25f, Deck + 0.4f, 3.9f), drift + w.hallRot * new Vector3(rng.Range(-11f, 11f) * (0.4f + v_), rng.Range(0.5f, 12f) * (0.5f + v_), rng.Range(4f, 16f) + 62f * v_), rng.Range(0.020f, 0.055f), rng.Range(0.18f, 0.75f), rng.Chance(0.4f) ? new Color32(255, 226, 170, 255) : new Color32(255, 178, 92, 255), rng.Range(3f, 7f), 0f, 1.9f, 0f, 0.030f);
                }
            }

            // signals, guide lamps, the lamps sagging as the catapult draws its power
            go01 = land ? 1f : away ? Mathf.MoveTowards(go01, 1f, dt / 0.07f) : 0f;
            wave += dt * (land ? -62f : Mathf.Lerp(46f, 150f, go01));                 // (coming home the lights run inward)
            float sag = away ? Mathf.Exp(-(idle += dt) * 5.5f) : 0f;
            lamp = 1f - 0.42f * sag * (0.75f + 0.25f * Mathf.Sin(idle * 90f));
            burner = M.Damp(burner, land ? 0.10f + 0.030f * Mathf.Abs(speed) : away ? 3.0f : 0.22f + 0.85f * w.hallHold * w.hallHold, away ? 16f : 7f, dt);
            ring.SetColor(idColor, Color.Lerp(new Color(1f, 0.10f, 0.05f), new Color(0.14f, 1f, 0.34f), go01));
            if ((land ? z < 6f : z > -7f) && pierce < 0f) pierce = 0f;
            else if (pierce >= 0f) pierce += dt;
            curtain.SetVector(idPierce, new Vector4(0f, 0f, pierce, 0f));

            Backdrop b = Gfx.Cur;
            Shader.SetGlobalMatrix(idM, Matrix4x4.TRS(w.hallPos, w.hallRot, Vector3.one).inverse);
            Shader.SetGlobalVector(idA, new Vector4(1f, lamp, burner * (0.94f + 0.06f * Mathf.Sin(G.Time * 61f)), !land ? z - 7.4f : seat ? z - 8f : z + 10f));
            Shader.SetGlobalVector(idB, new Vector4(wave, land ? 1.35f : away ? 1f + go01 : w.hallHold * 0.999f, Mathf.SmoothStep(1f, 0f, (z + 5f) / 8f), Haze));
            Vector3 sun = Quaternion.Inverse(w.hallRot) * b.sunDir.normalized;
            Shader.SetGlobalVector(idSun, new Vector4(sun.x, sun.y, sun.z, 0f));
            Shader.SetGlobalColor(idSky, b.ambSky * 1.4f + Gfx.PlanetShine * 0.7f);

            if (shotFile != null && land && --shotWait == 0) { Shoot(shotFile); shotFile = null; }

            // halos: the lamps ahead, the signals over the track
            Vector3 lc = Quaternion.Inverse(w.hallRot) * (cam - w.hallPos);
            for (int k = 0; k < Cells; k++)
            {
                float lz = -8f * k - 8f;
                if (lz < lc.z - 2f || lz > lc.z + 78f) continue;
                Halo(new Vector3(5.2f, LampY, lz), 2.7f, new Color(0.72f, 0.88f, 1f), 0.42f * lamp); Halo(new Vector3(-5.2f, LampY, lz), 2.7f, new Color(0.72f, 0.88f, 1f), 0.42f * lamp);
                Halo(new Vector3(18f, LampY, lz), 2.7f, new Color(1f, 0.76f, 0.46f), 0.36f * lamp); Halo(new Vector3(-18f, LampY, lz), 2.7f, new Color(1f, 0.76f, 0.46f), 0.36f * lamp);
            }
            Color sc = Color.Lerp(new Color(1f, 0.16f, 0.08f), new Color(0.2f, 1f, 0.42f), go01);
            for (int i = 0; i < 6 && lc.z < -21f; i++)
            {
                int q = i % 3; float at = 0.30f * (2 - q) + 0.07f;
                if (land || w.hallHold > at) Halo(new Vector3((3.50f + 0.85f * q) * (i < 3 ? 1f : -1f), 5.45f, -20.4f), 1.9f, sc, 0.55f);
            }

            // steam from the slot: a breath now and then while she waits, a white tail behind the shuttle once it runs
            if (land)
            {
                // she brakes on jets at the nose; as she settles the cradle takes her weight with a long breath
                float brake = Mathf.Clamp01((Mathf.Abs(speed) - 3f) / 26f) * (z < 12f ? 1f : 0f);
                steam += dt * 46f * brake;
                if (!settled && z < -47.5f)
                {
                    settled = true;
                    for (int i = 0; i < 34; i++)
                    {
                        float a = rng.Range(0f, 6.283f), r = rng.Range(0.8f, 2.6f);
                        Fx.I.Emit(Fx.Smoke, w.hallPos + w.hallRot * new Vector3(Mathf.Cos(a) * r, Deck + rng.Range(0.1f, 0.7f), z + Mathf.Sin(a) * r * 1.6f), drift + w.hallRot * new Vector3(Mathf.Cos(a) * rng.Range(2f, 7f), rng.Range(0.2f, 1.6f), Mathf.Sin(a) * rng.Range(2f, 7f)), rng.Range(0.5f, 0.9f), rng.Range(0.8f, 1.7f), new Color32(208, 214, 222, 92), 0f, rng.Range(1.6f, 3.0f), 2.2f, rng.Range(-0.8f, 0.8f));
                    }
                }
                while (steam >= 1f)
                {
                    steam -= 1f;
                    float sd = rng.Chance(0.5f) ? 1f : -1f;
                    Fx.I.Emit(Fx.Smoke, craft.pos + craft.rot * new Vector3(sd * 1.15f, -0.55f, 2.6f), craft.vel + craft.rot * new Vector3(sd * rng.Range(0.5f, 3f), rng.Range(-3.5f, -0.5f), rng.Range(9f, 19f)), rng.Range(0.16f, 0.28f), rng.Range(0.30f, 0.60f), new Color32(214, 222, 232, 120), 0f, rng.Range(2.4f, 4.2f), 2.6f, rng.Range(-1f, 1f));
                }
            }
            else steam += away ? Mathf.Abs(speed) * dt / 1.9f : dt * 9f;
            while (steam >= 1f)
            {
                steam -= 1f;
                if (z > 2f) continue;
                float x = rng.Range(-0.35f, 0.35f), back = away ? rng.Range(-2.5f, 2.5f) : rng.Range(-3.6f, 3.2f);
                Vector3 p = w.hallPos + w.hallRot * new Vector3(away ? x : (rng.Chance(0.5f) ? 1.7f : -1.7f), Deck + 0.2f, Mathf.Min(z, Stop) + back);
                Vector3 v = drift + w.hallRot * (away ? new Vector3(rng.Range(-3.4f, 3.4f), rng.Range(1.2f, 4.6f), rng.Range(4f, 16f)) : new Vector3(rng.Range(0.3f, 1.6f) * Mathf.Sign(x), rng.Range(0.5f, 1.6f), rng.Range(-0.6f, 0.6f)));
                Fx.I.Emit(Fx.Smoke, p, v, away ? rng.Range(0.9f, 1.5f) : rng.Range(0.35f, 0.6f), away ? rng.Range(0.8f, 1.5f) : rng.Range(0.7f, 1.2f), new Color32(205, 212, 220, (byte)(away ? 105 : 62)), 0f, away ? rng.Range(2.6f, 4.4f) : 1.4f, 1.6f, rng.Range(-0.8f, 0.8f));
            }
            if (away && !stopped && speed > 45f && rng.Chance(Mathf.Min(1f, dt * 60f)))
                for (int i = 0; i < 3; i++)
                    Fx.I.Emit(Fx.Spark, w.hallPos + w.hallRot * new Vector3((i & 1) == 0 ? 1.25f : -1.25f, Deck + 0.18f, z - 3.2f), drift + w.hallRot * new Vector3(rng.Range(-4f, 4f), rng.Range(0.5f, 6f), speed * rng.Range(0.15f, 0.6f)), 0.10f, rng.Range(0.15f, 0.4f), new Color32(255, 190, 110, 255), 3.6f, 0f, 1.2f, 0f, 0.028f);
        }

        // ── the picture of the hall for the mouths in the ships' sides (Mouth.shader): taken once with -hallshot <file.png>, kept as Resources/Space/Hall.png ──
        static string shotFile = Shot(); int shotWait = 8;
        static string Shot() { var a = System.Environment.GetCommandLineArgs(); int i = System.Array.IndexOf(a, "-hallshot"); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }

        /// <summary>From where a pilot comes in (Eye) toward the far end: four square views, put together into one wide picture whose middle is finest. Light, not colours: c / (1 + c), sRGB.</summary>
        void Shoot(string file)
        {
            const int N = 3072, W = 2048, H = 1024, Sub = 3;
            Vector3 eye = new Vector3(0f, 2.3f, 3f);
            float[] yaw = { 0f, 0f, 62f, -62f }, fov = { 62f, 118f, 118f, 118f };
            var g = new GameObject("Hall camera"); var cam = g.AddComponent<Camera>(); cam.CopyFrom(Gfx.Cam); cam.enabled = false;
            cam.cullingMask &= ~((1 << SeatCam.Layer) | (1 << ShipLayer)); cam.nearClipPlane = 0.05f; cam.farClipPlane = 400f; cam.aspect = 1f; cam.allowHDR = true; cam.allowMSAA = true;
            var d = cam.GetUniversalAdditionalCameraData(); d.renderType = CameraRenderType.Base; d.renderPostProcessing = false; d.renderShadows = true; d.antialiasing = AntialiasingMode.None;
            foreach (Transform c in root) if (c.name == "Curtain") c.gameObject.SetActive(false);
            var rt = new RenderTexture(N, N, 32, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear) { antiAliasing = 4 };
            var tex = new Texture2D(N, N, TextureFormat.RGBAHalf, false, true); cam.targetTexture = rt;
            var sum = new Color[W * H]; var got = new byte[W * H];
            for (int v = 0; v < yaw.Length; v++)
            {
                Quaternion rot = Quaternion.Euler(0f, 180f + yaw[v], 0f), inv = Quaternion.Inverse(rot); float tan = Mathf.Tan(fov[v] * 0.5f * Mathf.Deg2Rad), edge = 1f - 4f / N;
                cam.fieldOfView = fov[v]; cam.transform.SetPositionAndRotation(root.TransformPoint(eye), root.rotation * rot);
                cam.Render();
                RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, N, N), 0, 0, false); RenderTexture.active = null;
                var px = tex.GetPixels();
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        if (got[y * W + x] != 0) continue;
                        Color s = Color.clear; bool all = true;
                        for (int k = 0; k < Sub * Sub && all; k++)
                        {
                            Vector3 r = inv * new Vector3(Open((x + (k % Sub + 0.5f) / Sub) / W * 2f - 1f, 0.25f) * 4.8f, Open((y + (k / Sub + 0.5f) / Sub) / H * 2f - 1f, 0.35f) * 1.6f, -1f);
                            float a = r.x / (Mathf.Max(r.z, 1e-3f) * tan), b = r.y / (Mathf.Max(r.z, 1e-3f) * tan);
                            if (r.z < 1e-3f || Mathf.Abs(a) > edge || Mathf.Abs(b) > edge) { all = false; break; }
                            float fx = (a * 0.5f + 0.5f) * N - 0.5f, fy = (b * 0.5f + 0.5f) * N - 0.5f; int ix = (int)fx, iy = (int)fy; fx -= ix; fy -= iy;
                            s += Color.LerpUnclamped(Color.LerpUnclamped(px[iy * N + ix], px[iy * N + ix + 1], fx), Color.LerpUnclamped(px[(iy + 1) * N + ix], px[(iy + 1) * N + ix + 1], fx), fy);
                        }
                        if (!all) continue;
                        got[y * W + x] = 1; sum[y * W + x] = s / (Sub * Sub);
                    }
            }
            var pic = new Texture2D(W, H, TextureFormat.RGB24, false, false); int none = 0;
            for (int i = 0; i < sum.Length; i++)
            {
                if (got[i] == 0) none++;
                Color c = sum[i]; sum[i] = new Color(c.r / (1f + c.r), c.g / (1f + c.g), c.b / (1f + c.b), 1f).gamma;
            }
            pic.SetPixels(sum); System.IO.File.WriteAllBytes(file, pic.EncodeToPNG());
            Debug.Log("[Star] picture of the hall written, texels without a view: " + none);
            foreach (Transform c in root) if (c.name == "Curtain") c.gameObject.SetActive(true);
            cam.targetTexture = null; Object.Destroy(rt); Object.Destroy(tex); Object.Destroy(pic); Object.Destroy(g);
        }
        static float Open(float s, float q) { float a = Mathf.Abs(s); return Mathf.Sign(s) * a * q / (1f + q - a); }

        void Halo(Vector3 at, float size, Color c, float k) { Fx.I.Sprite(Fx.Glow, root.TransformPoint(at), size, c, k); }
    }
}
