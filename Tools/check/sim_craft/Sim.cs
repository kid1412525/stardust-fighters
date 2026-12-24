// Headless simulation of SmallCraft + Shots against stub services (throwaway test harness, not part of the Unity project).
// Build + run: Tools/check/sim_craft/run.sh [scenario]   scenarios: all (default), shim, duel, strike, battle, perf
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using Star;

namespace StarSim
{
    static class Issues
    {
        public static readonly Dictionary<string, int> Kinds = new Dictionary<string, int>();
        public static readonly List<string> First = new List<string>();
        public static void Add(string kind, string detail)
        {
            Kinds.TryGetValue(kind, out int c); Kinds[kind] = c + 1;
            if (c < 3) First.Add("t=" + G.Time.ToString("F2") + " " + kind + ": " + detail);
        }
    }

    sealed class SimFx : IFx
    {
        public void FlakBurst(Vector3 pos, Team team) { }
        public void CraftJump(Vector3 pos, Vector3 dir, Team team) { }
        public void SanshikiBurst(Vector3 pos, Vector3 dir, float reach, Team team) { }
        public int muzzle, launch, impact, mimpact, explosion, shake, impactShield;
        static void Chk(Vector3 p, string what) { if (float.IsNaN(p.x) || float.IsNaN(p.y) || float.IsNaN(p.z) || Math.Abs(p.x) > 1e6f) Issues.Add("fx-nan", what); }
        public readonly int[] lasers = new int[2], laserHits = new int[2];
        public void Muzzle(Vector3 pos, Vector3 dir, ShotKind kind, Team team) { muzzle++; if (kind == ShotKind.Laser) lasers[(int)team]++; Chk(pos, "muzzle"); Chk(dir, "muzzle dir"); }
        public void MissileLaunch(Vector3 pos, Vector3 dir, MissileKind kind, Team team) { launch++; Chk(pos, "launch"); if (kind == MissileKind.Torpedo && probe != null) launchDist.Add((pos - probe.pos).magnitude); }
        public void Impact(Vector3 pos, Vector3 normal, ShotKind kind, Team team, bool shield, Ship victim)
        {
            impact++; if (shield) impactShield++; if (kind == ShotKind.Laser && victim != null && !victim.capital) laserHits[(int)team]++; Chk(pos, "impact"); Chk(normal, "impact n");
            if (victim != null && victim.team == team) Issues.Add("friendly-fire", kind + " on " + victim.cls);
            if (victim != null && !victim.capital && (pos - victim.pos).magnitude > victim.radius * 1.01f + 0.01f) Issues.Add("impact-off-hull", (pos - victim.pos).magnitude.ToString("F1"));
        }
        public void MissileImpact(Vector3 pos, MissileKind kind, bool shield, Ship victim) { mimpact++; Chk(pos, "mimpact"); }
        public readonly List<float> downDist = new List<float>(), launchDist = new List<float>();
        public Ship probe;
        public void Explosion(Vector3 pos, float size, Team team) { explosion++; Chk(pos, "explosion"); if (size == 9f && probe != null) downDist.Add((pos - probe.pos).magnitude); }
        public void Shake(float amount) { shake++; }
        public void HitStop(float seconds) { }
        public void SlowMo(float scale, float seconds) { }
        public void Flash(Color color, float strength, float seconds) { }
    }

    sealed class SimAudio : IAudio
    {
        public readonly Dictionary<string, int> counts = new Dictionary<string, int>();
        public void Sfx(string name, float volume = 1f, float pitch = 1f) { counts.TryGetValue(name, out int c); counts[name] = c + 1; }
        public void SfxAt(string name, Vector3 pos, float volume = 1f, float pitch = 1f) { }
        public void Music(MusicState state) { }
        public void SetIntensity(float v01) { }
        public void SetVolumes(float master, float music, float sfx) { }
        public void SetMuffled(bool on) { }
        public void SetCockpit(bool active, PlayerMode mode, float throttle01, bool boosting) { }
        public void Tick(float unscaledDt) { }
    }

    sealed class SimInput : IInputs
    {
        public InputState st;
        public InputState State => st;
        public Func<InputState> Override { get; set; }
        public void Tick() { }
    }

