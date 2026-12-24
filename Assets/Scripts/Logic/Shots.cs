// STARDUST FIGHTERS — every projectile: lasers, flak, main-battery bolts, homing missiles and torpedoes.
// Plain C#; Boot does `G.Shots = new Shots()`, Game.Tick calls Tick(dt) after the ships have moved.
//
// Conventions other code relies on:
//  • Shot velocity = dir * speed + owner.vel (the owner's full velocity is inherited). Lead calculations must therefore use
//    M.Lead(muzzle, owner.vel, target.pos, target.vel, Tables.*Speed). For capitals (≤ 30 m/s) the difference is negligible.
//  • Fire()/FireMissile() call G.Fx.Muzzle / G.Fx.MissileLaunch themselves; callers must not.
//  • Hits: shield state is sampled BEFORE G.Battle.Damage(victim, dmg, hitPos, torpedo, owner); then G.Fx.Impact (shots) or
//    G.Fx.MissileImpact (missiles). Battle owns hull/shield/alive; this class never writes them.
//  • No friendly fire. Ships with alive == false or spawn01 < 0.5 are ignored (hangar / warp-in).
//  • Lasers/flak can shoot down enemy torpedoes (6 m sphere, 30 hp; flak does 40 % vs torpedoes: 4 laser or ~15 flak hits) → G.Fx.Explosion.
//    Homing missiles are not interceptable. Missiles that run out of life fizzle with G.Fx.Explosion.
//  • The player's shots get a ×1.8 hit radius against small craft; flak gets +3 m against small craft.
//  • A capital main bolt hitting the player's fighter deals at most 50 damage. Damage to the player's fighter is scaled by
//    SmallCraft.IncomingScale (0.3 during a dodge roll).
using System.Collections.Generic;
using UnityEngine;

namespace Star
{
    public sealed class Shots : IShots
    {
        // ───────── tunables ─────────
        const float PlayerHitScale = 1.8f;           // player's shots vs small craft
        const float FlakProximity = 3f;              // flak vs small craft (bursts near them)
        const float TorpedoRadius = 6f, TorpedoHp = 30f;
        const float MissileProximity = 5f;           // homing missile proximity fuse vs small craft
        const float MissileAccel = 260f, TorpedoAccel = 45f;
        const float MissileArm = 0.25f, TorpedoArm = 0.7f;   // fly straight out of the launcher before homing
        const float MainBoltVsPlayerCap = 50f;
        const float TorpedoVsCraftScale = 0.1f;
        const float FlakVsTorpedoScale = 0.2f;          // point defence needs a sustained stream to stop a torpedo

        // ───────── broadphase: uniform spatial hash of small craft + torpedoes, rebuilt each frame ─────────
        // Each object is inserted into every cell its (radius + half a shot step) box touches, so a shot only looks up the
        // single cell holding the midpoint of its swept segment. Buckets may alias; exact tests reject the extras.
        const int HashSize = 4096;                   // power of two
        const float InvCell = 1f / 64f;
        readonly int[] head = new int[HashSize];     // entry index + 1, 0 = empty
        int[] next = new int[2048], item = new int[2048];
        int entries;

        Ship[] craft = new Ship[256]; int craftN;
        Missile[] torps = new Missile[64]; int torpN;
        Ship[] caps = new Ship[32]; float[] capBound = new float[32]; int[] capStart = new int[32], capCount = new int[32]; int capN;
        Vector3[] hullC = new Vector3[512]; float[] hullR = new float[512]; int hullN;

        readonly Dictionary<Missile, float> torpHp = new Dictionary<Missile, float>();
        float maxShotSpeed = 950f;                   // fastest shot seen (sizes the hash padding)
        int ring;                                    // pool-full overwrite cursor
        const float BurstNear = 36f;                 // flak passing this close to the player's fighter may burst there (sight and shake only)
        float burstCd;
        readonly Rng rng = new Rng(616);

