using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace Star
{
    /// <summary>Particles, flashes, lights, debris, time effects. Implements the IFx seam used by the logic.</summary>
    public sealed class Fx : IFx
    {
        public static Fx I;
        public const byte Glow = 0, Flare = 1, Smoke = 2, Ring = 3, Spark = 4, Fire = 5, Hex = 6, Ribbon = 7;
        /// <summary>Flipbooks of computed gas (Tools/vfx/blast.py): 8–10 fireballs, 11 a burst out of a surface, 12 and 13 fires that burn on, 16–18 the smoke of the fireballs alone.</summary>
        public const byte Ball = 8, Burst = 11, Plume = 12, Puff = 16;

        [StructLayout(LayoutKind.Sequential)]
        struct PV { public Vector3 pos; public Vector3 normal; public Color32 color; public Vector4 uv0; public Vector4 uv1; }

        struct P
        {
            public Vector3 pos, vel, across; public float size, grow, rot, spin, age, life, intensity, drag, seed, stretch; public Color32 col; public byte shape;
        }
        struct S { public Vector3 pos, axis; public float size, rot, intensity, age, seed; public Color32 col; public byte shape; }
        struct D { public Vector3 pos, vel, axis; public float ang, spin, scale, age, life; public int mesh; public bool hot; }
        /// <summary>Something burning on its way out of a blast. It draws a ribbon of fire and smoke behind it (kind 0 fragment, 1 pellet of a Type 3 shell: a thread of pale smoke, 2 rides with a piece of debris).</summary>
        struct T { public Vector3 pos, vel; public float size, age, life, drag, seed, gap, run, smoke, gapRun; public byte kind; public int slot; }
        struct Q { public Vector3 pos, vel; public float size, t; public Team team; }         // delayed secondary blast
        struct L { public Light light; public float age, life, peak; }

        const int MaxP = 12000, MaxS = 2600, MaxF = 400, MaxQ = MaxP + MaxS + MaxF, MaxD = 300, MaxT = 300, MaxPop = 48;
        readonly S[] fs = new S[MaxF]; int fc;                                    // fires that burn on (drawn anew every frame)
        readonly float[] sortKey = new float[MaxP + MaxF]; readonly int[] sortId = new int[MaxP + MaxF];
        readonly T[] ts = new T[MaxT]; int tn;
        // the ribbons' points: a ring of the last RN for each burning thing
        const int RN = 20;
        struct Rp { public Vector3 pos; public float t, run; }
        readonly Rp[] rp = new Rp[MaxT * RN]; readonly int[] rHead = new int[MaxT], rCount = new int[MaxT], rFree = new int[MaxT]; int rFreeN;
        readonly Q[] qs = new Q[MaxPop]; int qc;
        readonly P[] ps = new P[MaxP]; int pc;
        readonly S[] ss = new S[MaxS]; int sc;
        readonly D[] ds = new D[MaxD]; int dc;
        readonly PV[] verts = new PV[MaxQ * 4];
        readonly L[] lights = new L[10];
        readonly Mesh mesh;
        const int Scraps = 9;                                                    // Tools/blender/wreck.py
        readonly Mesh[] debrisMesh = new Mesh[Scraps];
        readonly Matrix4x4[][] debrisM = new Matrix4x4[Scraps][];
        readonly int[] debrisN = new int[Scraps];
        readonly Vector3[] dust = new Vector3[220];
        readonly Rng rng = new Rng(4242);
        float hitStop, slowT, slowDur, slowScale = 1f;
        float sndMuzzleT;

        public Fx()
        {
            I = this;
            mesh = new Mesh { name = "Particles" };
            mesh.MarkDynamic();
            mesh.SetVertexBufferParams(MaxQ * 4,
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4));
            var idx = new int[MaxQ * 6];
            for (int i = 0; i < MaxQ; i++)
            {
                int v = i * 4, k = i * 6;
                idx[k] = v; idx[k + 1] = v + 2; idx[k + 2] = v + 1; idx[k + 3] = v; idx[k + 4] = v + 3; idx[k + 5] = v + 2;
            }
            mesh.SetIndexBufferParams(MaxQ * 6, IndexFormat.UInt32);
            mesh.SetIndexBufferData(idx, 0, 0, idx.Length);
            mesh.subMeshCount = 1;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, 0), MeshUpdateFlags.DontRecalculateBounds);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1e6f);
            var go = new GameObject("Particles");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = Mats.Particle; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            for (int i = 0; i < Scraps; i++) { debrisMesh[i] = ModelLib.MeshOf("Debris" + (i + 1)); debrisM[i] = new Matrix4x4[MaxD]; }
            for (int i = 0; i < lights.Length; i++)
            {
                var lg = new GameObject("FxLight");
                Object.DontDestroyOnLoad(lg);
                var l = lg.AddComponent<Light>();
                l.type = LightType.Point; l.shadows = LightShadows.None; l.enabled = false;
                lights[i].light = l;
            }
            for (int i = 0; i < MaxT; i++) rFree[rFreeN++] = i;
            for (int i = 0; i < dust.Length; i++) dust[i] = new Vector3(rng.Range(-1f, 1f), rng.Range(-1f, 1f), rng.Range(-1f, 1f)) * DustBox;
        }
        const float DustBox = 260f;

        /// <summary>Diagnostics: "-x1" … "-x9" on the command line switch single effects off, to find what a frame is spent on.</summary>
        public static bool X(int n) { return System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-x" + n) >= 0; }
        static readonly bool x1 = X(1), x3 = X(3), x6 = X(6);

        public string Stats() { return "particles=" + pc + " streamers=" + tn + " debris=" + dc + " pops=" + qc; }

        public void ClearAll()
        {
            pc = 0; sc = 0; dc = 0; qc = 0; fc = 0;
            while (tn > 0) rFree[rFreeN++] = ts[--tn].slot;
            for (int i = 0; i < lights.Length; i++) { lights[i].light.enabled = false; lights[i].life = 0f; }
            hitStop = 0f; slowT = 0f; G.TimeScale = 1f;
        }

        // ───────────── emission ─────────────
        public void Emit(byte shape, Vector3 pos, Vector3 vel, float size, float life, Color32 col, float intensity, float grow = 0f, float drag = 0f, float spin = 0f, float stretch = 0f)
        {
            int i;
            if (pc < MaxP) i = pc++;
            else i = rng.Range(0, MaxP);
            ps[i] = new P { shape = shape, pos = pos, vel = vel, size = size, life = life, col = col, intensity = intensity, grow = grow, drag = drag, spin = spin, stretch = stretch,
                            rot = rng.Range(0f, 6.283f), seed = rng.Value, age = 0f };
        }

        /// <summary>One computed fireball. size = half the width of its picture (the cloud comes to fill about two thirds of that); up ≠ 0: it bursts out of a surface that way.</summary>
        public void Blast(Vector3 pos, Vector3 vel, float size, float life, float heat, float delay = 0f, Vector3 up = default(Vector3), float opacity = 1f, float from = 0f)
        {
            int i = pc < MaxP ? pc++ : rng.Range(0, MaxP);
            bool burst = up.sqrMagnitude > 1e-6f;
            var c = Soot; c.a = (byte)(255f * Mathf.Clamp01(opacity));
            ps[i] = new P { shape = burst ? Burst : (byte)(Ball + rng.Range(0, 3)), pos = pos, vel = vel, size = size, life = life, age = from * life - delay, col = c, intensity = heat, across = burst ? up.normalized : Vector3.zero,
                            rot = rng.Range(0f, 6.283f), seed = rng.Value, grow = size * 0.05f, drag = 0.8f, spin = rng.Range(-0.07f, 0.07f) };
        }

        /// <summary>A puff of smoke that swells, tears and thins away; glow > 0: it still smoulders at first.</summary>
        public void SmokePuff(Vector3 pos, Vector3 vel, float size, float life, Color32 col, float glow = 0f, float delay = 0f)
        {
            int i = pc < MaxP ? pc++ : rng.Range(0, MaxP);
            ps[i] = new P { shape = (byte)(Puff + rng.Range(0, 3)), pos = pos, vel = vel, size = size, life = life, age = -delay, col = col, intensity = glow, rot = rng.Range(0f, 6.283f), seed = rng.Value, grow = size * 0.18f / life, drag = 0.9f, spin = rng.Range(-0.10f, 0.10f) };
        }

        /// <summary>A fire that burns on where it stands: call it every frame. axis = where it streams to, phase = its own clock (one turn is the length of the film).</summary>
        public void Burning(Vector3 pos, Vector3 axis, float width, float length, float phase, float seed, float heat, float opacity, bool smoky)
        {
            if (fc >= MaxF || opacity <= 0.004f) return;
            var c = Soot; c.a = (byte)(255f * Mathf.Clamp01(opacity));
            fs[fc++] = new S { shape = (byte)(smoky ? Plume + 1 : Plume), pos = pos, axis = axis.normalized, size = width, rot = length, age = phase - Mathf.Floor(phase), seed = seed, intensity = heat, col = c };
        }

        /// <summary>A shock front spreading in the plane across a direction (zero: any), fast at first, then slowing: reach = its radius in the end.</summary>
        public void Shock(Vector3 pos, Vector3 across, Vector3 vel, float size, float reach, float life, Color32 col, float intensity)
        {
            int i = pc < MaxP ? pc++ : rng.Range(0, MaxP);
            ps[i] = new P { shape = Ring, pos = pos, vel = vel, size = size, life = life, col = col, intensity = intensity, grow = (reach - size) * 2.6f / (life * 0.926f),
                            across = across.sqrMagnitude > 1e-6f ? across.normalized : rng.OnSphere(), seed = rng.Value };
        }

        /// <summary>One-frame sprite (engine glows, bolt heads, markers). axis ≠ 0 stretches it along that vector.</summary>
        public void Sprite(byte shape, Vector3 pos, float size, Color32 col, float intensity, float rot = 0f, Vector3 axis = default(Vector3), float age = 0f)
        {
            if (sc >= MaxS) return;
            ss[sc++] = new S { shape = shape, pos = pos, size = size, col = col, intensity = intensity, rot = rot, axis = axis, age = age };
        }

        public void Light(Vector3 pos, Color col, float intensity, float range, float life)
        {
            int best = 0; float bestV = float.MaxValue;
            for (int i = 0; i < lights.Length; i++)
            {
                float v = lights[i].life <= 0f ? -1f : lights[i].peak * (1f - lights[i].age / lights[i].life);
                if (v < bestV) { bestV = v; best = i; }
            }
            if (bestV > intensity || x3) return;
            var l = lights[best].light;
            l.transform.position = pos; l.color = col; l.range = range; l.intensity = intensity; l.enabled = true;
            lights[best].age = 0f; lights[best].life = life; lights[best].peak = intensity;
        }

        public void Debris(Vector3 pos, Vector3 baseVel, float speed, float scale, int count, float life = 4f)
        {
            for (int i = 0; i < count; i++)
            {
                int k = dc < MaxD ? dc++ : rng.Range(0, MaxD);
                bool hot = rng.Chance(0.4f);
                ds[k] = new D { pos = pos + rng.OnSphere() * scale, vel = baseVel + rng.OnSphere() * speed * rng.Range(0.3f, 1f), axis = rng.OnSphere(), spin = rng.Range(60f, 420f),
                                scale = scale * rng.Range(0.5f, 1.5f), life = life * rng.Range(0.6f, 1.2f), mesh = rng.Range(0, Scraps), hot = hot };
                if (hot) Burn(ds[k].pos, ds[k].vel, Mathf.Min(ds[k].scale * 0.85f, 1.2f + ds[k].scale * 0.42f), ds[k].life * 0.55f, 0f, 2, 2.2f);
            }
        }

        /// <summary>A burning fragment thrown out of a blast; it draws its own trail of fire and smoke.</summary>
        public void Streamer(Vector3 pos, Vector3 vel, float size, float life) { if (tn < MaxT - 60) Burn(pos, vel, size, life, 0.9f, 0, rng.Range(2.0f, 3.4f)); }

        void Burn(Vector3 pos, Vector3 vel, float size, float life, float drag, byte kind, float smoke)
        {
            if (tn >= MaxT || rFreeN == 0) return;
            float reach = vel.magnitude * (drag > 0f ? (1f - Mathf.Exp(-drag * life)) / drag : life);
            int slot = rFree[--rFreeN];
            rHead[slot] = 0; rCount[slot] = 1; rp[slot * RN] = new Rp { pos = pos, t = 0f, run = 0f };
            ts[tn++] = new T { pos = pos, vel = vel, size = size, life = life, drag = drag, kind = kind, slot = slot, seed = rng.Range(0f, 40f), gap = Mathf.Max(size * 0.7f, reach / (RN - 3)), smoke = smoke };
        }

        static Color32 C(Color c, float a = 1f) { return new Color(c.r, c.g, c.b, a); }
        static readonly Color32 Soot = new Color32(86, 82, 79, 255);
        static readonly Color32 White = new Color32(255, 255, 255, 255), Orange = new Color32(255, 170, 90, 255), Hot = new Color32(255, 225, 170, 255), Grey = new Color32(120, 118, 120, 255);

        float CamDist(Vector3 p) { return Gfx.CamT != null ? Vector3.Distance(Gfx.CamT.position, p) : 1000f; }

        // ───────────── IFx ─────────────
        public void Muzzle(Vector3 pos, Vector3 dir, ShotKind kind, Team team)
        {
            Color tc = Mats.TeamGlow[(int)team];
            if (kind == ShotKind.MainBolt)
            {
                Vector3 way = G.W.flagship != null && team == Team.Blue ? G.W.flagship.vel : Vector3.zero;
                Color hotc = Color.Lerp(tc, Color.white, 0.55f);
                float ringK = Mathf.Clamp01((CamDist(pos) - 160f) / 500f);           // from close by (the bridge) it would fill the view
                float farK = Mathf.Clamp01((CamDist(pos) - 130f) / 220f);            // … and from outside the same light would be a mere spark on so great a ship
                Emit(Flare, pos + dir * 4f, way + dir * 20f, Mathf.Lerp(8f, 34f, farK), Mathf.Lerp(0.055f, 0.20f, farK), C(hotc), Mathf.Lerp(2.2f, 3.8f, farK), -50f);
                // a tongue out of every barrel
                Vector3 mast = team == Team.Blue && G.W.flagship != null ? G.W.flagship.Up : Vector3.up, beam = Vector3.Cross(mast, dir);
                beam = beam.sqrMagnitude > 1e-4f ? beam.normalized : Vector3.right;
                int nb = team == Team.Blue ? 3 : 2;
                for (int i = 0; i < nb; i++)
                {
                    Vector3 o = beam * ((i - (nb - 1) * 0.5f) * 7.5f); float late = rng.Range(0.75f, 1.2f);
                    Emit(Spark, pos + o + dir * 42f, way + dir * (560f * late), Mathf.Lerp(2.6f, 6.5f, farK), Mathf.Lerp(0.10f, 0.26f, farK) * late, C(hotc), Mathf.Lerp(3.0f, 5.0f, farK), -8f, 9f, 0f, 0.150f);
                    Emit(Spark, pos + o + dir * 24f, way + dir * 260f, Mathf.Lerp(4.5f, 11f, farK), Mathf.Lerp(0.16f, 0.44f, farK) * late, C(tc), Mathf.Lerp(1.2f, 2.4f, farK), 8f, 7f, 0f, 0.190f);              // its cooler sheath
                }
                if (farK > 0.02f)
                {
                    // ionised gas hangs before the muzzles for a second or two, still shining at first, and is left behind
                    byte a = (byte)(120f * farK);
                    for (int i = 0; i < 3; i++)
                        SmokePuff(pos + dir * (10f + 17f * i) + rng.OnSphere() * 6f, way * 0.6f + dir * rng.Range(12f, 46f) + rng.OnSphere() * 7f, rng.Range(17f, 27f), rng.Range(1.3f, 2.4f), team == Team.Blue ? new Color32(120, 150, 178, a) : new Color32(168, 132, 120, a), 0f, 0.05f + 0.05f * i);
                    Emit(Glow, pos + dir * 26f, way + dir * 60f, 40f, 0.85f, C(tc), 0.75f * farK, 22f, 1.6f);
                }
                if (ringK > 0f) Shock(pos + dir * 8f, dir, way + dir * 20f, 6f, 62f, 0.50f, C(tc), 1.5f * ringK);
                for (int i = 0; i < 9; i++)
                {
                    Vector3 v = (dir + rng.OnSphere() * 0.35f).normalized * rng.Range(120f, 420f);
                    Emit(Spark, pos + dir * 10f, v, 1.1f, rng.Range(0.25f, 0.6f), C(Color.Lerp(tc, Color.white, 0.5f)), 4f, 0f, 2.5f, 0f, 0.07f);
                }
                // no powder smoke: the discharge leaves a breath of light and arcs of loose energy
                Emit(Glow, pos + dir * 18f, way + dir * 80f, Mathf.Lerp(12f, 24f, farK), 0.36f, C(tc), Mathf.Lerp(0.4f, 0.85f, farK), 16f, 2.0f);
                if (ringK > 0f) Shock(pos + dir * 26f, dir, way + dir * 110f, 4f, 36f, 0.40f, C(Color.Lerp(tc, Color.white, 0.5f)), 1.4f * ringK);
                Vector3 side = Vector3.Cross(dir, rng.OnSphere()).normalized;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 pv = Quaternion.AngleAxis(i * 45f + rng.Range(-15f, 15f), dir) * side;
                    Emit(Spark, pos + dir * 6f, pv * rng.Range(70f, 190f) + dir * rng.Range(20f, 90f), 0.7f, rng.Range(0.18f, 0.4f), C(Color.Lerp(tc, Color.white, 0.6f)), 4.5f, 0f, 3.5f, 0f, 0.05f);
                }
                Light(pos + dir * 20f + mast * 10f, Color.Lerp(tc, Color.white, 0.25f), Mathf.Lerp(13000f, 62000f, farK), 640f, Mathf.Lerp(0.26f, 0.42f, farK));
                G.Audio?.SfxAt(Snd.MainFire, pos, 1f, rng.Range(0.92f, 1.08f));
                float d = CamDist(pos);
                if (d < 1400f) Gfx.Shake(Mathf.Lerp(0.34f, 0.02f, d / 1400f));
                if (d < 520f) SeatCam.Blast(pos - Gfx.CamT.position, Color.Lerp(tc, Color.white, 0.25f), 2.4f * (1f - d / 520f));
            }
            else if (kind == ShotKind.Sanshiki)
            {
                // black powder and cordite: a tongue of fire, then brown billows rolling away from the muzzle
                Vector3 drift = G.W.flagship != null ? G.W.flagship.vel : Vector3.zero;
                Emit(Flare, pos + dir * 5f, drift + dir * 30f, 20f, 0.10f, Hot, 3.8f, -80f);
                Emit(Spark, pos + dir * 27f, drift + dir * 420f, 9f, 0.13f, Hot, 4.2f, -10f, 9f, 0f, 0.125f);
                if (CamDist(pos) > 420f) Shock(pos + dir * 10f, dir, drift + dir * 30f, 8f, 70f, 0.45f, new Color32(255, 214, 160, 255), 1.4f);
                Blast(pos + dir * 4f, drift + dir * 16f, 40f, 1.05f, 1.0f, 0f, dir + rng.OnSphere() * 0.08f);
                Blast(pos + dir * 22f, drift + dir * 60f, 24f, 0.85f, 0.9f, 0.03f);
                for (int i = 0; i < 5; i++)
                {
                    float f = (i + rng.Value) / 5f; byte g = (byte)rng.Range(96, 132);
                    SmokePuff(pos + dir * (10f + 46f * f) + rng.OnSphere() * 6f, drift + dir * rng.Range(14f, 60f) + rng.OnSphere() * 12f, rng.Range(22f, 34f), rng.Range(2.0f, 3.4f), new Color32(g, (byte)(g * 0.90f), (byte)(g * 0.80f), 210), 0.5f, 0.10f + 0.16f * f);
                }
                for (int i = 0; i < 16; i++)
                    Emit(Spark, pos + dir * 10f, drift + (dir + rng.OnSphere() * 0.4f).normalized * rng.Range(140f, 460f), 0.9f, rng.Range(0.25f, 0.7f), Orange, 4.5f, 0f, 2.4f, 0f, 0.06f);
                var pc_ = new Color(1f, 0.64f, 0.32f);
                Light(pos + dir * 20f, pc_, 34000f, 560f, 0.26f);
                G.Audio?.SfxAt(Snd.SanFire, pos, 1f, rng.Range(0.94f, 1.06f));
                float d = CamDist(pos);
                if (d < 1600f) Gfx.Shake(Mathf.Lerp(0.42f, 0.02f, d / 1600f));
                if (d < 560f) SeatCam.Blast(pos - Gfx.CamT.position, pc_, 3.2f * (1f - d / 560f));
            }
            else if (kind == ShotKind.Secondary)
            {
                float d = CamDist(pos);
                Color fc = Color.Lerp(new Color(1f, 0.72f, 0.40f), tc, 0.35f);
                Emit(Flare, pos + dir * 2.5f, dir * 20f, 9f, 0.09f, C(fc), 3.4f, -40f);
                Emit(Spark, pos + dir * 12f, dir * 210f, 2.6f, 0.11f, C(Color.Lerp(fc, Color.white, 0.4f)), 4.0f, 0f, 9f, 0f, 0.110f);
                if (d < 3600f)
                {
                    Blast(pos + dir * 1.5f, dir * 14f, rng.Range(7.5f, 9.5f), rng.Range(0.34f, 0.46f), 0.9f, 0f, dir);
                    for (int i = 0; i < 3; i++) Emit(Spark, pos + dir * 4f, (dir + rng.OnSphere() * 0.3f).normalized * rng.Range(90f, 240f), 0.45f, rng.Range(0.14f, 0.34f), Orange, 4f, 0f, 2.4f, 0f, 0.05f);
                    if (rng.Chance(0.6f)) SmokePuff(pos + dir * 8f, dir * rng.Range(12f, 28f) + rng.OnSphere() * 4f, rng.Range(8f, 12f), rng.Range(0.9f, 1.6f), new Color32(120, 112, 104, 170));
                }
                G.Audio?.SfxAt(Snd.SecFire, pos, 0.85f, rng.Range(0.93f, 1.08f));
                if (d < 420f) { Gfx.Shake(Mathf.Lerp(0.07f, 0f, d / 420f)); SeatCam.Blast(pos - Gfx.CamT.position, fc, 0.9f * (1f - d / 420f)); }
            }
            else if (kind == ShotKind.Flak)
            {
                Emit(Flare, pos + dir * 2f, dir * 10f, 9f, 0.07f, new Color32(255, 220, 150, 255), 3f);
                G.Audio?.SfxAt(Snd.Flak, pos, 0.7f, rng.Range(0.9f, 1.1f));
            }
            else
            {
                Emit(Flare, pos + dir * 1.5f, dir * 30f, 5.5f, 0.05f, C(tc), 3f);
                if (team == Team.Blue && Cockpit.I != null && Cockpit.I.On && CamDist(pos) < 14f) SeatCam.Blast(dir - Gfx.CamT.up * 0.3f, tc, 0.55f);
                G.Audio?.SfxAt(team == Team.Blue ? Snd.LaserBlue : Snd.LaserRed, pos, 0.8f, rng.Range(0.94f, 1.06f));
            }
        }

        /// <summary>A shell going off in empty space near the player: hard flash, a ball of dirty smoke, a few splinters.</summary>
        public void FlakBurst(Vector3 pos, Team team)
        {
            Vector3 drift = G.W.player != null ? G.W.player.vel * 0.25f : Vector3.zero;
            Emit(Flare, pos, drift, 11f, 0.07f, Hot, 3.0f, -60f);
            Blast(pos, drift, rng.Range(9.5f, 12.5f), rng.Range(1.7f, 2.4f), 0.80f, 0f, default(Vector3), 1f, 0.012f);
            if (rng.Chance(0.5f)) SmokePuff(pos + rng.OnSphere() * 3f, drift + rng.OnSphere() * 4f, rng.Range(9f, 12f), rng.Range(2.0f, 3.0f), new Color32(72, 68, 68, 200), 0.4f, 0.12f);
            for (int i = 0; i < 7; i++) Emit(Spark, pos, drift + rng.OnSphere() * rng.Range(60f, 170f), 0.26f, rng.Range(0.18f, 0.45f), Orange, 4f, 0f, 2f, 0f, 0.05f);
            float d = CamDist(pos);
            if (d < 90f) { Gfx.Shake(Mathf.Lerp(0.26f, 0.05f, d / 90f)); SeatCam.Blast(pos - Gfx.CamT.position, new Color(1f, 0.72f, 0.42f), Mathf.Lerp(2.4f, 0.3f, d / 90f)); }
            G.Audio?.SfxAt(Snd.Flak, pos, 0.9f, rng.Range(0.7f, 0.85f));
        }

        /// <summary>
        /// A Type 3 shell opening: the case bursts in a dirty puff, then hundreds of burning tubes fan out ahead in a cone, white-hot at first,
        /// each drawing a thread of pale smoke until it burns out at the end of its reach.
        /// </summary>
        public void SanshikiBurst(Vector3 pos, Vector3 dir, float reach, Team team)
        {
            float d = CamDist(pos), lod = d > 5200f ? 0.55f : 1f;
            Emit(Flare, pos, Vector3.zero, 26f, 0.13f, Hot, 3.6f, -90f);
            Emit(Glow, pos + dir * 30f, dir * 120f, 34f, 0.5f, new Color32(255, 178, 96, 255), 0.8f, 40f, 2f);
            Blast(pos, dir * 26f, 30f, 1.7f, 1.0f); Blast(pos + dir * 16f, dir * 60f, 20f, 1.2f, 0.9f, 0.04f);
            for (int i = 0; i < 4; i++)
            {
                byte g = (byte)rng.Range(66, 96);
                SmokePuff(pos + rng.OnSphere() * 9f, dir * rng.Range(4f, 30f) + rng.OnSphere() * 9f, rng.Range(26f, 38f), rng.Range(3.0f, 5.0f), new Color32(g, (byte)(g * 0.95f), (byte)(g * 0.92f), 220), 0.5f, 0.12f);
            }
            // tubes: the speed that carries each one to its place in the cone against the drag
            const float drag = 1.35f; float life = 2.1f, carry = (1f - Mathf.Exp(-drag * life)) / drag;
            Vector3 a1 = Vector3.Cross(dir, Mathf.Abs(dir.y) < 0.9f ? Vector3.up : Vector3.right).normalized, a2 = Vector3.Cross(dir, a1);
            int threads = (int)(34 * lod), sparks = (int)(120 * lod);
            for (int i = 0; i < threads + sparks; i++)
            {
                bool th = i < threads;
                float a = i * 2.39996f + rng.Range(-0.2f, 0.2f), r = Mathf.Sqrt(th ? (i + 0.5f) / threads : rng.Value) * rng.Range(0.88f, 1.06f);        // evenly spread over the cone
                Vector3 v = (dir + (a1 * Mathf.Cos(a) + a2 * Mathf.Sin(a)) * (r * 0.44f)).normalized;
                float go = reach * rng.Range(0.72f, 1.04f) * (1f - 0.10f * r) / carry;
                if (th) Burn(pos, v * go, rng.Range(1.5f, 2.3f), life * rng.Range(0.82f, 1.08f), drag, 1, rng.Range(1.4f, 2.2f));
                else Emit(Spark, pos + v * rng.Range(0f, 12f), v * go, rng.Range(0.7f, 1.2f), life * rng.Range(0.5f, 1.0f), rng.Chance(0.5f) ? Hot : Orange, 5.0f, 0f, drag, 0f, 0.045f);
            }
            Light(pos + dir * 40f, new Color(1f, 0.74f, 0.42f), 60000f, 700f, 0.6f);
            if (SeatCam.Active && d < 1600f) SeatCam.Blast(pos - Gfx.CamT.position, new Color(1f, 0.76f, 0.48f), 1.8f * (1f - d / 1600f));
            if (d < 1500f) Gfx.Shake(Mathf.Lerp(0.30f, 0.02f, d / 1500f));
            G.Audio?.SfxAt(Snd.SanBurst, pos, 1f, rng.Range(0.94f, 1.06f));
        }

        public void CraftJump(Vector3 pos, Vector3 dir, Team team)
        {
            Color tc = Mats.TeamGlow[(int)team];
            Emit(Flare, pos, dir * 60f, 15f, 0.22f, C(Color.Lerp(tc, Color.white, 0.5f)), 3.0f, -30f);
            Shock(pos, dir, dir * 40f, 3f, 34f, 0.55f, C(tc), 1.7f);
            for (int i = 0; i < 6; i++) Emit(Spark, pos - dir * rng.Range(0f, 60f) + rng.OnSphere() * 4f, dir * rng.Range(90f, 240f), 0.5f, rng.Range(0.25f, 0.6f), C(Color.Lerp(tc, Color.white, 0.4f)), 3.5f, 0f, 1.5f, 0f, 0.09f);
            if (CamDist(pos) < 1500f) G.Audio?.SfxAt(Snd.WarpIn, pos, 0.35f, rng.Range(1.7f, 2.0f));
        }

        public void MissileLaunch(Vector3 pos, Vector3 dir, MissileKind kind, Team team)
        {
            Emit(Flare, pos, dir * 20f, kind == MissileKind.Torpedo ? 11f : 6f, 0.10f, Hot, 2.8f);
            // (off the pilot's own rails the smoke is left under the wing, not blown into his face)
            bool mine = G.W.player != null && !G.W.player.capital && team == Team.Blue && (pos - G.W.player.pos).sqrMagnitude < 20f * 20f;
            float rk = mine ? 0.34f : 1f;
            for (int i = 0; i < 2; i++) SmokePuff(pos - dir * i * 3f, (mine ? G.W.player.vel * 0.86f : Vector3.zero) - dir * 12f + rng.OnSphere() * 4f, (kind == MissileKind.Torpedo ? 11f : 6.5f) * rk, rng.Range(1.1f, 1.7f) * (mine ? 0.45f : 1f), new Color32(112, 110, 112, (byte)(mine ? 110 : 190)), 0.8f);
            G.Audio?.SfxAt(kind == MissileKind.Torpedo ? Snd.TorpedoLaunch : Snd.MissileLaunch, pos, 0.9f, rng.Range(0.95f, 1.05f));
        }

        public void Impact(Vector3 pos, Vector3 normal, ShotKind kind, Team team, bool shield, Ship victim)
        {
            Color tc = Mats.TeamGlow[(int)team];
            Color sc2 = victim != null ? Mats.TeamGlow[(int)victim.team] : tc;
            bool big = kind == ShotKind.MainBolt;
            if (shield)
            {
                if (victim != null && victim.capital) Views.I?.ShieldHit(victim, pos, big ? 1f : 0.35f);
                bool cap = victim != null && victim.capital;
                // a big ship's own shell shows the blow; this flat flash only stands in for it far away, where the shell's cells are too fine to see
                float hexK = cap ? Mathf.Clamp01((CamDist(pos) - 1300f) / 900f) : 1f;
                // a small craft's shield is a small bubble: never a hex wall across the pilot's whole view
                if (hexK > 0.02f)
                    Emit(Hex, pos + normal * (big && cap ? 3f : 1.5f), victim != null ? victim.vel : Vector3.zero, cap ? (big ? 48f : 9f) : (victim != null ? Mathf.Clamp(victim.radius * 0.35f, 1.8f, 4f) : 4f), big ? 0.5f : 0.28f, C(Color.Lerp(sc2, Color.white, 0.25f)), (cap ? (big ? 2.6f : 2.0f) : 1.5f) * hexK);
                if (big)
                {
                    Emit(Flare, pos + normal * 6f, Vector3.zero, cap ? 17f : 8f, 0.13f, C(Color.Lerp(sc2, Color.white, 0.4f)), cap ? 2.4f : 1.6f);
                    Light(pos + normal * 30f, sc2, 16000f, 420f, 0.3f);
                    G.Audio?.SfxAt(Snd.HitShield, pos, 1f, rng.Range(0.7f, 0.85f));
                }
                else G.Audio?.SfxAt(Snd.HitShield, pos, 0.55f, rng.Range(0.95f, 1.15f));
                return;
            }
            Vector3 hv = victim != null ? victim.vel : Vector3.zero;
            if (victim != null && victim.capital && Views.I != null)
            {
                // onto the real plating, leaving a scar there
                if (big) pos = Views.I.HullHit(victim, pos, ref normal, rng.Range(10f, 14.5f));
                else if (CamDist(pos) < 1700f) pos = Views.I.HullHit(victim, pos, ref normal, rng.Chance(0.22f) ? rng.Range(1.6f, 2.8f) : 0f);
            }
            if (big)
            {
                Explosion(pos + normal * 5f, 26f, team, false, hv, normal);
                // the bolt itself bursts in its own colour before the hull starts to burn
                Emit(Flare, pos + normal * 3f, hv, 19f, 0.13f, C(Color.Lerp(tc, Color.white, 0.45f)), 3.0f, -60f);
                Shock(pos + normal * 3f, normal + rng.OnSphere() * 0.3f, hv, 6f, 66f, 0.55f, C(tc), 2.6f);
                for (int i = 0; i < 12; i++)
                {
                    Vector3 pv = (normal * 0.8f + rng.OnSphere()).normalized * rng.Range(40f, 150f);
                    Emit(Glow, pos + normal * 2f, hv + pv, rng.Range(1.8f, 3.6f), rng.Range(0.4f, 0.9f), C(tc), 3.0f, 0f, 2.2f);
                }
                for (int i = 0; i < 14; i++)
                {
                    Vector3 v = (normal * 0.9f + rng.OnSphere()).normalized * rng.Range(60f, 260f);
                    Emit(Spark, pos, hv + v, 0.8f, rng.Range(0.4f, 1.1f), Orange, 4f, 0f, 1.4f, 0f, 0.07f);
                }
                G.Audio?.SfxAt(Snd.HitHeavy, pos, 1f, rng.Range(0.9f, 1.1f));
                float d = CamDist(pos);
                if (d < 900f) Gfx.Shake(Mathf.Lerp(0.3f, 0.02f, d / 900f));
                return;
            }
            if (kind == ShotKind.Secondary) { Explosion(pos + normal * 2f, 6.5f, team, false, hv, normal); G.Audio?.SfxAt(Snd.HitHull, pos, 0.9f, rng.Range(0.62f, 0.75f)); return; }
            Emit(Flare, pos + normal * 0.8f, hv, kind == ShotKind.Flak ? 7f : 5f, 0.09f, C(Color.Lerp(tc, Color.white, 0.6f)), 3f);
            int n = kind == ShotKind.Flak ? 2 : 3;
            for (int i = 0; i < n; i++)
            {
                Vector3 v = (normal * 1.1f + rng.OnSphere()).normalized * rng.Range(25f, 90f);
                Emit(Spark, pos, hv + v, 0.22f, rng.Range(0.15f, 0.45f), Orange, 3.5f, 0f, 2f, 0f, 0.06f);
            }
            if (victim != null && rng.Chance(0.3f))
                Emit(Smoke, pos + normal * 1.2f, hv + normal * rng.Range(4f, 10f), rng.Range(1.6f, 2.6f), rng.Range(0.7f, 1.3f), Grey, 0.9f, 3.5f, 1.2f, rng.Range(-0.6f, 0.6f));
            G.Audio?.SfxAt(Snd.HitHull, pos, 0.6f, rng.Range(0.9f, 1.15f));
        }

        public void MissileImpact(Vector3 pos, MissileKind kind, bool shield, Ship victim)
        {
            Team t = victim != null ? (victim.team == Team.Blue ? Team.Red : Team.Blue) : Team.Blue;
            Vector3 hv = victim != null ? victim.vel : Vector3.zero;
            Vector3 normal = Vector3.zero;
            if (!shield && victim != null && victim.capital && Views.I != null)
                pos = Views.I.HullHit(victim, pos, ref normal, kind == MissileKind.Torpedo ? rng.Range(19f, 25f) : rng.Range(5.5f, 7.5f));
            if (kind == MissileKind.Torpedo)
            {
                if (shield && victim != null && victim.capital)
                {
                    Views.I?.ShieldHit(victim, pos, 1.4f);
                    float hexK = Mathf.Clamp01((CamDist(pos) - 1300f) / 900f);
                    if (hexK > 0.02f) Emit(Hex, pos, victim.vel, 70f, 0.6f, C(Color.Lerp(Mats.TeamGlow[(int)victim.team], Color.white, 0.3f)), 3f * hexK);
                }
                Explosion(pos + normal * 6f, 46f, t, true, hv, normal);
                float d = CamDist(pos);
                if (d < 1500f) Gfx.Shake(Mathf.Lerp(0.5f, 0.03f, d / 1500f));
            }
            else
            {
                if (shield && victim != null && victim.capital) Views.I?.ShieldHit(victim, pos, 0.5f);
                Explosion(pos + normal * 2f, 9f, t, true, hv, normal);
            }
        }

        public void Explosion(Vector3 pos, float size, Team team) { Explosion(pos, size, team, true); }

        /// <summary>
        /// A blast built in layers: flash → fireball (a slow core plus lobes thrown outward) → dark smoke that the sun lights →
        /// sparks and embers → shock ring and heat haze → burning fragments with trails → smaller blasts a moment later.
        /// normal ≠ 0 throws it away from a surface.
        /// </summary>
        public void Explosion(Vector3 pos, float size, Team team, bool sound, Vector3 drift = default(Vector3), Vector3 normal = default(Vector3), bool sub = false, bool ring = true)
        {
            float S = Mathf.Max(1f, size);
            Color tcol = Mats.TeamGlow[(int)team];
            float d = CamDist(pos);
            if (KillCam.I != null && KillCam.I.Sees(pos)) d = Mathf.Min(d, 2600f);
            float lod = d > 6000f ? 0.4f : d > 2600f ? 0.65f : 1f;
            // the bigger, the slower: that is what makes a blast look big
            float life = 0.85f + 0.29f * Mathf.Pow(S, 0.6f);
            bool on = normal.sqrMagnitude > 0.01f;

            // flash, and a warm glow that outlasts it
            Emit(Flare, pos + normal * (S * 0.3f), drift, S * 1.15f, 0.07f + S * 0.0014f, Hot, 3.2f, -S * 2.5f);
            Emit(Glow, pos, drift, S * 2.1f, 0.42f + S * 0.008f, new Color32(255, 132, 52, 255), 0.55f, S * 0.5f);

            // big fireballs burn deeper, or they would bleach the whole view
            float heat = Mathf.Lerp(1f, 0.70f, Mathf.InverseLerp(18f, 110f, S));
            Vector3 view = Gfx.CamT != null ? (Gfx.CamT.position - pos).normalized : Vector3.back;
            if (on && Mathf.Abs(Vector3.Dot(normal, view)) < 0.80f)
                Blast(pos - normal * (S * 0.12f), drift, S * 2.15f, life, heat, 0f, normal + rng.OnSphere() * 0.2f);
            else
                Blast(pos + normal * (S * 0.45f), drift + normal * (S * 0.35f), S * 2.15f, life, heat);
            // more of it goes up a moment later, beside the first: no two blasts have the same outline
            int more = S < 7f ? 0 : S < 24f ? 1 : S < 90f ? 2 : 4;
            if (lod < 0.5f) more = Mathf.Min(more, 1);
            for (int i = 0; i < more; i++)
            {
                Vector3 o = (rng.OnSphere() + normal * 0.9f).normalized;
                Blast(pos + o * (S * rng.Range(0.55f, 1.05f)), drift + o * (S * rng.Range(0.12f, 0.40f)), S * rng.Range(0.95f, 1.55f), life * rng.Range(0.62f, 0.95f), heat * rng.Range(0.85f, 1f), life * rng.Range(0.015f, 0.10f));
            }
            // a veil of smoke hangs on where it was
            if (S >= 9f && !sub)
            {
                int sm = S < 40f ? 1 : S < 110f ? 2 : 3;
                for (int i = 0; i < sm; i++)
                {
                    Vector3 o = (rng.OnSphere() + normal * 0.6f).normalized; byte g = (byte)rng.Range(74, 92);
                    SmokePuff(pos + o * (S * rng.Range(0.3f, 0.8f)), drift + o * (S * rng.Range(0.05f, 0.18f)), S * rng.Range(1.7f, 2.3f), life * (S > 60f ? rng.Range(0.75f, 1.0f) : rng.Range(1.25f, 1.6f)), new Color32(g, (byte)(g - 3), (byte)(g - 4), (byte)(S > 60f ? 78 : 150)), S > 60f ? 1.3f : 0.5f, life * rng.Range(0.14f, 0.30f));
                }
            }
            // sparks, then slower embers
            int sp = Mathf.Clamp((int)((6f + S * 0.6f) * lod), 4, 46);
            for (int i = 0; i < sp; i++)
            {
                Vector3 v = (rng.OnSphere() + normal * 0.5f) * S * rng.Range(3f, 9f);
                Emit(Spark, pos, drift + v, Mathf.Clamp(S * 0.013f, 0.12f, 1.1f) * rng.Range(0.45f, 1.15f), rng.Range(0.3f, 1.2f), rng.Chance(0.25f) ? Hot : Orange, rng.Range(2.2f, 4.4f), 0f, 1.7f, 0f, rng.Range(0.030f, 0.060f));
            }
            int em = Mathf.Clamp((int)((3f + S * 0.25f) * lod), 2, 24);
            for (int i = 0; i < em; i++)
            {
                Vector3 v = (rng.OnSphere() + normal * 0.4f) * S * rng.Range(0.6f, 2.4f);
                Emit(Glow, pos + v * 0.05f, drift + v, Mathf.Clamp(S * 0.022f, 0.24f, 2.2f) * rng.Range(0.6f, 1.4f), rng.Range(1.0f, 2.8f), new Color32(255, 150, 60, 255), 3.2f, 0f, 1.1f);
            }
            // shock front
            if (S >= 20f && !sub && ring) Shock(pos, normal != Vector3.zero ? normal + rng.OnSphere() * 0.35f : Vector3.zero, drift, S * 0.6f, S * (S < 40f ? 3.2f : 3.8f), 0.75f + S * 0.006f, C(Color.Lerp(tcol, Color.white, 0.6f)), d < S * 8f ? 1.0f : 1.8f);
            // burning fragments
            if (S >= 8f && lod > 0.5f)
            {
                int ns = Mathf.Clamp((int)(1f + S * 0.07f), 1, 9);
                for (int i = 0; i < ns; i++)
                {
                    Vector3 dir = (rng.OnSphere() + normal * 0.8f).normalized;
                    Streamer(pos + dir * S * 0.2f, drift + dir * S * rng.Range(2.0f, 4.6f), Mathf.Clamp(S * rng.Range(0.07f, 0.13f), 0.8f, 14f), rng.Range(0.9f, 1.9f) + S * 0.008f);
                }
            }
            // secondaries: something inside goes up a beat later
            if (S >= 34f && !sub)
            {
                int np = Mathf.Clamp((int)(S * 0.035f), 1, 5);
                for (int i = 0; i < np && qc < MaxPop; i++)
                    qs[qc++] = new Q { pos = pos + (rng.OnSphere() + normal * 0.5f) * S * rng.Range(0.3f, 0.8f), vel = drift, size = S * rng.Range(0.28f, 0.5f), t = rng.Range(0.10f, 0.75f), team = team };
            }
            Light(pos, Color.Lerp(new Color(1f, 0.62f, 0.3f), tcol, 0.15f), Mathf.Min(9f * S * S, 400000f), S * 13f, 0.35f + S * 0.008f);
            if (SeatCam.Active && d < S * 26f) SeatCam.Blast(pos - Gfx.CamT.position, new Color(1f, 0.66f, 0.34f), 3.4f * (1f - d / (S * 26f)));
            if (sound) G.Audio?.SfxAt(S < 7f ? Snd.ExplodeSmall : S < 22f ? Snd.ExplodeMedium : S < 75f ? Snd.ExplodeLarge : Snd.ExplodeHuge, pos, 1f, rng.Range(0.9f, 1.1f));
        }

        public void Shake(float amount) { Gfx.Shake(amount); }
        public void HitStop(float seconds) { hitStop = Mathf.Max(hitStop, seconds); }
        public void SlowMo(float scale, float seconds) { slowScale = Mathf.Clamp(scale, 0.05f, 1f); slowT = seconds; slowDur = seconds; }
        /// <summary>A great flash near by overexposes the lens for a moment (a veil of white over the picture would only turn it grey).</summary>
        public void Flash(Color color, float strength, float seconds) { Gfx.Dazzle(strength * 3f); }

        // ───────────── per frame ─────────────
        public void TickTime(float unscaledDt)
        {
            if (hitStop > 0f) { hitStop -= unscaledDt; G.TimeScale = 0.03f; return; }
            if (slowT > 0f)
            {
                slowT -= unscaledDt;
                float k = slowDur > 0f ? Mathf.Clamp01(slowT / slowDur) : 0f;
                G.TimeScale = Mathf.Lerp(1f, slowScale, Mathf.Clamp01(k * 3f));
                return;
            }
            G.TimeScale = 1f;
        }

        public void Tick(float dt)
        {
            // lights
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i].life <= 0f) continue;
                lights[i].age += dt;
                float k = 1f - lights[i].age / lights[i].life;
                if (k <= 0f) { lights[i].life = 0f; lights[i].light.enabled = false; continue; }
                lights[i].light.intensity = lights[i].peak * k * k;
            }
            // debris
            for (int i = 0; i < Scraps; i++) debrisN[i] = 0;
            for (int i = 0; i < dc; i++)
            {
                ds[i].age += dt;
                if (ds[i].age >= ds[i].life) { ds[i] = ds[--dc]; i--; continue; }
                ds[i].pos += ds[i].vel * dt;
                ds[i].ang += ds[i].spin * dt;
                float k = 1f - ds[i].age / ds[i].life;
                float sc1 = ds[i].scale * Mathf.Min(1f, k * 3f);
                int m = ds[i].mesh;
                debrisM[m][debrisN[m]++] = Matrix4x4.TRS(ds[i].pos, Quaternion.AngleAxis(ds[i].ang, ds[i].axis), new Vector3(sc1, sc1, sc1));
            }
            for (int i = 0; i < Scraps; i++)
                if (debrisN[i] > 0) Graphics.DrawMeshInstanced(debrisMesh[i], 0, Mats.Scrap, debrisM[i], debrisN[i], null, ShadowCastingMode.Off, false);

            // delayed secondary blasts
            for (int i = 0; i < qc; i++)
            {
                qs[i].t -= dt;
                qs[i].pos += qs[i].vel * dt;
                if (qs[i].t > 0f) continue;
                Q b = qs[i];
                qs[i] = qs[--qc]; i--;
                Explosion(b.pos, b.size, b.team, false, b.vel, default(Vector3), true);
            }
            // burning fragments lay down their trails
            for (int i = 0; i < tn; i++)
            {
                ts[i].age += dt;
                if (ts[i].age >= ts[i].life + (ts[i].kind == 0 ? 0f : ts[i].smoke)) { rFree[rFreeN++] = ts[i].slot; ts[i] = ts[--tn]; i--; continue; }
                if (ts[i].age >= ts[i].life) continue;                    // burnt out: only its smoke is left
                float k = 1f - ts[i].age / ts[i].life;
                Vector3 step = ts[i].vel * dt;
                ts[i].pos += step;
                ts[i].vel *= Mathf.Exp(-ts[i].drag * dt);
                ts[i].run += step.magnitude;
                int sl = ts[i].slot;
                if (ts[i].kind == 0)
                {
                    ts[i].gapRun += step.magnitude;
                    float g0 = Mathf.Max(ts[i].size * 1.15f, CamDist(ts[i].pos) * 0.004f);
                    while (ts[i].gapRun > g0)
                    {
                        ts[i].gapRun -= g0;
                        float sz0 = ts[i].size * (0.5f + 0.5f * k);
                        Blast(ts[i].pos - step.normalized * ts[i].gapRun + rng.OnSphere() * (sz0 * 0.25f), ts[i].vel * 0.05f + rng.OnSphere() * (sz0 * 0.5f), sz0 * rng.Range(2.3f, 3.1f), rng.Range(0.75f, 1.25f) + sz0 * 0.06f, 0.55f + 0.45f * k, 0f, default(Vector3), 0.55f + 0.4f * k, 0.03f);
                    }
                }
                else if (ts[i].run - rp[sl * RN + rHead[sl]].run > ts[i].gap)
                {
                    rHead[sl] = (rHead[sl] + 1) % RN; rCount[sl] = Mathf.Min(RN, rCount[sl] + 1);
                    rp[sl * RN + rHead[sl]] = new Rp { pos = ts[i].pos, t = ts[i].age, run = ts[i].run };
                }
                if (ts[i].kind == 1)
                {
                    float heat = Mathf.Clamp01(k * 1.7f), fl = 0.75f + 0.25f * rng.Value;
                    Sprite(Glow, ts[i].pos, ts[i].size * (2.6f + 2.4f * heat), new Color32(255, (byte)(150 + 80 * heat), (byte)(70 + 120 * heat), 255), 4.2f * heat * fl);
                    continue;
                }
                float sz = ts[i].size * (0.45f + 0.55f * k);
                if (ts[i].kind == 2) { Sprite(Glow, ts[i].pos, sz * 2.6f, new Color32(255, 170, 90, 255), 1.6f * k); continue; }
                // a white-hot tongue right behind it; the ribbon carries the rest of the flame and the smoke
                float sp0 = ts[i].vel.magnitude;
                if (sp0 > 1f)
                {
                    Vector3 fd = ts[i].vel / sp0; float fl0 = Mathf.Min(sp0 * 0.20f, sz * 9f) * (0.85f + 0.3f * rng.Value);
                    Sprite(Spark, ts[i].pos - fd * (fl0 * 0.22f), sz * 0.42f, new Color32(255, 204, 140, 255), 1.7f * k, 0f, fd * (fl0 * 0.45f));
                }
                Sprite(Glow, ts[i].pos, sz * 3.0f, new Color32(255, 160, 84, 255), 1.15f * k);
            }

            // space dust around the camera: gives speed its feel
            if (Gfx.CamT != null)
            {
                Vector3 cp = Gfx.CamT.position, cv = Gfx.CamVel;
                float speed = cv.magnitude;
                Vector3 axis = speed > 20f ? cv * Mathf.Min(0.05f, Mathf.Lerp(14f, 26f, Mathf.Clamp01((speed - 130f) / 130f)) / speed) : Vector3.zero;
                float amt = Mathf.Clamp01(speed / 60f);
                for (int i = 0; i < dust.Length; i++)
                {
                    Vector3 r = dust[i] - cp;
                    if (r.x > DustBox) dust[i].x -= DustBox * 2f; else if (r.x < -DustBox) dust[i].x += DustBox * 2f;
                    if (r.y > DustBox) dust[i].y -= DustBox * 2f; else if (r.y < -DustBox) dust[i].y += DustBox * 2f;
                    if (r.z > DustBox) dust[i].z -= DustBox * 2f; else if (r.z < -DustBox) dust[i].z += DustBox * 2f;
                    float dd = (dust[i] - cp).magnitude;
                    float a = Mathf.Clamp01(dd / 25f) * Mathf.Clamp01((DustBox - dd) / 80f);
                    if (a <= 0.02f) continue;
                    if (speed > 20f) Sprite(Spark, dust[i], 0.10f, new Color32(190, 205, 235, 255), (0.5f + 0.7f * Mathf.Clamp01((speed - 130f) / 130f)) * a * amt, 0f, axis);
                    else Sprite(Glow, dust[i], 0.22f, new Color32(190, 205, 235, 255), 0.35f * a);
                }
            }

            // particles → quads
            // simulate
            for (int i = 0; i < pc; i++)
            {
                ps[i].age += dt;
                if (ps[i].age >= ps[i].life) { ps[i] = ps[--pc]; i--; continue; }
                float dr = Mathf.Exp(-ps[i].drag * dt);
                ps[i].vel *= dr;
                ps[i].pos += ps[i].vel * dt;
                ps[i].size = Mathf.Max(0.01f, ps[i].size + ps[i].grow * dt * dr);
                if (ps[i].shape == Ring) ps[i].grow *= Mathf.Exp(-2.6f / ps[i].life * dt);
                ps[i].rot += ps[i].spin * dt;
            }
            int q = 0, sm_ = 0;
            Vector3 eye = Gfx.CamT != null ? Gfx.CamT.position : Vector3.zero, ahead = Gfx.CamT != null ? Gfx.CamT.forward : Vector3.forward;
            for (int i = 0; i < pc; i++)
            {
                byte sh = ps[i].shape;
                if (ps[i].age < 0f || !(sh == Smoke || sh == Fire || sh >= Ball)) continue;
                sortKey[sm_] = -Vector3.Dot(ps[i].pos - eye, ahead); sortId[sm_++] = i;
            }
            for (int i = 0; i < fc; i++) { sortKey[sm_] = -Vector3.Dot(fs[i].pos + fs[i].axis * (fs[i].rot * 0.3f) - eye, ahead); sortId[sm_++] = MaxP + i; }
            System.Array.Sort(sortKey, sortId, 0, sm_);
            if (!x6)
                for (int n = 0; n < sm_ && q < MaxQ; n++)
                {
                    int i = sortId[n];
                    if (i >= MaxP) { i -= MaxP; Quad(ref q, fs[i].pos, fs[i].axis, fs[i].size, fs[i].rot, fs[i].shape, fs[i].intensity, fs[i].age, fs[i].seed, fs[i].col); }
                    else Quad(ref q, ps[i].pos, ps[i].shape == Burst ? ps[i].across : Vector3.zero, ps[i].size, ps[i].rot, ps[i].shape, ps[i].intensity, ps[i].age / ps[i].life, ps[i].seed, ps[i].col);
                }
            fc = 0;
            for (int i = 0; i < pc && q < MaxQ; i++)
            {
                byte sh = ps[i].shape;
                if (sh == Smoke || sh == Fire || sh >= Ball) continue;
                float a01 = ps[i].age / ps[i].life;
                float inten = ps[i].intensity;
                Vector3 axis = Vector3.zero;
                if (sh == Spark)
                {
                    axis = ps[i].vel * ps[i].stretch;
                    inten *= 1f - a01 * a01;
                }
                else if (sh == Ring) axis = ps[i].across;
                else if (sh == Flare || sh == Glow) inten *= (1f - a01) * (1f - a01);
                Quad(ref q, ps[i].pos, axis, ps[i].size, ps[i].rot, sh, inten, a01, ps[i].seed, ps[i].col);
            }
            if (x1) q = 0;
            if (!x6) for (int i = 0; i < tn; i++) if (ts[i].kind != 0) Trail(ref q, ref ts[i]);
            for (int i = 0; i < sc && q < MaxQ && !x1; i++) Quad(ref q, ss[i].pos, ss[i].axis, ss[i].size, ss[i].rot, ss[i].shape, ss[i].intensity, ss[i].age, 0.37f, ss[i].col);
            sc = 0;
            mesh.SetVertexBufferData(verts, 0, 0, q * 4, 0, MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers);
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, q * 6), MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers);
        }

        /// <summary>One ribbon: quads that share their ends, each end with its own age and width, so that it reads as a single plume.</summary>
        void Trail(ref int q, ref T t)
        {
            int sl = t.slot, n = rCount[sl], b = sl * RN;
            bool burning = t.age < t.life;
            Vector3 p0 = Vector3.zero, d0 = Vector3.zero; float a0 = 0f, r0 = 0f; bool have = false;
            Color32 col = t.kind == 1 ? new Color32(196, 188, 180, 170) : new Color32(98, 92, 90, 212);
            float w0 = t.size * (t.kind == 1 ? 0.50f : t.kind == 2 ? 0.75f : 0.80f), grow = t.kind == 1 ? 1.5f : 2.1f, fire = t.kind == 1 ? 0.9f : 1.25f;
            for (int k = burning ? -1 : 0; k < n && q < MaxQ; k++)
            {
                Rp e = k < 0 ? new Rp { pos = t.pos, t = t.age, run = t.run } : rp[b + (rHead[sl] - k + RN) % RN];
                float age = (t.age - e.t) / t.smoke;
                // the plume spreads and wanders as it cools
                float wn = age * t.size * (t.kind == 1 ? 1.6f : 2.4f), u = e.run * 0.035f + t.seed;
                Vector3 p = e.pos + new Vector3(Mathf.PerlinNoise(u, 1.7f) - 0.5f, Mathf.PerlinNoise(u, 5.3f) - 0.5f, Mathf.PerlinNoise(u, 9.1f) - 0.5f) * (wn * 2f);
                if (have)
                {
                    Vector3 d = p0 - p;
                    if (d.sqrMagnitude > 1e-4f)
                    {
                        d.Normalize();
                        Vector3 dn = d0.sqrMagnitude > 0.5f ? (d0 + d).normalized : d;
                        End(q * 4, p0, dn, -1f, 1f, a0, r0, ref t, w0, grow, fire, col); End(q * 4 + 1, p0, dn, 1f, 1f, a0, r0, ref t, w0, grow, fire, col);
                        // (the older end takes the direction of the piece behind it)
                        Vector3 dn1 = d;
                        if (k + 1 < n)
                        {
                            Rp f = rp[b + (rHead[sl] - k - 1 + RN) % RN];
                            float ag = (t.age - f.t) / t.smoke, wf = ag * t.size * (t.kind == 1 ? 1.6f : 2.4f), uf = f.run * 0.035f + t.seed;
                            Vector3 pf = f.pos + new Vector3(Mathf.PerlinNoise(uf, 1.7f) - 0.5f, Mathf.PerlinNoise(uf, 5.3f) - 0.5f, Mathf.PerlinNoise(uf, 9.1f) - 0.5f) * (wf * 2f), d1 = p - pf;
                            if (d1.sqrMagnitude > 1e-4f) dn1 = (d + d1.normalized).normalized;
                        }
                        End(q * 4 + 2, p, dn1, 1f, 0f, age, e.run, ref t, w0, grow, fire, col); End(q * 4 + 3, p, dn1, -1f, 0f, age, e.run, ref t, w0, grow, fire, col);
                        q++;
                        d0 = d;
                    }
                }
                p0 = p; a0 = age; r0 = e.run; have = true;
                if (age >= 1f) break;
            }
        }
        void End(int v, Vector3 p, Vector3 dir, float x, float y, float age, float run, ref T t, float w0, float grow, float fire, Color32 col)
        {
            // the flame is only a few widths long, then come soot and smoke — also in the first instant, when the whole of it is new
            if (t.kind != 1) age = Mathf.Max(age, Mathf.Min((t.run - run) / (w0 * 30f), 0.40f));
            float a = Mathf.Clamp01(age), w = w0 * (0.55f + grow * Mathf.Sqrt(a));
            // it starts from a point; burnt out, its end thins away to nothing instead of being cut off
            float tip = t.age < t.life ? 0.35f : Mathf.Max(0f, 0.35f - (t.age - t.life) * 1.4f);
            w *= Mathf.Clamp01(tip + (t.run - run) / (w0 * 6f));
            verts[v] = new PV { pos = p, normal = dir, color = col, uv0 = new Vector4(x, y, Ribbon, fire), uv1 = new Vector4(w, run / Mathf.Max(0.3f, t.size), a, t.seed) };
        }

        void Quad(ref int q, Vector3 pos, Vector3 axis, float size, float rot, byte shape, float intensity, float age, float seed, Color32 col)
        {
            int v = q * 4;
            var u1 = new Vector4(size, rot, age, seed);
            verts[v] = new PV { pos = pos, normal = axis, color = col, uv0 = new Vector4(-1, -1, shape, intensity), uv1 = u1 };
            verts[v + 1] = new PV { pos = pos, normal = axis, color = col, uv0 = new Vector4(1, -1, shape, intensity), uv1 = u1 };
            verts[v + 2] = new PV { pos = pos, normal = axis, color = col, uv0 = new Vector4(1, 1, shape, intensity), uv1 = u1 };
            verts[v + 3] = new PV { pos = pos, normal = axis, color = col, uv0 = new Vector4(-1, 1, shape, intensity), uv1 = u1 };
            q++;
        }
    }
}