    sealed class SimBattle : IBattle
    {
        public void StrikeSub(Ship victim, Vector3 hitPos, Vector3 dir, float amount, int sub, bool torpedo, Ship attacker) { }
        public readonly Dictionary<Ship, float> firstHit = new Dictionary<Ship, float>();
        public readonly List<float> ttk = new List<float>();        // laser kills of small craft by small craft: first hit → death
        public readonly Dictionary<string, int> kills = new Dictionary<string, int>();
        public int craftDeaths, crashDeaths, capitalDeaths, playerDeaths, playerKills, docked, torpHits, hitsOnPlayer;
        public float torpDamage, dmgOnPlayer;
        public int missileKills; public bool missileKill;
        public readonly List<float> bomberDeathDist = new List<float>();
        public Ship focusBlue, focusRed;
        public bool Damage(Ship v, float amount, Vector3 hitPos, bool torpedo, Ship attacker)
        {
            if (!v.alive) return false;
            if (float.IsNaN(amount) || amount < 0f) Issues.Add("bad-damage", amount.ToString());
            if (!firstHit.ContainsKey(v)) firstHit[v] = G.Time;
            v.lastHitTime = G.Time; v.lastHitPos = hitPos; v.lastHitShield = v.shield > 0f;
            if (v.isPlayer && !v.capital) { hitsOnPlayer++; dmgOnPlayer += amount; }
            float a = amount;
            if (v.shield > 0f) { float ab = Math.Min(v.shield, a); v.shield -= ab; a -= ab; }
            v.hull -= a;
            if (torpedo) { torpHits++; torpDamage += amount; }
            if (v.hull > 0f) return false;
            v.hull = 0f; v.alive = false;
            if (v.capital) { capitalDeaths++; return true; }
            craftDeaths++;
            if (v.isPlayer) playerDeaths++;
            if (attacker == null && amount >= 99999f) crashDeaths++;
            if (attacker != null && attacker.isPlayer && !attacker.capital) playerKills++;
            string key = (attacker == null ? "crash/none" : (attacker.team == Team.Blue ? "B." : "R.") + (attacker.capital ? "capital" : attacker.cls.ToString())) + "→" + (v.team == Team.Blue ? "B." : "R.") + v.cls;
            if (!torpedo && amount >= 40f && amount < 99999f && attacker != null && !attacker.capital) missileKills++;
            if (v.cls == ShipClass.Bomber) { float bd = float.MaxValue; foreach (var o in G.W.ships) if (o.capital && o.alive && o.team != v.team) bd = Math.Min(bd, (o.pos - v.pos).magnitude); bomberDeathDist.Add(bd); }
            kills.TryGetValue(key, out int c); kills[key] = c + 1;
            if (attacker != null && !attacker.capital && !torpedo && firstHit.TryGetValue(v, out float fh)) ttk.Add(G.Time - fh);
            return true;
        }
        public Ship Focus(Team t) => t == Team.Blue ? focusBlue : focusRed;
        public void CraftDocked(Ship c) { docked++; if (c.alive || !c.docked) Issues.Add("dock-flags", c.cls.ToString()); if (G.W.ships.Contains(c)) Issues.Add("dock-still-listed", ""); }
    }

    /// <summary>Very small stand-in for the capital-ship logic: drift into range, point-defence flak, main guns.</summary>
    sealed class Fleet
    {
        static int ids;
        readonly Rng rng = new Rng(99);
        public readonly List<Ship> caps = new List<Ship>();
        public bool flak = true, mains = true;
        public int dummyLoad, dummyMissiles;
        readonly Dictionary<Turret, float[]> burst = new Dictionary<Turret, float[]>();
        Vector3 Disperse(Vector3 dir, float deg)
        {
            Vector3 r = rng.OnSphere(); r -= dir * Vector3.Dot(r, dir);
            return (dir + r.normalized * (Mathf.Tan(deg * Mathf.Deg2Rad) * Mathf.Sqrt(rng.Value))).normalized;
        }
        public Ship Make(Team team, ShipClass cls, Vector3 pos, Quaternion rot, string name)
        {
            ClassStats st = Tables.Stats(cls);
            ShipLayout lay = Layouts.Get(team, cls);
            var s = new Ship { id = ++ids, team = team, cls = cls, capital = true, name = name, pos = pos, rot = rot, radius = st.radius, maxHull = st.hull, hull = st.hull, maxShield = st.shield, shield = st.shield };
            var tl = new List<Turret>(); int hangars = 0;
            foreach (var hp in lay.points)
            {
                if (hp.kind == HpKind.MainGun || hp.kind == HpKind.Turret)
                    tl.Add(new Turret { kind = hp.kind, localPos = hp.pos, localUp = hp.up, localFwd = hp.fwd, arcDeg = hp.arcDeg, size = hp.size, hp = 300, maxHp = 300, cooldown = rng.Range(0f, 1f) });
                if (hp.kind == HpKind.Hangar) hangars++;
            }
            s.turrets = tl.ToArray(); s.hangarGlow = new float[hangars];
            G.W.ships.Add(s); caps.Add(s);
            return s;
        }