        // diagnostics (read by the headless sim)
        public int hitsCraft, hitsCapital, hitsTorpedo, torpedoesDowned, missileHits, missileFizzles, dropped;

        // ───────────────────────────── firing ─────────────────────────────
        public void Fire(Ship owner, ShotKind kind, Vector3 pos, Vector3 dir, float speed, float damage, float life)
        {
            float m = dir.sqrMagnitude;
            if (!(m > 1e-10f) || float.IsNaN(pos.x) || float.IsNaN(pos.y) || float.IsNaN(pos.z)) return;
            dir /= Mathf.Sqrt(m);
            Team team = owner != null ? owner.team : Team.Red;
            Vector3 v = dir * speed;
            if (owner != null) v += owner.vel;
            World w = G.W;
            Shot[] arr = w.shots;
            int i;
            if (w.shotCount < arr.Length) i = w.shotCount++;
            else { i = ring; ring = (ring + 1) % arr.Length; dropped++; }   // pool full: overwrite an old one
            arr[i] = new Shot { pos = pos, vel = v, life = life, team = team, kind = kind, damage = damage, owner = owner };
            float sp = v.magnitude;
            if (sp > maxShotSpeed) maxShotSpeed = Mathf.Min(sp, 4000f);
            if (G.Fx != null) G.Fx.Muzzle(pos, dir, kind, team);
        }

        public void FireMissile(Ship owner, MissileKind kind, Vector3 pos, Vector3 dir, Ship target, float damage)
        {
            float m = dir.sqrMagnitude;
            if (!(m > 1e-10f)) dir = owner != null ? owner.Forward : Vector3.forward; else dir /= Mathf.Sqrt(m);
            bool torp = kind == MissileKind.Torpedo;
            float top = torp ? Tables.TorpedoSpeed : Tables.MissileSpeed;
            float start = owner != null ? Mathf.Max(0f, Vector3.Dot(owner.vel, dir)) : 0f;
            start = Mathf.Min(start + (torp ? 10f : 40f), top);
            Team team = owner != null ? owner.team : Team.Red;
            var mi = new Missile
            {
                pos = pos, vel = dir * start, team = team, kind = kind, target = target, owner = owner,
                life = torp ? Tables.TorpedoLife : Tables.MissileLife, damage = damage,
            };
            G.W.missiles.Add(mi);
            if (torp) torpHp[mi] = TorpedoHp;
            if (G.Fx != null) G.Fx.MissileLaunch(pos, dir, kind, team);
        }

        public void Clear()
        {
            World w = G.W;
            for (int i = 0; i < w.shots.Length; i++) w.shots[i].owner = null;
            w.shotCount = 0;
            for (int i = 0; i < w.missiles.Count; i++) if (w.missiles[i] != null) w.missiles[i].alive = false;
            w.missiles.Clear();
            torpHp.Clear();
            System.Array.Clear(craft, 0, craft.Length); craftN = 0;
            System.Array.Clear(torps, 0, torps.Length); torpN = 0;
            System.Array.Clear(caps, 0, caps.Length); capN = 0;
            ring = 0;
        }

        // ───────────────────────────── tick ─────────────────────────────
        public void Tick(float dt)
        {
            if (!(dt > 0f)) return;
            Build(dt);
            TickShots(dt);
            TickMissiles(dt);
        }

