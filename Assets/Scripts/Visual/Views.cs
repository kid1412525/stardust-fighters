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

        class TurretView { public ModelInst inst; public Transform guns; public Vector3 gunRest; public Hardpoint hp; public float scale; public bool dead; public float burn; public int index; }
        class Flame { public Transform t; public float size; public Vector3 pos; }

        class CapView
        {
            public Ship ship; public Transform root, bow, stern;
            public ModelInst hull; public Material hullMat, darkMat, glowMat, shieldMat;
            public Material hullMat2, darkMat2, glowMat2;
            public readonly List<TurretView> turrets = new List<TurretView>();
            public readonly List<Flame> flames = new List<Flame>();
            public ShipLayout lay; public Transform shield;
            public readonly Vector4[] hits = new Vector4[8]; public int hitNext; public bool hitsLive;
            public readonly Vector4[] scar = new Vector4[8], scarH = new Vector4[8]; public readonly Vector3[] scarN = new Vector3[8];
            public bool scarLive, scarDirty, scarTest; public float scarFireT; public HullGeo geo; public float maxR;
            public float smokeT, chainT, shownDamage = -1f, splitZ, lastSpawn = 1f, idle;
            public bool dying, split, finished; public int stamp; public Vector3 spinA, spinB;
        }

        class CraftView
        {
            public Ship ship; public ModelInst inst; public TrailRenderer[] trails; public Hardpoint[] engines; public int stamp; public bool shown;
        }

        class MissileView { public Missile m; public GameObject go; public TrailRenderer trail; public int stamp; public float puff; }

        readonly List<CapView> caps = new List<CapView>();
        readonly List<CraftView> crafts = new List<CraftView>();
        readonly List<MissileView> missiles = new List<MissileView>();
        readonly List<Ship> show = new List<Ship>();
        readonly Matrix4x4[][] boltM = new Matrix4x4[6][];
        readonly int[] boltN = new int[6];
        readonly Rng rng = new Rng(977);
        int frame;
        static readonly int idDamage = Shader.PropertyToID("_Damage"), idHeat = Shader.PropertyToID("_Heat"), idPower = Shader.PropertyToID("_Power"),
            idClipZ = Shader.PropertyToID("_ClipZ"), idClipSign = Shader.PropertyToID("_ClipSign"), idCull = Shader.PropertyToID("_Cull"),
            idHits = Shader.PropertyToID("_Hits"), idIdle = Shader.PropertyToID("_Idle");
        static readonly int[] idScar = new int[8], idScarH = new int[8];

        public Views()
        {
            I = this;
            for (int i = 0; i < 6; i++) boltM[i] = new Matrix4x4[1023];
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
            v.hullMat = Mats.NewHull(team, Mathf.Clamp(L * 0.024f, 5.5f, 19f), 1f, 0.22f, 30f);
            v.hullMat.SetVector("_WinSize", new Vector4(L * 0.0115f, L * 0.0105f, 0, 0));
            v.hullMat.SetFloat("_DmgScale", 14f / L);
            v.darkMat = Mats.NewHull(team, Mathf.Clamp(L * 0.012f, 3f, 9f), 0.5f, 0.6f, 60f);
            v.darkMat.SetFloat("_DmgScale", 14f / L);
            v.glowMat = Mats.NewGlow(Color.white, 4.5f);
            v.hull = ModelLib.Spawn(Layouts.Model(s.team, s.cls), v.bow, new MatSet(v.hullMat, v.darkMat, v.glowMat, Mats.Glass[team]));
            int ti = 0;
            for (int i = 0; i < v.lay.points.Length; i++)
            {
                var hp = v.lay.points[i];
                if (hp.kind == HpKind.MainGun || hp.kind == HpKind.Turret)
                {
                    var tv = new TurretView { hp = hp, index = ti++, scale = art[i].scale };
                    if (!string.IsNullOrEmpty(art[i].model))
                    {
                        tv.inst = ModelLib.Spawn(art[i].model, v.bow, MatSet.Small(team));
                        tv.inst.root.localPosition = hp.pos;
                        tv.inst.root.localRotation = Quaternion.LookRotation(hp.fwd, hp.up);
                        tv.inst.root.localScale = Vector3.one * art[i].scale;
                        tv.guns = tv.inst.Part("Guns");
                        if (tv.guns != null) tv.gunRest = tv.guns.localPosition;
                    }
                    v.turrets.Add(tv);
                }
                else if (hp.kind == HpKind.Engine)
                {
                    var g = new GameObject("Flame");
                    g.transform.SetParent(v.bow, false);
                    g.transform.localPosition = hp.pos;
                    g.transform.localRotation = Quaternion.LookRotation(-hp.fwd, hp.up);
                    g.AddComponent<MeshFilter>().sharedMesh = Mats.FlameCone;
                    var r = g.AddComponent<MeshRenderer>();
                    r.sharedMaterial = Mats.Flame[team]; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
                    v.flames.Add(new Flame { t = g.transform, size = hp.size, pos = hp.pos });
                }
            }
            // shield shell around the hull
            float maxR = 0f;
            for (int i = 0; i < v.lay.hull.Length; i++) maxR = Mathf.Max(maxR, v.lay.hull[i].r);
            var sg = new GameObject("Shield");
            sg.transform.SetParent(v.root, false);
            sg.transform.localPosition = new Vector3(0, maxR * 0.25f, 0);
            sg.transform.localScale = new Vector3(maxR * 1.75f, maxR * 2.3f, L * 0.57f);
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
            return v;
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
                    v.scarN[i] = hn;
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
            v.scarH[slot] = new Vector4(1f, rng.Range(1f, 90f), 0f, 0f);
            v.scarN[slot] = hn;
            v.scarLive = v.scarDirty = true;
            return wp;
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
            // the bigger wounds keep burning and smoking for a while
            v.scarFireT -= dt;
            if (v.scarFireT <= 0f && any && camDist < 5200f && !v.split)
            {
                v.scarFireT = rng.Range(0.05f, 0.11f);
                int i = rng.Range(0, 8);
                float r = v.scar[i].w, h = v.scarH[i].x;
                if (r >= 5f && h > 0.08f)
                {
                    Vector3 lp = new Vector3(v.scar[i].x, v.scar[i].y, v.scar[i].z);
                    Vector3 n = s.rot * v.scarN[i];
                    Vector3 wp = v.bow.TransformPoint(lp) + n * (r * 0.12f) + rng.OnSphere() * (r * 0.22f);
                    Vector3 vel = s.vel + n * rng.Range(5f, 16f) + s.Up * rng.Range(2f, 9f) + rng.OnSphere() * 3f;
                    float sz = r * rng.Range(0.28f, 0.5f);
                    if (h > 0.3f) Fx.I.Emit(Fx.Fire, wp, vel, sz, rng.Range(0.9f, 1.7f), new Color32(255, 255, 255, 255), 0.55f + 0.5f * h, sz * 0.8f, 0.9f, rng.Range(-0.5f, 0.5f));
                    if (rng.Chance(0.55f)) Fx.I.Emit(Fx.Smoke, wp, vel * 1.15f, sz * 1.25f, rng.Range(3.2f, 5.5f), new Color32(92, 88, 90, 255), 0.5f * h, sz * 0.55f, 0.45f, rng.Range(-0.3f, 0.3f));
                    if (h > 0.5f && rng.Chance(0.3f)) Fx.I.Emit(Fx.Spark, wp, vel + rng.OnSphere() * 40f, Mathf.Max(0.3f, r * 0.03f), rng.Range(0.4f, 1.1f), new Color32(255, 170, 90, 255), 4f, 0f, 1.4f, 0f, 0.07f);
                }
            }
            for (int i = 0; i < 8; i++)
            {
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
            v.hits[v.hitNext] = new Vector4(d.x, d.y, d.z, strength >= 1f ? 0f : 0.25f);
            v.hitNext = (v.hitNext + 1) % 8;
            v.hitsLive = true;
            v.idle = Mathf.Max(v.idle, 0.12f * strength);
        }

        void TickCap(CapView v, float dt)
        {
            var s = v.ship;
            int team = (int)s.team;
            Color tc = Mats.TeamGlow[team];
            float L = v.lay.length;
            v.root.SetPositionAndRotation(s.pos, s.rot);
            // warp-in: the hull is stretched out behind it and snaps to length
            float sp = Mathf.Clamp01(s.spawn01);
            if (sp < 1f || v.lastSpawn < 1f)
            {
                float k = 1f - sp;
                v.root.localScale = new Vector3(1f, 1f, 1f + k * k * k * 14f);
                if (v.lastSpawn < 1f && sp >= 1f)
                {
                    Fx.I.Emit(Fx.Flare, s.pos, Vector3.zero, L * 2.2f, 0.5f, new Color32(210, 230, 255, 255), 4f);
                    Fx.I.Emit(Fx.Ring, s.pos, Vector3.zero, L * 0.3f, 0.9f, new Color(tc.r, tc.g, tc.b, 1f), 1.6f, L * 2.2f);
                    G.Audio?.SfxAt(Snd.WarpIn, s.pos, 1f, 1f);
                }
                v.lastSpawn = sp;
            }
            Vector3 camPos = Gfx.CamT.position;
            float camDist = Vector3.Distance(camPos, s.pos);

            // damage look
            float dmg = s.maxHull > 0f ? 1f - Mathf.Clamp01(s.hull / s.maxHull) : 0f;
            if (!s.alive) dmg = 1f;
            if (Mathf.Abs(dmg - v.shownDamage) > 0.01f)
            {
                v.shownDamage = dmg;
                float dv = Mathf.Pow(dmg, 1.25f) * 0.92f;
                v.hullMat.SetFloat(idDamage, dv); v.darkMat.SetFloat(idDamage, dv);
                if (v.hullMat2 != null) { v.hullMat2.SetFloat(idDamage, dv); v.darkMat2.SetFloat(idDamage, dv); }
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
                    if (s.alive && camDist < 2600f)
                    {
                        tv.burn -= dt;
                        if (tv.burn <= 0f)
                        {
                            tv.burn = rng.Range(0.10f, 0.22f);
                            Vector3 wp = tv.inst.root.position + s.rot * tv.hp.up * (3f * tv.scale);
                            Fx.I.Emit(Fx.Fire, wp, s.vel + s.rot * tv.hp.up * rng.Range(6f, 16f) + rng.OnSphere() * 4f, 5f * tv.scale * rng.Range(0.7f, 1.2f), rng.Range(0.8f, 1.5f), new Color32(255, 255, 255, 255), 0.8f, 5f * tv.scale, 1.2f);
                        }
                    }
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
                        float kick = since >= 0f && since < 1.2f ? Mathf.Exp(-since * 5f) * (1f - Mathf.Exp(-since * 60f)) : 0f;
                        tv.guns.localPosition = tv.gunRest + Quaternion.Euler(-deg, 0f, 0f) * new Vector3(0, 0, -kick * (t.kind == HpKind.MainGun ? 2.6f : 0.7f));
                    }
                    if (t.charge01 > 0.02f && t.kind == HpKind.MainGun && tv.guns != null)
                    {
                        Vector3 muzzle = tv.guns.position + s.rot * (Quaternion.LookRotation(flat, up) * Vector3.forward) * 0f + t.aimDir * (20f * tv.scale);
                        float c = t.charge01;
                        Fx.I.Sprite(Fx.Flare, muzzle, (6f + 30f * c) * tv.scale, new Color(tc.r, tc.g, tc.b, 1f), 1.2f + 2.6f * c, G.Time * 3f);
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
            for (int i = 0; i < v.flames.Count; i++)
            {
                var f = v.flames[i];
                float flick = 0.92f + 0.08f * Mathf.Sin(G.Time * 31f + i * 2.1f);
                float len = f.size * (1.2f + 6.5f * thr) * flick * sp;
                f.t.localScale = new Vector3(f.size * 0.92f, f.size * 0.92f, Mathf.Max(0.01f, len));
                if (s.alive)
                {
                    Vector3 wp = f.t.position;
                    float gs = f.size * (3.2f + 3.2f * thr) * sp;
                    Fx.I.Sprite(Fx.Flare, wp - s.Forward * f.size * 0.6f, Mathf.Max(gs, camDist * 0.005f), new Color(tc.r, tc.g, tc.b, 1f), 0.9f + 1.0f * thr, 0.4f);
                }
            }
            // hangar bays light up at each launch
            if (s.hangarGlow != null)
            {
                int hi = 0;
                for (int i = 0; i < v.lay.points.Length; i++)
                {
                    if (v.lay.points[i].kind != HpKind.Hangar) continue;
                    if (hi < s.hangarGlow.Length && s.hangarGlow[hi] > 0.03f)
                        Fx.I.Sprite(Fx.Flare, s.ToWorld(v.lay.points[i].pos), L * 0.07f * (0.5f + s.hangarGlow[hi]), new Color(tc.r, tc.g, tc.b, 1f), 2.5f * s.hangarGlow[hi]);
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
            TickScars(v, dt, camDist);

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
                v.idle = Mathf.Max(0f, v.idle - dt * 0.25f);
                v.shieldMat.SetVectorArray(idHits, v.hits);
                v.shieldMat.SetFloat(idIdle, v.idle);
                v.hitsLive = any || v.idle > 0.001f;
                var sr = v.shield.GetComponent<MeshRenderer>();
                if (sr.enabled != v.hitsLive) sr.enabled = v.hitsLive;
            }

            if (s.alive)
            {
                // fires on a badly hurt hull
                if (dmg > 0.35f && camDist < 5000f)
                {
                    v.smokeT -= dt;
                    if (v.smokeT <= 0f)
                    {
                        v.smokeT = Mathf.Lerp(0.34f, 0.07f, (dmg - 0.35f) / 0.65f);
                        var hs = v.lay.hull[rng.Range(0, v.lay.hull.Length)];
                        Vector3 wp = s.ToWorld(hs.c + new Vector3(rng.Range(-0.5f, 0.5f) * hs.r, hs.r * 0.45f, rng.Range(-0.6f, 0.6f) * hs.r));
                        float sz = hs.r * rng.Range(0.22f, 0.4f);
                        Fx.I.Emit(Fx.Fire, wp, s.vel + s.Up * rng.Range(6f, 22f) + rng.OnSphere() * 6f, sz, rng.Range(1.2f, 2.4f), new Color32(255, 255, 255, 255), 0.9f, sz * 0.9f, 0.9f);
                        if (rng.Chance(0.5f)) Fx.I.Emit(Fx.Smoke, wp, s.vel + s.Up * rng.Range(8f, 20f), sz * 1.2f, rng.Range(3f, 5f), new Color32(110, 106, 108, 255), 0.6f, sz * 0.5f, 0.5f);
                    }
                }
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
            }
            float heat = Mathf.Clamp01(dT / 3.2f);
            v.hullMat.SetFloat(idHeat, heat); v.darkMat.SetFloat(idHeat, heat * 0.6f);
            if (v.hullMat2 != null) { v.hullMat2.SetFloat(idHeat, heat); v.darkMat2.SetFloat(idHeat, heat * 0.6f); }
            float power = Mathf.Clamp01(1f - dT / 1.6f) * (0.5f + 0.5f * Mathf.Sin(G.Time * 43f) * Mathf.Sin(G.Time * 17f));
            v.glowMat.SetFloat(idPower, Mathf.Max(0f, power));
            if (v.glowMat2 != null) v.glowMat2.SetFloat(idPower, Mathf.Max(0f, power));
            v.chainT -= dt;
            if (v.chainT <= 0f)
            {
                v.chainT = rng.Range(0.10f, 0.32f);
                var hs = v.lay.hull[rng.Range(0, v.lay.hull.Length)];
                Vector3 lp = hs.c + rng.OnSphere() * hs.r * 0.7f;
                Transform grp = v.split && lp.z < v.splitZ ? v.stern : v.bow;
                Vector3 wp = grp.TransformPoint(lp);
                Fx.I.Explosion(wp, hs.r * rng.Range(0.25f, 0.6f), s.team, rng.Chance(0.6f), s.vel);
                if (rng.Chance(0.4f)) Fx.I.Debris(wp, s.vel, L * 0.12f, L * 0.008f, 3, 5f);
            }
            if (!v.split && dT >= 2.4f)
            {
                v.split = true;
                v.stern = new GameObject("Stern").transform; v.stern.SetParent(v.root, false);
                v.hullMat2 = new Material(v.hullMat); v.darkMat2 = new Material(v.darkMat); v.glowMat2 = new Material(v.glowMat);
                foreach (var m in new[] { v.hullMat, v.darkMat }) { m.SetFloat(idClipZ, v.splitZ); m.SetFloat(idClipSign, 1f); m.SetFloat(idCull, 0f); }
                foreach (var m in new[] { v.hullMat2, v.darkMat2 }) { m.SetFloat(idClipZ, v.splitZ); m.SetFloat(idClipSign, -1f); m.SetFloat(idCull, 0f); }
                var copy = ModelLib.Spawn(Layouts.Model(s.team, s.cls), v.stern, new MatSet(v.hullMat2, v.darkMat2, v.glowMat2, Mats.Glass[team]));
                // lights: each half keeps only its own side — simplest is to let the dying lights go dark on both
                for (int i = 0; i < v.turrets.Count; i++)
                    if (v.turrets[i].inst != null && v.turrets[i].hp.pos.z < v.splitZ) v.turrets[i].inst.root.SetParent(v.stern, false);
                for (int i = 0; i < v.flames.Count; i++) v.flames[i].t.gameObject.SetActive(false);
                Vector3 c = s.ToWorld(new Vector3(0, 0, v.splitZ));
                Fx.I.Explosion(c, L * 0.2f, s.team, true, s.vel);
                Fx.I.Emit(Fx.Ring, c, s.vel, L * 0.2f, 1.6f, new Color32(255, 235, 200, 255), 2.2f, L * 2.6f);
                Fx.I.Debris(c, s.vel, L * 0.35f, L * 0.014f, 36, 7f);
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
            }
        }

        void EndCap(CapView v, bool blast)
        {
            var s = v.ship;
            if (blast)
            {
                float L = v.lay.length;
                Fx.I.Explosion(s.pos, L * 0.30f, s.team, true, s.vel);
                Fx.I.Emit(Fx.Ring, s.pos, s.vel, L * 0.3f, 2.2f, new Color32(255, 240, 215, 255), 2.4f, L * 3.2f);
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
            Object.Destroy(v.root.gameObject);
            foreach (var m in new[] { v.hullMat, v.darkMat, v.glowMat, v.shieldMat, v.hullMat2, v.darkMat2, v.glowMat2 }) if (m != null) Object.Destroy(m);
            v.finished = true;
        }

        // ───────────────────────── small craft ─────────────────────────
        CraftView MakeCraft(Ship s)
        {
            int team = (int)s.team;
            var lay = Layouts.Get(s.team, s.cls);
            var v = new CraftView { ship = s };
            v.inst = ModelLib.Spawn(Layouts.Model(s.team, s.cls), null, MatSet.Craft(team));
            int n = 0;
            for (int i = 0; i < lay.points.Length; i++) if (lay.points[i].kind == HpKind.Engine) n++;
            v.engines = new Hardpoint[n]; v.trails = new TrailRenderer[n];
            n = 0;
            for (int i = 0; i < lay.points.Length; i++)
            {
                if (lay.points[i].kind != HpKind.Engine) continue;
                var hp = lay.points[i];
                v.engines[n] = hp;
                var g = new GameObject("Trail");
                g.transform.SetParent(v.inst.root, false);
                g.transform.localPosition = hp.pos;
                var tr = g.AddComponent<TrailRenderer>();
                tr.sharedMaterial = Mats.Trail[team];
                tr.time = 0.30f; tr.startWidth = hp.size * 1.5f; tr.endWidth = hp.size * 0.2f; tr.minVertexDistance = s.isPlayer ? 0.4f : 1.2f;
                tr.shadowCastingMode = ShadowCastingMode.Off; tr.receiveShadows = false; tr.textureMode = LineTextureMode.Stretch; tr.alignment = LineAlignment.View;
                tr.numCapVertices = 0; tr.emitting = false;
                v.trails[n++] = tr;
            }
            v.inst.go.SetActive(false);
            return v;
        }

        void TickCraft(CraftView v, float dt)
        {
            var s = v.ship;
            int team = (int)s.team;
            bool vis = s.spawn01 > 0.3f;
            if (vis != v.shown) { v.shown = vis; v.inst.go.SetActive(vis); }
            if (!vis) return;
            v.inst.root.SetPositionAndRotation(s.pos, s.rot);
            float sc = s.spawn01 >= 1f ? 1f : Mathf.Lerp(0.45f, 1f, (s.spawn01 - 0.3f) / 0.7f);
            v.inst.root.localScale = new Vector3(sc, sc, sc);
            Color tc = Mats.TeamGlow[team];
            var col = new Color(tc.r, tc.g, tc.b, 1f);
            Vector3 camPos = Gfx.CamT.position;
            float camDist = Vector3.Distance(camPos, s.pos);
            float thr = Mathf.Clamp01(s.throttle01);
            float boost = s.boosting ? 1f : 0f;
            for (int i = 0; i < v.engines.Length; i++)
            {
                var tr = v.trails[i];
                bool emit = s.spawn01 >= 1f && camDist < 4500f;
                if (tr.emitting != emit) tr.emitting = emit;
                // the player's own craft is seen from a few metres behind: short trails and a small glow, or they fill the screen
                bool own = s.isPlayer;
                tr.time = own ? 0.05f + 0.02f * thr + 0.03f * boost : 0.18f + 0.14f * thr + 0.12f * boost;
                Vector3 wp = s.ToWorld(v.engines[i].pos);
                float gs = v.engines[i].size * (own ? 2.0f + 1.4f * thr + 2.4f * boost : 4.2f + 4.2f * thr + 6f * boost);
                Fx.I.Sprite(Fx.Flare, wp, gs, col, own ? 0.9f + 0.6f * thr + 1.0f * boost : 1.3f + 1.1f * thr + 1.6f * boost, 0.5f);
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
            tr.time = m.kind == MissileKind.Torpedo ? 2.4f : 1.3f;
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
                AddShow(ShipClass.Cruiser, new Vector3(-420, -40, -260), "高雄");
                AddShow(ShipClass.Cruiser, new Vector3(460, 30, -420), "愛宕");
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
                        Fx.I.Explosion(s.pos, s.cls == ShipClass.Bomber ? 13f : 10f, s.team, true, s.vel * 0.6f);
                        Fx.I.Debris(s.pos, s.vel * 0.7f, 45f, 1.3f, 6, 3.5f);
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
                Fx.I.Sprite(Fx.Flare, m.pos - dir * len, Mathf.Max(m.kind == MissileKind.Torpedo ? 16f : 7f, camDist * 0.006f), new Color(1f, 0.8f, 0.55f, 1f), 2.6f, 0.3f);
                if (m.kind == MissileKind.Torpedo) Fx.I.Sprite(Fx.Glow, m.pos, Mathf.Max(9f, camDist * 0.007f), new Color(tc.r, tc.g, tc.b, 1f), 1.5f);
            }

            DrawShots(dt);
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
            for (int i = 0; i < 6; i++) boltN[i] = 0;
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
                    len = Mathf.Min(430f * sz, flown + 14f); wid = 23f * sz;
                    Color tc = Mats.TeamGlow[(int)sh.team];
                    float cd = Vector3.Distance(camPos, sh.pos);
                    Fx.I.Sprite(Fx.Flare, sh.pos, Mathf.Max(22f * sz, cd * 0.009f), new Color(tc.r, tc.g, tc.b, 1f), 1.8f, G.Time * 4f + i);
                    // motes of light shed along its path
                    if (cd < 6000f && rng.Chance(Mathf.Min(1f, dt * 16f)))
                    {
                        Vector3 mp = sh.pos - dir * (len * rng.Range(0.05f, 0.9f)) + rng.OnSphere() * (3.5f * sz);
                        Fx.I.Emit(Fx.Glow, mp, sh.vel * rng.Range(0.05f, 0.2f) + rng.OnSphere() * 14f, rng.Range(1.6f, 3.4f) * sz, rng.Range(0.35f, 0.8f), new Color(tc.r, tc.g, tc.b, 1f), 2.6f, 0f, 1.5f);
                    }
                }
                else if (sh.kind == ShotKind.Flak) { len = 13f; wid = 0.75f; }
                else { len = 24f; wid = 1.0f; }
                if (boltN[k] >= 1023) Flush(k);
                boltM[k][boltN[k]++] = Matrix4x4.TRS(sh.pos - dir * len, Quaternion.LookRotation(dir), new Vector3(wid, wid, len));
            }
            for (int i = 0; i < 6; i++) Flush(i);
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