        public void Tick(float dt)
        {
            List<Ship> ships = G.W.ships;
            for (int i = ships.Count - 1; i >= 0; i--)
            {
                Ship s = ships[i];
                if (!s.capital) continue;
                if (!s.alive) { s.deadT += dt; s.vel *= 0.99f; s.pos += s.vel * dt; if (s.deadT > Tables.CapitalDeathTime) ships.RemoveAt(i); continue; }
                for (int h = 0; h < s.hangarGlow.Length; h++) s.hangarGlow[h] = Math.Max(0f, s.hangarGlow[h] - dt);
                Ship ec = NearestCap(s);
                float spd = Tables.Stats(s.cls).speed * 0.5f;
                s.vel = (ec != null && (ec.pos - s.pos).magnitude > 2600f) ? s.Forward * spd : Vector3.zero;
                s.pos += s.vel * dt;
                Ship craft = NearestCraft(s, 760f, out Missile torp);
                foreach (var t in s.turrets)
                {
                    if (!t.alive) continue;
                    t.cooldown -= dt;
                    Vector3 mp = s.ToWorld(t.localPos);
                    if (t.kind == HpKind.Turret && flak)
                    {
                        // mirrors Battle.PdTurret: bursts of 4 (0.08 s apart) every ~1.15 s, 1.6° spread vs missiles, 2.2° vs craft, 760 m
                        float[] b; if (!burst.TryGetValue(t, out b)) burst[t] = b = new float[2];
                        Vector3 tp, tv; float disp;
                        if (torp != null) { tp = torp.pos; tv = torp.vel; disp = 1.6f; } else if (craft != null) { tp = craft.pos; tv = craft.vel; disp = 2.2f; } else continue;
                        Vector3 lead = M.Lead(mp, s.vel, tp, tv, Tables.FlakSpeed);
                        Vector3 aim = (lead - mp).normalized;
                        if (b[0] > 0f)
                        {
                            b[1] -= dt;
                            if (b[1] <= 0f) { b[0]--; b[1] = 0.08f; G.Shots.Fire(s, ShotKind.Flak, mp + aim * 5f, Disperse(aim, disp), Tables.FlakSpeed, Tables.FlakDamage, Tables.FlakLife * 1.05f); }
                            continue;
                        }
                        if (t.cooldown > 0f) continue;
                        b[0] = 4f; b[1] = 0f; t.cooldown = 1.15f * rng.Range(0.85f, 1.2f);
                    }
                    else if (t.kind == HpKind.MainGun && mains && ec != null && t.cooldown <= 0f)
                    {
                        Vector3 lead = M.Lead(mp, s.vel, ec.pos, ec.vel, Tables.MainSpeed);
                        Vector3 dir = Disperse((lead - mp).normalized, 0.6f);
                        G.Shots.Fire(s, ShotKind.MainBolt, mp, dir, Tables.MainSpeed, Tables.MainDamage, Tables.MainLife);
                        t.cooldown = 5f + rng.Range(0f, 1f);
                    }
                }
            }
            // optional synthetic load for the performance measurement: random flak streams from live capitals
            int live = 0; foreach (var c in caps) if (c.alive) live++;
            if (dummyLoad > 0 && live > 0)
            {
                int guard = 0;
                while (G.W.shotCount < dummyLoad && guard++ < 200)
                {
                    Ship c = caps[rng.Range(0, caps.Count)];
                    if (!c.alive) continue;
                    G.Shots.Fire(c, ShotKind.Flak, c.pos + rng.OnSphere() * c.radius, rng.OnSphere(), Tables.FlakSpeed, Tables.FlakDamage, Tables.FlakLife);
                }
            }
            if (dummyMissiles > 0)
            {
                int guard = 0;
                while (G.W.missiles.Count < dummyMissiles && guard++ < 10)
                {
                    Ship c = caps[rng.Range(0, caps.Count)];
                    if (!c.alive) continue;
                    Ship t = NearestCraft(c, 4000f, out _);
                    if (t == null) break;
                    G.Shots.FireMissile(c, MissileKind.Missile, c.pos + c.Up * c.radius, c.Up, t, Tables.MissileDamage);
                }
            }
        }

        static Ship NearestCap(Ship s)
        {
            Ship best = null; float bd = float.MaxValue;
            foreach (var o in G.W.ships) if (o.capital && o.alive && o.team != s.team) { float d = (o.pos - s.pos).sqrMagnitude; if (d < bd) { bd = d; best = o; } }
            return best;
        }
        static Ship NearestCraft(Ship s, float range, out Missile torp)
        {
            Ship best = null; float bd = range * range; torp = null; float td = range * range;
            foreach (var o in G.W.ships) if (!o.capital && o.alive && o.spawn01 >= 0.5f && o.team != s.team) { float d = (o.pos - s.pos).sqrMagnitude; if (d < bd) { bd = d; best = o; } }
            foreach (var m in G.W.missiles) if (m.alive && m.kind == MissileKind.Torpedo && m.team != s.team) { float d = (m.pos - s.pos).sqrMagnitude; if (d < td) { td = d; torp = m; } }
            return best;
        }
    }

    /// <summary>Plays the player's fighter: mouse-like aim at the lead point, bursts, missiles on lock, dodges warned missiles.</summary>
    sealed class PlayerBot
    {
        public int dodges, missiles, torpedoes;
        float missileT;
        public void Drive(SimInput inp, float dt)
        {
            var st = new InputState();
            Ship me = G.W.player;
            if (me == null || !me.alive || !me.isPlayer) { inp.st = st; return; }
            CraftStatus ps = G.Craft.PlayerStatus;
            Ship tgt = null; float bd = 2500f * 2500f;
            foreach (var o in G.W.ships) if (!o.capital && o.alive && o.team != me.team && o.spawn01 >= 0.5f) { float d = (o.pos - me.pos).sqrMagnitude * (o.target == me ? 0.4f : 1f); if (d < bd) { bd = d; tgt = o; } }
            if (tgt == null) foreach (var o in G.W.ships) if (o.capital && o.alive && o.team != me.team) { tgt = o; break; }
            Vector3 want = me.Forward;
            float dist = 9999f;
            if (tgt != null)
            {
                Vector3 lead = tgt.capital ? tgt.pos : M.Lead(me.pos, me.vel, tgt.pos, tgt.vel, Tables.LaserSpeed);
                want = (lead - me.pos).normalized; dist = (tgt.pos - me.pos).magnitude;
            }
            G.W.aimDir = M.TurnToward(G.W.aimDir, want, 300f * dt);   // a human hand on the mouse
            float ang = Vector3.Angle(me.Forward, want);
            st.fire = tgt != null && ang < 3f && dist < 900f;
            st.boost = dist > 1600f;
            st.throttle = dist > 600f ? 1f : -0.6f;
            missileT -= dt;
            if (missileT <= 0f && ps.lockTarget != null && (ps.lock01 >= 1f || (ps.lockTarget.capital && ps.torpedoes > 0 && ps.lock01 > 0.4f)))
            {
                st.altFire = true; missileT = 2.5f;
                if (ps.lockTarget.capital && ps.torpedoes > 0) torpedoes++; else missiles++;
            }
            if (ps.missileWarning)
            {
                foreach (var m in G.W.missiles)
                    if (m.alive && m.target == me && (m.pos - me.pos).magnitude < 320f) { st.dodge = true; dodges++; break; }
            }
            inp.st = st;
        }
    }