        void Build(float dt)
        {
            List<Ship> ships = G.W.ships;
            craftN = 0; capN = 0; hullN = 0; torpN = 0;
            for (int i = 0; i < ships.Count; i++)
            {
                Ship s = ships[i];
                if (s == null || !s.alive || s.spawn01 < 0.5f) continue;
                if (s.capital) AddCapital(s);
                else
                {
                    if (craftN == craft.Length) System.Array.Resize(ref craft, craftN * 2);
                    craft[craftN++] = s;
                }
            }
            List<Missile> ms = G.W.missiles;
            for (int i = 0; i < ms.Count; i++)
            {
                Missile mi = ms[i];
                if (mi == null || !mi.alive || mi.kind != MissileKind.Torpedo) continue;
                if (torpN == torps.Length) System.Array.Resize(ref torps, torpN * 2);
                torps[torpN++] = mi;
            }

            System.Array.Clear(head, 0, HashSize);
            entries = 0;
            float half = maxShotSpeed * dt * 0.5f + 1f;
            for (int i = 0; i < craftN; i++)
            {
                Ship s = craft[i];
                float r = Mathf.Max(s.radius * PlayerHitScale, s.radius + FlakProximity) + 1f;
                Insert(s.pos, r + half, i);
            }
            for (int j = 0; j < torpN; j++) Insert(torps[j].pos, TorpedoRadius + 4f + half, ~j);
        }

        void AddCapital(Ship s)
        {
            if (capN == caps.Length)
            {
                int n = capN * 2;
                System.Array.Resize(ref caps, n); System.Array.Resize(ref capBound, n);
                System.Array.Resize(ref capStart, n); System.Array.Resize(ref capCount, n);
            }
            ShipLayout lay = Layouts.Get(s.team, s.cls);
            Sphere[] hull = lay != null ? lay.hull : null;
            int count = hull != null && hull.Length > 0 ? hull.Length : 1;
            if (hullN + count > hullC.Length)
            {
                int n = Mathf.Max(hullC.Length * 2, hullN + count);
                System.Array.Resize(ref hullC, n); System.Array.Resize(ref hullR, n);
            }
            float bound = 0f;
            if (hull != null && hull.Length > 0)
            {
                for (int j = 0; j < hull.Length; j++)
                {
                    hullC[hullN + j] = s.pos + s.rot * hull[j].c;
                    hullR[hullN + j] = hull[j].r;
                    float e = hull[j].c.magnitude + hull[j].r;
                    if (e > bound) bound = e;
                }
            }
            else { hullC[hullN] = s.pos; hullR[hullN] = s.radius; bound = s.radius; }
            caps[capN] = s; capBound[capN] = bound; capStart[capN] = hullN; capCount[capN] = count;
            capN++; hullN += count;
        }

        static int CellOf(float v) { return (int)(v * InvCell + 65536f); }
        static int Bucket(int x, int y, int z) { return ((x * 73856093) ^ (y * 19349663) ^ (z * 83492791)) & (HashSize - 1); }

        void Insert(Vector3 c, float r, int it)
        {
            int x0 = CellOf(c.x - r), x1 = CellOf(c.x + r);
            int y0 = CellOf(c.y - r), y1 = CellOf(c.y + r);
            int z0 = CellOf(c.z - r), z1 = CellOf(c.z + r);
            for (int x = x0; x <= x1; x++)
                for (int y = y0; y <= y1; y++)
                    for (int z = z0; z <= z1; z++)
                    {
                        if (entries == item.Length)
                        {
                            System.Array.Resize(ref item, entries * 2);
                            System.Array.Resize(ref next, entries * 2);
                        }
                        int b = Bucket(x, y, z);
                        item[entries] = it;
                        next[entries] = head[b];
                        head[b] = ++entries;
                    }
        }

        /// <summary>Parameter t∈[0,1] where segment p0→p0+d first touches the sphere, 0 if it starts inside, 2 if it misses.</summary>
        static float SegT(Vector3 p0, Vector3 d, Vector3 c, float r)
        {
            float fx = p0.x - c.x, fy = p0.y - c.y, fz = p0.z - c.z;
            float cc = fx * fx + fy * fy + fz * fz - r * r;
            if (cc <= 0f) return 0f;
            float b = fx * d.x + fy * d.y + fz * d.z;
            if (b >= 0f) return 2f;
            float a = d.x * d.x + d.y * d.y + d.z * d.z;
            float disc = b * b - a * cc;
            if (disc < 0f) return 2f;
            float t = (-b - Mathf.Sqrt(disc)) / a;
            return t <= 1f ? t : 2f;
        }

