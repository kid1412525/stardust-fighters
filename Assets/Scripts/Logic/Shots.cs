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
            for (int i = 0; i < w.shotCount; i++)
            {
                Vector3 p0 = arr[i].pos;
                Vector3 d = arr[i].vel * dt;
                bool hit = Collide(i, p0, d);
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

        bool Collide(int si, Vector3 p0, Vector3 d)
        {
            Shot[] arr = G.W.shots;
            Team team = arr[si].team;
            ShotKind kind = arr[si].kind;
            Ship owner = arr[si].owner;
            bool byPlayer = owner != null && owner.isPlayer;
            bool flak = kind == ShotKind.Flak;

            float bestT = 2f; Ship victim = null; Vector3 hc = default(Vector3); float hr = 0f; int torp = -1;

            // capitals: bounding sphere, then hull spheres
            for (int k = 0; k < capN; k++)
            {
                Ship c = caps[k];
                if (c.team == team || !c.alive) continue;
                if (SegT(p0, d, c.pos, capBound[k]) > 1f) continue;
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
                    if (t < bestT) { bestT = t; victim = c; hc = c.pos; hr = r; torp = -1; }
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

            Vector3 nrm = hp - hc;
            float nl = nrm.magnitude;
            nrm = nl > 1e-4f ? nrm / nl : -d.normalized;
            if (!victim.capital) hp = hc + nrm * hr;          // spark on the hull even with a generous hit radius
            bool shield = victim.shield > 0f;
            float dmg = arr[si].damage;
            if (!victim.capital)
            {
                if (kind == ShotKind.MainBolt && victim.isPlayer) dmg = Mathf.Min(dmg, MainBoltVsPlayerCap);
                if (victim.isPlayer) dmg *= IncomingScale(victim);
                hitsCraft++;
            }
            else hitsCapital++;
            if (dmg > 0f && G.Battle != null) G.Battle.Damage(victim, dmg, hp, false, owner);
            if (G.Fx != null) G.Fx.Impact(hp, nrm, kind, team, shield, victim);
            return true;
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
            sp = Mathf.MoveTowards(sp, torp ? Tables.TorpedoSpeed : Tables.MissileSpeed, (torp ? TorpedoAccel : MissileAccel) * dt);
            if (t != null && age > (torp ? TorpedoArm : MissileArm))
            {
                Vector3 aim = M.Lead(m.pos, Vector3.zero, t.pos, t.vel, Mathf.Max(sp, 1f));
                Vector3 want = aim - m.pos;
                float wl = want.sqrMagnitude;
                if (wl > 1e-4f) dir = M.TurnToward(dir, want / Mathf.Sqrt(wl), (torp ? Tables.TorpedoTurnDeg : Tables.MissileTurnDeg) * dt);
            }
            m.vel = dir * sp;
            Vector3 d = m.vel * dt;

            // collision: the target (small craft: sphere + proximity fuse) and any enemy capital's hull
            float bestT = 2f; Ship victim = null; Vector3 hc = default(Vector3); float hr = 0f;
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
                if (dmg > 0f && G.Battle != null) G.Battle.Damage(victim, dmg, hp, torp, m.owner);
                if (G.Fx != null) G.Fx.MissileImpact(hp, m.kind, shield, victim);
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