    static class Sim
    {
        static SimFx fx; static SimAudio audio; static SimInput input; static SimBattle battle;
        static SmallCraft craft; static Shots shots; static Fleet fleet;
        static bool noPlayer, noFocus, noCaps, flip, redFirst, quiet, symmetric, swapTeams; static int seedOverride = -1;
        static int lastB, lastR;
        static Vector3 F(float x, float y, float z) { return flip ? new Vector3(-x, y, -z) : new Vector3(x, y, z); }

        static void Reset(int seed, int mission)
        {
            G.W.Clear();
            G.W.seed = seed; G.W.mission = mission; G.W.arenaRadius = 7000f; G.Time = 0f;
            for (int t = 0; t < 2; t++) G.W.mods[t] = new FleetMods();
            fx = new SimFx(); audio = new SimAudio(); input = new SimInput(); battle = new SimBattle();
            craft = new SmallCraft(); shots = new Shots(); fleet = new Fleet();
            G.Fx = fx; G.Audio = audio; G.Input = input; G.Battle = battle; G.Craft = craft; G.Shots = shots;
            craft.Clear(); shots.Clear();
        }

        static void CheckWorld()
        {
            foreach (var s in G.W.ships)
            {
                if (float.IsNaN(s.pos.x + s.pos.y + s.pos.z) || float.IsNaN(s.vel.x + s.vel.y + s.vel.z) || float.IsNaN(s.rot.x + s.rot.y + s.rot.z + s.rot.w))
                { Issues.Add("ship-nan", s.cls + " " + s.pos); continue; }
                if (!s.capital)
                {
                    float qn = s.rot.x * s.rot.x + s.rot.y * s.rot.y + s.rot.z * s.rot.z + s.rot.w * s.rot.w;
                    if (Math.Abs(qn - 1f) > 0.01f) Issues.Add("rot-unnormalised", qn.ToString());
                    if (s.alive && s.pos.magnitude > G.W.arenaRadius * 1.25f && !s.isPlayer) Issues.Add("out-of-arena", s.cls + " r=" + s.pos.magnitude.ToString("F0"));
                    if (s.spawn01 < 0f || s.spawn01 > 1f || s.throttle01 < 0f || s.throttle01 > 1f) Issues.Add("range01", s.spawn01 + " " + s.throttle01);
                    float sp = s.vel.magnitude; ClassStats cs = Tables.Stats(s.cls);
                    if (s.alive && sp > cs.boostSpeed * 1.5f + 60f) Issues.Add("overspeed", s.cls + " " + sp.ToString("F0"));
                }
            }
            for (int i = 0; i < G.W.shotCount; i++) { var sh = G.W.shots[i]; if (float.IsNaN(sh.pos.x + sh.vel.x + sh.life)) Issues.Add("shot-nan", ""); }
            foreach (var m in G.W.missiles) { if (!m.alive) Issues.Add("dead-missile-listed", ""); if (float.IsNaN(m.pos.x + m.vel.x)) Issues.Add("missile-nan", ""); }
        }

        static int Count(Team t, bool capital) { int n = 0; foreach (var s in G.W.ships) if (s.alive && s.team == t && s.capital == capital) n++; return n; }

        // ───────── scenarios ─────────
        static void ShimTest()
        {
            Console.WriteLine("== shim sanity ==");
            var rng = new Rng(3);
            float worst = 0f;
            for (int i = 0; i < 1000; i++)
            {
                Vector3 f = rng.OnSphere(), u = rng.OnSphere();
                Quaternion q = Quaternion.LookRotation(f, u);
                worst = Math.Max(worst, (q * Vector3.forward - f).magnitude);
                Vector3 r = Vector3.Cross(u, f).normalized;
                worst = Math.Max(worst, (q * Vector3.right - r).magnitude);
                Quaternion a = Quaternion.AngleAxis(37f, f);
                worst = Math.Max(worst, Math.Abs(Vector3.Angle(a * u, u) - Vector3.Angle(a * u, u)));
            }
            Vector3 rr = Quaternion.AngleAxis(90f, Vector3.forward) * Vector3.right;
            Console.WriteLine("  LookRotation error max " + worst.ToString("E2") + "; AngleAxis(90,fwd)*right = " + rr + " (Unity: (0,1,0))");
        }

        static void Duel(int runs)
        {
            Console.WriteLine("== duel: 1 AI fighter vs 1 AI fighter, head-on start 1500 m, no capitals (" + runs + " runs) ==");
            var times = new List<float>(); var ttks = new List<float>(); int timeouts = 0, extends = 0;
            for (int r = 0; r < runs; r++)
            {
                Reset(100 + r, 0);
                craft.Spawn(Team.Blue, ShipClass.Fighter, new Vector3(0, 0, -750), Quaternion.identity, null, 0, false);
                craft.Spawn(Team.Red, ShipClass.Fighter, new Vector3(0, 30, 750), Quaternion.LookRotation(Vector3.back), null, 0, false);
                float dt = 1f / 60f; bool done = false;
                for (int f = 0; f < 60 * 90 && !done; f++)
                {
                    G.Time += dt; craft.Tick(dt); shots.Tick(dt); CheckWorld();
                    if (battle.craftDeaths > 0) { times.Add(G.Time); done = true; }
                }
                if (!done) timeouts++;
                ttks.AddRange(battle.ttk);
            }
            times.Sort(); ttks.Sort();
            Console.WriteLine("  time to first kill: median " + Med(times).ToString("F1") + " s, p25 " + Pct(times, 0.25f).ToString("F1") + ", p75 " + Pct(times, 0.75f).ToString("F1") + ", timeouts(90 s) " + timeouts + "/" + runs);
            Console.WriteLine("  first hit → kill: median " + Med(ttks).ToString("F2") + " s, p25 " + Pct(ttks, 0.25f).ToString("F2") + ", p75 " + Pct(ttks, 0.75f).ToString("F2"));
        }