        void TickShots(float dt)
        {
            World w = G.W;
            Shot[] arr = w.shots;
            Ship me = w.mode == PlayerMode.Fighter && w.player != null && w.player.alive && !w.player.capital ? w.player : null;
            burstCd -= dt;
            for (int i = 0; i < w.shotCount; i++)
            {
                Vector3 p0 = arr[i].pos;
                Vector3 d = arr[i].vel * dt;
                bool hit = Collide(i, p0, d);
                if (!hit && arr[i].kind == ShotKind.Sanshiki) hit = SanFuse(ref arr[i], p0, d, dt);
                else if (!hit && arr[i].kind == ShotKind.Secondary && arr[i].life - dt <= 0f) { SecBurst(ref arr[i], p0 + d); hit = true; }
                if (!hit && me != null && burstCd <= 0f && arr[i].kind == ShotKind.Flak && arr[i].team != me.team)
                {
                    // proximity fuse: the shell goes off beside the player
                    Vector3 rel = me.pos - p0;
                    float dd = d.sqrMagnitude, u = dd > 1e-6f ? Mathf.Clamp01(Vector3.Dot(rel, d) / dd) : 0f;
                    Vector3 cp = p0 + d * u;
                    if ((cp - me.pos).sqrMagnitude < BurstNear * BurstNear && u < 1f)
                    {
                        burstCd = rng.Range(0.05f, 0.16f);
                        if (G.Fx != null) G.Fx.FlakBurst(cp + rng.OnSphere() * 5f, arr[i].team);
                        hit = true;
                    }
                }
                arr[i].life -= dt;
                if (hit || arr[i].life <= 0f)
                {
                    int last = --w.shotCount;
                    arr[i] = arr[last];
                    arr[last].owner = null;
                    i--;
                    continue;
                }
                arr[i].pos = p0 + d;
            }
        }

        /// <summary>Type 3 shell: opens when its fuse runs out or an enemy craft comes close. True when it has burst.</summary>
        bool SanFuse(ref Shot sh, Vector3 p0, Vector3 d, float dt)
        {
            Vector3 dir = sh.vel.normalized;
            float near = Tables.SanFuse;
            bool go = sh.life - dt <= 0f;
            Vector3 at = p0 + d;
            // the proximity part arms once the shell is well clear of the ship that fired it
            if (!go && (sh.owner == null || (p0 - sh.owner.pos).sqrMagnitude > 420f * 420f))
            {
                for (int i = 0; i < craftN && !go; i++)
                {
                    Ship c = craft[i];
                    if (c.team == sh.team || !c.alive) continue;
                    Vector3 rel = c.pos - p0; float f = Vector3.Dot(rel, dir);
                    if (f < 0f || f > 260f) continue;
                    if ((rel - dir * f).sqrMagnitude < near * near) { go = true; at = p0; }
                }
            }
            if (!go) return false;
            BurstSan(at, dir, sh.damage, sh.team, sh.owner);
            return true;
        }

