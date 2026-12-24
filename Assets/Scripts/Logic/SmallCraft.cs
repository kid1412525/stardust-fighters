// STARDUST FIGHTERS — small craft: fighters, interceptors, bombers.
// One arcade flight model shared by the AI and the player's fighter; the player's cockpit systems (lock-on, missiles,
// torpedoes, boost, dodge roll, gun heat); and the squadron AI (formation, pairs, pursuit with lead, break turns, extend
// and re-engage, interception, torpedo runs, turret strafing, docking).
// Plain C#; Boot does `G.Craft = new SmallCraft()`, Game.Tick calls Tick(dt) after capital/battle logic.
//
// Conventions other code relies on:
//  • Spawn() adds the Ship to G.W.ships. With a carrier the craft waits inside one of its Hangar hardpoints (spawn01 = 0,
//    squadron members staggered 0.40 s), then rides out along the hardpoint's fwd for 1.2 s while spawn01 rises 0→1, at
//    increasing speed and ignoring steering; carrier.hangarGlow[i] = 1 the moment it starts moving. spawn01 < 0.5 means
//    untargetable and non-colliding. Without a carrier it starts at pos/rot at 80 % speed with spawn01 = 1.
//    The player's own fighter starts HallRun metres further in, on a catapult (G.W.hall…): a count of HallHold seconds (the trigger cuts it
//    short), the run through the hall (spawn01 up to 0.49), and HallOut metres of open space before the stick answers.
//  • The player's craft (isPlayer) steers its nose toward G.W.aimDir at the craft's turn rate (fast ease-in near the
//    reticle, time constant ≈ 0.25 s); guns fire along the nose with ≤ 3° convergence on the lock target's lead point.
//    Lead for the HUD: M.Lead(player.pos, player.vel, target.pos, target.vel, Tables.LaserSpeed).
//  • Dead craft (alive == false) are removed from G.W.ships at the start of the next Tick. Crashing into a capital hull kills
//    AI craft via G.Battle.Damage(craft, 99999, …, null); the player's craft bounces off, takes 30 % of hull+shield and gets
//    1.5 s without further crash damage. Docking: alive=false, docked=true, removed at once, G.Battle.CraftDocked(craft).
//  • ship.rot includes the visual bank / barrel roll; ship.Forward is always the nose. throttle01, boosting, vel and target
//    are kept current every frame.
//  • Ids of small craft start at 1 000 000 (capitals' ids are Battle's business).
using System.Collections.Generic;
using UnityEngine;

namespace Star
{
    public sealed class SmallCraft : ISmallCraft
    {
        // ───────── tunables ─────────
        const float LaunchTime = 1.2f, LaunchStagger = 0.40f, LaunchV0 = 25f, LaunchMaxStagger = 2.5f;
        const float HallRun = 74f, HallHold = 1.5f, HallOut = 45f, HallSpeed = 1.1f;      // metres, seconds, metres, times the fighter's own top speed
        public static float TestHold;                // automated test: seconds to stay on the cradle (0 = HallHold)
        const float MinFrac = 0.35f;                 // slowest cruise = 35 % of class speed
        const float VelFollow = 5f;                  // velocity → nose rate (lower = more drift)
        const float BankMaxDeg = 70f;
        const float LockTime = 0.8f, LockCone = 14f, LockRangeCraft = 1800f, LockRangeCapital = 4500f, PinCone = 40f;
        const float AssistDeg = 3f;                  // guns converge on the lead point when the nose is this close
        const float DodgeTime = 0.6f, DodgeCooldown = 1.5f, DodgeScale = 0.3f, DodgeBreakRange = 450f, DodgeSlide = 80f;
        const float CrashInvuln = 1.2f;
        const float BoostDrain = 1f / 4.5f, BoostRegen = 1f / 6f, BoostRegenDelay = 0.5f, BoostRelock = 0.2f;
        // the player's fighter: a touch faster than the AI's, brakes hard to turn inside them, settles behind its prey by itself
        const float PlayerSpeed = 1.12f, PlayerBoost = 1.28f, CruiseThrottle = 0.70f;
        const float BrakeTurn = 1.60f, BrakeFollow = 2.3f;         // S: turn-rate factor, how loosely the flight path follows the nose (drift)
        const float TailRange = 800f, TailGap = 190f;              // hands off the throttle: match the speed of the craft ahead
        const float MissileReload = 5f, TorpedoReload = 14f;       // seconds to load one more round
        const float HeroTorpedoSpeed = 250f, HeroTorpedoTurn = 42f;
        const float SubAimRange = 2600f;                           // closer than this a capital is attacked by its weak points
        const float JumpTime = 0.7f, JumpDist = 900f;
        const float HeatPerShot = 0.042f, HeatCool = 0.2f, HeatCoolOver = 0.4f, HeatResume = 0.3f;
        const float ErrVsAi = 0.75f, ErrVsPlayer = 2.1f;   // AI aim wobble in degrees (divided by skill)
        const float MissileGap = 0.35f, TorpedoGap = 0.6f;
        const float WarnRange = 1500f;

        enum St { Transit, Form, Patrol, Attack, Extend, Break, Run, RunBreak, Return }

        sealed class Squad
        {
            public readonly List<Craft> m = new List<Craft>(8);
            public int spawned;
            public bool engaged;
            public float calm;
            public Craft Leader { get { return m.Count > 0 ? m[0] : null; } }
        }

        sealed class Craft
        {
            public Ship s; public ClassStats st; public FleetMods mods;
            public float maxSpeed, boostSpeed, turnDeg, gunRate, gunDamage, gunX;
            // flight
            public Vector3 fwd = Vector3.forward, up = Vector3.up;
            public Vector3 dDesired = Vector3.forward; public float dThr = 0.8f; public bool dBoost;   // pass-1 decision
            public float speed, bank, levelHold, boostE = 1f;
            public float dodgeT, dodgeDir;
            // launch
            public bool launching, launched, clearOfCarrier = true;
            public Ship launchFrom; public int hangar = -1; public Vector3 hpPos, hpFwd = Vector3.forward;
            public float launchDelay, launchT, sinceLaunch; public bool fireLetGo;
            public Vector3 launchOrigin, launchDir = Vector3.forward, launchUp = Vector3.up;
            // squad
            public Squad sq; public int rank;
            public Craft formOn; public Vector3 formOffset;
            // AI
            public St state, resume;
            public float stateT, thinkT;
            public Ship tgt; public Craft tgtCraft; public Missile tgtMissile;
            public Ship avoidTgt; public float avoidT;
            public int turret = -1;
            public Vector3 goal, extendDir = Vector3.forward, jinkDir = Vector3.up, runOffset, aimErr;
            public float jinkT, extendDist, aimErrT;
            public float fireCd, burstT, pauseT; public int gunSide;
            public float missileCd, lockT; public int missiles, torpedoes;
            public float skill = 1f, releaseDist = 900f, breakCd, engageT, salvoT; public int salvoLeft;
            public int returnPhase; public float orbitSign = 1f, patrolY; public Ship patrolAnchor;
            public bool chaffTried;
            // the standing air battle
            public bool air, jumping; public float jumpT; public Vector3 jumpTo, roam;
            public float turnMul = 1f, follow = VelFollow;
            // company for the player: a place at his side (1 left, 2 right), a sweep across his nose or past the bridge windows
            public int wing; public bool wingIn; public float wingOut, wingRest, wingFar, tuck, lag, speedMul = 1f, gunMul = 1f;
            public byte pass; public float passT; public Vector3 passAt;
            // per-frame threat info
            public int attackers; public Ship chaser; public float chaserScore; public Missile incoming; public float incomingDist;
            // player
            public float throttle = 0.65f, dodgeCd, invulnT, heat, boostIdle, denyT, lockTickT, lockLoseT, warnT;
            public bool overheated, boostLocked; public Ship pinned; public int missileSide;
            public float missileRe, torpedoRe, tailHold; public Vector3 prevPos;
        }

        readonly List<Craft> crafts = new List<Craft>(160);
        readonly Dictionary<Ship, Craft> map = new Dictionary<Ship, Craft>(160);
        readonly Dictionary<int, Squad> squads = new Dictionary<int, Squad>();
        readonly List<Squad> squadList = new List<Squad>();
        readonly Dictionary<ShipLayout, int[]> hangarCache = new Dictionary<ShipLayout, int[]>();
        readonly CraftStatus status = new CraftStatus();
        readonly List<Craft>[] teamCraft = { new List<Craft>(96), new List<Craft>(96) };   // alive, targetable (spawn01 ≥ 0.5)
        readonly List<Ship>[] teamCaps = { new List<Ship>(16), new List<Ship>(16) };       // alive, targetable capitals
        Craft playerCraft;
        Rng rng = new Rng(4242);
        static int nextId = 1000000;
        int playerAttackers, launchCounter;
        float playerMissileCd;

        // capitals incl. wrecks, with hull spheres in world space (rebuilt every frame)
        Ship[] capS = new Ship[32]; bool[] capAlive = new bool[32]; float[] capBound = new float[32];
        int[] capStart = new int[32], capCount = new int[32]; int capN;
        Vector3[] hullC = new Vector3[512]; float[] hullR = new float[512]; int hullN;

        // diagnostics (read by the headless sim)
        public int crashes, playerBumps, docked, torpedoesReleased, aiMissilesFired;

        public CraftStatus PlayerStatus { get { return status; } }

        static int Mission { get { return Mathf.Clamp(G.W.mission, 0, 4); } }
        static int Enemy(Team t) { return t == Team.Blue ? 1 : 0; }

        // the player's two wingmen and the scenes staged around him
        const float WingRadius = 230f;                       // this close to his place a wingman flies on rails, so to speak: held by a spring, not by the pursuit controller
        readonly Craft[] wings = new Craft[3]; readonly float[] wingGap = new float[3];
        float crossT = 4f, flybyT = 9f; bool wingsSent;
        public int crossings, flybys, wingKeeps;             // diagnostics
        public int WingsIn { get { int n = 0; for (int k = 1; k <= 2; k++) if (wings[k] != null && wings[k].wingIn) n++; return n; } }

        /// <summary>Multiplier for damage to `victim` (Shots applies it to the player's fighter): 0.3 during a dodge roll.</summary>
        public float IncomingScale(Ship victim)
        {
            Craft p = playerCraft;
            if (p != null && p.s == victim && p.dodgeT > 0f) return DodgeScale;
            return 1f;
        }

        // ───────────────────────────── spawn / clear ─────────────────────────────
        public Ship Spawn(Team team, ShipClass cls, Vector3 pos, Quaternion rot, Ship carrier, int squadron, bool isPlayer)
        {
            if (Tables.IsCapital(cls)) cls = ShipClass.Fighter;
            ClassStats st = Tables.Stats(cls);
            FleetMods mods = G.W.mods[(int)team] ?? new FleetMods();
            var s = new Ship
            {
                id = ++nextId, team = team, cls = cls, capital = false, isPlayer = isPlayer, name = Tables.ClassName(cls),
                radius = st.radius, maxHull = st.hull * mods.craftHull, maxShield = st.shield * mods.craftHull,
                carrier = carrier, squadron = squadron, spawn01 = 1f,
            };
            s.hull = s.maxHull; s.shield = s.maxShield;
            var c = new Craft
            {
                s = s, st = st, mods = mods,
                maxSpeed = st.speed * mods.craftSpeed, boostSpeed = st.boostSpeed * mods.craftSpeed, turnDeg = st.turnDeg,
                thinkT = rng.Range(0f, 0.4f), skill = rng.Range(0.85f, 1.1f), orbitSign = rng.Chance(0.5f) ? 1f : -1f,
                patrolY = rng.Range(-150f, 200f), missileCd = rng.Range(8f, 20f), aimErrT = 0f,
            };
            if (team == Team.Red) c.skill = rng.Range(0.75f, 1.0f) + 0.05f * Mission;
            switch (cls)
            {
                case ShipClass.Interceptor: c.gunRate = 8.5f; c.gunDamage = Tables.LaserDamage * 0.8f; c.gunX = 1.8f; c.missiles = 2 + Mathf.Max(0, mods.missileBonus); break;
                case ShipClass.Bomber: c.gunRate = 4f; c.gunDamage = Tables.LaserDamage; c.gunX = 2.6f; c.torpedoes = 2 + Mathf.Max(0, mods.torpedoBonus); break;
                default: c.gunRate = 7f; c.gunDamage = Tables.LaserDamage; c.gunX = 2.2f; c.missiles = 2 + Mathf.Max(0, mods.missileBonus); break;
            }

            int slot;
            if (squadron != 0 && !isPlayer)
            {
                int key = (int)team * 1000003 + squadron;
                Squad sq;
                if (!squads.TryGetValue(key, out sq)) { sq = new Squad(); squads[key] = sq; squadList.Add(sq); }
                slot = sq.spawned++;
                c.sq = sq; c.rank = sq.m.Count;
                sq.m.Add(c);
            }
            else slot = isPlayer ? 0 : (launchCounter++ & 7);

            c.fwd = Norm(rot * Vector3.forward, Vector3.forward);
            c.up = OrthoUp(rot * Vector3.up, c.fwd);
            int[] hangars = carrier != null ? Hangars(carrier) : null;
            if (carrier != null)
            {
                c.launching = true; c.launchFrom = carrier; c.clearOfCarrier = false;
                s.spawn01 = 0f;
                c.launchDelay = isPlayer ? 0f : Mathf.Min(slot * LaunchStagger, LaunchMaxStagger);
                if (hangars != null && hangars.Length > 0)
                {
                    ShipLayout lay = Layouts.Get(carrier.team, carrier.cls);
                    // the player's flagship sends a squadron out of one bay, so the other is clear for the captain's own fighter
                    c.hangar = isPlayer ? FreeHangar(carrier, hangars.Length) : (Mathf.Abs(squadron) + (carrier == G.W.flagship ? 0 : slot)) % hangars.Length;
                    Craft pc = playerCraft;
                    if (!isPlayer && pc != null && pc.launchFrom == carrier && pc.s.alive && pc.hangar == c.hangar && (pc.launching || pc.sinceLaunch < 2.5f)) c.hangar = (c.hangar + 1) % hangars.Length;
                    Hardpoint hp = lay.points[hangars[c.hangar]];
                    c.hpPos = hp.pos; c.hpFwd = Norm(hp.fwd, Vector3.forward);
                    s.pos = carrier.ToWorld(c.hpPos);
                    c.launchDir = Norm(carrier.rot * c.hpFwd, carrier.Forward);
                    c.launchUp = carrier.Up;
                    if (isPlayer)
                    {
                        // the catapult is cleared for the captain: he leaves a moment after the last machine out, and those still waiting let him by
                        float gap = 0f;
                        for (int i = 0; i < crafts.Count; i++)
                        {
                            Craft o = crafts[i];
                            if (o.launchFrom == carrier && o.hangar == c.hangar && o.s.alive && o.launching && o.launched) gap = Mathf.Max(gap, 0.80f - o.launchT);
                        }
                        c.launchDelay = gap;
                        for (int i = 0; i < crafts.Count; i++)
                        {
                            Craft o = crafts[i];
                            if (o.launchFrom == carrier && o.hangar == c.hangar && o.s.alive && o.launching && !o.launched) o.launchDelay += gap + 3.4f;
                        }
                    }
                }
                else
                {
                    c.hangar = -1;
                    s.pos = pos; c.launchOrigin = pos; c.launchDir = c.fwd; c.launchUp = c.up;
                }
                c.fwd = c.launchDir; c.up = OrthoUp(c.launchUp, c.fwd);
                s.vel = carrier.vel;
                c.speed = 0f;
            }
            else
            {
                s.pos = pos;
                c.speed = c.maxSpeed * 0.8f;
                s.vel = c.fwd * c.speed;
            }
            s.rot = Quaternion.LookRotation(c.fwd, c.up);
            c.state = St.Transit; c.goal = s.pos + c.fwd * 600f;

            c.prevPos = s.pos;
            if (isPlayer)
            {
                playerCraft = c;
                c.maxSpeed *= PlayerSpeed; c.boostSpeed *= PlayerBoost;
                c.throttle = CruiseThrottle;
                status.lockSub = -1; status.missileReload01 = status.torpedoReload01 = 1f; status.braking = status.tailing = false; status.chaser = null;
                status.missilesMax = 6 + mods.missileBonus; status.missiles = status.missilesMax;
                status.torpedoesMax = 2 + mods.torpedoBonus; status.torpedoes = status.torpedoesMax;
                status.boost01 = 1f; status.lock01 = 0f; status.lockTarget = null; status.missileWarning = false; status.gunHeat01 = 0f;
            }

            G.W.ships.Add(s);
            crafts.Add(c);
            map[s] = c;
            return s;
        }