        static void Strike(bool defenders, bool flakOn)
        {
            Console.WriteLine("== strike: 4 Blue bombers (1 squadron) vs a Red cruiser " + (flakOn ? " with point-defence flak" : " with NO flak") + (defenders ? ", + 2 Red interceptors vs 2 Blue escort fighters" : "") + " ==");
            var dDown = new List<float>(); var dLaunch = new List<float>();
            float sumFrac = 0f; int runs = 6, lost = 0, released = 0, hits = 0, downed = 0;
            for (int r = 0; r < runs; r++)
            {
                Reset(300 + r, 1);
                Ship cru = fleet.Make(Team.Red, ShipClass.Cruiser, Vector3.zero, Quaternion.LookRotation(Vector3.right), "Target");
                fx.probe = cru;
                fleet.mains = false; fleet.flak = flakOn;
                for (int i = 0; i < 4; i++) craft.Spawn(Team.Blue, ShipClass.Bomber, new Vector3(i * 40f, 200f, -4200f), Quaternion.identity, null, 1, false);
                if (defenders)
                {
                    for (int i = 0; i < 2; i++) craft.Spawn(Team.Blue, ShipClass.Fighter, new Vector3(i * 40f, 350f, -4400f), Quaternion.identity, null, 2, false);
                    for (int i = 0; i < 2; i++) craft.Spawn(Team.Red, ShipClass.Interceptor, cru.ToWorld(Vector3.zero), Quaternion.identity, cru, 3, false);
                }
                float dt = 1f / 60f; float ehp0 = cru.hull + cru.shield;
                for (int f = 0; f < 60 * 75; f++) { G.Time += dt; fleet.Tick(dt); craft.Tick(dt); shots.Tick(dt); CheckWorld(); }
                float frac = 1f - (cru.hull + cru.shield) / ehp0;
                sumFrac += frac; released += craft.torpedoesReleased; hits += battle.torpHits; downed += shots.torpedoesDowned;
                dDown.AddRange(fx.downDist); dLaunch.AddRange(fx.launchDist);
                int bl = 0; foreach (var k in battle.kills) if (k.Key.EndsWith("Bomber")) bl += k.Value; lost += bl;
            }
            Console.WriteLine("  cruiser hull+shield lost: avg " + (sumFrac / runs * 100f).ToString("F0") + "%  | torpedoes released " + released + ", hit " + hits + ", shot down " + downed + " | bombers lost " + lost + "/" + (runs * 4) + " (" + runs + " runs, 75 s each)");
            dDown.Sort(); dLaunch.Sort();
            Console.WriteLine("  torpedo launch distance from cruiser centre: median " + Med(dLaunch).ToString("F0") + " m; downed at median " + Med(dDown).ToString("F0") + " m (p10 " + Pct(dDown, 0.1f).ToString("F0") + ", p90 " + Pct(dDown, 0.9f).ToString("F0") + ")");
        }

        static void Docking()
        {
            Reset(77, 1);
            Ship home = fleet.Make(Team.Blue, ShipClass.Cruiser, new Vector3(0, 0, -3500), Quaternion.identity, "Home");
            Ship tgt = fleet.Make(Team.Red, ShipClass.Cruiser, new Vector3(0, 0, 1500), Quaternion.LookRotation(Vector3.right), "Target");
            fleet.flak = false; fleet.mains = false;
            for (int i = 0; i < 4; i++) craft.Spawn(Team.Blue, ShipClass.Bomber, Vector3.zero, Quaternion.identity, home, 1, false);
            float dt = 1f / 60f; float glow = 0f;
            for (int f = 0; f < 60 * 150; f++) { G.Time += dt; fleet.Tick(dt); craft.Tick(dt); shots.Tick(dt); CheckWorld(); foreach (var g in home.hangarGlow) glow = Math.Max(glow, g); }
            Console.WriteLine("== docking: 4 bombers from a carrier, unopposed: torpedoes released " + craft.torpedoesReleased + ", hits " + battle.torpHits + ", docked " + battle.docked + "/4 (CraftDocked calls), crashes " + craft.crashes + ", hangarGlow bumped " + (glow > 0f));
        }