        void BurstSan(Vector3 at, Vector3 dir, float damage, Team team, Ship owner)
        {
            float reach = Tables.SanReach;
            for (int i = 0; i < craftN; i++)
            {
                Ship c = craft[i];
                if (c.team == team || !c.alive) continue;
                Vector3 rel = c.pos - at; float f = Vector3.Dot(rel, dir);
                if (f < -45f || f > reach) continue;
                float w = 48f + Mathf.Max(0f, f) * 0.46f, l = (rel - dir * f).magnitude;
                if (l > w) continue;
                float k = 1f - 0.62f * Mathf.Max(0f, f) / reach - 0.25f * l / w;
                bool shield = c.shield > 0f;
                bool died = G.Battle != null && G.Battle.Damage(c, damage * k, c.pos - dir * c.radius, false, owner);
                if (G.Fx != null) G.Fx.Impact(c.pos - dir * c.radius, -dir, ShotKind.Flak, team, shield, c);
                if (owner != null && owner.isPlayer && G.Ui != null) G.Ui.HitMark(died ? HitKind.Kill : HitKind.Hull);
            }
            for (int j = 0; j < torpN; j++)
            {
                Missile tm = torps[j];
                if (!tm.alive || tm.team == team) continue;
                Vector3 rel = tm.pos - at; float f = Vector3.Dot(rel, dir);
                if (f < -40f || f > reach * 0.8f || (rel - dir * f).magnitude > 45f + Mathf.Max(0f, f) * 0.4f) continue;
                HitTorpedo(tm, 200f, ShotKind.Flak, team, tm.pos, dir);
            }
            if (G.Fx != null) G.Fx.SanshikiBurst(at, dir, reach, team);
        }

        /// <summary>A time-fused secondary shell going off among aircraft.</summary>
        void SecBurst(ref Shot sh, Vector3 at)
        {
            float r = Tables.SecBurst; bool any = false;
            for (int i = 0; i < craftN; i++)
            {
                Ship c = craft[i];
                if (c.team == sh.team || !c.alive) continue;
                float d = (c.pos - at).magnitude;
                if (d > r + c.radius) continue;
                any = true;
                float dmg = Tables.SecBurstDamage * (1f - 0.5f * d / (r + c.radius));
                if (c.isPlayer) dmg *= 0.6f * IncomingScale(c);
                Battle.OwnFlak = sh.owner != null && sh.owner.isPlayer;
                if (G.Battle != null) G.Battle.Damage(c, dmg, c.pos, false, sh.owner);
                Battle.OwnFlak = false;
            }
            if (G.Fx != null && (any || rng.Chance(0.6f))) G.Fx.FlakBurst(at, sh.team);
        }