        public Ship SpawnAir(Team team, ShipClass cls, Vector3 pos, Quaternion rot, Ship carrier, int squadron)
        {
            Ship s = Spawn(team, cls, pos, rot, carrier, squadron, false);
            Craft c = map[s];
            c.air = true; s.air = true;
            c.roam = rng.OnSphere() * rng.Range(250f, 800f);
            c.missiles = 1;                                         // plenty of them about: go easy on the missiles
            if (carrier == null)
            {
                c.jumping = true;
                c.jumpT = -0.16f * c.rank;                          // the flight arrives one by one
                c.jumpTo = pos;
                s.spawn01 = 0f;
                s.pos = pos - c.fwd * JumpDist;
                if (c.sq != null) c.sq.engaged = true;
            }
            return s;
        }

        void TickJump(Craft c, float dt)
        {
            Ship s = c.s;
            c.jumpT += dt;
            float k = Mathf.Clamp01(c.jumpT / JumpTime);
            s.spawn01 = Mathf.Min(k, 0.99f);
            s.pos = c.jumpTo - c.fwd * (JumpDist * (1f - M.EaseOut(k)));
            s.vel = c.fwd * c.maxSpeed;
            s.rot = Quaternion.LookRotation(c.fwd, c.up);
            s.throttle01 = 1f; s.boosting = true;
            if (k < 1f) return;
            c.jumping = false; s.spawn01 = 1f; c.speed = c.maxSpeed; s.boosting = false;
            c.state = St.Transit; c.goal = s.pos + c.fwd * 500f; c.thinkT = Mathf.Min(c.thinkT, 0.1f);
            if (G.Fx != null) G.Fx.CraftJump(s.pos, c.fwd, s.team);
        }

        public void Clear()
        {
            List<Ship> ships = G.W.ships;
            for (int i = 0; i < crafts.Count; i++)
            {
                Ship s = crafts[i].s;
                s.alive = false; s.docked = true;
                ships.Remove(s);
            }
            crafts.Clear(); map.Clear(); squads.Clear(); squadList.Clear();
            teamCraft[0].Clear(); teamCraft[1].Clear(); teamCaps[0].Clear(); teamCaps[1].Clear();
            System.Array.Clear(capS, 0, capS.Length); capN = 0; hullN = 0;
            playerCraft = null; playerAttackers = 0; playerMissileCd = 0f; launchCounter = 0;
            wings[1] = wings[2] = null; wingGap[1] = wingGap[2] = 0f; wingsSent = false; crossT = 4f; flybyT = 9f;
            status.lockTarget = null; status.lock01 = 0f; status.missileWarning = false; status.gunHeat01 = 0f; status.boost01 = 1f;
            status.lockSub = -1; status.braking = status.tailing = false; status.chaser = null;
            rng = new Rng(G.W.seed * 31 + 7);
        }

        /// <summary>The bay with the fewest craft in its launch lane.</summary>
        int FreeHangar(Ship carrier, int n)
        {
            int best = 0, bestN = int.MaxValue;
            for (int h = n - 1; h >= 0; h--)
            {
                int busy = 0;
                for (int i = 0; i < crafts.Count; i++)
                {
                    Craft o = crafts[i];
                    if (o.launchFrom == carrier && o.hangar == h && o.s.alive && (o.launching || o.sinceLaunch < 1.5f)) busy++;
                }
                if (busy < bestN) { bestN = busy; best = h; }
            }
            return best;
        }

        int[] Hangars(Ship carrier)
        {
            ShipLayout lay = Layouts.Get(carrier.team, carrier.cls);
            if (lay == null || lay.points == null) return null;
            int[] h;
            if (hangarCache.TryGetValue(lay, out h)) return h;
            int n = 0;
            for (int i = 0; i < lay.points.Length; i++) if (lay.points[i].kind == HpKind.Hangar) n++;
            h = new int[n]; n = 0;
            for (int i = 0; i < lay.points.Length; i++) if (lay.points[i].kind == HpKind.Hangar) h[n++] = i;
            hangarCache[lay] = h;
            return h;
        }

        // ───────────────────────────── tick ─────────────────────────────
        public void Tick(float dt)
        {
            if (!(dt > 0f)) return;
            Purge();
            BuildCaches();
            ThreatPass();
            Company(dt);
            int n = crafts.Count;
            // pass 1: every craft decides and fires from the same start-of-frame snapshot (no update-order bias in aiming)
            for (int i = 0; i < n && i < crafts.Count; i++)
            {
                Craft c = crafts[i];
                if (!c.s.alive || c.launching || c.jumping) continue;
                if (c.s.isPlayer) PlayerDecide(c, dt);
                else AiDecide(c, dt);
            }
            // pass 2: everyone moves
            for (int i = 0; i < n && i < crafts.Count; i++)
            {
                Craft c = crafts[i];
                if (!c.s.alive) continue;
                if (c.launching) TickLaunch(c, dt);
                else if (c.jumping) TickJump(c, dt);
                else
                {
                    c.prevPos = c.s.pos;
                    if (!FlyWing(c, dt)) Fly(c, c.dDesired, c.dThr, c.dBoost, dt);
                    if (c.s.isPlayer) PlayerAfterMove(c, dt);
                    else c.s.target = c.tgt;
                    CollideCraft(c);
                }
                if (c.fireCd < 0f) c.fireCd = 0f;
                if (!c.clearOfCarrier && !c.launching && c.s.alive) UpdateClearance(c, dt);
            }
            if (playerMissileCd > 0f) playerMissileCd -= dt;
        }

        void Purge()
        {
            List<Ship> ships = G.W.ships;
            int w = 0, n = ships.Count;
            for (int r = 0; r < n; r++)
            {
                Ship sh = ships[r];
                if (sh == null || (!sh.capital && !sh.alive)) continue;
                if (w != r) ships[w] = sh;
                w++;
            }
            if (w < n) ships.RemoveRange(w, n - w);
            for (int i = crafts.Count - 1; i >= 0; i--)
            {
                Craft c = crafts[i];
                if (c.s.alive) continue;
                map.Remove(c.s);
                int last = crafts.Count - 1;
                crafts[i] = crafts[last];
                crafts.RemoveAt(last);
                if (c == playerCraft) { Quiet(); playerCraft = null; }
            }
        }

        void BuildCaches()
        {
            capN = 0; hullN = 0;
            teamCaps[0].Clear(); teamCaps[1].Clear();
            List<Ship> ships = G.W.ships;
            for (int i = 0; i < ships.Count; i++)
            {
                Ship sh = ships[i];
                if (!sh.capital) continue;
                AddCap(sh);
                if (sh.alive && sh.spawn01 >= 0.5f) teamCaps[(int)sh.team].Add(sh);
            }
            teamCraft[0].Clear(); teamCraft[1].Clear();
            for (int i = 0; i < crafts.Count; i++)
            {
                Craft c = crafts[i];
                c.attackers = 0; c.chaser = null; c.chaserScore = 0f; c.incoming = null; c.incomingDist = 1e9f;
                if (c.s.alive && c.s.spawn01 >= 0.5f) teamCraft[(int)c.s.team].Add(c);
            }
            for (int q = 0; q < squadList.Count; q++)
            {
                List<Craft> m = squadList[q].m;
                for (int i = m.Count - 1; i >= 0; i--) if (!m[i].s.alive) m.RemoveAt(i);
                for (int i = 0; i < m.Count; i++) m[i].rank = i;
            }
        }