        static void Battle(float seconds, int mission, bool perf, int load, int missiles)
        {
            if (!quiet) Console.WriteLine("== battle: mission " + mission + ", " + seconds + " s" + (perf ? ", perf load " + load + " shots / " + missiles + " missiles" : "") + " ==");
            Reset(seedOverride >= 0 ? seedOverride : 7 + mission, mission);
            var bot = new PlayerBot();
            fleet.dummyLoad = load; fleet.dummyMissiles = missiles;
            Quaternion toRed = flip ? Quaternion.LookRotation(Vector3.back) : Quaternion.identity, toBlue = flip ? Quaternion.identity : Quaternion.LookRotation(Vector3.back);
            Team TA = swapTeams ? Team.Red : Team.Blue, TB = swapTeams ? Team.Blue : Team.Red;
            Ship bFlag = fleet.Make(TA, ShipClass.Battleship, F(0, 0, -3000), toRed, "Yamato");
            Ship bc1 = fleet.Make(TA, ShipClass.Cruiser, F(-900, 80, -2800), toRed, "Mogami");
            Ship bc2 = fleet.Make(TA, ShipClass.Cruiser, F(900, -80, -2800), toRed, "Tone");
            fleet.Make(TA, ShipClass.Frigate, F(-1600, 0, -2500), toRed, "Yukikaze");
            fleet.Make(TA, ShipClass.Frigate, F(1600, 0, -2500), toRed, "Shigure");
            Ship rFlag = fleet.Make(TB, ShipClass.Battleship, F(0, 0, 3000), toBlue, "Iowa");
            Ship rc1 = fleet.Make(TB, ShipClass.Cruiser, F(-900, -60, 2800), toBlue, "Baltimore");
            Ship rc2 = fleet.Make(TB, ShipClass.Cruiser, F(900, 60, 2800), toBlue, "Hood");
            fleet.Make(TB, ShipClass.Frigate, F(-1700, 0, 2500), toBlue, "Fletcher");
            if (!symmetric) fleet.Make(TB, ShipClass.Frigate, F(0, 300, 2400), toBlue, "Gearing");
            fleet.Make(TB, ShipClass.Frigate, F(1700, 0, 2500), toBlue, "Sumner");
            G.W.flagship = swapTeams ? rFlag : bFlag; G.W.enemyFlagship = swapTeams ? bFlag : rFlag;
            battle.focusBlue = noFocus ? null : rc1;
            if (noCaps) { fleet.flak = false; fleet.mains = false; }
            int sq = 1;
            Ship[] bCar = { bFlag, bc1, bc2 }, rCar = { rFlag, rc1, rc2 };
            for (int tt = 0; tt < 2; tt++)
            {
                int t = redFirst ? 1 - tt : tt;
                Ship[] car = t == 0 ? bCar : rCar; Team team = t == 0 ? TA : TB;
                for (int k = 0; k < 4; k++) { for (int i = 0; i < 6; i++) craft.Spawn(team, ShipClass.Fighter, Vector3.zero, Quaternion.identity, car[k % 3], sq, false); sq++; }
                for (int k = 0; k < 2; k++) { for (int i = 0; i < 6; i++) craft.Spawn(team, ShipClass.Interceptor, Vector3.zero, Quaternion.identity, car[k % 3], sq, false); sq++; }
                for (int k = 0; k < 3; k++) { for (int i = 0; i < 4; i++) craft.Spawn(team, ShipClass.Bomber, Vector3.zero, Quaternion.identity, car[(k + 1) % 3], sq, false); sq++; }
            }
            float dt = 1f / 60f;
            var swC = new Stopwatch(); var swS = new Stopwatch();
            var craftMs = new List<double>(); var shotMs = new List<double>();
            int frames = (int)(seconds * 60f), maxShots = 0, maxMissiles = 0, maxCraft = 0, maxOnPlayer = 0, playerSpawns = 0;
            double onPlayerSum = 0; int onPlayerFrames = 0;
            float playerDeadT = 0f; float resolvedAt = -1f;
            long gc0 = GC.CollectionCount(0); long alloc0 = 0;
            for (int f = 0; f < frames; f++)
            {
                G.Time += dt;
                // player: launch at t=4 s, relaunch 6 s after death
                Ship pl = G.W.player;
                if (!noPlayer && (pl == null || !pl.alive) && bFlag.alive && G.Time > 4f)
                {
                    playerDeadT += dt;
                    if (pl == null || playerDeadT > 6f)
                    {
                        playerDeadT = 0f; playerSpawns++;
                        G.W.player = craft.Spawn(Team.Blue, ShipClass.Fighter, Vector3.zero, Quaternion.identity, bFlag, 0, true);
                        G.W.mode = PlayerMode.Launching; G.W.aimDir = G.W.player.Forward;
                    }
                }
                if (G.W.player != null && G.W.player.alive && G.W.player.spawn01 >= 1f) G.W.mode = PlayerMode.Fighter;
                bot.Drive(input, dt);
                fleet.Tick(dt);
                long a0 = GC.GetAllocatedBytesForCurrentThread();
                swC.Restart(); craft.Tick(dt); swC.Stop();
                swS.Restart(); shots.Tick(dt); swS.Stop();
                if (f > 600) alloc0 += GC.GetAllocatedBytesForCurrentThread() - a0;
                if (f > 600) { craftMs.Add(swC.Elapsed.TotalMilliseconds); shotMs.Add(swS.Elapsed.TotalMilliseconds); }
                CheckWorld();
                int nc = 0, onP = 0; foreach (var s in G.W.ships) if (!s.capital && s.alive) { nc++; if (G.W.player != null && s.target == G.W.player && s.team == Team.Red) onP++; }
                maxCraft = Math.Max(maxCraft, nc); maxShots = Math.Max(maxShots, G.W.shotCount); maxMissiles = Math.Max(maxMissiles, G.W.missiles.Count);
                if (G.W.player != null && G.W.player.alive) { maxOnPlayer = Math.Max(maxOnPlayer, onP); onPlayerSum += onP; onPlayerFrames++; }
                if (resolvedAt < 0f && G.Time > 20f && (CountCraft(Team.Blue, true) == 0 || CountCraft(Team.Red, false) == 0)) resolvedAt = G.Time;
                if (!perf && !quiet && (f % (60 * 30) == 0 || (G.Time < 90f && f % (60 * 10) == 0)))
                    Console.WriteLine("  t=" + G.Time.ToString("F0").PadLeft(3) + "s  craft B/R " + CountCraft(Team.Blue, false) + "/" + CountCraft(Team.Red, false) +
                        "  capitals B/R " + Count(Team.Blue, true) + "/" + Count(Team.Red, true) + "  shots " + G.W.shotCount + "  missiles " + G.W.missiles.Count +
                        "  flagship B " + Pct01(bFlag) + " R " + Pct01(rFlag));
            }
            long allocBytes = alloc0;
            lastB = CountCraft(Team.Blue, false); lastR = CountCraft(Team.Red, false);
            if (quiet) return;
            craftMs.Sort(); shotMs.Sort();
            Console.WriteLine("  peak: craft " + maxCraft + ", shots " + maxShots + ", missiles " + maxMissiles);
            Console.WriteLine("  SmallCraft.Tick ms: avg " + Avg(craftMs).ToString("F3") + "  p99 " + Pct(craftMs, 0.99f).ToString("F3") + "  max " + craftMs[craftMs.Count - 1].ToString("F3"));
            Console.WriteLine("  Shots.Tick ms:      avg " + Avg(shotMs).ToString("F3") + "  p99 " + Pct(shotMs, 0.99f).ToString("F3") + "  max " + shotMs[shotMs.Count - 1].ToString("F3"));
            Console.WriteLine("  managed allocation inside SmallCraft.Tick+Shots.Tick after warm-up: " + allocBytes + " bytes over " + (frames - 600) + " frames");
            if (perf) return;
            battle.ttk.Sort();
            Console.WriteLine("  deaths: craft " + battle.craftDeaths + " (crashes into hulls " + battle.crashDeaths + " = " + (battle.craftDeaths > 0 ? (100f * battle.crashDeaths / battle.craftDeaths).ToString("F1") : "0") + "%), capitals " + battle.capitalDeaths + ", docked " + battle.docked);
            Console.WriteLine("  craft first-hit→kill (lasers): median " + Med(battle.ttk).ToString("F2") + " s, p25 " + Pct(battle.ttk, 0.25f).ToString("F2") + ", p75 " + Pct(battle.ttk, 0.75f).ToString("F2") + " (n=" + battle.ttk.Count + ")");
            battle.bomberDeathDist.Sort();
            Console.WriteLine("  bombers killed: " + battle.bomberDeathDist.Count + ", distance to nearest enemy capital at death: median " + Med(battle.bomberDeathDist).ToString("F0") + " m; craft killed by missiles " + battle.missileKills);
            Console.WriteLine("  torpedoes released " + craft.torpedoesReleased + ", hits " + battle.torpHits + " (" + battle.torpDamage.ToString("F0") + " dmg), shot down " + shots.torpedoesDowned + "; AI missiles fired " + craft.aiMissilesFired + ", missile hits " + shots.missileHits);
            Console.WriteLine("  player: spawns " + playerSpawns + ", kills " + battle.playerKills + ", deaths " + battle.playerDeaths + ", hits taken " + battle.hitsOnPlayer + " (" + battle.dmgOnPlayer.ToString("F0") + " dmg), hull bumps " + craft.playerBumps + ", dodges " + bot.dodges + ", missiles " + bot.missiles + ", torpedoes " + bot.torpedoes);
            Console.WriteLine("  Red craft targeting the player: avg " + (onPlayerFrames > 0 ? onPlayerSum / onPlayerFrames : 0).ToString("F2") + ", max " + maxOnPlayer + " (cap " + (2 + Math.Min(4, mission) / 2) + ")");
            Console.WriteLine("  resolved (one side's craft gone) at " + (resolvedAt < 0f ? "— (not within run)" : resolvedAt.ToString("F0") + " s"));
            var keys = new List<string>(battle.kills.Keys); keys.Sort();
            Console.Write("  kills:"); foreach (var k in keys) Console.Write(" " + k + "=" + battle.kills[k]); Console.WriteLine();
            Console.Write("  cockpit sfx:"); foreach (var k in audio.counts) Console.Write(" " + k.Key + "=" + k.Value); Console.WriteLine();
            Console.WriteLine("  lasers fired B/R " + fx.lasers[0] + "/" + fx.lasers[1] + ", hits on craft B/R " + fx.laserHits[0] + "/" + fx.laserHits[1]);
            Console.WriteLine("  fx: muzzle " + fx.muzzle + ", impact " + fx.impact + " (shield " + fx.impactShield + "), missile launch " + fx.launch + ", missile impact " + fx.mimpact + ", explosion " + fx.explosion + ", shake " + fx.shake + ", pool overwrites " + shots.dropped);
        }