        bool Collide(int si, Vector3 p0, Vector3 d)
        {
            Shot[] arr = G.W.shots;
            Team team = arr[si].team;
            ShotKind kind = arr[si].kind;
            Ship owner = arr[si].owner;
            bool byPlayer = owner != null && owner.isPlayer;
            bool flak = kind == ShotKind.Flak;

            float bestT = 2f; Ship victim = null; Vector3 hc = default(Vector3); float hr = 0f; int torp = -1;
            bool fine = byPlayer && !owner.capital, plate = false; Vector3 plateN = default(Vector3);

            // capitals: bounding sphere, then hull spheres (the player's own guns: the real plating)
            for (int k = 0; k < capN; k++)
            {
                Ship c = caps[k];
                if (c.team == team || !c.alive) continue;
                if (SegT(p0, d, c.pos, capBound[k]) > 1f) continue;
                if (fine)
                {
                    float ft; Vector3 fn;
                    int fr = FineHit(c, p0, d, out ft, out fn);
                    if (fr > 0 && ft < bestT) { bestT = ft; victim = c; plate = true; plateN = fn; }
                    if (fr >= 0) continue;
                }
                int e = capStart[k] + capCount[k];
                for (int j = capStart[k]; j < e; j++)
                {
                    float t = SegT(p0, d, hullC[j], hullR[j]);
                    if (t < bestT) { bestT = t; victim = c; hc = hullC[j]; hr = hullR[j]; }
                }
            }

            // small craft + torpedoes in the cell of the segment midpoint
            float mx = p0.x + d.x * 0.5f, my = p0.y + d.y * 0.5f, mz = p0.z + d.z * 0.5f;
            int b = Bucket(CellOf(mx), CellOf(my), CellOf(mz));
            for (int en = head[b]; en != 0; en = next[en - 1])
            {
                int it = item[en - 1];
                if (it >= 0)
                {
                    Ship c = craft[it];
                    if (c.team == team || !c.alive) continue;
                    float r = c.radius;
                    float re = byPlayer ? r * PlayerHitScale : (flak ? r + FlakProximity : r);
                    float t = SegT(p0, d, c.pos, re);
                    if (t < bestT) { bestT = t; victim = c; hc = c.pos; hr = r; torp = -1; plate = false; }
                }
                else
                {
                    int j = ~it;
                    Missile tm = torps[j];
                    if (!tm.alive || tm.team == team) continue;
                    float re = TorpedoRadius + (byPlayer ? 3f : 0f);
                    float t = SegT(p0, d, tm.pos, re);
                    if (t < bestT) { bestT = t; victim = null; torp = j; }
                }
            }
            if (bestT > 1f) return false;

            Vector3 hp = p0 + d * bestT;
            if (torp >= 0)
            {
                HitTorpedo(torps[torp], arr[si].damage * (flak ? FlakVsTorpedoScale : 1f), kind, team, hp, d);
                return true;
            }

            Vector3 nrm = plate ? plateN : hp - hc;
            float nl = nrm.magnitude;
            nrm = nl > 1e-4f ? nrm / nl : -d.normalized;
            if (!victim.capital) hp = hc + nrm * hr;          // spark on the hull even with a generous hit radius
            bool shield = victim.shield > 0f;
            float dmg = arr[si].damage;
            if (kind == ShotKind.Sanshiki)
            {
                // it opens on whatever it hits; against armour it does not quite half the harm of a normal shell
                BurstSan(hp, d.normalized, dmg, team, owner);
                if (victim.capital) { G.Battle?.Damage(victim, dmg * 0.8f, hp, false, owner); G.Fx?.Impact(hp, nrm, ShotKind.Secondary, team, shield, victim); if (byPlayer) G.Ui?.HitMark(shield ? HitKind.Shield : HitKind.Hull); }
                return true;
            }
            if (!victim.capital)
            {
                if (kind == ShotKind.MainBolt && victim.isPlayer) dmg = Mathf.Min(dmg, MainBoltVsPlayerCap);
                if (victim.isPlayer) dmg *= IncomingScale(victim);
                hitsCraft++;
            }
            else
            {
                hitsCapital++;
                if (victim.subs != null && G.Battle != null) G.Battle.StrikeSub(victim, hp, d.normalized, dmg, -1, false, owner);
            }
            bool hand = byPlayer && (!owner.capital || kind == ShotKind.MainBolt);        // (flak and the 15 cm guns lay themselves)
            Battle.OwnFlak = byPlayer && !hand;
            bool died = dmg > 0f && G.Battle != null && G.Battle.Damage(victim, dmg, hp, false, owner);
            Battle.OwnFlak = false;
            if (G.Fx != null) G.Fx.Impact(hp, nrm, kind, team, shield, victim);
            if (hand && G.Ui != null) G.Ui.HitMark(died ? HitKind.Kill : shield ? HitKind.Shield : HitKind.Hull);
            return true;
        }

        /// <summary>The player's fire against a capital's real shape: plating, gun houses, the shield generator's dome.
        /// 1 = hit (t = 0..1 along d, n = surface normal), 0 = clean miss, -1 = no geometry available.</summary>
        static int FineHit(Ship c, Vector3 p0, Vector3 d, out float t, out Vector3 n)
        {
            t = 2f; n = Vector3.up;
            float len = d.magnitude;
            if (G.HullRay == null || len < 1e-4f) return -1;
            Vector3 dn = d / len;
            float r = G.HullRay(c, p0, dn, len, out n);
            if (r < -1.5f) return -1;
            if (r >= 0f) t = r / len;
            for (int i = 0; c.turrets != null && i < c.turrets.Length; i++)
            {
                Turret tu = c.turrets[i];
                float tr = tu.kind == HpKind.MainGun ? 7f + 9f * tu.size : 2.2f + 3f * tu.size;
                Vector3 tc = c.ToWorld(tu.localPos + tu.localUp * (tr * 0.4f));
                float q = SegT(p0, d, tc, tr);
                if (q < t) { t = q; n = (p0 + d * q - tc) / tr; }
            }
            for (int i = 0; c.subs != null && i < c.subs.Length; i++)
            {
                Subsystem sb = c.subs[i];
                if (sb.kind != SubKind.Shield) continue;
                Vector3 sc = c.ToWorld(sb.localPos); float sr = WeakPoints.ModelScale(sb);
                float q = SegT(p0, d, sc, sr);
                if (q < t) { t = q; n = (p0 + d * q - sc) / sr; }
            }
            return t <= 1f ? 1 : 0;
        }

