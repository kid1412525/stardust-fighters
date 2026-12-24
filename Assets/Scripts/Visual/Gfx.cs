using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Star
{
    /// <summary>One battlefield's look: sun, nebula, planet.</summary>
    public class Backdrop
    {
        public Vector3 sunDir; public Color sun; public float sunSize = 1f, sunIntensity = 1.7f;
        public Color nebA, nebB, nebC, band; public float nebScale = 1.6f, nebAmount = 0.6f; public Vector3 bandAxis; public Vector3 seed;
        public Color ambSky, ambGround, rim;
        public int planetType; public Color pA, pB, pC, atmo; public Vector3 planetDir; public float planetDeg, bands = 9f, ringTilt; public bool ring; public bool spot; public Vector3 axis = Vector3.up;
        public bool moon; public Vector3 moonDir; public float moonDeg;
        // rocks drifting beyond the battle: how many are drawn one by one, how much grit between them, how far they stray from the plane of their orbits;
        // the great ones are placed by hand (which rock, azimuth and height in degrees from the fleet's heading, distance and size in km)
        public int rocks, grit; public float stray = 0.09f; public float[][] giants;
        public bool phobos;                                                  // the moon is a rock, not a globe
        public Vector3 nebDir = Vector3.forward; public float nebAside;      // the clouds lie on this side of the sky (0 = all round, 1 = only there)
        public float zodi = 0.012f;                                          // sunlit dust between the planets
        // photographed maps (Resources/Space): surface, which map longitude faces the fleet (deg), contrast / saturation / brightness
        public string map; public float mapLon; public Vector3 mapGain = new Vector3(1f, 1f, 1f); public bool ringMap;
        // the real Milky Way: where its centre stands, brightness
        public Vector3 galaxy = Vector3.forward; public float galaxyK = 0.30f;
    }

    /// <summary>Camera rig, sun, sky, backdrop and post-processing.</summary>
    public static class Gfx
    {
        public static Camera Cam;
        public static Transform CamT;
        public static Light Sun;
        public static float T;                    // visual time (follows game time)
        public static Vector3 CamVel;
        public static float ShakeScale = 1f;
        public static int QualityLevel = 2;
        public static Backdrop Cur;
        public static readonly Backdrop[] Backdrops = new Backdrop[6];   // 0..4 missions, 5 title

        static Volume volume;
        static Bloom bloom; static Vignette vignette; static ColorAdjustments grade; static ChromaticAberration chroma;
        static FilmGrain grain; static Tonemapping tone; static MotionBlur blur; static LensDistortion lens;

        static Material skyMat, planetMat, haloMat, ringMat, moonMat;
        static RenderTexture nebCube; static int bakeFace = 6; static float nebFade;
        const float HaloK = 0.11f, RingScale = 4.6f;
        static Transform skyT, planetT, haloT, ringT, moonT;
        struct Adrift { public Transform t; public Vector3 axis; public float rate; }
        static readonly System.Collections.Generic.List<Adrift> rocks = new System.Collections.Generic.List<Adrift>();
        static readonly Matrix4x4[][] grit = new Matrix4x4[4][];

        // rig state
        static Vector3 pos, lastPos, offset, upVec = Vector3.up, fromPos;
        static Quaternion rot = Quaternion.identity, fromRot = Quaternion.identity;
        static float fov = 50f, trauma, blend = 1f, orbit, deathHold;
        static float scopeK, speedKick, lastBoost;
        /// <summary>0..1: how far the view has moved into the gun director's telescope.</summary>
        public static float ScopeK => scopeK;
        static int lastKind = -1;
        static Ship lastSubject;
        static Vector3 lastSubjectPos, fromRel; static bool rel;                  // a change of shot that stays with the same machine is blended in its own frame
        /// <summary>Light the planet throws on the battle.</summary>
        public static Color PlanetShine;
        const float PlanetDist = 30000f, BridgeFov = 62f;

        static readonly int idSky = Shader.PropertyToID("_StarAmbSky"), idGround = Shader.PropertyToID("_StarAmbGround"), idRim = Shader.PropertyToID("_StarRimCol"),
            idFillC = Shader.PropertyToID("_StarFillCol"), idFillD = Shader.PropertyToID("_StarFillDir"), idSunD = Shader.PropertyToID("_StarSunDir"),
            idSunC = Shader.PropertyToID("_StarSunCol"), idTime = Shader.PropertyToID("_StarTime");

        public static void Init()
        {
            BuildBackdrops();
            var cgo = new GameObject("Camera");
            Object.DontDestroyOnLoad(cgo);
            Cam = cgo.AddComponent<Camera>();
            CamT = cgo.transform;
            cgo.tag = "MainCamera";
            Cam.fieldOfView = fov; Cam.nearClipPlane = 1.2f; Cam.farClipPlane = 70000f;
            Cam.clearFlags = CameraClearFlags.SolidColor; Cam.backgroundColor = Color.black;
            Cam.allowHDR = true;
            cgo.AddComponent<AudioListener>();
            var cd = Cam.GetUniversalAdditionalCameraData();
            if (cd != null) { cd.renderPostProcessing = true; cd.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing; cd.antialiasingQuality = AntialiasingQuality.High; cd.dithering = true; }
            G.Cam = Cam;

            var lgo = new GameObject("Sun");
            Object.DontDestroyOnLoad(lgo);
            Sun = lgo.AddComponent<Light>();
            Sun.type = LightType.Directional; Sun.shadows = LightShadows.Soft; Sun.shadowStrength = 0.92f;
            Sun.shadowBias = 1.0f; Sun.shadowNormalBias = 1.2f;

            var vgo = new GameObject("PostFx");
            Object.DontDestroyOnLoad(vgo);
            volume = vgo.AddComponent<Volume>();
            volume.isGlobal = true; volume.priority = 10f;
            var p = ScriptableObject.CreateInstance<VolumeProfile>();
            volume.profile = p;
            bloom = p.Add<Bloom>(true); bloom.threshold.Override(1.0f); bloom.intensity.Override(1.15f); bloom.scatter.Override(0.74f); bloom.highQualityFiltering.Override(true);
            tone = p.Add<Tonemapping>(true); tone.mode.Override(TonemappingMode.ACES);
            vignette = p.Add<Vignette>(true); vignette.intensity.Override(0.30f); vignette.smoothness.Override(0.45f); vignette.color.Override(Color.black);
            grade = p.Add<ColorAdjustments>(true); grade.contrast.Override(10f); grade.saturation.Override(10f); grade.postExposure.Override(0.25f); grade.colorFilter.Override(Color.white);
            chroma = p.Add<ChromaticAberration>(true); chroma.intensity.Override(0.012f);
            grain = p.Add<FilmGrain>(true); grain.type.Override(FilmGrainLookup.Thin1); grain.intensity.Override(0.14f); grain.response.Override(0.8f);
            blur = p.Add<MotionBlur>(true); blur.intensity.Override(0f); blur.quality.Override(MotionBlurQuality.Medium);
            lens = p.Add<LensDistortion>(true); lens.intensity.Override(0f);

            RenderSettings.fog = false;
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = Color.black;

            skyMat = new Material(Mats.ShSky);
            skyT = MakeObj("Sky", Mats.SkyCube, skyMat).transform;
            // the nebula is marched through a volume once per battlefield and kept in a cube map (alpha = what it lets through)
            nebCube = new RenderTexture(1024, 1024, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
            { name = "Nebula", dimension = TextureDimension.Cube, useMipMap = true, autoGenerateMips = false, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            nebCube.Create();
            skyMat.SetTexture("_NebCube", nebCube);
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-skytest") >= 0) skyMat.SetFloat("_Debug", 1f);
            haloMat = new Material(Mats.ShPlanet); haloMat.SetFloat("_Mode", 1f); haloMat.renderQueue = 1001;
            planetMat = new Material(Mats.ShPlanet); planetMat.SetFloat("_Mode", 0f); planetMat.SetFloat("_ZW", 1f); planetMat.renderQueue = 1002;
            ringMat = new Material(Mats.ShPlanet); ringMat.SetFloat("_Mode", 2f); ringMat.renderQueue = 1003;
            moonMat = new Material(Mats.ShPlanet); moonMat.SetFloat("_Mode", 0f); moonMat.SetFloat("_ZW", 1f); moonMat.SetFloat("_Type", 1f); moonMat.renderQueue = 1002;
            haloT = MakeObj("Halo", Mats.SphereHi, haloMat).transform;
            planetT = MakeObj("Planet", Mats.SphereHi, planetMat).transform;
            ringT = MakeObj("Ring", Mats.Quad, ringMat).transform;
            moonT = MakeObj("Moon", Mats.SphereHi, moonMat).transform;

            pos = new Vector3(0, 200, -900); lastPos = pos;
            SetBackdrop(5);
            ApplyQuality(2);
        }

        static readonly int idCenter = Shader.PropertyToID("_Center"), idRadius = Shader.PropertyToID("_Radius");

        static void BakeFace(int face)
        {
            if (!nebCube.IsCreated()) nebCube.Create();
            var prev = RenderTexture.active;
            Graphics.SetRenderTarget(nebCube, 0, (CubemapFace)face);
            skyMat.SetFloat("_Face", face);
            if (skyMat.SetPass(1))
            {
                GL.Begin(GL.TRIANGLES);
                GL.Vertex3(0f, 0f, 0f); GL.Vertex3(1f, 0f, 0f); GL.Vertex3(1f, 1f, 0f);
                GL.Vertex3(0f, 0f, 0f); GL.Vertex3(1f, 1f, 0f); GL.Vertex3(0f, 1f, 0f);
                GL.End();
            }
            RenderTexture.active = prev;
        }

        // ── test camera ──
        static readonly int watch = ArgInt("-watch", 0);
        /// <summary>Test: a camera that stands in the launch hall (-hallcam x y z yaw pitch, in hall space, metres and degrees).</summary>
        static readonly float[] hallCam = ArgFloats("-hallcam", 5);
        /// <summary>Test, with -watch: the camera fixed to the ship (-shipcam x y z yaw pitch fov, in the ship's own space; several such sets: each in turn for two seconds), and the class of ship to look at with -watch 8 (-cls, -team).</summary>
        static readonly float[] shipCam = ArgFloats("-shipcam", 6, true); static float shipCamT;
        static readonly int watchCls = ArgInt("-cls", 0), watchTeam = ArgInt("-team", 0);
        /// <summary>Test, with -watch 8 (-cls, -team): the camera goes from wound to wound of the ship, each straight and then aslant for two seconds, from this many hundredths of the wound's radius away.</summary>
        static readonly int scarCam = ArgInt("-scarcam", 0);
        /// <summary>Test, with -watch 8 and -shipcam: ships to look at one after the other ("team:class,team:class,…"); the places then count in half lengths of the ship.</summary>
        static readonly string[] shipRow = Row();
        static string[] Row() { string[] a = System.Environment.GetCommandLineArgs(); int k = System.Array.IndexOf(a, "-ships"); return k >= 0 && k + 1 < a.Length ? a[k + 1].Split(',') : null; }
        static float[] ArgFloats(string name, int n, bool sets = false)
        {
            string[] a = System.Environment.GetCommandLineArgs(); int k = System.Array.IndexOf(a, name);
            if (k < 0 || k + n >= a.Length) return null;
            if (sets)                                              // as many sets of n numbers as follow the name
            {
                int m = 0; float f;
                while (k + 1 + m < a.Length && float.TryParse(a[k + 1 + m], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out f)) m++;
                n = Mathf.Max(1, m / n) * n;
            }
            var v = new float[n];
            for (int i = 0; i < n; i++) float.TryParse(a[k + 1 + i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v[i]);
            return v;
        }
        static readonly float watchDist = ArgInt("-watchdist", 150) * 0.01f, watchAngle = ArgInt("-watchangle", 60) * Mathf.Deg2Rad;
        public static int ArgInt(string name, int def)
        {
            var a = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(a, name), v;
            return i >= 0 && i + 1 < a.Length && int.TryParse(a[i + 1], out v) ? v : def;
        }
        static readonly int msaaArg = ArgInt("-msaa", 0), scaleArg = ArgInt("-scale", 0), fakeGpu = ArgInt("-fakegpu", 0);
        static Ship watchShip; static float watchUntil;
        static Vector3 chasePos, chaseVel; static bool chasing;

        // keeps hold of one main-battery bolt from frame to frame (shots have no identity, so it is found again by position)
        static bool ChaseBolt(World w, float dt)
        {
            Vector3 guess = chasePos + chaseVel * dt;
            int best = -1; float bd = chasing ? 90f * 90f : float.MaxValue;
            for (int i = 0; i < w.shotCount; i++)
            {
                if (w.shots[i].kind != ShotKind.MainBolt) continue;
                float d = chasing ? (w.shots[i].pos - guess).sqrMagnitude : -w.shots[i].life;
                if (d < bd) { bd = d; best = i; }
            }
            if (best < 0) { if (chasing) { chasing = false; return ChaseBolt(w, dt); } return false; }
            chasePos = w.shots[best].pos; chaseVel = w.shots[best].vel; chasing = true;
            return true;
        }
        static Ship WatchShip(World w)
        {
            if (watch == 2) return w.flagship;
            if (watch == 8)
            {
                int cls = watchCls, team = watchTeam;
                if (shipRow != null && shipCam != null) { string q = shipRow[(int)(shipCamT * 0.5f) / (shipCam.Length / 6) % shipRow.Length]; team = q[0] - '0'; cls = q[2] - '0'; }
                if (watchShip != null && (int)watchShip.cls == cls && (int)watchShip.team == team && w.ships.Contains(watchShip) && (watchShip.alive || watchShip.deadT < 12f)) return watchShip;
                for (int i = 0; i < w.ships.Count; i++) if (w.ships[i].alive && (int)w.ships[i].cls == cls && (int)w.ships[i].team == team && w.ships[i].spawn01 >= 1f) return watchShip = w.ships[i];
                return watchShip = null;
            }
            if (watch == 5) return w.player != null && !w.player.capital ? w.player : null;
            if (watch == 6 || watch == 7)
            {
                // some enemy aircraft (6) or one of our own (7), for a few seconds each
                if (watchShip != null && watchShip.alive && !watchShip.capital && T < watchUntil) return watchShip;
                Ship near = null; float nd = float.MaxValue;
                for (int i = 0; i < w.ships.Count; i++)
                {
                    var o = w.ships[i];
                    if (o.capital || !o.alive || o.isPlayer || o == watchShip || o.team != (watch == 6 ? Team.Red : Team.Blue) || o.spawn01 < 1f) continue;
                    float d = (watchShip != null && watchShip.cls == o.cls ? 1e7f : 0f) + (o.pos - (w.flagship != null ? w.flagship.pos : Vector3.zero)).sqrMagnitude * 0.01f;
                    if (d < nd) { nd = d; near = o; }
                }
                watchShip = near; watchUntil = T + 3f;
                return near;
            }
            bool keep = watchShip != null && w.ships.Contains(watchShip) && (watchShip.alive ? T < watchUntil : watchShip.deadT < 6.8f);
            if (keep) return watchShip;
            // the enemy capital in the worst state
            Ship best = null; float bestV = 2f;
            for (int i = 0; i < w.ships.Count; i++)
            {
                var s = w.ships[i];
                if (!s.capital || !s.alive || s.team != Team.Red) continue;
                float v = (s.maxHull > 0f ? s.hull / s.maxHull : 1f) + (s.maxShield > 0f ? s.shield / s.maxShield : 0f) * 0.5f;
                if (v < bestV) { bestV = v; best = s; }
            }
            watchShip = best ?? w.enemyFlagship;
            watchUntil = T + 9f;
            return watchShip;
        }

        // ── looking at a ship that goes down ──
        /// <summary>A test camera has the picture.</summary>
        public static bool Watching => watch != 0;
        public static Vector3 SunDir => Cur.sunDir.normalized;
        /// <summary>The last shot of the battle is on: the whole screen belongs to the ship whose loss decided it.</summary>
        public static bool Film { get; private set; }
        static bool home; static float homeT;
        static Ship filmShip; static Vector3 filmDir; static float filmT, filmSide;

        /// <summary>How much other capital ships stand in the way of a look at s from a point: 0 = free.</summary>
        static float Blocked(Ship s, Vector3 from, float R)
        {
            float b = 0f; Vector3 d = s.pos - from; float len = Mathf.Max(d.magnitude, 1f); d /= len;
            var ships = G.W.ships;
            for (int i = 0; i < ships.Count; i++)
            {
                var o = ships[i];
                if (!o.capital || o == s) continue;
                Vector3 q = o.pos - from; float r = Mathf.Max(o.radius, 60f), along = Vector3.Dot(q, d);
                if (q.magnitude < r * 1.25f) b += 2f;
                else if (along > 0f && along < len - R * 0.4f && (q - d * along).magnitude < r * 0.55f) b += 1f;
            }
            return b;
        }

        /// <summary>The best side to see a ship from: three quarters to her beam, lit from the side, nothing in the way; near a wished direction, and with the planet behind her if that can be had.</summary>
        public static Vector3 Vantage(Ship s, float dist, Vector3 wish, float wishK, float planetK)
        {
            Vector3 best = wish, pd = Cur.planetDir.normalized, sd = SunDir; float bestV = -1e9f, R = Mathf.Max(s.radius, 100f);
            for (int i = 0; i < 24; i++)
                for (int e = 0; e < 3; e++)
                {
                    Vector3 d = Quaternion.AngleAxis(i * 15f, Vector3.up) * Vector3.forward; d.y = e == 0 ? 0.10f : e == 1 ? 0.26f : 0.46f; d.Normalize();
                    float v = Vector3.Dot(d, wish) * wishK - Mathf.Abs(Mathf.Abs(Vector3.Dot(d, s.Right)) - 0.80f) * 1.3f - Mathf.Abs(Vector3.Dot(d, sd) - 0.35f) * 0.6f - (e == 2 ? 0.12f : 0f)
                            + planetK * Mathf.InverseLerp(0.82f, 0.97f, Vector3.Dot(-d, pd)) - Blocked(s, s.pos + d * dist, R) * 4f;
                    if (v > bestV) { bestV = v; best = d; }
                }
            return best;
        }

        /// <summary>The battle is decided: a moment later the camera leaves the player and stays with the ship that decided it, until she is gone.</summary>
        static bool LastShot(float rdt, ref Vector3 p, ref Quaternion r, ref float f)
        {
            var b = Game.I != null ? Game.I.B : null;
            Ship s = b != null && b.Over ? b.Decisive : null;
            if (s == null) { filmShip = null; return false; }
            if (s.alive || !s.capital || b.OverT < 0.30f) return false;
            float R = Mathf.Max(s.radius, 100f);
            if (filmShip != s)
            {
                filmShip = s; filmT = 0f;
                filmDir = Vantage(s, R * 2.7f, (pos - s.pos).normalized, 0.30f, 0.55f);
                filmSide = Vector3.Dot(Vector3.Cross(Vector3.up, filmDir), s.Forward) > 0f ? 1f : -1f;               // toward her bow
            }
            filmT += rdt;
            // a slow walk round her, closing in until she breaks, drawing back before the last fire
            float dist = R * (Mathf.Lerp(3.0f, 2.45f, M.Ease(filmT / 4.5f)) + 1.05f * M.Ease((s.deadT - 4.9f) / 2.4f));
            Vector3 d = Quaternion.AngleAxis(filmSide * 2.6f * filmT, Vector3.up) * filmDir;
            p = s.pos + d * dist;
            r = Quaternion.LookRotation(s.pos + Vector3.up * (R * 0.05f) - p, Vector3.up);
            f = 40f;
            return true;
        }

        static GameObject MakeObj(string name, Mesh mesh, Material mat)
        {
            var g = new GameObject(name);
            Object.DontDestroyOnLoad(g);
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = g.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return g;
        }

        static void BuildBackdrops()
        {
            // 1 — ringed giant, cool blue nebula
            Backdrops[0] = new Backdrop
            {
                sunDir = new Vector3(0.52f, 0.40f, -0.58f), sun = new Color(1f, 0.95f, 0.86f), sunSize = 1f,
                nebA = new Color(0.07f, 0.16f, 0.46f), nebB = new Color(0.34f, 0.12f, 0.44f), nebC = new Color(0.85f, 0.55f, 0.28f), band = new Color(0.55f, 0.6f, 0.8f),
                nebScale = 1.5f, nebAmount = 0.55f, bandAxis = new Vector3(0.25f, 0.9f, 0.3f), seed = new Vector3(3.1f, 7.7f, 1.3f),
                ambSky = new Color(0.085f, 0.105f, 0.16f), ambGround = new Color(0.07f, 0.06f, 0.055f), rim = new Color(0.45f, 0.62f, 1f, 1f),
                planetType = 0, pA = new Color(0.86f, 0.73f, 0.50f), pB = new Color(0.60f, 0.44f, 0.29f), pC = new Color(0.96f, 0.90f, 0.78f), atmo = new Color(1f, 0.8f, 0.55f),
                planetDir = new Vector3(-0.62f, -0.16f, 0.77f), planetDeg = 17f, bands = 11f, ring = true, ringTilt = 16f,
                map = "Saturn", ringMap = true, mapGain = new Vector3(1.22f, 1.02f, 0.74f), galaxy = new Vector3(0.62f, 0.34f, 0.70f), galaxyK = 0.34f
            };
            // 2 — Jupiter: above the cloud tops, the great red spot below
            Backdrops[1] = new Backdrop
            {
                sunDir = new Vector3(-0.45f, 0.5f, -0.6f), sun = new Color(1f, 0.96f, 0.9f), sunSize = 0.85f,
                nebA = new Color(0.10f, 0.14f, 0.40f), nebB = new Color(0.36f, 0.14f, 0.24f), nebC = new Color(0.95f, 0.62f, 0.34f), band = new Color(0.6f, 0.6f, 0.75f),
                nebScale = 1.7f, nebAmount = 0.5f, bandAxis = new Vector3(-0.4f, 0.8f, 0.2f), seed = new Vector3(11.2f, 2.4f, 5.9f),
                ambSky = new Color(0.085f, 0.10f, 0.15f), ambGround = new Color(0.11f, 0.08f, 0.06f), rim = new Color(0.55f, 0.7f, 1f, 1f),
                planetType = 0, pA = new Color(0.86f, 0.72f, 0.56f), pB = new Color(0.60f, 0.36f, 0.22f), pC = new Color(0.95f, 0.90f, 0.82f), atmo = new Color(1f, 0.78f, 0.55f),
                planetDir = new Vector3(0.28f, -0.78f, 0.56f), planetDeg = 34f, bands = 15f, spot = true, axis = new Vector3(1f, 0.36f, 0f), moon = true, moonDir = new Vector3(-0.55f, 0.3f, 0.78f), moonDeg = 1.5f,
                map = "Jupiter", mapLon = 48f, mapGain = new Vector3(1.25f, 1.25f, 0.95f), galaxy = new Vector3(-0.35f, 0.40f, 0.85f), galaxyK = 0.32f
            };
            // 3 — the asteroid belt: a grey dwarf world and drifting rocks
            Backdrops[2] = new Backdrop
            {
                // the sun stands to the right: rocks and ships ahead show their long shadows, those to the left their full faces
                sunDir = new Vector3(0.88f, 0.31f, 0.28f), sun = new Color(1f, 0.95f, 0.86f), sunSize = 1f, sunIntensity = 1.7f,
                nebA = new Color(0.05f, 0.10f, 0.20f), nebB = new Color(0.17f, 0.12f, 0.13f), nebC = new Color(0.75f, 0.66f, 0.52f), band = new Color(0.64f, 0.66f, 0.72f),
                nebScale = 1.5f, nebAmount = 0.30f, nebDir = new Vector3(-0.5f, 0.45f, 0.74f), nebAside = 0.9f, bandAxis = new Vector3(0.62f, 0.70f, 0.35f), seed = new Vector3(5.5f, 9.1f, 2.2f),
                ambSky = new Color(0.085f, 0.095f, 0.13f), ambGround = new Color(0.055f, 0.05f, 0.05f), rim = new Color(0.72f, 0.80f, 1f, 1f), zodi = 0.030f,
                planetType = 1, pA = new Color(0.50f, 0.47f, 0.43f), pB = new Color(0.27f, 0.25f, 0.24f), pC = new Color(0.78f, 0.75f, 0.70f), atmo = new Color(0.25f, 0.24f, 0.22f),
                planetDir = new Vector3(-0.66f, -0.20f, 0.72f), planetDeg = 7f, rocks = 74, grit = 1300,
                giants = new[]
                {
                    new[] { 1f, -24f, 7.5f, 12.5f, 2.7f }, new[] { 3f, 17f, -6.5f, 14.0f, 1.9f }, new[] { 4f, 40f, 11f, 11.5f, 1.5f }, new[] { 2f, -72f, -3f, 10.5f, 1.9f },
                    new[] { 1f, 118f, 5f, 12.0f, 2.2f }, new[] { 2f, 168f, -8f, 11.0f, 2.3f }, new[] { 3f, -140f, 6f, 12.5f, 2.4f }, new[] { 4f, 2f, 24f, 15.0f, 1.3f },
                },
                map = "Ceres", mapGain = new Vector3(1.25f, 0.8f, 0.80f), galaxy = new Vector3(0.20f, 0.52f, 0.83f), galaxyK = 0.34f
            };
            // 4 — Mars below, Phobos overhead
            Backdrops[3] = new Backdrop
            {
                sunDir = new Vector3(0.62f, 0.3f, 0.72f), sun = new Color(1f, 0.96f, 0.88f), sunSize = 1.1f,
                nebA = new Color(0.08f, 0.10f, 0.32f), nebB = new Color(0.30f, 0.10f, 0.22f), nebC = new Color(0.9f, 0.7f, 0.6f), band = new Color(0.65f, 0.6f, 0.75f),
                nebScale = 1.7f, nebAmount = 0.34f, bandAxis = new Vector3(0.5f, 0.7f, 0.5f), seed = new Vector3(1.9f, 4.4f, 8.8f),
                ambSky = new Color(0.09f, 0.095f, 0.14f), ambGround = new Color(0.15f, 0.085f, 0.06f), rim = new Color(0.6f, 0.7f, 1f, 1f),
                planetType = 1, pA = new Color(0.74f, 0.38f, 0.21f), pB = new Color(0.44f, 0.21f, 0.13f), pC = new Color(0.90f, 0.66f, 0.46f), atmo = new Color(1f, 0.62f, 0.42f),
                planetDir = new Vector3(-0.25f, -0.82f, 0.5f), planetDeg = 33f, moon = true, phobos = true, moonDir = new Vector3(-0.50f, 0.40f, 0.76f), moonDeg = 3.4f, rocks = 5, grit = 60, stray = 0.3f,
                map = "Mars", mapLon = 54f, mapGain = new Vector3(1.05f, 0.72f, 0.80f), galaxy = new Vector3(0.30f, 0.42f, 0.86f), galaxyK = 0.30f
            };
            // 5 — beyond Neptune: a cold pale giant, half lit, and one bank of clouds in the void
            Backdrops[4] = new Backdrop
            {
                sunDir = new Vector3(-0.90f, 0.30f, 0.32f), sun = new Color(0.94f, 0.96f, 1f), sunSize = 0.55f, sunIntensity = 1.6f,
                nebA = new Color(0.05f, 0.12f, 0.24f), nebB = new Color(0.20f, 0.10f, 0.20f), nebC = new Color(0.50f, 0.72f, 0.90f), band = new Color(0.58f, 0.62f, 0.78f),
                nebScale = 1.7f, nebAmount = 0.80f, nebDir = new Vector3(-0.35f, 0.42f, 0.84f), nebAside = 1f, bandAxis = new Vector3(-0.72f, 0.60f, 0.35f), seed = new Vector3(8.3f, 1.2f, 6.6f),
                ambSky = new Color(0.075f, 0.090f, 0.14f), ambGround = new Color(0.045f, 0.055f, 0.075f), rim = new Color(0.60f, 0.76f, 1f, 1f), zodi = 0.004f,
                planetType = 0, pA = new Color(0.42f, 0.60f, 0.76f), pB = new Color(0.30f, 0.48f, 0.68f), pC = new Color(0.72f, 0.84f, 0.90f), atmo = new Color(0.42f, 0.66f, 0.88f),
                planetDir = new Vector3(0.60f, -0.17f, 0.78f), planetDeg = 14f, bands = 6f, rocks = 16, grit = 160, stray = 0.22f,
                map = "Neptune", mapLon = -12f, mapGain = new Vector3(1.10f, 0.88f, 0.92f), galaxy = new Vector3(-0.46f, 0.40f, 0.80f), galaxyK = 0.36f
            };
            // title — the fleet at anchor over the ringed giant
            Backdrops[5] = new Backdrop
            {
                sunDir = new Vector3(0.58f, 0.34f, -0.74f), sun = new Color(1f, 0.93f, 0.82f), sunSize = 1f,
                nebA = new Color(0.07f, 0.15f, 0.44f), nebB = new Color(0.30f, 0.10f, 0.42f), nebC = new Color(0.9f, 0.6f, 0.3f), band = new Color(0.55f, 0.6f, 0.8f),
                nebScale = 1.5f, nebAmount = 0.6f, bandAxis = new Vector3(0.3f, 0.9f, 0.25f), seed = new Vector3(3.1f, 7.7f, 1.3f),
                ambSky = new Color(0.085f, 0.105f, 0.16f), ambGround = new Color(0.07f, 0.06f, 0.055f), rim = new Color(0.45f, 0.62f, 1f, 1f),
                planetType = 0, pA = new Color(0.86f, 0.73f, 0.50f), pB = new Color(0.60f, 0.44f, 0.29f), pC = new Color(0.96f, 0.90f, 0.78f), atmo = new Color(1f, 0.8f, 0.55f),
                planetDir = new Vector3(-0.84f, -0.28f, -0.42f), planetDeg = 17f, bands = 11f, ring = true, ringTilt = 14f,
                map = "Saturn", ringMap = true, mapGain = new Vector3(1.22f, 1.02f, 0.74f), galaxy = new Vector3(-0.40f, 0.30f, -0.86f), galaxyK = 0.36f
            };
        }

        static Quaternion PlanetRot(Backdrop b) { return Quaternion.FromToRotation(Vector3.up, b.axis.normalized) * Quaternion.Euler(b.ringTilt, 0f, 8f); }

        public static void SetBackdrop(int index)
        {
            index = Mathf.Clamp(index, 0, Backdrops.Length - 1);
            var b = Backdrops[index];
            Cur = b;
            HallLight(false, Quaternion.identity);
            Vector3 sd = b.sunDir.normalized;
            Sun.transform.rotation = Quaternion.LookRotation(-sd);
            Sun.color = b.sun; Sun.intensity = b.sunIntensity;
            Shader.SetGlobalVector(idSunD, sd);
            Shader.SetGlobalColor(idSunC, b.sun * b.sunIntensity);
            Shader.SetGlobalColor(idSky, b.ambSky); Shader.SetGlobalColor(idGround, b.ambGround); Shader.SetGlobalColor(idRim, b.rim);
            Vector3 pd = b.planetDir.normalized;
            Color fill = Color.Lerp(b.pA, b.atmo, 0.4f) * (0.10f + 0.011f * b.planetDeg) * Mathf.Clamp01(Vector3.Dot(pd, sd) * -0.5f + 0.75f);
            PlanetShine = fill;
            Shader.SetGlobalColor(idFillC, fill); Shader.SetGlobalVector(idFillD, pd);
            skyMat.SetColor("_NebA", b.nebA); skyMat.SetColor("_NebB", b.nebB); skyMat.SetColor("_NebC", b.nebC); skyMat.SetColor("_BandCol", b.band);
            skyMat.SetFloat("_NebScale", b.nebScale); skyMat.SetFloat("_NebAmount", b.nebAmount); skyMat.SetVector("_BandAxis", b.bandAxis.normalized);
            skyMat.SetVector("_Seed", b.seed); skyMat.SetFloat("_SunSize", b.sunSize);
            Vector3 nd = b.nebDir.normalized; skyMat.SetVector("_NebDir", new Vector4(nd.x, nd.y, nd.z, b.nebAside));
            Vector3 zp = Vector3.Cross(sd, Vector3.Cross(BeltPole, sd)).normalized;                 // (the plane of the planets goes through the sun)
            skyMat.SetVector("_Zodi", new Vector4(zp.x, zp.y, zp.z, b.zodi));
            // turn the celestial panorama so that the galaxy's centre and pole fall where this battlefield wants them
            Texture mw = SpaceTex("MilkyWay");
            skyMat.SetTexture("_Milky", mw); skyMat.SetFloat("_MilkyK", mw != null ? b.galaxyK : 0f);
            {
                Quaternion q = Quaternion.LookRotation(Celestial(266.4f, -28.9f), Celestial(192.86f, 27.13f)) * Quaternion.Inverse(Quaternion.LookRotation(b.galaxy.normalized, b.bandAxis.normalized));
                Vector3 cx = q * Vector3.right, cy = q * Vector3.up, cz = q * Vector3.forward;
                skyMat.SetVector("_MwX", new Vector4(cx.x, cy.x, cz.x)); skyMat.SetVector("_MwY", new Vector4(cx.y, cy.y, cz.y)); skyMat.SetVector("_MwZ", new Vector4(cx.z, cy.z, cz.z));
            }
            Texture pm = b.map != null ? SpaceTex(b.map) : null, rm = b.ringMap ? SpaceTex("SaturnRing") : null;
            bakeFace = 0; nebFade = 0f; skyMat.SetFloat("_NebFade", 0f);
            foreach (var m in new[] { planetMat, haloMat, ringMat })
            {
                m.SetFloat("_Type", b.planetType); m.SetColor("_ColA", b.pA); m.SetColor("_ColB", b.pB); m.SetColor("_ColC", b.pC); m.SetColor("_Atmo", b.atmo);
                m.SetFloat("_Bands", b.bands); m.SetFloat("_Seed", b.seed.x);
                // the great spot faces the fleet, a little south of the equator
                Vector3 sp = Quaternion.Inverse(PlanetRot(b)) * (-pd + sd * 0.35f).normalized; sp.y = -0.34f; sp.Normalize();
                m.SetVector("_SpotDir", new Vector4(sp.x, sp.y, sp.z, b.spot ? 1f : 0f));
                if (pm != null) m.SetTexture("_Map", pm);
                m.SetFloat("_MapW", pm != null ? pm.width : 0f); m.SetVector("_MapGain", b.mapGain);
                m.SetFloat("_MapLon", b.mapLon * Mathf.Deg2Rad - Mathf.Atan2(sp.x, sp.z));
                if (rm != null) m.SetTexture("_RingMap", rm);
                m.SetFloat("_HasRingMap", rm != null ? 1f : 0f);
            }
            moonMat.SetColor("_ColA", new Color(0.55f, 0.55f, 0.58f)); moonMat.SetColor("_ColB", new Color(0.3f, 0.3f, 0.33f)); moonMat.SetColor("_ColC", new Color(0.8f, 0.8f, 0.82f));
            moonMat.SetColor("_Atmo", Color.black); moonMat.SetFloat("_Seed", b.seed.y);
            Texture mm = SpaceTex("Moon");
            if (mm != null) { moonMat.SetTexture("_Map", mm); moonMat.SetFloat("_MapW", mm.width); moonMat.SetVector("_MapGain", new Vector4(1.1f, 1f, 0.85f)); moonMat.SetFloat("_MapLon", b.seed.z); }
            ringT.gameObject.SetActive(b.ring);
            moonT.gameObject.SetActive(b.moon);
            moonT.GetComponent<MeshFilter>().sharedMesh = b.phobos ? ModelLib.MeshOf("Asteroid2") : Mats.SphereHi;
            moonT.GetComponent<MeshRenderer>().sharedMaterial = b.phobos ? Mats.Rock[1] : moonMat;
            moonT.rotation = b.phobos ? Quaternion.Euler(24f, 160f, -14f) : Quaternion.identity;
            Belt(b, index);
        }

        // ── the belt ──
        static readonly Vector3 BeltPole = new Vector3(0.13f, 1f, -0.09f).normalized;
        const float BeltIn = 7500f, BeltOut = 17000f;                       // (the battle itself stays within seven kilometres)
        static float Bell(Rng r) { return (r.Value + r.Value + r.Value + r.Value - 2f) * 1.73f; }

        static void AddRock(int kind, Vector3 at, float size, Rng rng)
        {
            // seen as large as the moon or larger: the full mesh, else the light one
            bool large = size / at.magnitude > 0.012f;
            var g = MakeObj("Rock", ModelLib.MeshOf("Asteroid" + kind + (large ? "" : "_L")), Mats.Rock[kind - 1]);
            g.transform.SetPositionAndRotation(at, Quaternion.LookRotation(rng.OnSphere(), rng.OnSphere()));
            g.transform.localScale = Vector3.one * size;
            rocks.Add(new Adrift { t = g.transform, axis = rng.OnSphere(), rate = Mathf.Clamp(50f / size, 0.02f, 0.7f) });       // (mountains turn slowly)
        }

        /// <summary>Drifting rocks beyond the battle, scenery only: a few mountains, the swarms they broke into, and grit, ever more of it the smaller it is.</summary>
        static void Belt(Backdrop b, int index)
        {
            for (int i = 0; i < rocks.Count; i++) Object.Destroy(rocks[i].t.gameObject);
            rocks.Clear();
            for (int k = 0; k < 4; k++) grit[k] = null;
            if (b.rocks <= 0) return;
            var rng = new Rng(index * 77 + 5);
            Vector3 u = Vector3.Cross(BeltPole, Vector3.forward).normalized, w = Vector3.Cross(u, BeltPole);
            // where the swarms are: round the great rocks, and some on their own
            int own = Mathf.Max(3, b.rocks / 9), ng = b.giants != null ? b.giants.Length : 0;
            var swarm = new Vector3[ng + own]; var reach = new float[ng + own];
            for (int i = 0; i < ng; i++)
            {
                float[] g = b.giants[i];
                Vector3 at = Quaternion.Euler(-g[2], g[1], 0f) * Vector3.forward * (g[3] * 1000f);
                AddRock((int)g[0], at, g[4] * 1000f, rng);
                swarm[i] = at; reach[i] = g[4] * 1000f * 1.9f;
            }
            for (int i = 0; i < own; i++)
            {
                float a = (i + rng.Range(0.1f, 0.9f)) / own * Mathf.PI * 2f, d = rng.Range(9500f, 15500f);
                swarm[ng + i] = (u * Mathf.Cos(a) + w * Mathf.Sin(a)) * d + BeltPole * (Bell(rng) * b.stray * d); reach[ng + i] = rng.Range(1300f, 2600f);
            }
            System.Func<float, float, Vector3> place = (inSwarm, size) =>
            {
                for (int tries = 0; ; tries++)
                {
                    Vector3 p;
                    if (rng.Chance(inSwarm)) { int s = rng.Range(0, swarm.Length); p = swarm[s] + new Vector3(Bell(rng), Bell(rng) * 0.6f, Bell(rng)) * reach[s]; }
                    else { float a = rng.Range(0f, Mathf.PI * 2f), d = Mathf.Lerp(BeltIn, BeltOut, Mathf.Sqrt(rng.Value)); p = (u * Mathf.Cos(a) + w * Mathf.Sin(a)) * d + BeltPole * (Bell(rng) * b.stray * d); }
                    float r = p.magnitude;
                    if (r - size > BeltIn - 200f && r < 21000f) return p;
                    if (tries > 40) return p.normalized * (BeltIn + size);
                }
            };
            for (int i = 0; i < b.rocks; i++)
            {
                float size = Mathf.Min(900f, 95f * Mathf.Pow(Mathf.Max(1f - rng.Value, 1e-3f), -0.55f));            // ten times smaller, many times more
                AddRock(1 + rng.Range(0, 4), place(0.62f, size), size, rng);
            }
            for (int k = 0; k < 4; k++)
            {
                int n = Mathf.Min(480, b.grit / 4);
                if (n <= 0) continue;
                grit[k] = new Matrix4x4[n];
                for (int i = 0; i < n; i++)
                {
                    float size = Mathf.Min(90f, 13f * Mathf.Pow(Mathf.Max(1f - rng.Value, 1e-3f), -0.55f));
                    grit[k][i] = Matrix4x4.TRS(place(0.55f, size), Quaternion.LookRotation(rng.OnSphere(), rng.OnSphere()), Vector3.one * size);
                }
            }
        }

        static void TickBelt(float dt)
        {
            for (int i = 0; i < rocks.Count; i++) rocks[i].t.Rotate(rocks[i].axis, dt * rocks[i].rate, Space.World);
            for (int k = 0; k < 4; k++)
                if (grit[k] != null) Graphics.DrawMeshInstanced(ModelLib.MeshOf("Asteroid" + (k + 1) + "_S"), 0, Mats.Rock[k], grit[k], grit[k].Length, null, ShadowCastingMode.Off, false);
        }

        static bool hallLit; static float hallZ0;
        /// <summary>While the camera is in the launch hall the flagship is left out of the picture and the light with the shadows hangs overhead, for the hall's lamps
        /// (the shaders light what lies beyond the mouth by the true sun).</summary>
        public static void HallLight(bool on, Quaternion hall)
        {
            if (on) Sun.transform.rotation = hall * Quaternion.LookRotation(new Vector3(0.10f, -1f, 0.14f), Vector3.forward);
            if (on == hallLit) return;
            hallLit = on;
            if (on) Cam.cullingMask &= ~(1 << LaunchBay.ShipLayer); else Cam.cullingMask |= 1 << LaunchBay.ShipLayer;
            Backdrop b = Cur;
            Sun.color = on ? new Color(0.86f, 0.95f, 1f) : b.sun; Sun.intensity = on ? 1f : b.sunIntensity;
            if (!on) Sun.transform.rotation = Quaternion.LookRotation(-b.sunDir.normalized);
            var asset = UniversalRenderPipeline.asset;
            if (asset != null) asset.shadowDistance = on ? 130f : ShadowReach;
        }
        static float ShadowReach => QualityLevel == 0 ? 2200f : 4200f;

        static readonly System.Collections.Generic.Dictionary<string, Texture> spaceTex = new System.Collections.Generic.Dictionary<string, Texture>();
        static Texture SpaceTex(string name)
        {
            Texture t;
            if (!spaceTex.TryGetValue(name, out t)) { t = Resources.Load<Texture2D>("Space/" + name); spaceTex[name] = t; if (t == null) Debug.LogWarning("[Star] map missing: " + name); }
            return t;
        }
        /// <summary>Direction on the celestial panorama (right ascension, declination in degrees), in its own axes: +z = its middle, longitude to the right.</summary>
        static Vector3 Celestial(float ra, float dec)
        {
            float lon = -ra * Mathf.Deg2Rad, lat = dec * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(lon) * Mathf.Cos(lat), Mathf.Sin(lat), Mathf.Cos(lon) * Mathf.Cos(lat));
        }

        public static void ApplyQuality(int q)
        {
            var asset = UniversalRenderPipeline.asset;
            if (asset != null)
            {
                baseScale = q == 0 ? 0.75f : 1f; dyn = 1f; dynT = 0f; dynN = 0; holdFor = 4f; heldAt = -99f; roomy = 0; tight = 0;
                asset.renderScale = scaleArg > 0 ? scaleArg * 0.01f : baseScale;
                if (skyMat != null) skyMat.SetFloat("_NebSteps", q == 0 ? 12f : q == 1 ? 18f : 24f);
                asset.shadowDistance = hallLit ? 130f : q == 0 ? 2200f : 4200f;
                asset.msaaSampleCount = msaaArg > 0 ? msaaArg : q == 0 ? 1 : q == 1 ? 2 : 4;
                Shader.SetGlobalFloat("_StarSamples", asset.msaaSampleCount);
            }
            QualitySettings.shadows = UnityEngine.ShadowQuality.All;
            if (bloom != null) bloom.highQualityFiltering.Override(q >= 2);
            if (grain != null) grain.active = q >= 1;
            if (blur != null) blur.active = false;
            var cd = Cam != null ? Cam.GetUniversalAdditionalCameraData() : null;
            if (cd != null) cd.antialiasing = q == 0 ? AntialiasingMode.FastApproximateAntialiasing : AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            QualityLevel = q;
        }

        // ── picture size: as fine as the graphics chip manages without dropping frames ──
        // A Retina display asks for six million pixels. When frames start to come late because of the graphics chip, the picture is drawn a step
        // smaller (instruments and texts are not). It goes by the typical frame, so that a hitch while something loads changes nothing, and comes back
        // up as soon as the measured time leaves room; if a step up was too much it waits longer the next time.
        static float baseScale = 1f, dyn = 1f, dynT, holdFor = 4f, heldAt = -99f; static int dynN, roomy, tight, crawl, floorN;
        static readonly FrameTiming[] gpuT = new FrameTiming[48]; static readonly float[] gpuS = new float[48];
        /// <summary>Linear size of the rendered picture, 1 = every pixel of the display.</summary>
        public static float RenderScale { get { var a = UniversalRenderPipeline.asset; return a != null ? a.renderScale : 1f; } }
        static void FitPicture(float udt)
        {
            dynT += udt; dynN++;
            if (dynT < 0.8f) return;
            float ms = 1000f * dynT / dynN; dynT = 0f; dynN = 0;
            if (ms > 70f)
            {
                // loading, or the window was hidden; when it goes on, this machine cannot carry the picture at all: down in one step
                roomy = tight = 0;
                if (!Application.isFocused || scaleArg > 0 || ++crawl < 4) return;
                crawl = 0;
                if (dyn <= 0.601f) { Boot.Lower(); return; }
                dyn = 0.6f; heldAt = Time.unscaledTime; holdFor = 30f;
                var ua = UniversalRenderPipeline.asset;
                if (ua != null) ua.renderScale = baseScale * dyn;
                Debug.Log("[Gfx] far too slow (" + ms.ToString("F0") + " ms a frame): picture at 60 %");
                return;
            }
            crawl = 0;
            // what one frame may take: a sixtieth of a second, or as long as the display shows it when that is longer (48 and 50 Hz panels, 30 Hz television)
            double hz = Screen.currentResolution.refreshRateRatio.value;
            float due = hz > 10.0 ? Mathf.Clamp((float)(1000.0 * Mathf.Max(1, QualitySettings.vSyncCount) / hz), G.Save != null && G.Save.Settings.frameCap != 60 ? 8.2f : 16.6f, 42f) : 16.7f;
            if (scaleArg > 0 || (dyn >= 1f && ms < due * 1.055f && fakeGpu == 0)) { roomy = tight = 0; return; }         // full size and on time
            float gpu;
            if (fakeGpu > 0) { gpu = fakeGpu * dyn * dyn; ms = Mathf.Max(ms, gpu); }                      // (test: a chip that needs this long for the full picture)
            else
            {
                FrameTimingManager.CaptureFrameTimings();
                uint n = FrameTimingManager.GetLatestTimings((uint)gpuT.Length, gpuT);
                int c = 0;
                for (int i = 0; i < n; i++) if (gpuT[i].gpuFrameTime > 0.0) gpuS[c++] = (float)gpuT[i].gpuFrameTime;
                if (c == 0) return;                                                                          // this driver does not tell
                System.Array.Sort(gpuS, 0, c); gpu = gpuS[c / 2];
            }
            float was = dyn, now = Time.unscaledTime;
            if (ms > due * 1.055f && gpu > due * 0.84f)
            {
                roomy = 0;
                if (++tight < 2 && ms < due * 1.44f) return;                                                 // once is chance
                if (now - heldAt < 6f) holdFor = Mathf.Min(60f, holdFor * 2f);                               // the last step up did not hold
                heldAt = now;
                if (dyn <= 0.601f && ++floorN >= 5) { floorN = 0; Boot.Lower(); }
                dyn = Mathf.Max(0.6f, dyn * Mathf.Clamp(Mathf.Sqrt(due * 0.78f / gpu), 0.80f, 0.94f));
            }
            else if (dyn < 1f && ms < due * 1.042f)
            {
                tight = 0;
                float next = Mathf.Min(1f, dyn * (gpu < due * 0.36f ? 1.18f : 1.08f)), then = gpu * next * next / (dyn * dyn);
                if (then > due * 0.80f) roomy = 0;
                else if (++roomy >= 2 && now - heldAt > holdFor) { dyn = next; heldAt = now; roomy = 0; }
                if (now - heldAt > 60f) holdFor = 4f;
            }
            else roomy = tight = 0;
            if (Mathf.Abs(dyn - was) < 0.005f) return;
            var asset = UniversalRenderPipeline.asset;
            if (asset != null) asset.renderScale = baseScale * dyn;
        }

        public static void Shake(float amount) { trauma = Mathf.Min(1f, trauma + amount * ShakeScale); }
        static float dazzle;
        /// <summary>Overexposes the picture for a moment, 0..1.</summary>
        public static void Dazzle(float strength) { dazzle = Mathf.Min(1f, Mathf.Max(dazzle, strength)); }

        /// <summary>World position → viewport (x, y in 0..1, z > 0 in front).</summary>
        public static Vector3 ToViewport(Vector3 world) { return Cam.WorldToViewportPoint(world); }

        public static void Tick(float dt, float unscaledDt)
        {
            T += dt;
            Shader.SetGlobalFloat(idTime, T);
            if (dt <= 0f && unscaledDt <= 0f) return;
            FitPicture(Time.unscaledDeltaTime);
            float rdt = Mathf.Max(unscaledDt, 1e-4f);

            // ── choose the shot ──
            var w = G.W;
            GameState st = G.Game != null ? G.Game.State : GameState.Title;
            Ship subject = w.player;
            bool over = st == GameState.Result || st == GameState.Choosing;       // the report is up: seen from outside
            int kind;            // 0 showcase orbit, 1 command from outside, 2 launching, 3 fighter, 4 wreck hold, 5 test, 6 pilot's seat, 7 the captain's place on the bridge
            Vector3 tPos = pos; Quaternion tRot = rot; float tFov = 50f;
            if (watch == 4 && st == GameState.Playing && ChaseBolt(w, rdt))
            {
                // test camera: fly alongside a main-battery bolt
                kind = 5;
                Vector3 bd = chaseVel.normalized;
                Vector3 side = Vector3.Cross(Vector3.up, bd).normalized;
                Vector3 mid = chasePos - bd * 170f;
                tPos = mid + side * 380f * watchDist + Vector3.up * 70f * watchDist + bd * 60f;
                tRot = Quaternion.LookRotation((mid - tPos).normalized, Vector3.up);
                tFov = 50f;
            }
            else if (watch == 3 && st == GameState.Playing && w.flagship != null && w.enemyFlagship != null)
            {
                // test camera: both battle lines seen from the side, so the main-battery fire crosses the frame
                kind = 5;
                Vector3 fa = w.flagship.pos, fb = w.enemyFlagship.pos, mid = (fa + fb) * 0.5f, dd = fb - fa;
                Vector3 side = Vector3.Cross(Vector3.up, dd).normalized;
                tPos = mid + side * dd.magnitude * 0.55f * watchDist + Vector3.up * dd.magnitude * 0.07f;
                tRot = Quaternion.LookRotation((mid - tPos).normalized, Vector3.up);
                tFov = 58f;
            }
            else if (watch != 0 && st == GameState.Playing && WatchShip(w) != null)
            {
                // test camera (-watch 1 = enemy capital under fire, 2 = own flagship, 3 = fleet in profile): a close slow orbit
                Ship s = WatchShip(w);
                kind = 5;
                orbit += rdt * 0.10f;
                float L = s.capital ? Mathf.Max(s.radius, 120f) : 10f;
                float a = watchAngle + orbit;
                Vector3 dir = (s.Forward * Mathf.Cos(a) + s.Right * Mathf.Sin(a)).normalized;
                tPos = s.pos + dir * L * watchDist + Vector3.up * L * 0.42f;
                tRot = Quaternion.LookRotation((s.pos - tPos).normalized, Vector3.up);
                tFov = 42f;
                if (shipCam != null)
                {
                    shipCamT += rdt;
                    int c = (int)(shipCamT * 0.5f) % (shipCam.Length / 6) * 6;
                    tPos = s.pos + s.rot * new Vector3(shipCam[c], shipCam[c + 1], shipCam[c + 2]) * (shipRow != null ? Layouts.Get(s.team, s.cls).length * 0.5f : 1f); tRot = s.rot * Quaternion.Euler(-shipCam[c + 4], shipCam[c + 3], 0f); tFov = shipCam[c + 5];
                }
                if (scarCam > 0)
                {
                    shipCamT += rdt;
                    int c = (int)(shipCamT * 0.5f);
                    if (Views.Wound(s, c / 2, out Vector3 wp, out Vector3 wn, out float wr))
                    {
                        Vector3 along = Vector3.ProjectOnPlane(s.Forward, wn).normalized;
                        Vector3 look = (c & 1) == 0 ? (wn + s.Up * 0.10f).normalized : (wn * 0.52f + along * 0.80f + s.Up * 0.22f).normalized;
                        tPos = wp + look * (wr * scarCam * 0.01f); tRot = Quaternion.LookRotation((wp - tPos).normalized, s.Up); tFov = 45f;
                    }
                }
            }
            else if (subject == null || st == GameState.Title || st == GameState.Briefing)
            {
                Ship s = Views.ShowcaseShip != null ? Views.ShowcaseShip : (w.flagship ?? subject);
                kind = 0;
                orbit += rdt * 0.045f;
                Vector3 c = s != null ? s.pos : Vector3.zero;
                float L = s != null ? Mathf.Max(s.radius, 120f) : 350f;
                Vector3 fw = s != null ? s.Forward : Vector3.forward, rt = s != null ? s.Right : Vector3.right;
                float a = 0.78f + Mathf.Sin(orbit) * 0.30f;
                Vector3 dir = (fw * Mathf.Cos(a) + rt * Mathf.Sin(a)).normalized;
                tPos = c + dir * L * (st == GameState.Title ? 3.0f : 3.1f) + Vector3.up * L * (0.34f + 0.14f * Mathf.Sin(orbit * 0.7f));
                // the ship sits in the right half of the frame, clear of the menu column
                tRot = Quaternion.LookRotation((c - tPos).normalized, Vector3.up) * Quaternion.Euler(st == GameState.Title ? 6.0f : 1.5f, st == GameState.Title ? -10.5f : -11.5f, 0f);
                tFov = 38f;
            }
            else if (st == GameState.Playing && LastShot(rdt, ref tPos, ref tRot, ref tFov))
            {
                kind = 8;
                upVec = Vector3.up;
            }
            else if (!subject.alive && !subject.capital)
            {
                kind = 4;
                tPos = pos + (pos - subject.pos).normalized * rdt * 6f;
                tRot = Quaternion.Slerp(rot, Quaternion.LookRotation((subject.pos - pos).normalized, upVec), 1f - Mathf.Exp(-3f * rdt));
                tFov = 55f;
            }
            else if (w.mode == PlayerMode.Command || subject.capital)
            {
                kind = 1;
                Vector3 a = w.aimDir.sqrMagnitude > 0.01f ? w.aimDir.normalized : subject.Forward;
                float scale = Mathf.Max(subject.radius, 100f) / 345f;
                float dist = Mathf.Lerp(400f, 1450f, Mathf.Pow(Mathf.Clamp01(w.camZoom01), 1.4f)) * Mathf.Lerp(0.6f, 1f, scale);
                Vector3 right = Vector3.Cross(Vector3.up, a);
                if (right.sqrMagnitude < 1e-4f) right = Vector3.right;
                right.Normalize();
                Vector3 up = Vector3.Cross(a, right);
                // she lies below the sight and a little to the left of it: the shot goes out past her tower, over the forward turrets
                Vector3 focus = subject.pos + Vector3.up * 22f * scale;
                tPos = focus - a * dist + up * dist * 0.168f + right * dist * 0.092f;
                tRot = Quaternion.LookRotation(a, up);
                tFov = 48f;
                upVec = up;
                if (w.onBridge && w.mode == PlayerMode.Command && subject.alive && !over && Bridge.I != null)
                {
                    // the captain on the bridge: the room keeps level on the screen, the stars tilt when she heels
                    kind = 7;
                    Vector3 su = subject.Up, bu = su - a * Vector3.Dot(su, a);
                    if (bu.sqrMagnitude > 1e-4f) up = bu.normalized;
                    tPos = subject.ToWorld(Bridge.Eye(subject));
                    tRot = Quaternion.LookRotation(a, up);
                    tFov = BridgeFov; upVec = up;
                }
                scopeK = Mathf.MoveTowards(scopeK, w.scope && st == GameState.Playing ? 1f : 0f, rdt / 0.20f);
                if (scopeK > 0f)
                {
                    // the gun director on top of the bridge: nothing of the own ship in the way, magnified
                    float k = M.Ease(scopeK);
                    Vector3 eye = subject.ToWorld(new Vector3(0f, subject.radius * 0.385f, subject.radius * 0.10f));
                    tPos = Vector3.Lerp(tPos, eye, k);
                    tFov = Mathf.Lerp(tFov, w.scopeFov, k);
                }
            }
            else
            {
                bool launching = w.mode == PlayerMode.Launching || subject.spawn01 < 1f, hall = launching && w.hallOn;
                kind = launching ? 2 : 3;
                Vector3 a = launching ? subject.Forward : (w.aimDir.sqrMagnitude > 0.01f ? w.aimDir.normalized : subject.Forward);
                Vector3 su = subject.Up, nose = subject.Forward;
                // behind the craft the horizon leans with the turn, but less than the craft itself: one sees it bank, and a barrel roll does not spin the world
                Vector3 lean = !w.firstPerson && subject.rideUp.sqrMagnitude > 0.5f ? subject.rideUp : su;
                upVec = Vector3.Slerp(upVec, lean, 1f - Mathf.Exp(-(launching ? 12f : 5f) * rdt));
                // the view runs half way ahead of the nose toward the aim; the camera itself stays nearly square behind the tail
                Vector3 view = launching ? nose : Vector3.Slerp(nose, a, 0.5f).normalized, tail = launching ? nose : Vector3.Slerp(nose, a, 0.22f).normalized;
                Vector3 up = upVec - view * Vector3.Dot(upVec, view);
                if (up.sqrMagnitude < 1e-4f) up = su;
                up.Normalize(); upVec = up;
                float boost = subject.boosting ? 1f : 0f;
                if (boost > 0f && lastBoost <= 0f) speedKick = 1f;                 // the burner lights: a kick in the back
                lastBoost = boost;
                speedKick = Mathf.Max(0f, speedKick - rdt * 2.2f);
                float sp01 = Mathf.Clamp01(subject.vel.magnitude / 240f);
                if (w.firstPerson && !over)
                {
                    // the pilot's eyes: the head turns ahead of the craft, toward where the player aims
                    kind = 6;
                    Vector3 lookDir = launching ? nose : Vector3.Slerp(nose, a, 0.72f).normalized;
                    // however low the prey dives, the pilot keeps his eyes over the coaming: the board must not fill the view
                    Vector3 ll = Quaternion.Inverse(subject.rot) * lookDir;
                    float ly = Mathf.Clamp(Mathf.Atan2(ll.x, ll.z) * Mathf.Rad2Deg, -62f, 62f), lp = Mathf.Asin(Mathf.Clamp(ll.y, -1f, 1f)) * Mathf.Rad2Deg;
                    if (lp < 0f) lp = -13f * (1f - Mathf.Exp(lp / 13f));
                    lookDir = subject.rot * (Quaternion.Euler(-lp, ly, 0f) * Vector3.forward);
                    Vector3 cu = su - lookDir * Vector3.Dot(su, lookDir);
                    if (cu.sqrMagnitude < 1e-4f) cu = up;
                    tPos = subject.ToWorld(Cockpit.Eye);
                    tRot = Quaternion.LookRotation(lookDir, cu.normalized);
                    tFov = launching ? Mathf.Lerp(64f, 80f, M.Ease(w.launch01)) : 63f + 5f * sp01 + 9f * boost;
                }
                else if (hall && w.landing)
                {
                    // coming home, from the deck beside the track: the machine comes in through the bright mouth, grows, and stops before us
                    float near = M.Ease(Mathf.InverseLerp(6f, -44f, w.hallZ));                      // the camera goes to meet it, and never quite stands still
                    Vector3 c = Vector3.Lerp(new Vector3(3.4f, 0.9f, -57f), new Vector3(5.6f, -0.35f, -62.5f), near) + new Vector3(-0.55f, 0.12f, 0.5f) * (w.land01 * w.land01), m = new Vector3(0f, 0.5f, Mathf.Min(w.hallZ, 6f)), l = Vector3.Lerp(new Vector3(-0.6f, 0.9f, 2f), m, 0.72f + 0.2f * near) + new Vector3(-0.9f, 0f, 0f) * near;
                    tPos = w.hallPos + w.hallRot * c;
                    tRot = w.hallRot * Quaternion.LookRotation((l - c).normalized, Vector3.up);
                    tFov = Mathf.Lerp(30f, 50f, M.Ease(w.land01 * 1.15f));
                    upVec = w.hallRot * Vector3.up; offset = tPos - subject.pos;
                    if (hallCam != null) { tPos = w.hallPos + w.hallRot * new Vector3(hallCam[0], hallCam[1], hallCam[2]); tRot = w.hallRot * Quaternion.Euler(-hallCam[4], hallCam[3], 0f); tFov = 55f; }
                }
                else if (hall)
                {
                    // the start: from low beside the tail round to its place behind the fighter while the signals count, then left behind a little by the catapult
                    float e = M.Ease((w.hallHold - 0.06f) / 0.90f), z = w.hallZ;
                    Vector3 from = new Vector3(-6.6f, -0.95f, -10.6f), to = new Vector3(0f, 3.5f, -15f - 0.052f * Vector3.Dot(subject.vel - (w.flagship != null ? w.flagship.vel : Vector3.zero), nose));
                    Vector3 lookA = new Vector3(0.9f, 0.55f, 3.0f), lookB = new Vector3(0f, 1.1f, 46f);
                    Vector3 c = Vector3.Lerp(from, to, e), l = Vector3.Lerp(lookA, lookB, e * e);
                    tPos = w.hallPos + w.hallRot * (c + Vector3.forward * z);
                    tRot = w.hallRot * Quaternion.LookRotation((l - c).normalized, Vector3.up);
                    tFov = Mathf.Lerp(Mathf.Lerp(50f, 60f, e), 80f, M.Ease(w.launch01 * 1.3f));
                    upVec = w.hallRot * Vector3.up; offset = tPos - subject.pos;
                    if (hallCam != null) { tPos = w.hallPos + w.hallRot * new Vector3(hallCam[0], hallCam[1], hallCam[2]); tRot = w.hallRot * Quaternion.Euler(-hallCam[4], hallCam[3], 0f); tFov = 55f; }
                }
                else
                {
                    Vector3 want = launching ? (-tail * 15f + up * 3.6f) : (-tail * (23.0f + 4f * sp01 + 5f * boost - 5f * speedKick * speedKick) + up * 5.4f);
                    offset = lastKind == kind ? M.Damp(offset, want, launching ? 20f : 9f, rdt) : want;
                    tPos = subject.pos + offset;
                    tRot = Quaternion.LookRotation(view, up);
                    tFov = launching ? Mathf.Lerp(62f, 84f, M.Ease(w.launch01)) : 57f + 7f * sp01 + 12f * boost;
                    // however hard the player pulls, his own machine stays in the picture
                    float tv = Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad), th = tv * Cam.aspect;
                    Vector3 l = Quaternion.Inverse(tRot) * (subject.pos + su * 0.6f - tPos);
                    if (l.z > 1f)
                    {
                        float ex = Mathf.Atan(l.x / l.z), ey = Mathf.Atan(l.y / l.z), mx = Mathf.Atan(0.60f * th), my = Mathf.Atan(0.62f * tv);
                        float yawBy = ex > mx ? ex - mx : ex < -mx ? ex + mx : 0f, top = launching ? my : Mathf.Atan(-0.17f * tv), pitchBy = ey > top ? ey - top : ey < -my ? ey + my : 0f;
                        if (yawBy != 0f || pitchBy != 0f) tRot = tRot * Quaternion.Euler(-pitchBy * Mathf.Rad2Deg, yawBy * Mathf.Rad2Deg, 0f);
                    }
                }
            }
            if (kind != 1 && kind != 7) scopeK = 0f;
            Film = kind == 8;

            // ── blend between shots ──
            homeT = w.landing ? 0.5f : Mathf.Max(0f, homeT - rdt);
            if (w.landing != home)
            {
                home = w.landing;
                if (home) { lastKind = kind; blend = 1f; fov = tFov; Ui.I?.ScreenFlash(Color.black, 1f, 0.40f); }       // a blink, and we are at the flagship's side
            }
            if (kind != lastKind || (kind != 0 && subject != lastSubject && lastSubject != null))
            {
                // switching seats is instant; coming back to the bridge is a blink, not a flight through the armour
                bool off = (lastKind == 7 || (lastKind == 1 && w.hallOn)) && (kind == 2 || kind == 3 || kind == 6);          // from the bridge down to the catapult
                bool cut = (homeT > 0f && kind == 1) || (kind == 6 && lastKind == 3) || (kind == 3 && lastKind == 6) || kind == 7 || (kind == 1 && lastKind == 7) || off || kind == 8 || lastKind == 8;
                if (lastKind == 8) Ui.I?.ScreenFlash(Color.black, 1f, 0.55f);
                if ((kind == 7 && lastKind > 0) || off || (homeT > 0f && kind == 1)) Ui.I?.ScreenFlash(Color.black, 1f, lastKind == 1 ? 0.16f : 0.42f);
                if (lastKind >= 0 && !cut)
                {
                    blend = 0f; fromPos = pos; fromRot = rot;
                    rel = subject != null && subject == lastSubject && !subject.capital && kind != 4 && kind != 5;
                    fromRel = pos - lastSubjectPos;
                }
                if (cut) { blend = 1f; fov = tFov; }
                lastKind = kind;
            }
            lastSubject = subject;
            if (subject != null) lastSubjectPos = subject.pos;
            if (blend < 1f)
            {
                blend = Mathf.Min(1f, blend + rdt / (kind == 2 || kind == 6 ? 0.45f : 0.9f));
                float e = M.Ease(blend);
                pos = Vector3.Lerp(rel ? subject.pos + fromRel : fromPos, tPos, e);
                rot = Quaternion.Slerp(fromRot, tRot, e);
            }
            else { pos = tPos; rot = tRot; }
            fov = M.Damp(fov, tFov, scopeK > 0f ? 26f : 5f, rdt);

            // ── shake ──
            trauma = Mathf.Max(0f, trauma - rdt * 1.1f);
            float sh = trauma * trauma;
            if ((kind == 3 || kind == 6) && dt > 0f)
            {
                // skimming a hull at speed, or the burner: the airframe shudders
                float skim = Mathf.Clamp01(1f - w.hullNear / 34f) * Mathf.Clamp01(subject.vel.magnitude / 160f);
                sh = Mathf.Max(sh, 0.05f * skim * ShakeScale + 0.05f * speedKick * ShakeScale);
            }
            if ((kind == 2 || kind == 6) && w.landing && dt > 0f)
            {
                // the hold of the arresting gear, and the touch of the cradle
                sh = Mathf.Max(sh, (0.020f + (w.hallZ < 0f ? 0.030f : 0f)) * Mathf.Clamp01((1f - w.land01) * 4f - 0.6f) * ShakeScale);
                if (hallZ0 > -48.6f && w.hallZ <= -48.6f) Shake(kind == 6 ? 0.26f : 0.16f);
                hallZ0 = w.hallZ;
            }
            else if ((kind == 2 || kind == 6) && w.hallOn && w.hallHold > 0f && dt > 0f)
            {
                // on the catapult: a tremble while the engine runs up, hard rattling over the deck joints, a blow when the shuttle hits the buffers
                float go = w.hallHold >= 1f ? Mathf.Clamp01((w.hallZ + 74f) / 74f) : 0f;
                sh = Mathf.Max(sh, (w.hallHold < 1f ? 0.012f * w.hallHold * w.hallHold : w.hallZ < 1f ? 0.035f + 0.075f * Mathf.Sqrt(go) : 0f) * ShakeScale);
                if (hallZ0 < 1f && w.hallZ >= 1f) Shake(0.34f);
                hallZ0 = w.hallZ;
            }
            if (scopeK > 0.5f) sh *= 0.12f;                                       // the telescope is stabilised
            Quaternion shake = Quaternion.identity; Vector3 shakePos = Vector3.zero;
            if (sh > 0.0005f)
            {
                float t = Time.unscaledTime * 26f;
                shake = Quaternion.Euler((Mathf.PerlinNoise(t, 0.3f) - 0.5f) * 2.4f * sh, (Mathf.PerlinNoise(0.7f, t) - 0.5f) * 2.4f * sh, (Mathf.PerlinNoise(t, t * 0.6f) - 0.5f) * 3.2f * sh);
                shakePos = new Vector3(Mathf.PerlinNoise(t, 9.1f) - 0.5f, Mathf.PerlinNoise(5.5f, t) - 0.5f, 0f) * (kind == 1 ? 9f : kind == 7 ? 0f : 0.9f) * sh;
            }
            CamT.SetPositionAndRotation(pos + rot * shakePos, rot * shake);
            Cam.fieldOfView = fov;
            bool seat = kind == 6 && blend >= 1f;
            LaunchBay.I?.Tick((kind == 2 || kind == 6) && w.hallOn, kind == 6, CamT.position, subject, dt);
            SeatCam.Tick(rdt);
            Cockpit.I?.Tick(seat, subject, CamT.rotation, fov, rdt);
            Bridge.I?.Tick(kind == 7 && scopeK < 0.5f && st != GameState.Title, subject, CamT.rotation, fov, sh, rdt);
            CamVel = (pos - lastPos) / rdt;
            lastPos = pos;

            // ── scenery that rides with the camera ──
            Scenery(CamT.position);
            var b = Cur;
            // nebula: one cube face a frame after a change of battlefield, then fade it in
            if (nebCube != null && !nebCube.IsCreated()) bakeFace = 0;               // the graphics device was lost: painted anew
            if (bakeFace < 6) { BakeFace(bakeFace++); if (bakeFace == 6) nebCube.GenerateMips(); }
            else if (nebFade < 1f) { nebFade = Mathf.Min(1f, nebFade + rdt * 1.6f); skyMat.SetFloat("_NebFade", nebFade); }
            TickBelt(rdt);

            // ── lens ──
            dazzle = Mathf.Max(0f, dazzle - rdt * (0.7f + 3.2f * dazzle));
            if (grade != null) grade.postExposure.Override(0.25f + 1.35f * dazzle);
            if (bloom != null) bloom.intensity.Override(1.15f + 0.8f * dazzle);
            bool fly = kind == 3 || kind == 6;
            float speedK = fly && subject != null && subject.boosting ? 1f : 0f;
            if (blur != null) blur.intensity.Override(0f);       // it works from the camera's motion alone, so it would smear the very craft the camera rides with
            if (vignette != null) vignette.intensity.Override(Mathf.Lerp(0.30f, 0.46f, scopeK));
            if (lens != null) lens.intensity.Override(M.Damp(lens.intensity.value, -0.22f * speedK, 5f, rdt));
            if (chroma != null) chroma.intensity.Override(Mathf.Min(0.034f, 0.010f + 0.026f * sh + 0.012f * speedK));
        }

        /// <summary>Hangs the sky, the planet, its rings and the moon round a camera (they are infinitely far away: a second camera needs them round itself while it draws).</summary>
        public static void Scenery(Vector3 cp)
        {
            skyT.position = cp;
            var b = Cur;
            Vector3 pd = b.planetDir.normalized;
            float R = PlanetDist * Mathf.Tan(b.planetDeg * Mathf.Deg2Rad);
            Vector3 pc = cp + pd * PlanetDist;
            planetT.position = pc; planetT.localScale = Vector3.one * R * 1.004f;          // (Planet.shader finds the true sphere inside it)
            planetT.rotation = PlanetRot(b);
            haloT.position = pc; haloT.localScale = Vector3.one * R * (1f + HaloK);
            haloMat.SetVector(idCenter, pc); haloMat.SetFloat(idRadius, R); haloMat.SetFloat("_HaloK", HaloK);
            planetMat.SetVector(idCenter, pc); planetMat.SetFloat(idRadius, R);
            if (b.ring)
            {
                ringT.position = pc; ringT.localScale = Vector3.one * R * RingScale;
                ringT.rotation = Quaternion.Euler(b.ringTilt, 0f, 8f) * Quaternion.Euler(90f, 0f, 0f);
                ringMat.SetVector(idCenter, pc); ringMat.SetFloat(idRadius, R);
                Vector3 rn = ringT.forward;
                planetMat.SetVector("_RingN", new Vector4(rn.x, rn.y, rn.z, 1f)); planetMat.SetFloat("_RingOut", R * RingScale * 0.5f);
            }
            else planetMat.SetVector("_RingN", new Vector4(0f, 1f, 0f, 0f));
            if (b.moon)
            {
                float mr = PlanetDist * 0.8f * Mathf.Tan(b.moonDeg * Mathf.Deg2Rad);
                moonT.position = cp + b.moonDir.normalized * PlanetDist * 0.8f; moonT.localScale = Vector3.one * mr * (b.phobos ? 1f : 1.004f);
                moonMat.SetVector(idCenter, moonT.position); moonMat.SetFloat(idRadius, mr);
            }
        }
    }
}