        static void Mirror(bool swap, int seed)
        {
            Reset(500 + seed, 2);
            float zb = swap ? 2500f : -2500f;
            Quaternion qb = swap ? Quaternion.LookRotation(Vector3.back) : Quaternion.identity, qr = swap ? Quaternion.identity : Quaternion.LookRotation(Vector3.back);
            int sq = 1;
            for (int t = 0; t < 2; t++)
            {
                Team team = (Team)t; float z = t == 0 ? zb : -zb; Quaternion q = t == 0 ? qb : qr;
                for (int k = 0; k < 2; k++) { for (int i = 0; i < 6; i++) craft.Spawn(team, ShipClass.Fighter, new Vector3(k * 600f - 300f + i * 30f, i * 8f, z), q, null, sq, false); sq++; }
                for (int i = 0; i < 6; i++) craft.Spawn(team, ShipClass.Interceptor, new Vector3(i * 30f, 200f, z), q, null, sq, false); sq++;
            }
            float dt = 1f / 60f;
            for (int f = 0; f < 60 * 120; f++) { G.Time += dt; craft.Tick(dt); shots.Tick(dt); CheckWorld(); if (CountCraft(Team.Blue, true) == 0 || CountCraft(Team.Red, true) == 0) break; }
            mirrorB += CountCraft(Team.Blue, true); mirrorR += CountCraft(Team.Red, true); mirrorT += G.Time;
        }
        static int mirrorB, mirrorR; static float mirrorT;