        void HitTorpedo(Missile m, float damage, ShotKind kind, Team team, Vector3 hp, Vector3 d)
        {
            hitsTorpedo++;
            float hpLeft;
            if (!torpHp.TryGetValue(m, out hpLeft)) hpLeft = TorpedoHp;
            hpLeft -= damage;
            if (G.Fx != null) G.Fx.Impact(hp, -d.normalized, kind, team, false, null);
            if (hpLeft <= 0f)
            {
                m.alive = false;
                torpHp.Remove(m);
                torpedoesDowned++;
                if (G.Fx != null) G.Fx.Explosion(m.pos, 9f, m.team);
            }
            else torpHp[m] = hpLeft;
        }

        static float IncomingScale(Ship v)
        {
            var sc = G.Craft as SmallCraft;
            return sc != null ? sc.IncomingScale(v) : 1f;
        }

        // ───────────────────────────── missiles & torpedoes ─────────────────────────────
        void TickMissiles(float dt)
        {
            List<Missile> list = G.W.missiles;
            for (int i = 0; i < list.Count; i++)
            {
                Missile m = list[i];
                bool gone = m == null || !m.alive || TickMissile(m, dt);
                if (!gone) continue;
                if (m != null) { m.alive = false; if (m.kind == MissileKind.Torpedo) torpHp.Remove(m); }
                int last = list.Count - 1;
                list[i] = list[last];
                list.RemoveAt(last);
                i--;
            }
        }