        void AddCap(Ship s)
        {
            if (capN == capS.Length)
            {
                int n = capN * 2;
                System.Array.Resize(ref capS, n); System.Array.Resize(ref capAlive, n); System.Array.Resize(ref capBound, n);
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
            capS[capN] = s; capAlive[capN] = s.alive && s.spawn01 >= 0.5f; capBound[capN] = bound;
            capStart[capN] = hullN; capCount[capN] = count;
            capN++; hullN += count;
        }

        Craft CraftOf(Ship s)
        {
            Craft c;
            return s != null && map.TryGetValue(s, out c) ? c : null;
        }

        void ThreatPass()
        {
            playerAttackers = 0;
            for (int i = 0; i < crafts.Count; i++)
            {
                Craft c = crafts[i];
                if (!c.s.alive || c.launching || c.jumping || c.s.isPlayer) continue;
                Craft v = c.tgtCraft;
                if (v != null && (!v.s.alive || c.tgt != v.s)) { c.tgtCraft = null; v = null; }
                if (v == null) continue;
                v.attackers++;
                if (v.s.isPlayer) playerAttackers++;
                ScoreChaser(c.s, c.fwd, v);
            }
            // the player counts as a chaser of whatever they are locking
            Craft p = playerCraft;
            if (p != null && p.s.alive && !p.launching && p.s.isPlayer)
            {
                Ship lt = status.lockTarget;
                if (lt != null && !lt.capital) { Craft v = CraftOf(lt); if (v != null) ScoreChaser(p.s, p.fwd, v); }
            }
            List<Missile> ms = G.W.missiles;
            for (int i = 0; i < ms.Count; i++)
            {
                Missile m = ms[i];
                if (m == null || !m.alive || m.kind != MissileKind.Missile || m.target == null || m.target.capital) continue;
                Craft v = CraftOf(m.target);
                if (v == null) continue;
                float d = Vector3.Distance(m.pos, v.s.pos);
                if (d < v.incomingDist) { v.incoming = m; v.incomingDist = d; }
            }
        }

        static void ScoreChaser(Ship att, Vector3 attFwd, Craft v)
        {
            Vector3 rel = att.pos - v.s.pos;
            float d = rel.magnitude;
            if (d > 900f || d < 1f) return;
            Vector3 rn = rel / d;
            float aim = -Vector3.Dot(attFwd, rn);
            if (aim < 0.85f) return;
            float behind = -Vector3.Dot(v.fwd, rn);       // 1 = right on the victim's tail
            float sc = (1f - d / 900f) * (0.5f + aim) * (behind > 0f ? 1f + behind : 0.4f);
            if (sc > v.chaserScore) { v.chaserScore = sc; v.chaser = att; }
        }

        // ───────────────────────────── flight model ─────────────────────────────
        void Fly(Craft c, Vector3 desired, float thr, bool boost, float dt)
        {
            Ship s = c.s;
            thr = Mathf.Clamp01(thr);
            float minS = c.maxSpeed * MinFrac;
            float target = (boost ? c.boostSpeed : Mathf.Lerp(minS, c.maxSpeed, thr)) * c.speedMul;
            float acc = c.st.accel * c.mods.craftSpeed * (boost ? 1.6f : 1f) * c.speedMul;
            if (target < c.speed) acc *= 1.3f;
            c.speed = Mathf.MoveTowards(c.speed, target, acc * dt);
            float sf = Mathf.Clamp01((c.speed - minS) / Mathf.Max(1f, c.maxSpeed - minS));
            float maxDeg = c.turnDeg * c.turnMul * Mathf.Lerp(1.25f, 1f, sf) * (boost ? (s.isPlayer ? 0.78f : 0.65f) : 1f);

            Vector3 oldF = c.fwd;
            Vector3 right = Vector3.Cross(c.up, oldF);
            float dm = desired.sqrMagnitude;
            if (dm > 1e-8f && !float.IsNaN(dm))
            {
                desired /= Mathf.Sqrt(dm);
                float ang = Vector3.Angle(oldF, desired);
                if (ang > 1e-3f)
                {
                    float step = Mathf.Min(maxDeg, ang * 4f + 3f) * dt;
                    c.fwd = M.TurnToward(oldF, desired, Mathf.Min(step, ang));
                    if (float.IsNaN(c.fwd.x)) c.fwd = oldF;
                }
            }
            // bank into the turn
            float lat = Vector3.Dot(c.fwd - oldF, right) / Mathf.Max(1e-5f, maxDeg * Mathf.Deg2Rad * dt);
            c.bank = M.Damp(c.bank, -Mathf.Clamp(lat, -1f, 1f) * BankMaxDeg, 6f, dt);
            // keep up ⟂ fwd; level slowly toward world up unless the pilot rolled by hand
            Vector3 u = c.up - c.fwd * Vector3.Dot(c.up, c.fwd);
            if (c.levelHold > 0f) c.levelHold -= dt;
            else
            {
                Vector3 wu = Vector3.up - c.fwd * c.fwd.y;
                if (wu.sqrMagnitude > 0.04f && u.sqrMagnitude > 1e-6f)
                    u = Vector3.Lerp(u.normalized, wu.normalized, 1f - Mathf.Exp(-0.7f * dt));
            }
            c.up = OrthoUp(u, c.fwd);

            float roll = 0f; Vector3 lateral = Vector3.zero;
            if (c.dodgeT > 0f)
            {
                c.dodgeT -= dt;
                float ph = 1f - Mathf.Clamp01(c.dodgeT / DodgeTime);
                roll = -c.dodgeDir * 360f * M.Ease(ph);
                lateral = Vector3.Cross(c.up, c.fwd) * (c.dodgeDir * DodgeSlide * Mathf.Sin(ph * Mathf.PI));
            }
            s.rot = Quaternion.LookRotation(c.fwd, c.up) * Quaternion.AngleAxis(c.bank + roll, Vector3.forward);
            s.rideUp = Quaternion.AngleAxis(c.bank * 0.42f, c.fwd) * c.up;
            s.vel = M.Damp(s.vel, c.fwd * c.speed, c.follow, dt);
            s.pos += (s.vel + lateral) * dt;
            s.throttle01 = boost ? 1f : Mathf.Max(0.15f, thr);
            s.boosting = boost;
        }

        void TickLaunch(Craft c, float dt)
        {
            Ship s = c.s;
            Ship cv = c.launchFrom;
            Vector3 o, f, u, baseVel = Vector3.zero;
            if (cv != null && c.hangar >= 0)
            {
                o = cv.ToWorld(c.hpPos);
                f = Norm(cv.rot * c.hpFwd, cv.Forward);
                u = cv.Up;
                baseVel = cv.vel;
                c.launchOrigin = o; c.launchDir = f; c.launchUp = u;
            }
            else { o = c.launchOrigin; f = c.launchDir; u = c.launchUp; if (cv != null) baseVel = cv.vel; }
            if (s.isPlayer && cv != null && c.hangar >= 0) { if (G.W.landing) TickLanding(c, dt, o, f, u, baseVel); else TickHall(c, dt, o, f, u, baseVel); return; }

            if (c.launchDelay > 0f)
            {
                c.launchDelay -= dt;
                s.pos = o; s.vel = baseVel; s.spawn01 = 0f;
                c.fwd = f; c.up = OrthoUp(u, f);
                s.rot = Quaternion.LookRotation(c.fwd, c.up);
                s.throttle01 = 0.15f; s.boosting = false;
                return;
            }
            if (!c.launched)
            {
                c.launched = true; c.launchT = 0f;
                if (cv != null && cv.hangarGlow != null && c.hangar >= 0 && c.hangar < cv.hangarGlow.Length) cv.hangarGlow[c.hangar] = 1f;
            }
            c.launchT += dt;
            float t = Mathf.Min(c.launchT, LaunchTime);
            float v1 = c.maxSpeed * 0.9f;
            float a = (v1 - LaunchV0) / LaunchTime;
            float v = LaunchV0 + a * t;
            s.pos = o + f * (LaunchV0 * t + 0.5f * a * t * t);
            s.vel = baseVel + f * v;
            c.speed = v;
            c.fwd = f; c.up = OrthoUp(u, f); c.bank = 0f;
            s.rot = Quaternion.LookRotation(c.fwd, c.up); s.rideUp = c.up;
            s.spawn01 = Mathf.Clamp01(c.launchT / LaunchTime);
            s.throttle01 = 1f; s.boosting = false;
            if (c.launchT >= LaunchTime)
            {
                c.launching = false; s.spawn01 = 1f; c.sinceLaunch = 0f;
                c.state = St.Transit; c.goal = s.pos + f * 600f; c.thinkT = Mathf.Min(c.thinkT, 0.1f);
                if (s.isPlayer) c.throttle = 0.75f;
            }
        }

        /// <summary>The player's start: the fighter waits on its cradle while the signals count, then the catapult throws it the length of the hall and out.</summary>
        void TickHall(Craft c, float dt, Vector3 o, Vector3 f, Vector3 u, Vector3 baseVel)
        {
            World w = G.W; Ship s = c.s, cv = c.launchFrom;
            Vector3 up = OrthoUp(u, f);
            if (!w.hallOn) { w.hallOn = true; w.hallHold = 0f; c.fireLetGo = false; }
            bool trigger = G.Input != null && G.Input.State.fire;
            if (!trigger) c.fireLetGo = true;                                  // (still held from the bridge: it has to be let go once)
            w.hallPos = o; w.hallRot = Quaternion.LookRotation(f, up);
            float v1 = c.maxSpeed * HallSpeed, a = v1 * v1 / (2f * HallRun), run = v1 / a, z = -HallRun, v = 0f;
            if (c.launchDelay > 0f) c.launchDelay -= dt;                       // the last machine out is still in the way
            else if (w.hallHold < 1f)
            {
                bool now = trigger && c.fireLetGo && w.hallHold > 0.25f && TestHold <= 0f;
                w.hallHold = cv.alive ? Mathf.Min(1f, w.hallHold + dt / (TestHold > 0f ? TestHold : now ? 0.4f : HallHold)) : 1f;      // (out of a sinking ship at once)
            }
            else
            {
                if (!c.launched)
                {
                    c.launched = true; c.launchT = 0f;
                    if (cv.hangarGlow != null && c.hangar < cv.hangarGlow.Length) cv.hangarGlow[c.hangar] = 1f;
                    SendWings(c, run);
                }
                c.launchT += dt;
                float t = Mathf.Min(c.launchT, run);
                v = a * t;
                z = -HallRun + 0.5f * a * t * t + (c.launchT - t) * v1;
            }
            w.hallZ = z;
            c.speed = v; c.fwd = f; c.up = up; c.bank = 0f;
            s.pos = o + f * z; s.vel = baseVel + f * v;
            s.rot = w.hallRot; s.rideUp = up;
            s.spawn01 = z < 0f ? 0.49f * (1f + z / HallRun) : 0.5f + 0.5f * Mathf.Clamp01(z / HallOut);
            s.throttle01 = c.launched ? 1f : 0.16f + 0.70f * w.hallHold * w.hallHold;   // run up against the holdback
            s.boosting = false;
            if (z < HallOut) return;
            w.hallOn = false;
            c.launching = false; s.spawn01 = 1f; c.sinceLaunch = 0f;
            c.state = St.Transit; c.goal = s.pos + f * 600f; c.thinkT = Mathf.Min(c.thinkT, 0.1f);
            c.throttle = 0.75f;
        }

        // ── coming home ──
        const float LandFrom = 54f, LandTo = -50f, LandTime = 3.0f, LandRest = 0.55f;          // metres from the mouth, seconds

        public bool Land(Ship craft, Ship carrier)
        {
            Craft c;
            if (craft == null || carrier == null || !map.TryGetValue(craft, out c)) return false;
            int[] h = Hangars(carrier);
            if (h == null || h.Length == 0) return false;
            ShipLayout lay = Layouts.Get(carrier.team, carrier.cls);
            int best = 0; float bd = float.MaxValue;
            for (int i = 0; i < h.Length; i++)
            {
                float d = (carrier.ToWorld(lay.points[h[i]].pos) - craft.pos).sqrMagnitude;
                if (d < bd) { bd = d; best = i; }
            }
            c.hangar = best; c.hpPos = lay.points[h[best]].pos; c.hpFwd = Norm(lay.points[h[best]].fwd, Vector3.forward);
            c.launching = true; c.launched = false; c.launchFrom = carrier; c.launchDelay = 0f; c.launchT = 0f;
            c.dodgeT = 0f; c.bank = 0f; craft.boosting = false; craft.spawn01 = 0.49f;            // (nothing can hit it from here on)
            if (c == playerCraft) Quiet();
            return true;
        }

        /// <summary>In through the mouth at speed, held back harder and harder, down on to the cradle. The trigger cuts it short.</summary>
        void TickLanding(Craft c, float dt, Vector3 o, Vector3 f, Vector3 u, Vector3 baseVel)
        {
            World w = G.W; Ship s = c.s; Vector3 up = OrthoUp(u, f);
            w.hallOn = true; w.hallPos = o; w.hallRot = Quaternion.LookRotation(f, up); w.hallHold = 0f;
            c.launchT += dt;
            float k = Mathf.Clamp01(c.launchT / LandTime), left = 1f - k, z = Mathf.Lerp(LandTo, LandFrom, left * left), v = 2f * (LandFrom - LandTo) * left / LandTime;
            // it floats in a little high, finds the middle, and its nose drops as it settles
            Vector3 at = new Vector3(Mathf.Sin(c.launchT * 2.2f + 0.6f) * 0.75f * left, 1.30f * M.Ease(left * 1.2f), z);
            float sat = c.launchT - (LandTime - 0.12f), sag = sat > 0f ? Mathf.Exp(-sat * 6f) * Mathf.Sin(sat * 17f) : 0f;      // the cradle takes the weight: it gives, comes back, and lies still
            at.y -= 0.15f * sag;
            s.pos = o + w.hallRot * at; s.vel = baseVel - f * v;
            s.rot = w.hallRot * Quaternion.Euler(-5f * Mathf.Sin(k * Mathf.PI) * (0.4f + 0.6f * k) + 1.6f * sag, 180f, Mathf.Sin(c.launchT * 2.7f) * 4.5f * left);
            s.rideUp = up; c.fwd = -f; c.up = up; c.speed = v;
            s.spawn01 = 0.49f; s.throttle01 = Mathf.Lerp(0f, 0.55f, left); s.boosting = false;
            w.hallZ = z; w.land01 = Mathf.Clamp01(c.launchT / (LandTime + LandRest));
            if (c.launchT > 0.6f && G.Input != null && G.Input.State.fire && c.fireLetGo) w.land01 = 1f;
            if (G.Input == null || !G.Input.State.fire) c.fireLetGo = true; else if (c.launchT < 0.1f) c.fireLetGo = false;
        }

        /// <summary>A freshly launched craft ignores its own carrier's hull until it has cleared it once.</summary>
        void UpdateClearance(Craft c, float dt)
        {
            c.sinceLaunch += dt;
            Ship cv = c.launchFrom;
            if (cv == null || c.sinceLaunch > 8f) { c.clearOfCarrier = true; return; }
            int k = CapIndex(cv);
            if (k < 0) { c.clearOfCarrier = true; return; }
            Vector3 p = c.s.pos;
            float pad = c.s.radius + 4f;
            int e = capStart[k] + capCount[k];
            for (int j = capStart[k]; j < e; j++)
            {
                float rr = hullR[j] + pad;
                if ((hullC[j] - p).sqrMagnitude < rr * rr) return;
            }
            c.clearOfCarrier = true;
        }

        int CapIndex(Ship cap)
        {
            for (int k = 0; k < capN; k++) if (capS[k] == cap) return k;
            return -1;
        }

        bool IgnoreCap(Craft c, Ship cap)
        {
            if (!c.clearOfCarrier && cap == c.launchFrom) return true;
            if (c.state == St.Return && c.returnPhase == 1 && cap == c.s.carrier) return true;
            return false;
        }

        /// <summary>Distance from p to the nearest hull sphere surface of a capital (negative inside).</summary>
        float SurfaceDist(Ship cap, Vector3 p)
        {
            int k = CapIndex(cap);
            if (k < 0) return Vector3.Distance(cap.pos, p) - cap.radius;
            float best = float.MaxValue;
            int e = capStart[k] + capCount[k];
            for (int j = capStart[k]; j < e; j++)
            {
                float d = Vector3.Distance(hullC[j], p) - hullR[j];
                if (d < best) best = d;
            }
            return best;
        }

        // ───────────────────────────── the player's fighter ─────────────────────────────
        /// <summary>Pass 1 for the player's fighter: cockpit systems and weapons from the start-of-frame pose.</summary>
        void PlayerDecide(Craft c, float dt)
        {
            Ship s = c.s;
            CraftStatus ps = status;
            InputState inp = G.Input != null ? G.Input.State : default(InputState);
            c.dodgeCd -= dt; c.invulnT -= dt; c.fireCd -= dt; c.missileCd -= dt; c.denyT -= dt; c.warnT -= dt;

            // boost
            bool boost = inp.boost && !c.boostLocked && ps.boost01 > 0f;
            if (boost)
            {
                if (!s.boosting) Sfx(Snd.Boost);
                ps.boost01 -= BoostDrain * dt; c.boostIdle = 0f;
                if (ps.boost01 <= 0f) { ps.boost01 = 0f; c.boostLocked = true; }
            }
            else
            {
                c.boostIdle += dt;
                if (c.boostIdle > BoostRegenDelay) ps.boost01 = Mathf.Min(1f, ps.boost01 + BoostRegen * dt);
                if (c.boostLocked && ps.boost01 >= BoostRelock) c.boostLocked = false;
                if (inp.boost && c.boostLocked) Deny();
            }

            // throttle: W full speed, S air brake (tight, sliding turns), hands off = cruise, or hold station behind the craft ahead
            bool brake = inp.throttle < -0.35f && !boost;
            float want = boost || inp.throttle > 0.35f ? 1f : brake ? 0f : CruiseThrottle;
            bool tail = false;
            if (!boost && !brake && inp.throttle <= 0.35f)
            {
                Ship lt = ps.lockTarget;
                if (lt != null && lt.alive && !lt.capital)
                {
                    Vector3 to = lt.pos - s.pos; float d = to.magnitude;
                    if (d < TailRange && d > 1f && Vector3.Dot(c.fwd, to) > 0.86f * d && Vector3.Dot(c.fwd, lt.Forward) > 0.2f)
                    {
                        tail = true;
                        float v = lt.vel.magnitude + (d - TailGap) * 0.5f, lo = c.maxSpeed * MinFrac;
                        want = Mathf.Clamp01((v - lo) / Mathf.Max(1f, c.maxSpeed - lo));
                    }
                }
            }
            c.tailHold = tail ? 0.35f : c.tailHold - dt;
            ps.tailing = c.tailHold > 0f; ps.braking = brake;
            c.throttle = Mathf.MoveTowards(c.throttle, want, (brake ? 4f : 2.4f) * dt);
            c.turnMul = M.Damp(c.turnMul, brake ? BrakeTurn : 1f, 9f, dt);
            c.follow = M.Damp(c.follow, brake ? BrakeFollow : boost ? 3.6f : VelFollow, 6f, dt);

            // manual roll (A/D)
            if (Mathf.Abs(inp.strafe) > 0.01f)
            {
                c.up = Quaternion.AngleAxis(-inp.strafe * 110f * dt, c.fwd) * c.up;
                c.levelHold = 1.2f;
            }
            // dodge roll (Space)
            if (inp.dodge)
            {
                if (c.dodgeCd <= 0f) StartDodge(c, inp.strafe);
                else Deny();
            }

            Vector3 aim = G.W.aimDir;
            if (!(aim.sqrMagnitude > 1e-6f) || float.IsNaN(aim.x)) aim = c.fwd;
            c.dDesired = aim; c.dThr = c.throttle; c.dBoost = boost;

            // guns + heat
            if (c.overheated)
            {
                c.heat -= HeatCoolOver * dt;
                if (c.heat <= HeatResume) c.overheated = false;
                if (inp.fire) Deny();
            }
            else
            {
                c.heat = Mathf.Max(0f, c.heat - HeatCool * dt);
                if (inp.fire) FirePlayerGuns(c);
            }
            ps.gunHeat01 = Mathf.Clamp01(c.heat);

            // the racks reload themselves, one round at a time
            Reload(ref ps.missiles, ps.missilesMax, ref c.missileRe, MissileReload, dt, out ps.missileReload01);
            Reload(ref ps.torpedoes, ps.torpedoesMax, ref c.torpedoRe, TorpedoReload, dt, out ps.torpedoReload01);

            if (inp.altFire) PlayerMissile(c);
        }

        static void Reload(ref int have, int max, ref float t, float time, float dt, out float k)
        {
            if (have >= max) { t = 0f; k = 1f; return; }
            t += dt;
            if (t >= time) { t = 0f; have++; }
            k = have >= max ? 1f : t / time;
        }

        /// <summary>Pass 2 for the player's fighter, after it moved: lock-on and warnings.</summary>
        void PlayerAfterMove(Craft c, float dt)
        {
            Ship s = c.s;
            CraftStatus ps = status;
            InputState inp = G.Input != null ? G.Input.State : default(InputState);
            UpdateLock(c, dt, inp.targetNext);
            bool warn = c.incoming != null && c.incomingDist < WarnRange;
            ps.missileWarning = warn;
            if (warn && c.warnT <= 0f) { Sfx(Snd.MissileWarning); c.warnT = c.incomingDist < 500f ? 0.4f : 0.75f; }
            s.target = ps.lockTarget;
            ps.chaser = c.chaser;
        }

        /// <summary>Down, or coming in to land: warnings, lock and pursuer are over.</summary>
        void Quiet() { status.missileWarning = false; status.chaser = null; status.lockTarget = null; status.lock01 = 0f; status.lockSub = -1; }

        void StartDodge(Craft c, float strafe)
        {
            c.dodgeT = DodgeTime; c.dodgeCd = DodgeCooldown;
            c.dodgeDir = Mathf.Abs(strafe) > 0.1f ? Mathf.Sign(strafe) : (rng.Chance(0.5f) ? 1f : -1f);
            Sfx(Snd.Dodge);
            // missiles closing in lose their lock
            List<Missile> ms = G.W.missiles;
            for (int i = 0; i < ms.Count; i++)
            {
                Missile m = ms[i];
                if (m != null && m.alive && m.target == c.s && (m.pos - c.s.pos).sqrMagnitude < DodgeBreakRange * DodgeBreakRange) m.target = null;
            }
        }

        void Deny()
        {
            if (playerCraft == null || playerCraft.denyT > 0f) return;
            playerCraft.denyT = 0.45f;
            Sfx(Snd.Denied);
        }

        static void Sfx(string name) { if (G.Audio != null) G.Audio.Sfx(name); }

        void UpdateLock(Craft c, float dt, bool cycle)
        {
            CraftStatus ps = status;
            Ship s = c.s;
            if (ps.lockTarget != null && (!ps.lockTarget.alive || ps.lockTarget.spawn01 < 0.5f)) { ps.lockTarget = null; ps.lock01 = 0f; ps.lockSub = -1; }
            if (c.pinned != null && (!c.pinned.alive || !InCone(c, c.pinned, PinCone, 1.4f))) c.pinned = null;

            if (cycle)
            {
                Ship nx = NextCandidate(c, ps.lockTarget);
                if (nx != null && nx != ps.lockTarget) { c.pinned = nx; ps.lockTarget = nx; ps.lock01 = 0f; c.lockTickT = 0f; }
                else if (nx == null) Deny();
            }

            Ship cand = c.pinned;
            float candAng = 0f;
            if (cand != null) candAng = AngleTo(c, cand);
            else
            {
                float bestScore = float.MaxValue;
                int e = Enemy(s.team);
                List<Craft> ec = teamCraft[e];
                for (int i = 0; i < ec.Count; i++)
                {
                    Ship t = ec[i].s;
                    Vector3 to = t.pos - s.pos; float d = to.magnitude;
                    if (d > LockRangeCraft || d < 1f) continue;
                    float ang = Vector3.Angle(c.fwd, to);
                    if (ang > LockCone) continue;
                    float sc = ang + d * 0.004f;
                    if (sc < bestScore) { bestScore = sc; cand = t; candAng = ang; }
                }
                List<Ship> caps = teamCaps[e];
                for (int i = 0; i < caps.Count; i++)
                {
                    Ship t = caps[i];
                    Vector3 to = t.pos - s.pos; float d = to.magnitude;
                    if (d > LockRangeCapital || d < 1f) continue;
                    float ang = Mathf.Max(0f, Vector3.Angle(c.fwd, to) - Mathf.Atan2(t.radius * 0.5f, d) * Mathf.Rad2Deg);
                    int sub = NearestSub(c, t, out float subAng);
                    if (sub >= 0) ang = Mathf.Min(ang, subAng);
                    if (ang > LockCone) continue;
                    float sc = ang + d * 0.004f + (sub >= 0 && subAng < 4f ? 0f : 3f);
                    if (sc < bestScore) { bestScore = sc; cand = t; candAng = ang; }
                }
            }

            if (cand != null && cand != ps.lockTarget) { ps.lockTarget = cand; ps.lock01 = 0f; c.lockTickT = 0f; }
            if (cand == null)
            {
                c.lockLoseT += dt;
                ps.lock01 = Mathf.Max(0f, ps.lock01 - 2.5f * dt);
                if (c.lockLoseT > 0.5f || ps.lock01 <= 0f) { ps.lockTarget = null; ps.lock01 = 0f; ps.lockSub = -1; }
                return;
            }
            ps.lockSub = cand.capital ? NearestSub(c, cand, out _, ps.lockSub) : -1;
            c.lockLoseT = 0f;
            if (candAng <= LockCone)
            {
                float before = ps.lock01;
                ps.lock01 = Mathf.Min(1f, ps.lock01 + dt / LockTime);
                if (before < 1f && ps.lock01 >= 1f) Sfx(Snd.LockOn);
                else if (ps.lock01 < 1f)
                {
                    c.lockTickT -= dt;
                    if (c.lockTickT <= 0f) { Sfx(Snd.LockTick); c.lockTickT = 0.12f; }
                }
            }
            else ps.lock01 = Mathf.Max(0f, ps.lock01 - dt);
        }

        /// <summary>The live weak point of a capital closest to the nose (-1 = none / too far off). `held` is favoured a little so the pick does not flicker.</summary>
        static int NearestSub(Craft c, Ship t, out float angle, int held = -1)
        {
            angle = 999f;
            if (t.subs == null) return -1;
            int best = -1; float bestS = 60f;
            for (int i = 0; i < t.subs.Length; i++)
            {
                if (!t.subs[i].alive) continue;
                Vector3 to = t.ToWorld(t.subs[i].localPos) - c.s.pos;
                if (to.sqrMagnitude > SubAimRange * SubAimRange * 1.7f) continue;
                float a = Vector3.Angle(c.fwd, to), sc = a - (i == held ? 2.5f : 0f);
                if (sc < bestS) { bestS = sc; best = i; angle = a; }
            }
            return best;
        }

        static float AngleTo(Craft c, Ship t)
        {
            Vector3 to = t.pos - c.s.pos;
            float ang = Vector3.Angle(c.fwd, to);
            if (t.capital) ang = Mathf.Max(0f, ang - Mathf.Atan2(t.radius * 0.5f, Mathf.Max(1f, to.magnitude)) * Mathf.Rad2Deg);
            return ang;
        }

        static bool InCone(Craft c, Ship t, float cone, float rangeMul)
        {
            float range = (t.capital ? LockRangeCapital : LockRangeCraft) * rangeMul;
            return (t.pos - c.s.pos).sqrMagnitude < range * range && AngleTo(c, t) <= cone;
        }

        /// <summary>targetNext: the candidate in a 35° cone with the next larger angle than the current one (wraps).</summary>
        Ship NextCandidate(Craft c, Ship cur)
        {
            float curAng = cur != null ? AngleTo(c, cur) : -1f;
            Ship nextS = null, first = null; float nextA = float.MaxValue, firstA = float.MaxValue;
            int e = Enemy(c.s.team);
            List<Craft> ec = teamCraft[e];
            for (int i = 0; i < ec.Count + teamCaps[e].Count; i++)
            {
                Ship t = i < ec.Count ? ec[i].s : teamCaps[e][i - ec.Count];
                if (t == cur || !InCone(c, t, 35f, 1.4f)) continue;
                float a = AngleTo(c, t);
                if (a < firstA) { firstA = a; first = t; }
                if (a > curAng && a < nextA) { nextA = a; nextS = t; }
            }
            if (nextS != null) return nextS;
            return first ?? cur;
        }

        void FirePlayerGuns(Craft c)
        {
            Ship s = c.s;
            Vector3 dir = c.fwd;
            Ship lt = status.lockTarget;
            if (lt != null && !lt.capital && (lt.pos - s.pos).sqrMagnitude < 1600f * 1600f)
            {
                Vector3 lp = M.Lead(s.pos, s.vel, lt.pos, lt.vel, Tables.LaserSpeed);
                Vector3 ld = lp - s.pos;
                if (ld.sqrMagnitude > 1f)
                {
                    ld.Normalize();
                    float ang = Vector3.Angle(c.fwd, ld);
                    if (ang < AssistDeg) dir = M.TurnToward(c.fwd, ld, ang * (1f - ang / AssistDeg));
                }
            }
            int shots = FireGuns(c, dir);
            if (shots > 0)
            {
                c.heat += HeatPerShot * shots;
                if (c.heat >= 1f) { c.heat = 1f; c.overheated = true; }
            }
        }

        void PlayerMissile(Craft c)
        {
            CraftStatus ps = status;
            if (c.missileCd > 0f) return;
            Ship s = c.s; Ship lt = ps.lockTarget;
            if (lt != null && lt.alive)
            {
                if (lt.capital && ps.torpedoes > 0 && ps.lock01 >= 0.35f)
                {
                    int n0 = G.W.missiles.Count;
                    if (G.Shots != null) G.Shots.FireMissile(s, MissileKind.Torpedo, s.ToWorld(new Vector3(0f, -2.5f, 1f)), c.fwd, lt, Tables.TorpedoDamage * c.mods.craftDamage);
                    if (G.W.missiles.Count > n0)
                    {
                        Missile tp = G.W.missiles[G.W.missiles.Count - 1];
                        tp.sub = ps.lockSub; tp.speed = HeroTorpedoSpeed; tp.turnDeg = HeroTorpedoTurn;
                    }
                    ps.torpedoes--; c.missileCd = TorpedoGap; torpedoesReleased++;
                    return;
                }
                if (ps.lock01 >= 1f && ps.missiles > 0)
                {
                    c.missileSide ^= 1;
                    Vector3 lp = new Vector3(c.missileSide == 0 ? -1.6f : 1.6f, -1.2f, 2f);
                    if (G.Shots != null) G.Shots.FireMissile(s, MissileKind.Missile, s.ToWorld(lp), c.fwd, lt, Tables.MissileDamage * c.mods.craftDamage);
                    ps.missiles--; c.missileCd = MissileGap;
                    return;
                }
            }
            Deny();
        }

        /// <summary>Fires as many shots as the fire-rate accumulator allows this frame. Returns the count.</summary>
        int FireGuns(Craft c, Vector3 dir)
        {
            Ship s = c.s;
            float interval = 1f / Mathf.Max(0.1f, c.gunRate * c.mods.craftFireRate);
            int n = 0;
            while (c.fireCd <= 0f && n < 3)
            {
                c.gunSide ^= 1;
                Vector3 lp = new Vector3(c.gunSide == 0 ? -c.gunX : c.gunX, -0.3f, c.st.length * 0.5f);
                if (G.Shots != null) G.Shots.Fire(s, ShotKind.Laser, s.ToWorld(lp), dir, Tables.LaserSpeed, c.gunDamage * c.mods.craftDamage * c.gunMul, Tables.LaserLife);
                c.fireCd += interval;
                n++;
            }
            return n;
        }

        /// <summary>The player's fighter against the real plating of nearby capitals, so it can skim decks and thread between towers.
        /// Returns false when no geometry is available (hull spheres are used instead).</summary>
        bool CollidePlayer(Craft c)
        {
            if (G.HullRay == null) return false;
            Ship s = c.s;
            float near = 999f;
            for (int k = 0; k < capN; k++)
            {
                if (!capAlive[k]) continue;
                Ship cap = capS[k];
                float reach = capBound[k] + 120f;
                if ((cap.pos - s.pos).sqrMagnitude > reach * reach) continue;
                if (IgnoreCap(c, cap)) continue;
                Vector3 n;
                Vector3 mv = s.pos - c.prevPos; float ml = mv.magnitude;
                Vector3 dir = ml > 1e-3f ? mv / ml : c.fwd;
                float t = G.HullRay(cap, c.prevPos - dir * 3f, dir, ml + 3f + 7f, out n);
                if (t < -1.5f) return false;
                Vector3 hitN = Vector3.zero, push = Vector3.zero;
                if (t >= 0f) { hitN = n; push = -dir * (ml + 10f - t); }
                // wing tips, belly, canopy: how close is the plating on every side?
                Vector3 up = c.up, right = Vector3.Cross(up, c.fwd);
                for (int a = 0; a < 6; a++)
                {
                    Vector3 d = a == 0 ? -up : a == 1 ? up : a == 2 ? right : a == 3 ? -right : a == 4 ? (right - up).normalized : (-right - up).normalized;
                    float body = a < 2 ? 2.4f : a < 4 ? 6f : 4f;
                    float r = G.HullRay(cap, s.pos, d, 60f, out n);
                    if (r < 0f) continue;
                    if (r - body < near) near = Mathf.Max(0f, r - body);
                    if (r < body && push == Vector3.zero) { hitN = n; push = -d * (body - r); }
                }
                // deep inside (a glancing entry between two triangles): the hull spheres push it out
                if (push == Vector3.zero)
                {
                    int e = capStart[k] + capCount[k];
                    for (int j = capStart[k]; j < e; j++)
                    {
                        Vector3 rel = s.pos - hullC[j]; float rr = hullR[j] * 0.5f;
                        if (rel.sqrMagnitude >= rr * rr) continue;
                        hitN = Norm(rel, c.up); push = hitN * (hullR[j] - rel.magnitude);
                        break;
                    }
                }
                if (push == Vector3.zero) continue;
                s.pos += push + hitN * 0.4f;
                Bump(c, hitN, s.pos - hitN * 3f);
                near = 0f;
                break;
            }
            G.W.hullNear = near;
            return true;
        }

        /// <summary>The player's craft glances off something solid.</summary>
        void Bump(Craft c, Vector3 n, Vector3 at)
        {
            Ship s = c.s;
            playerBumps++;
            float vn = Vector3.Dot(s.vel, n);
            if (vn < 0f) s.vel -= n * (vn * 1.6f);
            float fn = Vector3.Dot(c.fwd, n);
            if (fn < 0f) { c.fwd = Norm(c.fwd - n * (fn * 1.6f), n); c.up = OrthoUp(c.up, c.fwd); }
            c.speed *= 0.6f;
            if (c.invulnT > 0f) return;
            c.invulnT = CrashInvuln;
            // a scrape costs a little, flying straight into the armour a lot
            float hard = Mathf.Clamp01(-vn / 110f);
            if (G.Battle != null) G.Battle.Damage(s, (s.maxHull + s.maxShield) * Mathf.Lerp(0.08f, 0.38f, hard), at, false, null);
            if (G.Fx != null) G.Fx.Shake(Mathf.Lerp(0.3f, 0.8f, hard));
        }

        /// <summary>Hull contact: AI craft crash; the player's craft bounces off (forgiving).</summary>
        void CollideCraft(Craft c)
        {
            Ship s = c.s;
            if (s.isPlayer && CollidePlayer(c)) return;
            if (c.wingIn) return;                             // (he pulls in behind the player before it gets that tight)
            Vector3 p = s.pos;
            for (int k = 0; k < capN; k++)
            {
                if (!capAlive[k]) continue;
                Ship cap = capS[k];
                if (IgnoreCap(c, cap)) continue;
                float reach = capBound[k] + s.radius;
                if ((cap.pos - p).sqrMagnitude > reach * reach) continue;
                int e = capStart[k] + capCount[k];
                for (int j = capStart[k]; j < e; j++)
                {
                    float rr = hullR[j] + s.radius * 0.6f;
                    Vector3 rel = p - hullC[j];
                    if (rel.sqrMagnitude >= rr * rr) continue;
                    if (!s.isPlayer)
                    {
                        crashes++;
                        if (G.Battle != null) G.Battle.Damage(s, 99999f, p, false, null);
                        return;
                    }
                    Vector3 n = Norm(rel, c.up);
                    s.pos = hullC[j] + n * (rr + 0.5f);
                    Bump(c, n, hullC[j] + n * hullR[j]);
                    return;
                }
            }
        }

        // ───────────────────────────── AI ─────────────────────────────
        /// <summary>Pass 1 for an AI craft: think, pick a manoeuvre, fire; the flight inputs are applied in pass 2.</summary>
        void AiDecide(Craft c, float dt)
        {
            Ship s = c.s;
            c.stateT -= dt; c.fireCd -= dt; c.missileCd -= dt; c.breakCd -= dt; c.burstT -= dt; c.pauseT -= dt; c.avoidT -= dt;
            c.aimErrT -= dt;
            if (c.aimErrT <= 0f) { c.aimErr = rng.OnSphere(); c.aimErrT = rng.Range(0.3f, 0.7f); }
            c.thinkT -= dt;
            if (c.thinkT <= 0f) { Think(c); c.thinkT = rng.Range(0.3f, 0.5f); }

            // incoming missile: break hard across its path, sometimes shake it off
            Missile inc = c.incoming;
            if (inc != null)
            {
                if (c.incomingDist < 700f && c.state != St.Break && c.state != St.Return)
                {
                    Vector3 md = Norm(inc.vel, c.fwd);
                    EnterBreak(c, Perp(md, rng.OnSphere()), true);
                }
                if (c.incomingDist < 260f && !c.chaffTried)
                {
                    c.chaffTried = true;
                    if (rng.Chance(0.3f * c.skill)) inc.target = null;
                }
            }
            else c.chaffTried = false;

            if (c.salvoLeft > 0)
            {
                c.salvoT -= dt;
                if (c.salvoT <= 0f)
                {
                    c.salvoLeft = 0;
                    if (c.tgt != null && c.tgt.alive && c.tgt.capital && c.torpedoes > 0) ReleaseTorpedo(c, c.tgt);
                }
            }

            Vector3 desired = c.fwd; float thr = 0.8f; bool boost = false;
            if (c.wing > 0) WingGuns(c);
            if (c.pass != 0 && SteerPass(c, dt, ref desired, ref thr, ref boost)) { }
            else switch (c.state)
            {
                case St.Transit:
                {
                    Vector3 to = c.goal - s.pos;
                    desired = Norm(to, c.fwd);
                    thr = (c.sq != null && c.rank == 0 && c.sq.m.Count > 1) ? 0.7f : 1f;
                    boost = to.sqrMagnitude > 2500f * 2500f && c.boostE > 0.5f;
                    if (to.sqrMagnitude < 150f * 150f) c.thinkT = Mathf.Min(c.thinkT, 0.05f);
                    break;
                }
                case St.Form: SteerForm(c, ref desired, ref thr, ref boost); break;
                case St.Patrol: SteerPatrol(c, ref desired, ref thr); break;
                case St.Attack: SteerAttack(c, dt, ref desired, ref thr, ref boost); break;
                case St.Extend:
                {
                    desired = c.extendDir; thr = 1f; boost = c.boostE > 0.4f;
                    bool far = c.resume == St.Attack && c.tgt != null && (c.tgt.pos - s.pos).sqrMagnitude > c.extendDist * c.extendDist;
                    if (c.stateT <= 0f || far) { c.state = c.resume; c.thinkT = Mathf.Min(c.thinkT, 0.05f); }
                    break;
                }
                case St.Break:
                {
                    c.jinkT -= dt;
                    if (c.jinkT <= 0f) { c.jinkDir = Norm(Perp(c.fwd, rng.OnSphere()) + c.jinkDir * 0.5f, c.jinkDir); c.jinkT = rng.Range(0.35f, 0.6f); }
                    desired = c.jinkDir; thr = 1f; boost = c.boostE > 0.2f;
                    if (c.stateT <= 0f) ResumeAfterManeuver(c);
                    break;
                }
                case St.Run: SteerRun(c, dt, ref desired, ref thr, ref boost); break;
                case St.RunBreak:
                {
                    desired = c.extendDir; thr = 1f; boost = c.boostE > 0.3f;
                    if (c.stateT <= 0f)
                    {
                        Vector3 away = c.tgt != null ? Norm(s.pos - c.tgt.pos, c.fwd) : c.fwd;
                        EnterExtend(c, rng.Range(3.5f, 5.5f), Norm(away + c.fwd * 0.5f, c.fwd), St.Run);
                    }
                    break;
                }
                case St.Return: SteerReturn(c, ref desired, ref thr, ref boost); break;
            }
            if (!s.alive) return;   // docked this frame

            desired = Arena(c, desired);
            desired = KeepClear(c, desired);
            desired = AvoidHulls(c, desired, ref thr, ref boost);
            if (boost && c.boostE > 0.05f) c.boostE -= 0.3f * dt;
            else { boost = false; c.boostE = Mathf.Min(1f, c.boostE + 0.12f * dt); }
            c.dDesired = desired; c.dThr = thr; c.dBoost = boost;
        }

        void ResumeAfterManeuver(Craft c)
        {
            if (c.tgtMissile != null && c.tgtMissile.alive) c.state = St.Attack;
            else if (c.tgt != null && c.tgt.alive) c.state = c.tgt.capital ? St.Run : St.Attack;
            else { c.state = St.Transit; c.goal = c.s.pos + c.fwd * 400f; }
            c.thinkT = Mathf.Min(c.thinkT, 0.05f);
        }

        void EnterBreak(Craft c, Vector3 dir, bool missile)
        {
            c.jinkDir = Norm(dir, Perp(c.fwd, c.up));
            c.state = St.Break;
            c.stateT = missile ? rng.Range(1.0f, 1.6f) : rng.Range(1.0f, 2.0f);
            c.jinkT = rng.Range(0.35f, 0.6f);
            c.breakCd = c.stateT + rng.Range(1.5f, 3.5f);
            if (missile && c.dodgeT <= 0f && rng.Chance(0.5f)) { c.dodgeT = DodgeTime; c.dodgeDir = rng.Chance(0.5f) ? 1f : -1f; }
        }

        void EnterExtend(Craft c, float dur, Vector3 dir, St resume)
        {
            c.extendDir = Norm(dir, c.fwd);
            c.state = St.Extend; c.stateT = dur; c.resume = resume;
            c.extendDist = rng.Range(600f, 1000f);
        }

        void Think(Craft c)
        {
            Ship s = c.s;
            if (c.tgt != null && (!c.tgt.alive || c.tgt.spawn01 < 0.5f)) SetTarget(c, null);
            if (c.tgtMissile != null && !c.tgtMissile.alive) c.tgtMissile = null;
            if (c.formOn != null && !c.formOn.s.alive) c.formOn = null;
            if (c.state == St.Return)
            {
                if (s.carrier == null || !s.carrier.alive) { c.state = St.Transit; c.goal = s.pos + c.fwd * 400f; }
                else return;
            }
            if (c.wing > 0 && ThinkWing(c)) return;
            int e = Enemy(s.team);
            bool anyCraft = teamCraft[e].Count > 0, anyCap = teamCaps[e].Count > 0;
            if (c.air && !anyCraft) { SetTarget(c, null); c.tgtMissile = null; AirRoam(c, Busy(c)); return; }
            if (!anyCraft && !anyCap)
            {
                SetTarget(c, null); c.tgtMissile = null;
                if (s.carrier != null && s.carrier.alive) { c.state = St.Return; c.returnPhase = 0; return; }
                Ship a = Anchor(c);
                if (a != null) { c.patrolAnchor = a; c.state = St.Patrol; }
                else { c.state = St.Transit; c.goal = s.pos + c.fwd * 400f; }
                return;
            }

            // someone on my tail: break, or turn the tables
            if (c.chaser != null && c.breakCd <= 0f && c.state != St.Break && c.state != St.RunBreak)
            {
                bool bomber = s.cls == ShipClass.Bomber;
                float p = (bomber ? 0.2f : 0.5f) * c.skill * Mathf.Min(1.5f, c.chaserScore);
                if (rng.Chance(p)) { EnterBreak(c, Perp(c.fwd, rng.OnSphere()), false); return; }
                if (!bomber && c.tgtMissile == null && CanTarget(c, c.chaser) && rng.Chance(0.35f)) { SetTarget(c, c.chaser); c.state = St.Attack; c.breakCd = 2f; return; }
                c.breakCd = 0.8f;
            }

            switch (s.cls)
            {
                case ShipClass.Bomber: ThinkBomber(c); break;
                case ShipClass.Interceptor: if (c.air) ThinkFighter(c); else ThinkInterceptor(c); break;
                default: ThinkFighter(c); break;
            }
        }

        static bool Busy(Craft c) { return c.state == St.Extend || c.state == St.Break || c.state == St.RunBreak; }

        void ThinkFighter(Craft c)
        {
            Ship s = c.s;
            Squad sq = c.sq;
            Craft lead = sq != null ? sq.Leader : null;
            bool amLeader = lead == null || lead == c;
            bool busy = Busy(c);
            Ship pick = null;
            // keep the fight where the player is
            if (c.air && G.W.airZoneOn && c.chaser == null && (s.pos - G.W.airZone).sqrMagnitude > 2100f * 2100f) { SetTarget(c, null); AirRoam(c, busy); return; }
            // wingman: cover the element leader
            if (sq != null && sq.engaged && (c.rank & 1) == 1 && c.rank - 1 < sq.m.Count)
            {
                Craft el = sq.m[c.rank - 1];
                if (el.chaser != null && el.chaser.alive && el.chaser.team != s.team && CanTarget(c, el.chaser)) pick = el.chaser;
                else if (el.tgtCraft != null && el.tgt != null && el.tgt.alive && c.tgt != el.tgt && CanTarget(c, el.tgt) && rng.Chance(0.5f)) pick = el.tgt;
            }
            if (pick == null) pick = BestCraftTarget(c, s.pos, 3200f, 2.4f, 1.3f, 1.2f);
            if (pick != null)
            {
                if (sq != null && !sq.engaged)
                {
                    if (amLeader)
                    {
                        if ((pick.pos - s.pos).sqrMagnitude < 2300f * 2300f) sq.engaged = true;
                        else { SetTarget(c, null); c.goal = pick.pos; if (!busy) c.state = St.Transit; return; }
                    }
                    else { FormOnLeader(c, lead, busy); return; }
                }
                if (sq != null) sq.calm = 0f;
                SetTarget(c, pick);
                c.tgtMissile = null;
                if (!busy) c.state = St.Attack;
                return;
            }
            if (sq != null && sq.engaged) { sq.calm += 0.4f; if (sq.calm > 5f) sq.engaged = false; }
            if (!amLeader && sq != null && !sq.engaged) { FormOnLeader(c, lead, busy); return; }
            if (c.air) { SetTarget(c, null); AirRoam(c, busy); return; }
            if (teamCraft[Enemy(s.team)].Count > 0)
            {
                SetTarget(c, null);
                Craft esc = NearestFriendlyBomberLeader(c);
                if (esc != null && s.cls == ShipClass.Fighter)
                {
                    c.formOn = esc;
                    c.formOffset = new Vector3((c.orbitSign) * 90f, 130f, -90f);
                    if (!busy) c.state = St.Form;
                    return;
                }
                Ship ne = NearestEnemyCraft(c);
                c.goal = ne != null ? ne.pos : s.pos + c.fwd * 400f;
                if (!busy) c.state = St.Transit;
                return;
            }
            StartStrafe(c, busy);
        }

        /// <summary>A craft of the standing air battle with nobody to shoot at: sweep back and forth through the fight.</summary>
        void AirRoam(Craft c, bool busy)
        {
            Vector3 centre;
            if (G.W.airZoneOn) centre = G.W.airZone;
            else { Ship a = Anchor(c); centre = a != null ? a.pos + (Vector3.zero - a.pos) * 0.35f : Vector3.zero; }
            if ((centre + c.roam - c.s.pos).sqrMagnitude < 260f * 260f) c.roam = rng.OnSphere() * rng.Range(350f, 950f);
            c.goal = centre + c.roam;
            if (!busy) c.state = St.Transit;
        }

        void FormOnLeader(Craft c, Craft lead, bool busy)
        {
            c.formOn = lead;
            c.formOffset = SlotOffset(c.rank, c.s.cls == ShipClass.Bomber ? 1.4f : 1f);
            if (!busy) c.state = St.Form;
        }

        void ThinkInterceptor(Craft c)
        {
            Ship s = c.s;
            Squad sq = c.sq;
            Craft lead = sq != null ? sq.Leader : null;
            bool amLeader = lead == null || lead == c;
            bool busy = Busy(c);
            Ship anchor = Anchor(c);
            Vector3 ap = anchor != null ? anchor.pos : s.pos;
            float leash = 1500f + (anchor != null ? anchor.radius : 0f);

            Missile mt = c.tgtMissile;
            if (mt == null || !mt.alive || (mt.pos - ap).sqrMagnitude > (leash + 1200f) * (leash + 1200f)) mt = PickTorpedo(c, ap, leash + 800f);
            if (mt != null)
            {
                if (sq != null) { sq.engaged = true; sq.calm = 0f; }
                c.tgtMissile = mt; SetTarget(c, null);
                if (!busy) c.state = St.Attack;
                return;
            }
            c.tgtMissile = null;
            Ship pick = BestCraftTarget(c, ap, leash + 900f, 3.5f, 1.2f, 1.0f);
            if (pick == null && anchor == null) pick = BestCraftTarget(c, s.pos, 3500f, 2f, 1.3f, 1.2f);
            if (pick != null)
            {
                if (sq != null) { sq.engaged = true; sq.calm = 0f; }
                SetTarget(c, pick);
                if (!busy) c.state = St.Attack;
                return;
            }
            SetTarget(c, null);
            if (anchor == null)
            {
                if (teamCraft[Enemy(s.team)].Count > 0)
                {
                    Ship ne = NearestEnemyCraft(c);
                    c.goal = ne != null ? ne.pos : s.pos + c.fwd * 400f;
                    if (!busy) c.state = St.Transit;
                }
                else StartStrafe(c, busy);
                return;
            }
            if (sq != null && sq.engaged) { sq.calm += 0.4f; if (sq.calm > 3f) sq.engaged = false; }
            if (sq != null && !amLeader && !sq.engaged) { FormOnLeader(c, lead, busy); return; }
            c.patrolAnchor = anchor;
            if (!busy) c.state = St.Patrol;
        }

        void ThinkBomber(Craft c)
        {
            Ship s = c.s;
            bool busy = Busy(c);
            int e = Enemy(s.team);
            if (c.torpedoes <= 0)
            {
                if (s.carrier != null && s.carrier.alive)
                {
                    if (c.state != St.RunBreak && c.state != St.Extend) { SetTarget(c, null); c.state = St.Return; c.returnPhase = 0; }
                    return;
                }
                if (teamCaps[e].Count > 0) { StartStrafe(c, busy); return; }
                Ship p = BestCraftTarget(c, s.pos, 3000f, 1.5f, 1f, 1f);
                if (p != null) { SetTarget(c, p); if (!busy) c.state = St.Attack; }
                return;
            }
            Ship cap = PickCapital(c);
            if (cap == null)
            {
                Ship p = BestCraftTarget(c, s.pos, 3000f, 1.5f, 1f, 1f);
                if (p != null) { SetTarget(c, p); if (!busy) c.state = St.Attack; }
                return;
            }
            if (cap != c.tgt)
            {
                SetTarget(c, cap);
                c.runOffset = Perp(Norm(s.pos - cap.pos, c.fwd), rng.OnSphere());
                c.releaseDist = rng.Range(750f, 1050f);
            }
            if (busy) return;
            Squad sq = c.sq;
            Craft lead = sq != null ? sq.Leader : null;
            if (sq != null && !sq.engaged && lead != null)
            {
                if (SurfaceDist(cap, lead.s.pos) < 2700f) sq.engaged = true;
                else if (lead != c) { FormOnLeader(c, lead, false); return; }
            }
            c.state = St.Run;
        }

        void StartStrafe(Craft c, bool busy)
        {
            Ship cap = PickCapital(c);
            if (cap == null) { SetTarget(c, null); c.goal = c.s.pos + c.fwd * 400f; if (!busy) c.state = St.Transit; return; }
            if (cap != c.tgt) { SetTarget(c, cap); c.turret = PickTurret(cap); }
            else if (!TurretAlive(cap, c.turret)) c.turret = PickTurret(cap);
            if (!busy) c.state = St.Run;
        }

        void SetTarget(Craft c, Ship t)
        {
            if (c.tgt == t) return;
            c.tgt = t;
            c.tgtCraft = t != null && !t.capital ? CraftOf(t) : null;
            c.engageT = 0f; c.lockT = 0f;
            if (t != null && t.isPlayer && !t.capital) playerAttackers++;
        }

        int PlayerAttackCap() { return 2 + Mission / 2; }
        /// <summary>The player may only be engaged by PlayerAttackCap() AI craft at once.</summary>
        bool CanTarget(Craft c, Ship t) { return t == null || !t.isPlayer || c.tgt == t || playerAttackers < PlayerAttackCap(); }

        Ship BestCraftTarget(Craft c, Vector3 from, float range, float wBomber, float wFighter, float wInterceptor)
        {
            List<Craft> list = teamCraft[Enemy(c.s.team)];
            Ship best = null; float bestS = 0f;
            int cap = PlayerAttackCap();
            float r2 = range * range;
            for (int i = 0; i < list.Count; i++)
            {
                Craft e = list[i]; Ship es = e.s;
                if (es == c.avoidTgt && c.avoidT > 0f) continue;
                Vector3 to = es.pos - from;
                float d2 = to.sqrMagnitude;
                if (d2 > r2) continue;
                float w = es.cls == ShipClass.Bomber ? wBomber : es.cls == ShipClass.Fighter ? wFighter : wInterceptor;
                if (es.isPlayer)
                {
                    if (c.tgt != es && playerAttackers >= cap) continue;
                    w *= 1.4f;
                }
                Vector3 toE = es.pos - c.s.pos; float dm = toE.magnitude;
                float facing = dm > 1f ? Vector3.Dot(c.fwd, toE / dm) : 1f;
                w *= 0.65f + 0.35f * facing;
                w /= 1f + 0.8f * Mathf.Max(0, e.attackers - (c.tgt == es ? 1 : 0));
                Ship et = es.target;
                if (et != null)
                {
                    if (et == c.s) w *= 1.6f;
                    else if (et.team == c.s.team && (et.capital || et.cls == ShipClass.Bomber)) w *= 1.4f;
                }
                if (c.tgt == es) w *= 1.5f;
                if (c.air && G.W.airZoneOn) w /= 1f + (es.pos - G.W.airZone).magnitude / 1600f;
                float sc = w / (1f + Mathf.Sqrt(d2) / 700f);
                if (sc > bestS) { bestS = sc; best = es; }
            }
            return best;
        }

        Missile PickTorpedo(Craft c, Vector3 ap, float range)
        {
            List<Missile> ms = G.W.missiles;
            List<Craft> mine = teamCraft[(int)c.s.team];
            Missile best = null; float bestD = float.MaxValue;
            for (int i = 0; i < ms.Count; i++)
            {
                Missile m = ms[i];
                if (m == null || !m.alive || m.kind != MissileKind.Torpedo || m.team == c.s.team) continue;
                if ((m.pos - ap).sqrMagnitude > range * range) continue;
                int assigned = 0;
                for (int j = 0; j < mine.Count; j++) if (mine[j] != c && mine[j].tgtMissile == m) assigned++;
                if (assigned >= 2) continue;
                float d = (m.pos - c.s.pos).sqrMagnitude;
                if (d < bestD) { bestD = d; best = m; }
            }
            return best;
        }

        Ship NearestEnemyCraft(Craft c)
        {
            List<Craft> list = teamCraft[Enemy(c.s.team)];
            Ship best = null; float bd = float.MaxValue;
            for (int i = 0; i < list.Count; i++)
            {
                float d = (list[i].s.pos - c.s.pos).sqrMagnitude;
                if (d < bd) { bd = d; best = list[i].s; }
            }
            return best;
        }

        Craft NearestFriendlyBomberLeader(Craft c)
        {
            List<Craft> list = teamCraft[(int)c.s.team];
            Craft best = null; float bd = float.MaxValue;
            for (int i = 0; i < list.Count; i++)
            {
                Craft b = list[i];
                if (b.s.cls != ShipClass.Bomber || b.s.isPlayer || (b.sq != null && b.rank != 0) || b.torpedoes <= 0) continue;
                float d = (b.s.pos - c.s.pos).sqrMagnitude;
                if (d < bd) { bd = d; best = b; }
            }
            return best;
        }

        Ship Anchor(Craft c)
        {
            Ship s = c.s;
            if (s.carrier != null && s.carrier.alive) return s.carrier;
            Ship flag = s.team == Team.Blue ? G.W.flagship : G.W.enemyFlagship;
            if (flag != null && flag.alive) return flag;
            List<Ship> own = teamCaps[(int)s.team];
            Ship best = null; float bd = float.MaxValue;
            for (int i = 0; i < own.Count; i++)
            {
                float d = (own[i].pos - s.pos).sqrMagnitude;
                if (d < bd) { bd = d; best = own[i]; }
            }
            return best;
        }

        Ship PickCapital(Craft c)
        {
            Ship s = c.s;
            Ship f = G.Battle != null ? G.Battle.Focus(s.team) : null;
            if (f != null && f.alive && f.capital && f.team != s.team && f.spawn01 >= 0.5f) return f;
            List<Ship> caps = teamCaps[Enemy(s.team)];
            Ship best = null; float bs = 0f;
            for (int i = 0; i < caps.Count; i++)
            {
                Ship cap = caps[i];
                float d = Vector3.Distance(cap.pos, s.pos);
                float sc = Mathf.Sqrt(Tables.Stats(cap.cls).score) / (1f + d / 1200f);
                if (cap == c.tgt) sc *= 1.3f;
                if (sc > bs) { bs = sc; best = cap; }
            }
            return best;
        }

        int PickTurret(Ship cap)
        {
            Turret[] ts = cap.turrets;
            if (ts == null || ts.Length == 0) return -1;
            int alive = 0;
            for (int i = 0; i < ts.Length; i++) if (ts[i] != null && ts[i].alive) alive++;
            if (alive == 0) return -1;
            int pick = rng.Range(0, alive);
            for (int i = 0; i < ts.Length; i++)
                if (ts[i] != null && ts[i].alive) { if (pick == 0) return i; pick--; }
            return -1;
        }

        static bool TurretAlive(Ship cap, int i) { return cap.turrets != null && i >= 0 && i < cap.turrets.Length && cap.turrets[i] != null && cap.turrets[i].alive; }

        // ───────── steering per state ─────────
        void SteerForm(Craft c, ref Vector3 desired, ref float thr, ref bool boost)
        {
            Craft L = c.formOn;
            if (L == null || !L.s.alive || L == c) { c.state = St.Transit; c.goal = c.s.pos + c.fwd * 400f; c.thinkT = Mathf.Min(c.thinkT, 0.05f); return; }
            Ship s = c.s;
            Vector3 slot = L.s.pos + Quaternion.LookRotation(L.fwd, L.up) * c.formOffset;
            Vector3 to = slot + L.s.vel * 0.5f - s.pos;
            float d = to.magnitude;
            float k = Mathf.Clamp01(d / 150f);
            desired = Norm(Norm(to, L.fwd) * k + L.fwd * (1f - k), L.fwd);
            float along = Vector3.Dot(slot - s.pos, L.fwd);
            float want = L.speed + along * 0.8f;
            thr = Mathf.Clamp01((want / c.maxSpeed - MinFrac) / (1f - MinFrac));
            boost = along > 350f && c.boostE > 0.3f;
        }

        void SteerPatrol(Craft c, ref Vector3 desired, ref float thr)
        {
            Ship a = c.patrolAnchor;
            if (a == null || !a.alive) { c.state = St.Transit; c.goal = c.s.pos + c.fwd * 400f; c.thinkT = Mathf.Min(c.thinkT, 0.05f); return; }
            Ship s = c.s;
            Vector3 rel = s.pos - a.pos;
            Vector3 au = a.Up;
            Vector3 flat = rel - au * Vector3.Dot(rel, au);
            float fr = flat.magnitude;
            Vector3 rdir = fr > 1f ? flat / fr : Perp(au, c.fwd);
            float R = a.radius + 650f;
            Vector3 tang = Vector3.Cross(au, rdir) * c.orbitSign;
            float h = Vector3.Dot(rel, au) - c.patrolY;
            desired = Norm(tang + rdir * Mathf.Clamp((R - fr) / R * 2.5f, -2f, 2f) - au * Mathf.Clamp(h / 300f, -1f, 1f), c.fwd);
            thr = 0.6f;
        }

        void SteerAttack(Craft c, float dt, ref Vector3 desired, ref float thr, ref bool boost)
        {
            Ship s = c.s;
            Ship ts = c.tgt;
            Vector3 tp, tv; bool vsPlayer = false;
            if (c.tgtMissile != null)
            {
                if (!c.tgtMissile.alive) { c.tgtMissile = null; ResumeAfterManeuver(c); return; }
                tp = c.tgtMissile.pos; tv = c.tgtMissile.vel;
            }
            else if (ts != null && ts.alive && !ts.capital) { tp = ts.pos; tv = ts.vel; vsPlayer = ts.isPlayer; }
            else { SetTarget(c, null); ResumeAfterManeuver(c); return; }

            Vector3 to = tp - s.pos;
            float d = to.magnitude;
            Vector3 dirTo = d > 1e-3f ? to / d : c.fwd;
            float ahead = Vector3.Dot(c.fwd, dirTo);
            c.engageT += dt;

            // too close or overshot: extend instead of spinning in place
            if ((d < 60f + c.speed * 0.3f && ahead < 0.5f) || (ahead < -0.2f && d < 300f))
            {
                EnterExtend(c, rng.Range(1.2f, 2.4f), c.fwd + Perp(c.fwd, -dirTo) * 0.25f + rng.OnSphere() * 0.2f, St.Attack);
                return;
            }
            // head-on merge: pass, extend, come back around
            if (ts != null && d < 170f && ahead > 0.8f && Vector3.Dot(ts.Forward, -dirTo) > 0.8f)
            {
                EnterExtend(c, rng.Range(1.5f, 2.6f), c.fwd + Perp(c.fwd, rng.OnSphere()) * 0.35f, St.Attack);
                return;
            }

            Vector3 lead = M.Lead(s.pos, s.vel, tp, tv, Tables.LaserSpeed);
            Vector3 ld = Norm(lead - s.pos, dirTo);
            desired = d < 1300f ? ld : Norm(tp + tv * 1.2f - s.pos, dirTo);
            thr = 1f;
            if (d < 320f && ahead > 0.6f)
                thr = Mathf.Clamp01(((tv.magnitude + (d - 160f) * 0.5f) / c.maxSpeed - MinFrac) / (1f - MinFrac));
            boost = d > 1400f && ahead > 0.9f && c.boostE > 0.3f;

            float ang = Vector3.Angle(c.fwd, ld);
            float cone = vsPlayer ? 3.5f : 4.5f;
            float range = c.tgtMissile != null ? 700f : 850f;
            // snap shots at a target coming straight at us are hard: the first pass damages, the turn fight finishes
            float aspect = ts != null ? Vector3.Dot(ts.Forward, -dirTo) : 0f;
            float errMul = 1f + 1.6f * Mathf.Clamp01((aspect - 0.4f) / 0.5f);
            if (ang < cone && d < range) TryBurst(c, ld, vsPlayer, errMul);

            if (c.missiles > 0 && c.missileCd <= 0f && ts != null && c.tgtMissile == null && d > 300f && d < 1300f && ang < 15f
                && (!vsPlayer || playerMissileCd <= 0f))
            {
                c.lockT += dt;
                if (c.lockT > 1.0f) FireAiMissile(c, ts);
            }
            else c.lockT = Mathf.Max(0f, c.lockT - dt * 0.5f);

            if (c.engageT > 14f)
            {
                c.avoidTgt = ts; c.avoidT = 6f;
                SetTarget(c, null); c.tgtMissile = null;
                EnterExtend(c, rng.Range(1.5f, 2.5f), c.fwd + rng.OnSphere() * 0.4f, St.Transit);
                c.goal = s.pos + c.fwd * 400f;
            }
        }

        void TryBurst(Craft c, Vector3 dir, bool vsPlayer, float errMul)
        {
            if (c.burstT <= 0f)
            {
                if (c.pauseT > 0f) return;
                c.burstT = rng.Range(0.5f, 1.1f);
                c.pauseT = c.burstT + rng.Range(0.25f, 0.7f);
            }
            float sigma = errMul * (vsPlayer ? Mathf.Max(1.2f, ErrVsPlayer - 0.15f * Mission) : ErrVsAi) / Mathf.Max(0.5f, c.skill);
            FireGuns(c, Norm(dir + c.aimErr * (sigma * Mathf.Deg2Rad), dir));
        }

        void FireAiMissile(Craft c, Ship t)
        {
            Ship s = c.s;
            if (G.Shots != null) G.Shots.FireMissile(s, MissileKind.Missile, s.ToWorld(new Vector3(0f, -1.2f, 2f)), c.fwd, t, Tables.MissileDamage * c.mods.craftDamage);
            c.missiles--; c.lockT = 0f; aiMissilesFired++;
            c.missileCd = rng.Range(16f, 26f) / (1f + 0.15f * Mission);
            if (t.isPlayer) playerMissileCd = Mathf.Lerp(7f, 3.5f, Mission / 4f);
        }

        void SteerRun(Craft c, float dt, ref Vector3 desired, ref float thr, ref bool boost)
        {
            Ship s = c.s;
            Ship cap = c.tgt;
            if (cap == null || !cap.alive || !cap.capital) { SetTarget(c, null); ResumeAfterManeuver(c); return; }
            float sd = SurfaceDist(cap, s.pos);
            if (s.cls == ShipClass.Bomber && c.torpedoes > 0)
            {
                Vector3 aim = cap.pos + c.runOffset * (Mathf.Clamp(sd - 700f, 0f, 2500f) * 0.35f);
                desired = Norm(aim - s.pos, c.fwd);
                bool leading = c.sq != null && c.rank == 0 && !c.sq.engaged && c.sq.m.Count > 1;
                thr = leading ? 0.75f : 1f;
                boost = !leading && sd < 2200f && sd > c.releaseDist && c.boostE > 0.2f;
                if (sd < c.releaseDist && Vector3.Angle(c.fwd, cap.pos - s.pos) < 28f)
                {
                    // salvo of two (0.35 s apart) to saturate point defence, then break away
                    ReleaseTorpedo(c, cap);
                    if (c.torpedoes > 0) { c.salvoLeft = 1; c.salvoT = 0.35f; }
                    EnterRunBreak(c, cap);
                }
                else if (sd < 380f) EnterRunBreak(c, cap);
                return;
            }
            // strafing run on a turret
            if (!TurretAlive(cap, c.turret)) c.turret = PickTurret(cap);
            Vector3 tp = c.turret >= 0 ? cap.ToWorld(cap.turrets[c.turret].localPos) : cap.pos;
            Vector3 lead = M.Lead(s.pos, s.vel, tp, cap.vel, Tables.LaserSpeed);
            Vector3 ld = Norm(lead - s.pos, c.fwd);
            desired = ld; thr = 1f;
            boost = sd > 1800f && c.boostE > 0.3f;
            if ((tp - s.pos).sqrMagnitude < 900f * 900f && Vector3.Angle(c.fwd, ld) < 5f) TryBurst(c, ld, false, 1f);
            if (sd < 220f + c.speed * 0.9f) EnterRunBreak(c, cap);
        }

        void ReleaseTorpedo(Craft c, Ship cap)
        {
            Ship s = c.s;
            Vector3 p = s.ToWorld(new Vector3(0f, -s.radius * 0.4f, s.radius * 0.3f));
            Vector3 dir = Norm(Vector3.Lerp(c.fwd, Norm(cap.pos - p, c.fwd), 0.5f), c.fwd);
            if (G.Shots != null) G.Shots.FireMissile(s, MissileKind.Torpedo, p, dir, cap, Tables.TorpedoDamage * c.mods.craftDamage);
            c.torpedoes--;
            torpedoesReleased++;
        }

        void EnterRunBreak(Craft c, Ship cap)
        {
            Ship s = c.s;
            Vector3 cu = cap.Up;
            float side = Vector3.Dot(s.pos - cap.pos, cu) >= 0f ? 1f : -1f;
            // pull up (or down) relative to the target and away from it — out of the flak envelope
            c.extendDir = Norm(c.fwd * 0.15f + cu * side - Norm(cap.pos - s.pos, c.fwd) * 0.35f, c.up);
            c.state = St.RunBreak; c.stateT = rng.Range(1.6f, 2.4f);
            c.turret = PickTurret(cap);
            c.runOffset = Perp(Norm(s.pos - cap.pos, c.fwd), rng.OnSphere());
            c.releaseDist = rng.Range(750f, 1050f);
        }

        void SteerReturn(Craft c, ref Vector3 desired, ref float thr, ref bool boost)
        {
            Ship s = c.s;
            Ship cv = s.carrier;
            if (cv == null || !cv.alive) { c.state = St.Transit; c.goal = s.pos + c.fwd * 400f; c.thinkT = 0f; return; }
            Vector3 hpL = Vector3.zero, hfL = Vector3.forward;
            int[] hs = Hangars(cv);
            if (hs != null && hs.Length > 0)
            {
                int i = c.launchFrom == cv && c.hangar >= 0 && c.hangar < hs.Length ? c.hangar : (s.id & 0x7fffffff) % hs.Length;
                Hardpoint hp = Layouts.Get(cv.team, cv.cls).points[hs[i]];
                hpL = hp.pos; hfL = hp.fwd;
            }
            Vector3 hpW = cv.ToWorld(hpL);
            Vector3 fW = Norm(cv.rot * hfL, cv.Forward);
            if (c.returnPhase == 0)
            {
                Vector3 entry = hpW + fW * 240f;
                Vector3 to = entry - s.pos;
                desired = Norm(to, c.fwd); thr = 1f;
                boost = to.sqrMagnitude > 1500f * 1500f && c.boostE > 0.3f;
                if (to.sqrMagnitude < 90f * 90f) c.returnPhase = 1;
            }
            else
            {
                Vector3 to = hpW - s.pos;
                desired = Norm(to, -fW); thr = 0.1f;
                if (to.sqrMagnitude < 22f * 22f || Vector3.Dot(to, fW) > 0f) Dock(c);
            }
        }

        void Dock(Craft c)
        {
            Ship s = c.s;
            s.alive = false; s.docked = true;
            if (s.carrier != null) s.vel = s.carrier.vel;
            G.W.ships.Remove(s);
            map.Remove(s);
            docked++;
            if (G.Battle != null) G.Battle.CraftDocked(s);
        }

        Vector3 Arena(Craft c, Vector3 desired)
        {
            float R = G.W.arenaRadius;
            if (!(R > 0f)) return desired;
            Vector3 p = c.s.pos;
            float r = p.magnitude, inner = R * 0.85f;
            if (r <= inner) return desired;
            Vector3 inward = -p / r;
            if (Vector3.Dot(desired, inward) > 0.3f) return desired;
            float w = Mathf.Clamp01((r - inner) / (R * 0.15f));
            return Norm(Vector3.Lerp(desired, inward, w), inward);
        }

        /// <summary>Own machines stay out of the lane the player flies and shoots along, and out from between him and the camera.</summary>
        Vector3 KeepClear(Craft c, Vector3 desired)
        {
            Craft p = playerCraft;
            if (p == null || !p.s.alive || c.s.team != p.s.team || c == p) return desired;
            Vector3 rel = c.s.pos - p.s.pos;
            float along = Vector3.Dot(rel, p.fwd);
            if (along < -70f || along > 150f) return desired;
            Vector3 off = rel - p.fwd * along;
            float d = off.magnitude, room = 24f + c.s.radius;
            if (d > room) return desired;
            Vector3 side = d > 0.5f ? off / d : Perp(p.fwd, (c.s.id & 1) == 0 ? p.up : -p.up);
            return Norm(Vector3.Lerp(desired, side + p.fwd * 0.55f, 0.45f + 0.55f * (1f - d / room)), desired);
        }

        /// <summary>Look-ahead hull avoidance: steer out of the way of capital hull spheres (wrecks included).</summary>
        Vector3 AvoidHulls(Craft c, Vector3 desired, ref float thr, ref bool boost)
        {
            Ship s = c.s;
            Vector3 p = s.pos;
            float spd = s.vel.magnitude;
            Vector3 md = spd > 1f ? s.vel / spd : c.fwd;
            md = Norm(md + c.fwd, c.fwd);
            float look = Mathf.Max(c.speed, 40f) * 2.4f + 60f;
            float margin = 30f + s.radius * 2f;
            Vector3 push = Vector3.zero; float urg = 0f;
            for (int k = 0; k < capN; k++)
            {
                Ship cap = capS[k];
                if (IgnoreCap(c, cap)) continue;
                float reach = capBound[k] + look + margin;
                if ((cap.pos - p).sqrMagnitude > reach * reach) continue;
                int e = capStart[k] + capCount[k];
                for (int j = capStart[k]; j < e; j++)
                {
                    Vector3 rc = hullC[j] - p;
                    float rr = hullR[j] + margin;
                    float d2 = rc.sqrMagnitude;
                    if (d2 < rr * rr)
                    {
                        float dd = Mathf.Sqrt(d2);
                        Vector3 outw = dd > 1e-3f ? -rc / dd : c.up;
                        float u = 1f - 0.5f * dd / rr;
                        push += outw * u;
                        if (u > urg) urg = u;
                        continue;
                    }
                    float along = Vector3.Dot(rc, md);
                    if (along <= 0f || along > look + rr) continue;
                    Vector3 off = md * along - rc;             // sphere centre → closest point on the path
                    float cd = off.magnitude;
                    if (cd >= rr) continue;
                    float u2 = (1f - along / (look + rr)) * (1f - 0.5f * cd / rr);
                    Vector3 side = cd > 1e-3f ? off / cd : Perp(md, c.up);
                    push += side * u2;
                    if (u2 > urg) urg = u2;
                }
            }
            if (urg <= 0f) return desired;
            Vector3 avoid = Norm(Norm(push, c.up) + md * 0.25f, c.up);
            float w = Mathf.Clamp01(urg * 1.7f);
            if (urg > 0.35f) { boost = false; thr = Mathf.Min(thr, 0.55f); }
            return Norm(Vector3.Lerp(desired, avoid, w), avoid);
        }

        // ───────────────────────────── company for the player ─────────────────────────────
        /// <summary>As the catapult throws the player's fighter down the hall, two more leave by the bay next door, so that the three are out together.</summary>
        void SendWings(Craft p, float run)
        {
            if (wingsSent || p.launchFrom == null || !p.launchFrom.alive) return;
            wingsSent = true;
            for (int k = 1; k <= 2; k++)
            {
                Ship s = Spawn(p.s.team, ShipClass.Fighter, p.s.pos, p.s.rot, p.launchFrom, 0, false);
                Craft c = map[s];
                c.air = s.air = true; c.missiles = 1;
                c.launchDelay = Mathf.Max(0f, run - 0.30f) + 0.42f * (k - 1);
                TakeWing(c, k);
            }
        }

        void TakeWing(Craft c, int k)
        {
            if (c.sq != null) { c.sq.m.Remove(c); c.sq = null; }
            c.rank = 0; c.wing = k; c.wingIn = false; c.wingOut = 0f; c.wingRest = 3f; c.wingFar = 0f; c.tuck = 0f; c.pass = 0;
            wings[k] = c; wingGap[k] = 9f;
            SetTarget(c, null); c.tgtMissile = null;
            if (c.s.maxHull < c.st.hull * c.mods.craftHull * 1.5f) { c.s.maxHull *= 2.2f; c.s.hull = c.s.maxHull; }      // (friends one gets used to should last a while)
        }

        void DropWing(Craft c)
        {
            if (c.wing > 0 && wings[c.wing] == c) wings[c.wing] = null;
            c.wing = 0; c.wingIn = false; c.speedMul = 1f; c.gunMul = 1f; c.formOn = null;
            c.state = St.Transit; c.goal = c.s.pos + c.fwd * 400f; c.thinkT = Mathf.Min(c.thinkT, 0.1f);
        }

        void Company(float dt)
        {
            Craft p = playerCraft;
            bool fly = p != null && p.s.alive && p.s.isPlayer && !p.launching;
            for (int k = 1; k <= 2; k++)
            {
                Craft w = wings[k];
                if (w != null && (!w.s.alive || w.wing != k)) { wings[k] = w = null; }
                if (p == null || !p.s.alive) { if (w != null) DropWing(w); wingsSent = false; continue; }
                if (!fly || w != null) continue;
                if ((wingGap[k] -= dt) > 0f) continue;
                // the place is free: the nearest friend of the air battle takes it
                Craft best = null; float bd = 1500f * 1500f;
                List<Craft> own = teamCraft[(int)p.s.team];
                for (int i = 0; i < own.Count; i++)
                {
                    Craft c = own[i];
                    if (!c.air || c.wing > 0 || c.launching || c.jumping || c.s.cls == ShipClass.Bomber || c.state == St.Return) continue;
                    float d2 = (c.s.pos - p.s.pos).sqrMagnitude;
                    if (d2 < bd) { bd = d2; best = c; }
                }
                if (best != null) { TakeWing(best, k); Radio.Chatter(Chat.WingJoin); } else wingGap[k] = 1.5f;
            }
            if (fly) { if (p.sinceLaunch > 0.5f || p.clearOfCarrier) Crossing(p, dt); }
            else if (p == null) Flyby(dt);
        }

        Vector3 WingSlot(Craft c, Craft p)
        {
            bool seat = G.W.firstPerson;                       // from the cockpit one only sees what flies a little ahead
            float side = c.wing == 1 ? -1f : 1f, t = G.Time;
            Vector3 o = c.wing == 1 ? new Vector3(side * (seat ? 30f : 26.5f), 1.6f, seat ? 45f : 12f) : new Vector3(side * (seat ? 34f : 31f), -1.8f, seat ? 38f : 3f);
            // nobody sits still up there
            o += new Vector3(Mathf.Sin(t * 0.83f + c.wing * 2.1f) * 1.5f + Mathf.Sin(t * 1.9f + c.wing) * 0.35f, Mathf.Sin(t * 0.61f + c.wing * 4.0f) * 1.2f, Mathf.Sin(t * 0.47f + c.wing * 1.3f) * 2.4f);
            o.z -= 30f * c.lag;                                 // the burner catches them half asleep
            Vector3 trail = new Vector3(side * 11f, 8.5f, -34f - 9f * c.wing);
            return Vector3.Lerp(o, trail, c.tuck);
        }

        /// <summary>A wingman in his place: carried by a spring in the player's frame, turning and banking a moment after him. False = not there yet.</summary>
        bool FlyWing(Craft c, float dt)
        {
            Craft p = playerCraft;
            if (c.wing == 0) return false;
            if (p == null || !p.s.alive || p.launching || c.state != St.Form || c.pass != 0) { c.wingIn = false; return false; }
            Ship s = c.s, ps = p.s;
            Vector3 up = ps.rideUp.sqrMagnitude > 0.5f ? OrthoUp(ps.rideUp, p.fwd) : p.up;
            Quaternion frame = Quaternion.LookRotation(p.fwd, up);
            Vector3 slot = ps.pos + frame * WingSlot(c, p);
            // the lane between the player's eye and his machine stays free: whoever comes from the other side goes over the top
            Vector3 q = Quaternion.Inverse(frame) * (s.pos - ps.pos); float side = c.wing == 1 ? -1f : 1f;
            bool seat = G.W.firstPerson;
            float z0 = seat ? -20f : -58f, z1 = seat ? 85f : 34f, wide = seat ? 17f : 22f, mid = seat ? 0f : 2.5f;
            Vector3 aim = slot;
            if (q.x * side < 9f && q.z > z0 - 40f && q.z < z1 + 40f && q.sqrMagnitude < 170f * 170f)
                aim = ps.pos + frame * new Vector3(q.x * side < -9f ? side * 4f : side * 20f, wide + 11f, Mathf.Clamp(q.z, seat ? -10f : 0f, 45f));
            Vector3 to = aim - s.pos; float d = Vector3.Distance(slot, s.pos);
            if (!c.wingIn)
            {
                if (d > WingRadius || Vector3.Dot(c.fwd, p.fwd) < 0.2f) return false;
                c.wingIn = true; wingKeeps++;
            }
            else if (d > WingRadius * 1.6f) { c.wingIn = false; return false; }
            // a tower or a turret where he would fly: tuck in behind
            float room = 999f;
            for (int k = 0; k < capN; k++)
            {
                if (!capAlive[k] || (capS[k].pos - slot).sqrMagnitude > (capBound[k] + 90f) * (capBound[k] + 90f)) continue;
                room = Mathf.Min(room, Mathf.Min(SurfaceDist(capS[k], slot), SurfaceDist(capS[k], slot + p.fwd * (c.speed * 0.8f))));
            }
            c.tuck = M.Damp(c.tuck, room < 24f ? 1f : 0f, room < 24f ? 4.5f : 1.1f, dt);
            c.lag = M.Damp(c.lag, ps.boosting ? 1f : 0f, ps.boosting ? 2.6f : 0.8f, dt);
            // critically damped toward the place, no harder than a fighter can pull
            float wn = Mathf.Lerp(1.5f, 2.5f, Mathf.Clamp01(1f - d / 90f));
            Vector3 rel = s.vel - ps.vel;
            Vector3 acc = Vector3.ClampMagnitude(to * (wn * wn) - rel * (2f * wn), 190f);
            if (q.z > z0 && q.z < z1)
            {
                Vector2 off = new Vector2(q.x, q.y - mid); float r = off.magnitude;
                if (r < wide)
                {
                    off = r > 0.5f ? off / r : new Vector2(side, 0f);
                    off = (off + new Vector2(0f, off.y > -0.35f ? 0.7f : -0.5f)).normalized;              // over or under, never through
                    acc += frame * new Vector3(off.x, off.y, 0f) * ((wide - r) * 16f);
                }
            }
            rel = Vector3.ClampMagnitude(rel + acc * dt, 105f);
            // he follows the turn itself a moment late: that is what swings the outer man wide
            s.vel = ps.vel + rel;
            s.pos += s.vel * dt;
            c.speed = s.vel.magnitude;
            Vector3 want = Norm(p.fwd * 0.72f + Norm(s.vel, p.fwd) * 0.28f + rel * 0.0016f, p.fwd);
            Vector3 old = c.fwd;
            c.fwd = Norm(Vector3.Slerp(c.fwd, want, 1f - Mathf.Exp(-(c.wing == 1 ? 6.5f : 5.4f) * dt)), want);
            c.up = OrthoUp(Vector3.Slerp(c.up, p.up, 1f - Mathf.Exp(-3.2f * dt)), c.fwd);
            float sideways = Vector3.Dot(acc, Vector3.Cross(c.up, c.fwd));
            c.bank = M.Damp(c.bank, Mathf.Clamp(p.bank * 0.92f - sideways * 0.16f, -78f, 78f) + Mathf.Sin(G.Time * 0.9f + c.wing * 3f) * 2.2f, c.wing == 1 ? 5.5f : 4.6f, dt);
            float roll = 0f;
            if (c.dodgeT > 0f) { c.dodgeT -= dt; roll = -c.dodgeDir * 360f * M.Ease(1f - Mathf.Clamp01(c.dodgeT / DodgeTime)); }
            s.rot = Quaternion.LookRotation(c.fwd, c.up) * Quaternion.AngleAxis(c.bank + roll, Vector3.forward);
            s.rideUp = c.up;
            s.boosting = ps.boosting && c.lag > 0.35f; s.throttle01 = Mathf.Clamp01(0.35f + 0.5f * p.throttle + rel.magnitude * 0.004f);
            return true;
        }

        /// <summary>What a wingman does: keep his place, go for whoever is on the player's tail, come back. False = no player to fly with.</summary>
        bool ThinkWing(Craft c)
        {
            Craft p = playerCraft;
            if (p == null || !p.s.alive) { DropWing(c); return false; }
            Ship s = c.s;
            bool busy = Busy(c);
            c.tgtMissile = null; c.gunMul = 1f;
            float d = Vector3.Distance(s.pos, p.s.pos);
            bool attacking = c.tgt != null && c.tgt.alive && !c.tgt.capital;
            if (attacking)
            {
                c.wingOut += 0.4f;
                if (c.wingOut < 7f && d < 900f && Vector3.Distance(c.tgt.pos, p.s.pos) < 1300f) { if (!busy) { c.state = St.Attack; c.speedMul = 1.12f; } return true; }
                SetTarget(c, null); c.wingRest = 9f;
            }
            if (c.wingRest > 0f) c.wingRest -= 0.4f;
            Ship foe = p.chaser;
            if (foe != null && foe.alive && !foe.capital && c.wingRest <= 0f && playerAttackers >= (c.wing == 1 ? 1 : 3) && d < 700f)
            {
                SetTarget(c, foe); c.wingOut = 0f; c.wingIn = false; c.speedMul = 1.12f;
                if (!busy) c.state = St.Attack;
                Radio.Chatter(Chat.WingCover);
                return true;
            }
            // lost him in the scrap: someone nearer takes the place
            if (d > 1600f && !p.launching) { c.wingFar += 0.4f; if (c.wingFar > 5f) { DropWing(c); return false; } } else c.wingFar = 0f;
            c.formOn = p; c.speedMul = d > WingRadius ? 1.9f : 1.3f;
            bool seat = G.W.firstPerson; float side = c.wing == 1 ? -1f : 1f;
            c.formOffset = new Vector3(side * (seat ? 32f : 28f), 1f, seat ? 40f : 8f);
            if (!busy) c.state = St.Form;
            return true;
        }

        /// <summary>From his place a wingman adds his tracers to the player's: at the machine in front of them, or at the weak point under the player's sight.</summary>
        void WingGuns(Craft c)
        {
            Craft p = playerCraft;
            c.gunMul = 1f;
            if (!c.wingIn || p == null || G.Input == null || !G.Input.State.fire || p.overheated) return;
            Ship t = status.lockTarget;
            if (t == null || !t.alive) return;
            Vector3 at;
            if (!t.capital) at = M.Lead(c.s.pos, c.s.vel, t.pos, t.vel, Tables.LaserSpeed);
            else
            {
                if (status.lockSub < 0 || t.subs == null || status.lockSub >= t.subs.Length) return;
                at = t.ToWorld(t.subs[status.lockSub].localPos);
            }
            Vector3 to = at - c.s.pos; float d = to.magnitude;
            if (d < 60f || d > (t.capital ? 1300f : 900f)) return;
            Vector3 dir = to / d;
            if (Vector3.Dot(dir, c.fwd) < 0.985f) return;
            c.gunMul = 0.35f;                                   // (the kill is the player's)
            TryBurst(c, dir, false, 1.3f);
        }

        /// <summary>Every few seconds an enemy crosses the player's nose close enough to be more than a spark, with a friend on its tail.</summary>
        void Crossing(Craft p, float dt)
        {
            if ((crossT -= dt) > 0f) return;
            List<Craft> foes = teamCraft[Enemy(p.s.team)];
            Craft best = null; float bs = -9f;
            for (int i = 0; i < foes.Count; i++)
            {
                Craft c = foes[i];
                if (c.launching || c.jumping || c.state == St.Return || c.s.cls == ShipClass.Bomber) continue;
                Vector3 rel = c.s.pos - p.s.pos; float d = rel.magnitude;
                if (d < 1f) continue;
                float ahead = Vector3.Dot(rel, p.fwd) / d;
                if (d < 330f && ahead > 0.82f) { crossT = 2.2f; return; }              // there is one in front of him already
                if (c.pass != 0 || c.tgt == p.s || d < 260f || d > 1900f || ahead < -0.2f || ahead > 0.955f) continue;
                float sc = -Mathf.Abs(d - 700f) / 700f + (ahead > 0.25f ? 0.5f : 0f) + (c.chaser != null ? 0.4f : 0f);
                if (sc > bs) { bs = sc; best = c; }
            }
            if (best == null) { crossT = 0.8f; return; }
            StartPass(best, 1, new Vector3(0f, rng.Range(-14f, 26f), rng.Range(85f, 185f)));
            Chase(best, p.s.team);
            crossings++;
            crossT = rng.Range(6.5f, 10.5f);
        }

        /// <summary>The same for the captain: a chase that sweeps past the windows of the bridge, over the fore turrets.</summary>
        void Flyby(float dt)
        {
            Ship f = G.W.flagship;
            if (f == null || !f.alive || G.W.mode != PlayerMode.Command) return;
            if ((flybyT -= dt) > 0f) return;
            Craft best = null; float bs = -9f; Team hunted = rng.Chance(0.72f) ? Team.Red : Team.Blue;
            List<Craft> list = teamCraft[(int)hunted];
            for (int i = 0; i < list.Count; i++)
            {
                Craft c = list[i];
                if (c.launching || c.jumping || c.pass != 0 || c.state == St.Return || c.s.cls == ShipClass.Bomber || !c.clearOfCarrier) continue;
                Vector3 rel = c.s.pos - f.pos; float d = rel.magnitude;
                if (d < 420f || d > 2600f) continue;
                float ahead = Vector3.Dot(rel, f.Forward) / d;
                if (ahead < -0.25f) continue;
                float sc = -Mathf.Abs(d - 1000f) / 900f + (c.chaser != null ? 0.4f : 0f);
                if (sc > bs) { bs = sc; best = c; }
            }
            if (best == null) { flybyT = 1.2f; return; }
            float k = f.radius / 347.9f;
            StartPass(best, 2, new Vector3(rng.Range(-30f, 30f), rng.Range(76f, 112f), rng.Range(135f, 290f)) * k);
            Chase(best, hunted == Team.Red ? Team.Blue : Team.Red);
            flybys++;
            flybyT = rng.Range(9f, 16f);
        }

        void StartPass(Craft c, byte kind, Vector3 at)
        {
            c.pass = kind; c.passT = 14f; c.passAt = at;
            SetTarget(c, null); c.tgtMissile = null; c.boostE = Mathf.Max(c.boostE, 0.75f);
        }

        /// <summary>The nearest machine of the other side goes after it.</summary>
        void Chase(Craft prey, Team hunters)
        {
            Craft best = null; float bd = 1300f * 1300f;
            List<Craft> list = teamCraft[(int)hunters];
            for (int i = 0; i < list.Count; i++)
            {
                Craft c = list[i];
                if (c.launching || c.jumping || c.wing > 0 || c.pass != 0 || c.s.isPlayer || c.s.cls == ShipClass.Bomber || c.state == St.Return || !c.clearOfCarrier) continue;
                if (c.tgt != null && c.tgt.isPlayer) continue;
                float d2 = (c.s.pos - prey.s.pos).sqrMagnitude;
                if (d2 < bd) { bd = d2; best = c; }
            }
            if (best == null) return;
            SetTarget(best, prey.s); best.tgtMissile = null; best.avoidT = 0f; best.state = St.Attack; best.boostE = Mathf.Max(best.boostE, 0.7f);
            best.thinkT = Mathf.Max(best.thinkT, 0.4f);
            if (best.sq != null) best.sq.engaged = true;
        }

        /// <summary>Steers for the point where the scene is to happen. False = over, the machine is its own master again.</summary>
        bool SteerPass(Craft c, float dt, ref Vector3 desired, ref float thr, ref bool boost)
        {
            Ship s = c.s; Vector3 at, along;
            c.passT -= dt;
            float t;
            if (c.pass == 1)
            {
                Craft p = playerCraft;
                if (p == null || !p.s.alive || c.passT <= 0f) { c.pass = 0; return false; }
                Vector3 rel = s.pos - p.s.pos;
                float ah = Vector3.Dot(rel, p.fwd);
                float off = (rel - p.fwd * ah).magnitude;
                t = Mathf.Clamp(off / Mathf.Max(70f, c.speed), 0f, 6f);
                at = p.s.pos + p.s.vel * t + p.fwd * c.passAt.z + p.up * c.passAt.y;
                along = p.fwd;
                if (ah < 15f && off < 260f) { EndPass(c); return false; }           // he turned away: let it go
            }
            else
            {
                Ship f = G.W.flagship;
                if (f == null || !f.alive || c.passT <= 0f) { c.pass = 0; return false; }
                t = Mathf.Clamp(Vector3.Distance(s.pos, f.pos) / Mathf.Max(70f, c.speed), 0f, 8f);
                at = f.ToWorld(c.passAt) + f.vel * t;
                along = f.Forward;
            }
            Vector3 to = at - s.pos; float d = to.magnitude;
            if (d < 30f + c.speed * 0.22f) { EndPass(c); return false; }
            Vector3 dir = to / Mathf.Max(d, 1e-3f);
            // come in from the side, not down his throat: farther out it aims past the point, so that it crosses at a wide angle
            float head = Mathf.Abs(Vector3.Dot(dir, along));
            if (d > 240f && head > 0.55f)
            {
                Vector3 side = Perp(along, s.pos - at);
                dir = Norm(at + side * Mathf.Min(d * 0.45f, 420f) - s.pos, dir);
            }
            // jink a little: he knows he is followed
            dir = Norm(dir + (c.up * Mathf.Sin(G.Time * 2.3f + s.id) + Vector3.Cross(c.up, c.fwd) * Mathf.Sin(G.Time * 1.7f + s.id * 1.3f)) * 0.075f, dir);
            desired = dir; thr = 1f; boost = d > 260f;
            return true;
        }

        void EndPass(Craft c)
        {
            c.pass = 0;
            EnterExtend(c, rng.Range(1.6f, 2.6f), c.fwd + rng.OnSphere() * 0.14f, St.Transit);
            c.goal = c.s.pos + c.fwd * 600f;
        }

        // ───────────────────────────── helpers ─────────────────────────────
        static Vector3 SlotOffset(int rank, float scale)
        {
            if (rank <= 0) return Vector3.zero;
            int row = (rank + 1) / 2;
            float side = (rank & 1) == 1 ? -1f : 1f;
            return new Vector3(side * row * 36f, -row * 5f, -row * 34f) * scale;
        }

        static Vector3 Norm(Vector3 v, Vector3 fallback)
        {
            float m = v.sqrMagnitude;
            if (m > 1e-10f && !float.IsNaN(m) && !float.IsInfinity(m)) return v / Mathf.Sqrt(m);
            return fallback;
        }

        /// <summary>Unit vector perpendicular to f, as close to `hint` as possible.</summary>
        static Vector3 Perp(Vector3 f, Vector3 hint)
        {
            Vector3 p = hint - f * Vector3.Dot(hint, f);
            if (p.sqrMagnitude < 1e-6f) p = Vector3.Cross(f, Mathf.Abs(f.y) < 0.9f ? Vector3.up : Vector3.right);
            return p.normalized;
        }

        static Vector3 OrthoUp(Vector3 u, Vector3 f)
        {
            Vector3 p = u - f * Vector3.Dot(u, f);
            if (p.sqrMagnitude < 1e-6f) p = Vector3.Cross(f, Mathf.Abs(f.y) < 0.9f ? Vector3.right : Vector3.forward);
            return p.normalized;
        }
    }
}