        static int CountCraft(Team t, bool includePlayer) { int n = 0; foreach (var s in G.W.ships) if (s.alive && s.team == t && !s.capital && (includePlayer || !s.isPlayer)) n++; return n; }
        static string Pct01(Ship s) => s.alive ? ((s.hull + s.shield) / (s.maxHull + s.maxShield) * 100f).ToString("F0") + "%" : "dead";
        static float Med(List<float> l) => l.Count == 0 ? float.NaN : l[l.Count / 2];
        static float Pct(List<float> l, float p) => l.Count == 0 ? float.NaN : l[Math.Min(l.Count - 1, (int)(l.Count * p))];
        static double Pct(List<double> l, float p) => l.Count == 0 ? double.NaN : l[Math.Min(l.Count - 1, (int)(l.Count * p))];
        static double Avg(List<double> l) { double s = 0; foreach (var v in l) s += v; return l.Count > 0 ? s / l.Count : 0; }

        static int Main(string[] args)
        {
            string sc = args.Length > 0 ? args[0] : "all";
            foreach (var a in args) { if (a == "-noplayer") noPlayer = true; if (a == "-nofocus") noFocus = true; if (a == "-nocaps") noCaps = true; if (a == "-flip") flip = true; if (a == "-redfirst") redFirst = true; }
            try
            {
                if (sc == "all" || sc == "shim") ShimTest();
                if (sc == "all" || sc == "duel") Duel(40);
                if (sc == "all" || sc == "mirror")
                {
                    for (int sw = 0; sw < 2; sw++)
                    {
                        mirrorB = mirrorR = 0; mirrorT = 0f;
                        for (int k = 0; k < 8; k++) Mirror(sw == 1, k);
                        Console.WriteLine("== mirror furball 18 v 18, equal skill, Blue starts at " + (sw == 1 ? "+z" : "-z") + " (8 runs): survivors B " + mirrorB + " R " + mirrorR + ", avg end " + (mirrorT / 8f).ToString("F0") + " s");
                    }
                }
                if (sc == "balance")
                {
                    noPlayer = true; noFocus = true; noCaps = true; quiet = true; symmetric = true;
                    int faW = 0, fbW = 0, bw = 0, rw = 0, bs = 0, rs = 0, lzB = 0, lzR = 0, lhB = 0, lhR = 0;
                    for (int k = 0; k < 16; k++)
                    {
                        seedOverride = 1000 + k * 13; redFirst = (k & 1) == 1; flip = (k & 2) == 2; swapTeams = (k & 4) == 4;
                        Battle(90f, 2, false, 0, 0);
                        lzB += fx.lasers[0]; lzR += fx.lasers[1]; lhB += fx.laserHits[0]; lhR += fx.laserHits[1];
                        bs += lastB; rs += lastR; if (lastB > lastR) bw++; else if (lastR > lastB) rw++;
                        int fa = swapTeams ? lastR : lastB, fb = swapTeams ? lastB : lastR; if (fa > fb) faW++; else if (fb > fa) fbW++;
                    }
                    Console.WriteLine("  lasers fired B/R " + lzB + "/" + lzR + ", craft hits B/R " + lhB + "/" + lhR);
                    Console.WriteLine("  by fleet: fleet A (first-defined, Blue-side setup) wins " + faW + ", fleet B wins " + fbW);
                    Console.WriteLine("== balance: 16 symmetric-ish battles (mission 2, no capital weapons, alternating spawn order and side), 90 s: wins B " + bw + " R " + rw + ", survivors B " + bs + " R " + rs);
                }
                if (sc == "all" || sc == "dock") Docking();
                if (sc == "all" || sc == "strike") { Strike(false, false); Strike(false, true); Strike(true, true); }
                if (sc == "all" || sc == "battle") { Battle(300f, 0, false, 0, 0); Battle(240f, 4, false, 0, 0); if (noCaps) { Battle(120f, 2, false, 0, 0); } }
                if (sc == "all" || sc == "perf") Battle(60f, 2, true, 2000, 40);
            }
            catch (Exception e) { Console.WriteLine("EXCEPTION " + e); return 1; }
            Console.WriteLine("== issues ==");
            if (Issues.Kinds.Count == 0) Console.WriteLine("  none");
            foreach (var k in Issues.Kinds) Console.WriteLine("  " + k.Key + " x" + k.Value);
            foreach (var s in Issues.First) Console.WriteLine("    " + s);
            return Issues.Kinds.Count == 0 ? 0 : 2;
        }
    }
}