        /// <summary>Moves one missile. Returns true when it is finished (hit or fizzled).</summary>
        bool TickMissile(Missile m, float dt)
        {
            bool torp = m.kind == MissileKind.Torpedo;
            float maxLife = torp ? Tables.TorpedoLife : Tables.MissileLife;
            m.life -= dt;
            if (m.life <= 0f)
            {
                missileFizzles++;
                if (G.Fx != null) G.Fx.Explosion(m.pos, torp ? 8f : 4f, m.team);
                return true;
            }
            float age = maxLife - m.life;

            Ship t = m.target;
            if (t != null && (!t.alive || t.spawn01 < 0.5f || t.team == m.team)) { t = null; m.target = null; }
            if (t == null && torp) { t = FindCapital(m); m.target = t; }

            float sp = m.vel.magnitude;
            Vector3 dir = sp > 1e-3f ? m.vel / sp : (m.owner != null ? m.owner.Forward : Vector3.forward);
            float top = m.speed > 0f ? m.speed : torp ? Tables.TorpedoSpeed : Tables.MissileSpeed;
            sp = Mathf.MoveTowards(sp, top, (torp ? (m.speed > 0f ? 170f : TorpedoAccel) : MissileAccel) * dt);
            if (t != null && age > (torp ? (m.speed > 0f ? 0.3f : TorpedoArm) : MissileArm))
            {
                Vector3 tp = t.pos;
                if (m.sub >= 0)
                {
                    if (t.subs != null && m.sub < t.subs.Length && t.subs[m.sub].alive) tp = t.ToWorld(t.subs[m.sub].localPos);
                    else m.sub = -1;
                }
                Vector3 aim = M.Lead(m.pos, Vector3.zero, tp, t.vel, Mathf.Max(sp, 1f));
                Vector3 want = aim - m.pos;
                float wl = want.sqrMagnitude;
                if (wl > 1e-4f) dir = M.TurnToward(dir, want / Mathf.Sqrt(wl), (m.turnDeg > 0f ? m.turnDeg : torp ? Tables.TorpedoTurnDeg : Tables.MissileTurnDeg) * dt);
            }
            m.vel = dir * sp;
            Vector3 d = m.vel * dt;

            // collision: the target (small craft: sphere + proximity fuse) and any enemy capital's hull
            float bestT = 2f; Ship victim = null; Vector3 hc = default(Vector3); float hr = 0f;
            bool mine = m.owner != null && m.owner.isPlayer && !m.owner.capital;
            if (t != null && !t.capital)
            {
                float tt = SegT(m.pos, d, t.pos, t.radius + (torp ? 2f : MissileProximity));
                if (tt < bestT) { bestT = tt; victim = t; hc = t.pos; hr = t.radius; }
            }
            for (int k = 0; k < capN; k++)
            {
                Ship c = caps[k];
                if (c.team == m.team || !c.alive) continue;
                if (SegT(m.pos, d, c.pos, capBound[k]) > 1f) continue;
                if (mine)
                {
                    float ft; Vector3 fn;
                    int fr = FineHit(c, m.pos, d, out ft, out fn);
                    if (fr > 0 && ft < bestT) { bestT = ft; victim = c; }
                    if (fr >= 0) continue;
                }
                int e = capStart[k] + capCount[k];
                for (int j = capStart[k]; j < e; j++)
                {
                    float tt = SegT(m.pos, d, hullC[j], hullR[j]);
                    if (tt < bestT) { bestT = tt; victim = c; hc = hullC[j]; hr = hullR[j]; }
                }
            }
            if (bestT <= 1f)
            {
                Vector3 hp = m.pos + d * bestT;
                if (!victim.capital)
                {
                    Vector3 n = hp - hc; float nl = n.magnitude;
                    hp = hc + (nl > 1e-4f ? n / nl : -dir) * hr;
                }
                bool shield = victim.shield > 0f;
                float dmg = m.damage;
                if (!victim.capital)
                {
                    if (torp) dmg *= TorpedoVsCraftScale;
                    if (victim.isPlayer) dmg *= IncomingScale(victim);
                }
                missileHits++;
                m.pos = hp;
                if (victim.capital && victim.subs != null && G.Battle != null) G.Battle.StrikeSub(victim, hp, dir, dmg, victim == t ? m.sub : -1, torp, m.owner);
                bool died = dmg > 0f && G.Battle != null && G.Battle.Damage(victim, dmg, hp, torp, m.owner);
                if (G.Fx != null) G.Fx.MissileImpact(hp, m.kind, shield, victim);
                if (mine && G.Ui != null) G.Ui.HitMark(died ? HitKind.Kill : shield ? HitKind.Shield : HitKind.Hull);
                return true;
            }
            m.pos += d;
            return false;
        }

        /// <summary>A torpedo that lost its target picks the nearest enemy capital roughly ahead.</summary>
        Ship FindCapital(Missile m)
        {
            Vector3 f = m.vel.sqrMagnitude > 1e-4f ? m.vel.normalized : Vector3.forward;
            Ship best = null; float bestD = 3000f * 3000f;
            for (int k = 0; k < capN; k++)
            {
                Ship c = caps[k];
                if (c.team == m.team || !c.alive) continue;
                Vector3 to = c.pos - m.pos;
                float d2 = to.sqrMagnitude;
                if (d2 >= bestD) continue;
                if (Vector3.Dot(to, f) < 0.25f * Mathf.Sqrt(d2)) continue;   // within ~75° of the heading
                bestD = d2; best = c;
            }
            return best;
        }
    }
}
