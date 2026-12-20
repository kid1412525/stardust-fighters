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
        public int rocks;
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
        static readonly System.Collections.Generic.List<Transform> rocks = new System.Collections.Generic.List<Transform>();
        static readonly System.Collections.Generic.List<Vector3> rockPos = new System.Collections.Generic.List<Vector3>();

        // rig state
        static Vector3 pos, lastPos, offset, upVec = Vector3.up, fromPos;
        static Quaternion rot = Quaternion.identity, fromRot = Quaternion.identity;
        static float fov = 50f, trauma, blend = 1f, orbit, deathHold;
        static int lastKind = -1;
        static Ship lastSubject;
        const float PlanetDist = 30000f;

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
            chroma = p.Add<ChromaticAberration>(true); chroma.intensity.Override(0.06f);
            grain = p.Add<FilmGrain>(true); grain.type.Override(FilmGrainLookup.Thin1); grain.intensity.Override(0.14f); grain.response.Override(0.8f);
            blur = p.Add<MotionBlur>(true); blur.intensity.Override(0f); blur.quality.Override(MotionBlurQuality.Medium);
            lens = p.Add<LensDistortion>(true); lens.intensity.Override(0f);

            RenderSettings.fog = false;
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = Color.black;

            skyMat = new Material(Mats.ShSky);
            skyT = MakeObj("Sky", Mats.SkyCube, skyMat).transform;
            // the nebula is marched through a volume once per battlefield and kept in a cube map (alpha = what it lets through)
            nebCube = new RenderTexture(1024, 1024, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
            { name = "Nebula", dimension = TextureDimension.Cube, useMipMap = false, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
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
        static readonly float watchDist = ArgInt("-watchdist", 150) * 0.01f, watchAngle = ArgInt("-watchangle", 60) * Mathf.Deg2Rad;
        static int ArgInt(string name, int def)
        {
            var a = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(a, name), v;
            return i >= 0 && i + 1 < a.Length && int.TryParse(a[i + 1], out v) ? v : def;
        }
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
                planetDir = new Vector3(-0.62f, -0.16f, 0.77f), planetDeg = 17f, bands = 11f, ring = true, ringTilt = 16f
            };
            // 2 — Jupiter: above the cloud tops, the great red spot below
            Backdrops[1] = new Backdrop
            {
                sunDir = new Vector3(-0.45f, 0.5f, -0.6f), sun = new Color(1f, 0.96f, 0.9f), sunSize = 0.85f,
                nebA = new Color(0.10f, 0.14f, 0.40f), nebB = new Color(0.36f, 0.14f, 0.24f), nebC = new Color(0.95f, 0.62f, 0.34f), band = new Color(0.6f, 0.6f, 0.75f),
                nebScale = 1.7f, nebAmount = 0.5f, bandAxis = new Vector3(-0.4f, 0.8f, 0.2f), seed = new Vector3(11.2f, 2.4f, 5.9f),
                ambSky = new Color(0.085f, 0.10f, 0.15f), ambGround = new Color(0.11f, 0.08f, 0.06f), rim = new Color(0.55f, 0.7f, 1f, 1f),
                planetType = 0, pA = new Color(0.86f, 0.72f, 0.56f), pB = new Color(0.60f, 0.36f, 0.22f), pC = new Color(0.95f, 0.90f, 0.82f), atmo = new Color(1f, 0.78f, 0.55f),
                planetDir = new Vector3(0.28f, -0.78f, 0.56f), planetDeg = 34f, bands = 15f, spot = true, axis = new Vector3(1f, 0.36f, 0f), moon = true, moonDir = new Vector3(-0.55f, 0.3f, 0.78f), moonDeg = 1.5f
            };
            // 3 — the asteroid belt: a grey dwarf world and drifting rocks
            Backdrops[2] = new Backdrop
            {
                sunDir = new Vector3(0.3f, 0.22f, 0.93f), sun = new Color(1f, 0.92f, 0.78f), sunSize = 1.25f, sunIntensity = 1.65f,
                nebA = new Color(0.16f, 0.15f, 0.26f), nebB = new Color(0.26f, 0.13f, 0.10f), nebC = new Color(0.95f, 0.78f, 0.5f), band = new Color(0.75f, 0.68f, 0.6f),
                nebScale = 1.3f, nebAmount = 0.5f, bandAxis = new Vector3(0.1f, 0.95f, -0.2f), seed = new Vector3(5.5f, 9.1f, 2.2f),
                ambSky = new Color(0.10f, 0.095f, 0.10f), ambGround = new Color(0.06f, 0.05f, 0.05f), rim = new Color(1f, 0.82f, 0.6f, 1f),
                planetType = 1, pA = new Color(0.50f, 0.47f, 0.43f), pB = new Color(0.27f, 0.25f, 0.24f), pC = new Color(0.78f, 0.75f, 0.70f), atmo = new Color(0.25f, 0.24f, 0.22f),
                planetDir = new Vector3(-0.7f, -0.3f, -0.64f), planetDeg = 10f, rocks = 52
            };
            // 4 — Mars below, Phobos overhead
            Backdrops[3] = new Backdrop
            {
                sunDir = new Vector3(0.62f, 0.3f, 0.72f), sun = new Color(1f, 0.96f, 0.88f), sunSize = 1.1f,
                nebA = new Color(0.08f, 0.10f, 0.32f), nebB = new Color(0.30f, 0.10f, 0.22f), nebC = new Color(0.9f, 0.7f, 0.6f), band = new Color(0.65f, 0.6f, 0.75f),
                nebScale = 1.7f, nebAmount = 0.34f, bandAxis = new Vector3(0.5f, 0.7f, 0.5f), seed = new Vector3(1.9f, 4.4f, 8.8f),
                ambSky = new Color(0.09f, 0.095f, 0.14f), ambGround = new Color(0.15f, 0.085f, 0.06f), rim = new Color(0.6f, 0.7f, 1f, 1f),
                planetType = 1, pA = new Color(0.74f, 0.38f, 0.21f), pB = new Color(0.44f, 0.21f, 0.13f), pC = new Color(0.90f, 0.66f, 0.46f), atmo = new Color(1f, 0.62f, 0.42f),
                planetDir = new Vector3(-0.25f, -0.82f, 0.5f), planetDeg = 33f, moon = true, moonDir = new Vector3(0.75f, 0.2f, -0.6f), moonDeg = 2.2f, rocks = 6
            };
            // 5 — beyond Neptune: a cold blue giant and a violet void
            Backdrops[4] = new Backdrop
            {
                sunDir = new Vector3(-0.2f, 0.18f, 0.96f), sun = new Color(0.86f, 0.9f, 1f), sunSize = 0.5f, sunIntensity = 1.5f,
                nebA = new Color(0.16f, 0.06f, 0.46f), nebB = new Color(0.42f, 0.05f, 0.30f), nebC = new Color(0.45f, 0.75f, 1f), band = new Color(0.55f, 0.5f, 0.9f),
                nebScale = 1.25f, nebAmount = 1.0f, bandAxis = new Vector3(-0.3f, 0.9f, 0.1f), seed = new Vector3(8.3f, 1.2f, 6.6f),
                ambSky = new Color(0.085f, 0.075f, 0.16f), ambGround = new Color(0.05f, 0.04f, 0.09f), rim = new Color(0.62f, 0.5f, 1f, 1f),
                planetType = 0, pA = new Color(0.22f, 0.40f, 0.82f), pB = new Color(0.12f, 0.24f, 0.64f), pC = new Color(0.60f, 0.80f, 1f), atmo = new Color(0.4f, 0.65f, 1f),
                planetDir = new Vector3(0.66f, -0.22f, -0.72f), planetDeg = 15f, bands = 6f, rocks = 14
            };
            // title — the fleet at anchor over the ringed giant
            Backdrops[5] = new Backdrop
            {
                sunDir = new Vector3(0.58f, 0.34f, -0.74f), sun = new Color(1f, 0.93f, 0.82f), sunSize = 1f,
                nebA = new Color(0.07f, 0.15f, 0.44f), nebB = new Color(0.30f, 0.10f, 0.42f), nebC = new Color(0.9f, 0.6f, 0.3f), band = new Color(0.55f, 0.6f, 0.8f),
                nebScale = 1.5f, nebAmount = 0.6f, bandAxis = new Vector3(0.3f, 0.9f, 0.25f), seed = new Vector3(3.1f, 7.7f, 1.3f),
                ambSky = new Color(0.085f, 0.105f, 0.16f), ambGround = new Color(0.07f, 0.06f, 0.055f), rim = new Color(0.45f, 0.62f, 1f, 1f),
                planetType = 0, pA = new Color(0.86f, 0.73f, 0.50f), pB = new Color(0.60f, 0.44f, 0.29f), pC = new Color(0.96f, 0.90f, 0.78f), atmo = new Color(1f, 0.8f, 0.55f),
                planetDir = new Vector3(-0.5f, -0.2f, 0.84f), planetDeg = 21f, bands = 11f, ring = true, ringTilt = 14f
            };
        }

        static Quaternion PlanetRot(Backdrop b) { return Quaternion.FromToRotation(Vector3.up, b.axis.normalized) * Quaternion.Euler(b.ringTilt, 0f, 8f); }

        public static void SetBackdrop(int index)
        {
            index = Mathf.Clamp(index, 0, Backdrops.Length - 1);
            var b = Backdrops[index];
            Cur = b;
            Vector3 sd = b.sunDir.normalized;
            Sun.transform.rotation = Quaternion.LookRotation(-sd);
            Sun.color = b.sun; Sun.intensity = b.sunIntensity;
            Shader.SetGlobalVector(idSunD, sd);
            Shader.SetGlobalColor(idSunC, b.sun * b.sunIntensity);
            Shader.SetGlobalColor(idSky, b.ambSky); Shader.SetGlobalColor(idGround, b.ambGround); Shader.SetGlobalColor(idRim, b.rim);
            Vector3 pd = b.planetDir.normalized;
            Color fill = Color.Lerp(b.pA, b.atmo, 0.4f) * (0.10f + 0.011f * b.planetDeg) * Mathf.Clamp01(Vector3.Dot(pd, sd) * -0.5f + 0.75f);
            Shader.SetGlobalColor(idFillC, fill); Shader.SetGlobalVector(idFillD, pd);
            skyMat.SetColor("_NebA", b.nebA); skyMat.SetColor("_NebB", b.nebB); skyMat.SetColor("_NebC", b.nebC); skyMat.SetColor("_BandCol", b.band);
            skyMat.SetFloat("_NebScale", b.nebScale); skyMat.SetFloat("_NebAmount", b.nebAmount); skyMat.SetVector("_BandAxis", b.bandAxis.normalized);
            skyMat.SetVector("_Seed", b.seed); skyMat.SetFloat("_SunSize", b.sunSize);
            bakeFace = 0; nebFade = 0f; skyMat.SetFloat("_NebFade", 0f);
            foreach (var m in new[] { planetMat, haloMat, ringMat })
            {
                m.SetFloat("_Type", b.planetType); m.SetColor("_ColA", b.pA); m.SetColor("_ColB", b.pB); m.SetColor("_ColC", b.pC); m.SetColor("_Atmo", b.atmo);
                m.SetFloat("_Bands", b.bands); m.SetFloat("_Seed", b.seed.x);
                // the great spot faces the fleet, a little south of the equator
                Vector3 sp = Quaternion.Inverse(PlanetRot(b)) * (-pd + sd * 0.35f).normalized; sp.y = -0.34f; sp.Normalize();
                m.SetVector("_SpotDir", new Vector4(sp.x, sp.y, sp.z, b.spot ? 1f : 0f));
            }
            moonMat.SetColor("_ColA", new Color(0.55f, 0.55f, 0.58f)); moonMat.SetColor("_ColB", new Color(0.3f, 0.3f, 0.33f)); moonMat.SetColor("_ColC", new Color(0.8f, 0.8f, 0.82f));
            moonMat.SetColor("_Atmo", Color.black); moonMat.SetFloat("_Seed", b.seed.y);
            ringT.gameObject.SetActive(b.ring);
            moonT.gameObject.SetActive(b.moon);
            // drifting rocks beyond the battle (scenery only)
            for (int i = 0; i < rocks.Count; i++) Object.Destroy(rocks[i].gameObject);
            rocks.Clear(); rockPos.Clear();
            var rng = new Rng(index * 77 + 5);
            for (int i = 0; i < b.rocks; i++)
            {
                var g = MakeObj("Rock", ModelLib.MeshOf("Asteroid" + (1 + i % 3)), Mats.Rock);
                g.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.On;
                Vector3 d = rng.OnSphere(); d.y *= 0.35f; d.Normalize();
                float dist = rng.Range(7600f, 15000f);
                g.transform.position = d * dist;
                g.transform.rotation = Quaternion.LookRotation(rng.OnSphere(), rng.OnSphere());
                g.transform.localScale = Vector3.one * rng.Range(90f, 520f);
                rocks.Add(g.transform); rockPos.Add(rng.OnSphere());
            }
        }

        public static void ApplyQuality(int q)
        {
            var asset = UniversalRenderPipeline.asset;
            if (asset != null)
            {
                asset.renderScale = q == 0 ? 0.75f : 1f;
                if (skyMat != null) skyMat.SetFloat("_NebSteps", q == 0 ? 12f : q == 1 ? 18f : 24f);
                asset.shadowDistance = q == 0 ? 2200f : 4200f;
                asset.msaaSampleCount = 1;
            }
            QualitySettings.shadows = UnityEngine.ShadowQuality.All;
            if (bloom != null) bloom.highQualityFiltering.Override(q >= 2);
            if (grain != null) grain.active = q >= 1;
            if (blur != null) blur.active = q >= 1;
            var cd = Cam != null ? Cam.GetUniversalAdditionalCameraData() : null;
            if (cd != null) cd.antialiasing = q == 0 ? AntialiasingMode.FastApproximateAntialiasing : AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            QualityLevel = q;
        }

        public static void Shake(float amount) { trauma = Mathf.Min(1f, trauma + amount * ShakeScale); }

        /// <summary>World position → viewport (x, y in 0..1, z > 0 in front).</summary>
        public static Vector3 ToViewport(Vector3 world) { return Cam.WorldToViewportPoint(world); }

        public static void Tick(float dt, float unscaledDt)
        {
            T += dt;
            Shader.SetGlobalFloat(idTime, T);
            if (dt <= 0f && unscaledDt <= 0f) return;
            float rdt = Mathf.Max(unscaledDt, 1e-4f);

            // ── choose the shot ──
            var w = G.W;
            GameState st = G.Game != null ? G.Game.State : GameState.Title;
            Ship subject = w.player;
            int kind;            // 0 showcase orbit, 1 command, 2 launching, 3 fighter, 4 wreck hold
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
                float L = Mathf.Max(s.radius, 120f);
                float a = watchAngle + orbit;
                Vector3 dir = (s.Forward * Mathf.Cos(a) + s.Right * Mathf.Sin(a)).normalized;
                tPos = s.pos + dir * L * watchDist + Vector3.up * L * 0.42f;
                tRot = Quaternion.LookRotation((s.pos - tPos).normalized, Vector3.up);
                tFov = 42f;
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
                tPos = c + dir * L * (st == GameState.Title ? 3.0f : 2.55f) + Vector3.up * L * (0.34f + 0.14f * Mathf.Sin(orbit * 0.7f));
                // the ship sits in the right half of the frame, clear of the menu column
                tRot = Quaternion.LookRotation((c - tPos).normalized, Vector3.up) * Quaternion.Euler(st == GameState.Title ? 6.5f : -2.5f, st == GameState.Title ? -9.5f : 0f, 0f);
                tFov = 38f;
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
                float dist = Mathf.Lerp(430f, 1750f, Mathf.Clamp01(w.camZoom01)) * Mathf.Lerp(0.6f, 1f, scale);
                Vector3 right = Vector3.Cross(Vector3.up, a);
                if (right.sqrMagnitude < 1e-4f) right = Vector3.right;
                right.Normalize();
                Vector3 up = Vector3.Cross(a, right);
                Vector3 focus = subject.pos + Vector3.up * 30f * scale;
                tPos = focus - a * dist + up * dist * 0.135f;
                tRot = Quaternion.LookRotation(a, up);
                tFov = 48f;
                upVec = up;
                if (st == GameState.Result) { orbit += rdt * 0.05f; }
            }
            else
            {
                bool launching = w.mode == PlayerMode.Launching || subject.spawn01 < 1f;
                kind = launching ? 2 : 3;
                Vector3 a = launching ? subject.Forward : (w.aimDir.sqrMagnitude > 0.01f ? w.aimDir.normalized : subject.Forward);
                Vector3 su = subject.Up;
                upVec = Vector3.Slerp(upVec, su, 1f - Mathf.Exp(-(launching ? 12f : 3.2f) * rdt));
                Vector3 up = upVec - a * Vector3.Dot(upVec, a);
                if (up.sqrMagnitude < 1e-4f) up = su;
                up.Normalize(); upVec = up;
                float boost = subject.boosting ? 1f : 0f;
                Vector3 want = launching ? (-a * 15f + up * 3.6f) : (-a * (25f + 5f * boost) + up * 6.2f);
                offset = lastKind == kind ? M.Damp(offset, want, launching ? 20f : 9f, rdt) : want;
                tPos = subject.pos + offset;
                tRot = Quaternion.LookRotation(a, up);
                tFov = launching ? Mathf.Lerp(62f, 84f, M.Ease(w.launch01)) : 60f + 13f * boost;
            }

            // ── blend between shots ──
            if (kind != lastKind || (kind != 0 && subject != lastSubject && lastSubject != null))
            {
                if (lastKind >= 0) { blend = 0f; fromPos = pos; fromRot = rot; }
                lastKind = kind;
            }
            lastSubject = subject;
            if (blend < 1f)
            {
                blend = Mathf.Min(1f, blend + rdt / (kind == 2 ? 0.45f : 0.9f));
                float e = M.Ease(blend);
                pos = Vector3.Lerp(fromPos, tPos, e);
                rot = Quaternion.Slerp(fromRot, tRot, e);
            }
            else { pos = tPos; rot = tRot; }
            fov = M.Damp(fov, tFov, 5f, rdt);

            // ── shake ──
            trauma = Mathf.Max(0f, trauma - rdt * 1.1f);
            float sh = trauma * trauma;
            Quaternion shake = Quaternion.identity; Vector3 shakePos = Vector3.zero;
            if (sh > 0.0005f)
            {
                float t = Time.unscaledTime * 26f;
                shake = Quaternion.Euler((Mathf.PerlinNoise(t, 0.3f) - 0.5f) * 2.4f * sh, (Mathf.PerlinNoise(0.7f, t) - 0.5f) * 2.4f * sh, (Mathf.PerlinNoise(t, t * 0.6f) - 0.5f) * 3.2f * sh);
                shakePos = new Vector3(Mathf.PerlinNoise(t, 9.1f) - 0.5f, Mathf.PerlinNoise(5.5f, t) - 0.5f, 0f) * (kind == 1 ? 9f : 0.9f) * sh;
            }
            CamT.SetPositionAndRotation(pos + rot * shakePos, rot * shake);
            Cam.fieldOfView = fov;
            CamVel = (pos - lastPos) / rdt;
            lastPos = pos;

            // ── scenery that rides with the camera ──
            Vector3 cp = CamT.position;
            skyT.position = cp;
            var b = Cur;
            Vector3 pd = b.planetDir.normalized;
            float R = PlanetDist * Mathf.Tan(b.planetDeg * Mathf.Deg2Rad);
            Vector3 pc = cp + pd * PlanetDist;
            planetT.position = pc; planetT.localScale = Vector3.one * R;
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
            // nebula: one cube face a frame after a change of battlefield, then fade it in
            if (bakeFace < 6) BakeFace(bakeFace++);
            else if (nebFade < 1f) { nebFade = Mathf.Min(1f, nebFade + rdt * 1.6f); skyMat.SetFloat("_NebFade", nebFade); }
            if (b.moon)
            {
                float mr = PlanetDist * 0.8f * Mathf.Tan(b.moonDeg * Mathf.Deg2Rad);
                moonT.position = cp + b.moonDir.normalized * PlanetDist * 0.8f; moonT.localScale = Vector3.one * mr;
            }
            for (int i = 0; i < rocks.Count; i++) rocks[i].Rotate(rockPos[i], rdt * 1.5f, Space.World);

            // ── lens ──
            bool fly = kind == 3;
            float speedK = fly && subject != null && subject.boosting ? 1f : 0f;
            if (blur != null) blur.intensity.Override(fly ? 0.22f + 0.2f * speedK : 0f);
            if (lens != null) lens.intensity.Override(M.Damp(lens.intensity.value, -0.22f * speedK, 5f, rdt));
            if (chroma != null) chroma.intensity.Override(0.06f + 0.5f * sh + 0.12f * speedK);
        }
    }
}
