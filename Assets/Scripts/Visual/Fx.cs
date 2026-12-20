using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace Star
{
    /// <summary>Particles, flashes, lights, debris, time effects. Implements the IFx seam used by the logic.</summary>
    public sealed class Fx : IFx
    {
        public static Fx I;
        public const byte Glow = 0, Flare = 1, Smoke = 2, Ring = 3, Spark = 4, Fire = 5, Hex = 6;

        [StructLayout(LayoutKind.Sequential)]
        struct PV { public Vector3 pos; public Vector3 normal; public Color32 color; public Vector4 uv0; public Vector4 uv1; }

        struct P
        {
            public Vector3 pos, vel; public float size, grow, rot, spin, age, life, intensity, drag, seed, stretch; public Color32 col; public byte shape;
        }
        struct S { public Vector3 pos, axis; public float size, rot, intensity, age; public Color32 col; public byte shape; }
        struct D { public Vector3 pos, vel, axis; public float ang, spin, scale, age, life; public int mesh; }
        struct L { public Light light; public float age, life, peak; }

        const int MaxP = 7000, MaxS = 2600, MaxQ = MaxP + MaxS, MaxD = 260;
        readonly P[] ps = new P[MaxP]; int pc;
        readonly S[] ss = new S[MaxS]; int sc;
        readonly D[] ds = new D[MaxD]; int dc;
        readonly PV[] verts = new PV[MaxQ * 4];
        readonly L[] lights = new L[10];
        readonly Mesh mesh;
        readonly Mesh[] debrisMesh = new Mesh[4];
        readonly Matrix4x4[][] debrisM = { new Matrix4x4[MaxD], new Matrix4x4[MaxD], new Matrix4x4[MaxD], new Matrix4x4[MaxD] };
        readonly int[] debrisN = new int[4];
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
            for (int i = 0; i < 4; i++) debrisMesh[i] = ModelLib.MeshOf("Debris" + (i + 1));
            for (int i = 0; i < lights.Length; i++)
            {
                var lg = new GameObject("FxLight");
                Object.DontDestroyOnLoad(lg);
                var l = lg.AddComponent<Light>();
                l.type = LightType.Point; l.shadows = LightShadows.None; l.enabled = false;
                lights[i].light = l;
            }
            for (int i = 0; i < dust.Length; i++) dust[i] = new Vector3(rng.Range(-1f, 1f), rng.Range(-1f, 1f), rng.Range(-1f, 1f)) * DustBox;
        }
        const float DustBox = 260f;

        public void ClearAll()
        {
            pc = 0; sc = 0; dc = 0;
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
            if (bestV > intensity) return;
            var l = lights[best].light;
            l.transform.position = pos; l.color = col; l.range = range; l.intensity = intensity; l.enabled = true;
            lights[best].age = 0f; lights[best].life = life; lights[best].peak = intensity;
        }

        public void Debris(Vector3 pos, Vector3 baseVel, float speed, float scale, int count, float life = 4f)
        {
            for (int i = 0; i < count; i++)
            {
                int k = dc < MaxD ? dc++ : rng.Range(0, MaxD);
                ds[k] = new D { pos = pos + rng.OnSphere() * scale, vel = baseVel + rng.OnSphere() * speed * rng.Range(0.3f, 1f), axis = rng.OnSphere(), spin = rng.Range(60f, 420f),
                                scale = scale * rng.Range(0.5f, 1.5f), life = life * rng.Range(0.6f, 1.2f), mesh = rng.Range(0, 4) };
            }
        }

        static Color32 C(Color c, float a = 1f) { return new Color(c.r, c.g, c.b, a); }
        static readonly Color32 White = new Color32(255, 255, 255, 255), Orange = new Color32(255, 170, 90, 255), Hot = new Color32(255, 225, 170, 255), Grey = new Color32(120, 118, 120, 255);

        float CamDist(Vector3 p) { return Gfx.CamT != null ? Vector3.Distance(Gfx.CamT.position, p) : 1000f; }

        // ───────────── IFx ─────────────
        public void Muzzle(Vector3 pos, Vector3 dir, ShotKind kind, Team team)
        {
            Color tc = Mats.TeamGlow[(int)team];
            if (kind == ShotKind.MainBolt)
            {
                Emit(Flare, pos + dir * 12f, dir * 30f, 95f, 0.22f, C(Color.Lerp(tc, Color.white, 0.4f)), 5f, -120f);
                Emit(Ring, pos + dir * 8f, dir * 20f, 16f, 0.45f, C(tc), 1.6f, 150f);
                for (int i = 0; i < 9; i++)
                {
                    Vector3 v = (dir + rng.OnSphere() * 0.35f).normalized * rng.Range(120f, 420f);
                    Emit(Spark, pos + dir * 10f, v, 1.1f, rng.Range(0.25f, 0.6f), C(Color.Lerp(tc, Color.white, 0.5f)), 4f, 0f, 2.5f, 0f, 0.07f);
                }
                for (int i = 0; i < 3; i++) Emit(Smoke, pos + dir * (12f + i * 14f), dir * rng.Range(20f, 60f) + rng.OnSphere() * 10f, rng.Range(16f, 26f), rng.Range(1.6f, 2.6f), Grey, 0.6f, 14f, 1.5f);
                Light(pos + dir * 20f, tc, 26000f, 520f, 0.28f);
                G.Audio?.SfxAt(Snd.MainFire, pos, 1f, rng.Range(0.92f, 1.08f));
                float d = CamDist(pos);
                if (d < 1400f) Gfx.Shake(Mathf.Lerp(0.34f, 0.02f, d / 1400f));
            }
            else if (kind == ShotKind.Flak)
            {
                Emit(Flare, pos + dir * 2f, dir * 10f, 9f, 0.07f, new Color32(255, 220, 150, 255), 3f);
                G.Audio?.SfxAt(Snd.Flak, pos, 0.7f, rng.Range(0.9f, 1.1f));
            }
            else
            {
                Emit(Flare, pos + dir * 1.5f, dir * 30f, 5.5f, 0.05f, C(tc), 3f);
                G.Audio?.SfxAt(team == Team.Blue ? Snd.LaserBlue : Snd.LaserRed, pos, 0.8f, rng.Range(0.94f, 1.06f));
            }
        }

        public void MissileLaunch(Vector3 pos, Vector3 dir, MissileKind kind, Team team)
        {
            Emit(Flare, pos, dir * 20f, kind == MissileKind.Torpedo ? 22f : 11f, 0.12f, Hot, 3.5f);
            for (int i = 0; i < 3; i++) Emit(Smoke, pos - dir * i * 2f, -dir * 12f + rng.OnSphere() * 4f, 3.5f, 1.2f, Grey, 0.8f, 5f, 1f);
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
                Emit(Hex, pos + normal * (big ? 6f : 1.5f), Vector3.zero, big ? 70f : 9f, big ? 0.5f : 0.28f, C(Color.Lerp(sc2, Color.white, 0.25f)), big ? 3.2f : 2.2f);
                if (big)
                {
                    Emit(Flare, pos + normal * 8f, Vector3.zero, 120f, 0.18f, C(Color.Lerp(sc2, Color.white, 0.5f)), 4f);
                    Light(pos + normal * 30f, sc2, 16000f, 420f, 0.3f);
                    G.Audio?.SfxAt(Snd.HitShield, pos, 1f, rng.Range(0.7f, 0.85f));
                }
                else G.Audio?.SfxAt(Snd.HitShield, pos, 0.55f, rng.Range(0.95f, 1.15f));
                return;
            }
            if (big)
            {
                Explosion(pos + normal * 6f, 26f, team, false);
                for (int i = 0; i < 14; i++)
                {
                    Vector3 v = (normal * 0.9f + rng.OnSphere()).normalized * rng.Range(60f, 260f);
                    Emit(Spark, pos, v, 0.8f, rng.Range(0.4f, 1.1f), Orange, 4f, 0f, 1.4f, 0f, 0.07f);
                }
                G.Audio?.SfxAt(Snd.HitHeavy, pos, 1f, rng.Range(0.9f, 1.1f));
                float d = CamDist(pos);
                if (d < 900f) Gfx.Shake(Mathf.Lerp(0.3f, 0.02f, d / 900f));
                return;
            }
            Emit(Flare, pos + normal * 0.8f, Vector3.zero, kind == ShotKind.Flak ? 7f : 5f, 0.09f, C(Color.Lerp(tc, Color.white, 0.6f)), 3f);
            int n = kind == ShotKind.Flak ? 2 : 3;
            for (int i = 0; i < n; i++)
            {
                Vector3 v = (normal * 1.1f + rng.OnSphere()).normalized * rng.Range(25f, 90f);
                Emit(Spark, pos, v, 0.22f, rng.Range(0.15f, 0.45f), Orange, 3.5f, 0f, 2f, 0f, 0.06f);
            }
            G.Audio?.SfxAt(Snd.HitHull, pos, 0.6f, rng.Range(0.9f, 1.15f));
        }

        public void MissileImpact(Vector3 pos, MissileKind kind, bool shield, Ship victim)
        {
            Team t = victim != null ? (victim.team == Team.Blue ? Team.Red : Team.Blue) : Team.Blue;
            if (kind == MissileKind.Torpedo)
            {
                if (shield && victim != null && victim.capital)
                {
                    Views.I?.ShieldHit(victim, pos, 1.4f);
                    Emit(Hex, pos, Vector3.zero, 110f, 0.6f, C(Color.Lerp(Mats.TeamGlow[(int)victim.team], Color.white, 0.3f)), 3.5f);
                }
                Explosion(pos, 46f, t);
                float d = CamDist(pos);
                if (d < 1500f) Gfx.Shake(Mathf.Lerp(0.5f, 0.03f, d / 1500f));
            }
            else
            {
                if (shield && victim != null && victim.capital) Views.I?.ShieldHit(victim, pos, 0.5f);
                Explosion(pos, 9f, t);
            }
        }

        public void Explosion(Vector3 pos, float size, Team team) { Explosion(pos, size, team, true); }

        public void Explosion(Vector3 pos, float size, Team team, bool sound, Vector3 drift = default(Vector3))
        {
            float S = Mathf.Max(1f, size);
            Color tc = Mats.TeamGlow[(int)team];
            float d = CamDist(pos);
            float lod = d > 5000f ? 0.35f : d > 2200f ? 0.6f : 1f;
            Emit(Flare, pos, drift, S * 4.2f, 0.16f + S * 0.004f, Hot, 5.5f, -S * 3f);
            int n = Mathf.Clamp((int)((4 + S * 0.3f) * lod), 3, 26);
            for (int i = 0; i < n; i++)
            {
                Vector3 o = rng.OnSphere();
                float life = Mathf.Min(0.7f + S * 0.022f, 3.6f) * rng.Range(0.7f, 1.25f);
                Emit(Fire, pos + o * S * rng.Range(0.05f, 0.45f), drift + o * S * rng.Range(0.3f, 1.5f), S * rng.Range(0.55f, 1.0f), life, White, rng.Range(0.8f, 1.3f), S * rng.Range(0.5f, 1.1f), 2.4f, rng.Range(-0.6f, 0.6f));
            }
            int sp = Mathf.Clamp((int)((6 + S * 0.6f) * lod), 4, 46);
            for (int i = 0; i < sp; i++)
            {
                Vector3 v = rng.OnSphere() * S * rng.Range(3f, 9f);
                Emit(Spark, pos, drift + v, Mathf.Max(0.18f, S * 0.022f), rng.Range(0.4f, 1.3f), Orange, 4.5f, 0f, 1.5f, 0f, 0.075f);
            }
            if (S >= 20f)
            {
                Emit(Ring, pos, drift, S * 0.8f, 0.7f + S * 0.006f, C(Color.Lerp(tc, Color.white, 0.6f)), 1.6f, S * 5.5f);
                int sm = Mathf.Clamp((int)(S * 0.08f * lod), 2, 12);
                for (int i = 0; i < sm; i++)
                {
                    Vector3 o = rng.OnSphere();
                    Emit(Smoke, pos + o * S * 0.4f, drift + o * S * 0.25f, S * rng.Range(0.7f, 1.2f), rng.Range(3f, 6f), Grey, 0.5f, S * 0.18f, 0.6f, rng.Range(-0.2f, 0.2f));
                }
            }
            Light(pos, Color.Lerp(new Color(1f, 0.62f, 0.3f), tc, 0.15f), Mathf.Min(9f * S * S, 400000f), S * 13f, 0.35f + S * 0.008f);
            if (sound) G.Audio?.SfxAt(S < 7f ? Snd.ExplodeSmall : S < 22f ? Snd.ExplodeMedium : S < 75f ? Snd.ExplodeLarge : Snd.ExplodeHuge, pos, 1f, rng.Range(0.9f, 1.1f));
        }

        public void Shake(float amount) { Gfx.Shake(amount); }
        public void HitStop(float seconds) { hitStop = Mathf.Max(hitStop, seconds); }
        public void SlowMo(float scale, float seconds) { slowScale = Mathf.Clamp(scale, 0.05f, 1f); slowT = seconds; slowDur = seconds; }
        public void Flash(Color color, float strength, float seconds) { Ui.I?.ScreenFlash(color, strength, seconds); }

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
            for (int i = 0; i < 4; i++) debrisN[i] = 0;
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
            for (int i = 0; i < 4; i++)
                if (debrisN[i] > 0) Graphics.DrawMeshInstanced(debrisMesh[i], 0, Mats.Wreck, debrisM[i], debrisN[i], null, ShadowCastingMode.Off, false);

            // space dust around the camera: gives speed its feel
            if (Gfx.CamT != null)
            {
                Vector3 cp = Gfx.CamT.position, cv = Gfx.CamVel;
                float speed = cv.magnitude;
                Vector3 axis = speed > 20f ? cv * Mathf.Min(0.05f, 14f / speed) : Vector3.zero;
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
                    if (speed > 20f) Sprite(Spark, dust[i], 0.10f, new Color32(190, 205, 235, 255), 0.5f * a * amt, 0f, axis);
                    else Sprite(Glow, dust[i], 0.22f, new Color32(190, 205, 235, 255), 0.35f * a);
                }
            }

            // particles → quads (smoke first so glow sits on top of it)
            // simulate
            for (int i = 0; i < pc; i++)
            {
                ps[i].age += dt;
                if (ps[i].age >= ps[i].life) { ps[i] = ps[--pc]; i--; continue; }
                float dr = Mathf.Exp(-ps[i].drag * dt);
                ps[i].vel *= dr;
                ps[i].pos += ps[i].vel * dt;
                ps[i].size = Mathf.Max(0.01f, ps[i].size + ps[i].grow * dt * dr);
                ps[i].rot += ps[i].spin * dt;
            }
            int q = 0;
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < pc && q < MaxQ; i++)
                {
                    if ((ps[i].shape == Smoke) != (pass == 0)) continue;
                    float a01 = ps[i].age / ps[i].life;
                    float inten = ps[i].intensity;
                    Vector3 axis = Vector3.zero;
                    if (ps[i].shape == Spark)
                    {
                        axis = ps[i].vel * ps[i].stretch;
                        inten *= 1f - a01 * a01;
                    }
                    else if (ps[i].shape == Flare || ps[i].shape == Glow) inten *= (1f - a01) * (1f - a01);
                    Quad(ref q, ps[i].pos, axis, ps[i].size, ps[i].rot, ps[i].shape, inten, a01, ps[i].seed, ps[i].col);
                }
            }
            for (int i = 0; i < sc && q < MaxQ; i++) Quad(ref q, ss[i].pos, ss[i].axis, ss[i].size, ss[i].rot, ss[i].shape, ss[i].intensity, ss[i].age, 0.37f, ss[i].col);
            sc = 0;
            mesh.SetVertexBufferData(verts, 0, 0, q * 4, 0, MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers);
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, q * 6), MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers);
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
