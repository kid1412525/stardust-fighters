// Capital ships and everything around them: fleet AI, manoeuvring, collision avoidance, main batteries, point defence,
// shields, damage and turret destruction, hangars and squadrons, reinforcement waves, focus targets, victory / defeat.
// Small craft flight and all projectiles belong to SmallCraft / Shots; this class only spawns craft and fires shots.
using System.Collections.Generic;
using UnityEngine;

namespace Star
{
    public sealed class Squad
    {
        public int id;
        public Team team;
        public ShipClass cls;
        public Cap cap;
        public readonly List<Ship> members = new List<Ship>(8);
        public int pending;
        public float spawnT;
        public int Alive()
        {
            int n = 0;
            for (int i = 0; i < members.Count; i++) if (members[i] != null && members[i].alive) n++;
            return n;
        }
    }

    /// <summary>Logic-side state of one capital ship (the Ship object is the shared data).</summary>
    public sealed class Cap
    {
        public Ship s;
        public Team team;
        public ShipLayout layout;
        public ClassStats st;
        public int index;
        public float maxSpeed, accel, turnDeg;
        public float speed, want01 = 0.6f;
        // player control (flagship in Command mode)
        public float ordered01 = 0.35f, playerYaw, yawRate;
        // AI
        public Ship target;
        public float retargetT;
        public int side = 1;
        public float prefRange, prefY, bestBearing = 90f, tiltBias;
        public Vector3 slot;             // formation offset (Blue escorts, flagship space)
        public bool escort, key, flag, retreat;
        public float mainGate;           // ripple: next time any main turret of this ship may fire
        public float outT;
        // turrets (parallel to s.turrets)
        public int n, mainCount, topMains, ventralMains;
        public Ship[] tShip;
        public Missile[] tMis;
        public int[] tAim;               // >= 0 hull sphere index, < 0: -(turret index + 1) on tShip
        public float[] tAcq, tReload, tDamage, tRange, tCosArc, tTraverse, burstT;
        public int[] burstLeft;
        // hangars
        public int hangars;
        public readonly int[] reserve = new int[3];
        public readonly int[] reserveMax = new int[3];
        public readonly float[] launchCd = new float[3];
        public readonly float[] launchCdMax = new float[3];
        public float doctrineT;
        public Squad launching;
        // nearby threats
        public readonly List<Ship> nearCraft = new List<Ship>(48);
        public readonly List<Missile> nearMis = new List<Missile>(24);
        public float nearT;
        public Ship nearestEnemyCap;
        public float nearestEnemyCapDist = 1e9f;
        // warp-in
        public bool warping;
        public Vector3 warpFrom, warpTo;
        public float lastShieldDownT = -99f;
        public bool wasShieldUp = true;
    }

    public sealed class Battle : IBattle
    {
        // ───────────── tuning ─────────────
        public const int MaxCapitals = 12;
        public const float MainDamageScale = 0.42f;      // global main-battery damage factor (balance)
        public const float WarpTime = 1.8f, WarpDistance = 2600f;
        public const float SalvoCooldown = 30f, SalvoBonus = 1.5f;
        public const float TorpedoVsCapital = 0.75f, AaVsCapital = 0.5f;
        public const float FlagHullBonus = 1.3f, FlagShieldBonus = 1.2f;
        public const float HeroTorpedo = 1.6f, HeroGunVsTurret = 2.5f;      // the player's fighter vs capitals
        public const float PdVsPlayerSpread = 1.7f;                          // flak dispersion multiplier against the player's fighter   // the player's flagship is the toughest hull in the fleet
        public const float ShieldRegenDelay = 4.5f, ShieldRegenRate = 0.045f;  // fraction of max per second
        public const float CraftShieldDelay = 3f, CraftShieldRate = 0.2f;
        static readonly float[] SquadBaseCd = { 22f, 18f, 30f };
        static readonly ShipClass[] SquadClass = { ShipClass.Fighter, ShipClass.Interceptor, ShipClass.Bomber };

        // ───────────── state ─────────────
        public MissionDef Def;
        public int MissionIndex;
        public readonly List<Cap> Caps = new List<Cap>(16);
        readonly Dictionary<Ship, Cap> capOf = new Dictionary<Ship, Cap>(32);
        public readonly List<Squad> Squads = new List<Squad>(64);
        public bool Active, Over, Victory, ResultDue, Contact;
        public float Time, OverT;
        public Ship FocusBlue, FocusRed;
        public Ship Decisive;
        public int Score, PlayerKills, EnemyCraftDown, EnemyCapitalsDown, CraftLost, CapitalsLost, BlueCapitalKills;
        public int RedCapLost, CapitalKillsTotal;
        public float LastCapitalKillTime = -99f;
        public bool FlagCritical, FlagCriticalEvent, EnemyFlagAppearedEvent;
        public int PlayerCraftDeaths;
        public bool PlayerCraftDied;    // set when the player's fighter dies (Game consumes it)
        public int MainShotsFired, PlayerMainShots, SalvosFired, SquadsLaunchedByPlayer, FlakFired;
        // player orders (set by PlayerCtl every frame)
        public bool PlayerFire;
        public Vector3 PlayerAimPoint;
        public Ship PlayerAimShip;
        public float CmdThrottle, CmdTurn;
        public float SalvoCd;
        public bool GodMode;
        // fleet stats (refreshed every frame)
        public readonly int[] LiveCraft = new int[2];
        public readonly int[,] LiveByClass = new int[2, 3];
        public readonly int[] LiveCapitals = new int[2];
        public readonly int[] ThreatBombers = new int[2];   // enemy bombers near this team's capitals
        public readonly Vector3[] Centroid = new Vector3[2];
        public int MaxSimultaneousCaps;

        Rng rng = new Rng(1);
        bool[] waveDone = new bool[0];
        int nextSquadId = 1;
        static int nextShipId = 100000;
        float redFocusT, craftRegenT;
        float lastPlayerHitSfx = -9f;
        int frame;

        public Cap FlagCap => W.flagship != null && capOf.TryGetValue(W.flagship, out Cap c) ? c : null;
        static World W => G.W;

        // ═════════════════════════════ build / teardown ═════════════════════════════
        public void Build(int mission, FleetMods blueMods)
        {
            Clear();
            MissionIndex = Mathf.Clamp(mission, 0, Tables.Missions - 1);
            Def = Missions.Get(MissionIndex);
            rng = new Rng(Def.seed * 31 + 7);
            W.mission = MissionIndex;
            W.seed = Def.seed;
            W.arenaRadius = Def.arena;
            Upgrades.Copy(W.mods[0], blueMods);
            Upgrades.Copy(W.mods[1], Def.redMods);
            waveDone = new bool[Def.waves.Length];

            Quaternion bq = Quaternion.Euler(0f, Missions.BlueYaw, 0f), rq = Quaternion.Euler(0f, Missions.RedYaw, 0f);
            for (int i = 0; i < Def.blue.Length; i++)
            {
                ShipSpawn sp = Def.blue[i];
                Cap c = SpawnCapital(Team.Blue, sp, Missions.BlueBase + bq * sp.offset, bq, false);
                if (sp.flag && W.flagship == null) W.flagship = c.s;
                else { c.escort = true; c.slot = sp.offset; }
            }
            for (int i = 0; i < Def.red.Length; i++)
            {
                ShipSpawn sp = Def.red[i];
                Cap c = SpawnCapital(Team.Red, sp, Missions.RedBase + rq * sp.offset, rq, false);
                if (sp.flag && W.enemyFlagship == null) W.enemyFlagship = c.s;
            }
            if (W.flagship == null && Caps.Count > 0) W.flagship = Caps[0].s;
            Cap fc = FlagCap;
            if (fc != null)
            {
                fc.escort = false;
                fc.s.isPlayer = true;
                fc.s.maxHull *= FlagHullBonus; fc.s.hull = fc.s.maxHull;
                fc.s.maxShield *= FlagShieldBonus; fc.s.shield = fc.s.maxShield;
                fc.ordered01 = 0.35f;
                fc.playerYaw = Missions.BlueYaw;
                fc.speed = fc.maxSpeed * 0.35f;
                // the player's flagship carries the big air group (launches from its own position if the layout has no hangar)
                SetReserve(fc, 0, 12 + 2 * MissionIndex); SetReserve(fc, 1, 8 + 2 * MissionIndex); SetReserve(fc, 2, 8 + 2 * MissionIndex);
                if (fc.hangars == 0) fc.hangars = 1;
            }
            W.player = W.flagship;
            W.mode = PlayerMode.Command;
            Active = true;
        }

        public void Clear()
        {
            Caps.Clear(); capOf.Clear(); Squads.Clear();
            Active = Over = Victory = ResultDue = Contact = false;
            Time = OverT = 0f;
            FocusBlue = FocusRed = null; Decisive = null;
            Score = PlayerKills = EnemyCraftDown = EnemyCapitalsDown = CraftLost = CapitalsLost = BlueCapitalKills = 0;
            RedCapLost = CapitalKillsTotal = 0; LastCapitalKillTime = -99f;
            FlagCritical = FlagCriticalEvent = EnemyFlagAppearedEvent = false;
            PlayerCraftDeaths = 0; PlayerCraftDied = false;
            MainShotsFired = PlayerMainShots = SalvosFired = SquadsLaunchedByPlayer = FlakFired = 0;
            PlayerFire = false; PlayerAimShip = null; CmdThrottle = CmdTurn = 0f; SalvoCd = 0f;
            redFocusT = craftRegenT = 0f;
            nextSquadId = 1; MaxSimultaneousCaps = 0;
            for (int t = 0; t < 2; t++) { LiveCraft[t] = 0; LiveCapitals[t] = 0; ThreatBombers[t] = 0; for (int k = 0; k < 3; k++) LiveByClass[t, k] = 0; }
        }

        void SetReserve(Cap c, int slot, int n) { c.reserve[slot] = n; c.reserveMax[slot] = n; }

        Cap SpawnCapital(Team team, ShipSpawn sp, Vector3 pos, Quaternion rot, bool warp)
        {
            FleetMods m = W.mods[(int)team];
            ClassStats st = Tables.Stats(sp.cls);
            ShipLayout lay = Layouts.Get(team, sp.cls);
            var s = new Ship
            {
                id = nextShipId++, team = team, cls = sp.cls, capital = true, name = sp.name,
                pos = pos, rot = rot, radius = lay != null && lay.radius > 1f ? lay.radius : st.radius,
                maxHull = st.hull * m.capitalHull, maxShield = st.shield * m.capitalShield,
            };
            s.hull = s.maxHull; s.shield = s.maxShield;
            var c = new Cap
            {
                s = s, team = team, layout = lay, st = st, index = Caps.Count,
                maxSpeed = st.speed, accel = Mathf.Max(0.5f, st.accel), turnDeg = st.turnDeg,
                key = sp.key || (team == Team.Red && Def.objective == Objective.DestroyAll), flag = sp.flag,
            };
            c.speed = c.maxSpeed * 0.6f;
            c.side = rng.Chance(0.5f) ? 1 : -1;
            c.prefRange = sp.cls == ShipClass.Frigate ? 1250f : sp.cls == ShipClass.Cruiser ? 1650f : sp.cls == ShipClass.Battleship ? 2000f : 2300f;
            c.prefRange += rng.Range(-150f, 150f);
            c.prefY = pos.y;
            c.retargetT = rng.Range(0f, 1f);
            c.doctrineT = rng.Range(2f, 5f);
            c.nearT = rng.Range(0f, 0.25f);

            // turrets and hangars from the layout, in hardpoint order
            int nt = 0, nh = 0;
            Hardpoint[] pts = lay != null && lay.points != null ? lay.points : new Hardpoint[0];
            for (int i = 0; i < pts.Length; i++)
            {
                if (pts[i].kind == HpKind.MainGun || pts[i].kind == HpKind.Turret) nt++;
                else if (pts[i].kind == HpKind.Hangar) nh++;
            }
            s.turrets = new Turret[nt];
            s.hangarGlow = new float[nh];
            c.hangars = nh;
            c.n = nt;
            c.tShip = new Ship[nt]; c.tMis = new Missile[nt]; c.tAim = new int[nt];
            c.tAcq = new float[nt]; c.tReload = new float[nt]; c.tDamage = new float[nt]; c.tRange = new float[nt];
            c.tCosArc = new float[nt]; c.tTraverse = new float[nt]; c.burstT = new float[nt]; c.burstLeft = new int[nt];
            int k = 0;
            for (int i = 0; i < pts.Length; i++)
            {
                Hardpoint hp = pts[i];
                if (hp.kind != HpKind.MainGun && hp.kind != HpKind.Turret) continue;
                float size = Mathf.Max(0.1f, hp.size);
                var t = new Turret
                {
                    kind = hp.kind, localPos = hp.pos, localUp = SafeDir(hp.up, Vector3.up), arcDeg = hp.arcDeg, size = size,
                };
                Vector3 f = hp.fwd - t.localUp * Vector3.Dot(hp.fwd, t.localUp);
                t.localFwd = SafeDir(f, Mathf.Abs(t.localUp.z) < 0.9f ? Vector3.forward : Vector3.right);
                t.aimDir = rot * t.localFwd;
                c.tCosArc[k] = t.arcDeg >= 179.9f ? -2f : Mathf.Cos(t.arcDeg * Mathf.Deg2Rad);
                if (hp.kind == HpKind.MainGun)
                {
                    c.mainCount++;
                    if (t.localUp.y >= 0f) c.topMains++; else c.ventralMains++;
                    t.maxHp = Mathf.Max(300f, 1800f * size);
                    c.tReload[k] = Mathf.Clamp(2.5f + (size - 0.3f) / 0.7f * 4.5f, 2f, 9f);
                    c.tDamage[k] = Tables.MainDamage * Mathf.Pow(size, 1.5f) * MainDamageScale;
                    c.tRange[k] = Mathf.Min(3600f, 2400f + 1400f * size);
                    c.tTraverse[k] = Mathf.Clamp(50f - 20f * size, 22f, 48f);
                    t.cooldown = rng.Range(0.4f, c.tReload[k]);
                }
                else
                {
                    t.maxHp = 220f * size;
                    c.tReload[k] = size >= 1.6f ? 1.8f : 1.15f;
                    c.tDamage[k] = Tables.FlakDamage * Mathf.Pow(size, 1.6f);
                    c.tRange[k] = 760f * (1f + 0.35f * (size - 1f));
                    c.tTraverse[k] = size >= 1.6f ? 75f : 150f;
                    t.cooldown = rng.Range(0f, 1f);
                }
                t.hp = t.maxHp;
                c.tAcq[k] = rng.Range(0f, 0.5f);
                s.turrets[k] = t;
                k++;
            }
            c.tiltBias = c.topMains > c.ventralMains ? 1.5f : c.ventralMains > c.topMains ? -1.5f : 0f;
            c.bestBearing = BestBearing(c);

            // hangar reserves (craft count) by class; the player's flagship is overridden by Build
            if (nh > 0)
            {
                float mul = team == Team.Red ? Def.redReserveMul : 1f;
                int f, ic, b;
                switch (sp.cls)
                {
                    case ShipClass.Frigate: f = 4; ic = 0; b = 0; break;
                    case ShipClass.Cruiser: f = 8; ic = 4; b = 4; break;
                    case ShipClass.Battleship: f = 8; ic = 8; b = 8; break;
                    default: f = 16; ic = 12; b = 16; break;
                }
                if (team == Team.Blue) { f = f / 2; b = sp.cls == ShipClass.Battleship ? 4 : 0; }
                SetReserve(c, 0, Mathf.RoundToInt(f * mul));
                SetReserve(c, 1, Mathf.RoundToInt(ic * mul));
                SetReserve(c, 2, Mathf.RoundToInt(b * mul));
            }
            for (int q = 0; q < 3; q++) { c.launchCdMax[q] = SquadBaseCd[q]; c.launchCd[q] = 0f; }

            if (warp)
            {
                c.warping = true;
                c.warpTo = pos;
                c.warpFrom = pos - (rot * Vector3.forward) * WarpDistance;
                s.pos = c.warpFrom;
                s.spawn01 = 0f;
                c.speed = c.maxSpeed;
            }
            W.ships.Add(s);
            Caps.Add(c);
            capOf[s] = c;
            return c;
        }

        static Vector3 SafeDir(Vector3 v, Vector3 fallback)
        {
            float m = v.magnitude;
            return m > 1e-4f ? v / m : fallback;
        }

        /// <summary>Relative bearing (deg from the bow, 0..180) at which the most main turrets bear (ties → nearest 90°).</summary>
        static float BestBearing(Cap c)
        {
            if (c.mainCount == 0) return 90f;
            float best = 90f; int bestN = -1; float bestTie = 999f;
            for (int a = 20; a <= 160; a += 5)
            {
                float rad = a * Mathf.Deg2Rad;
                int nR = 0, nL = 0;
                Vector3 dR = new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad)), dL = new Vector3(-dR.x, 0f, dR.z);
                for (int i = 0; i < c.n; i++)
                {
                    Turret t = c.s.turrets[i];
                    if (t.kind != HpKind.MainGun) continue;
                    if (BearsLocal(t, c.tCosArc[i], dR)) nR++;
                    if (BearsLocal(t, c.tCosArc[i], dL)) nL++;
                }
                int nn = Mathf.Max(nR, nL);
                float tie = Mathf.Abs(a - 90f);
                if (nn > bestN || (nn == bestN && tie < bestTie)) { bestN = nn; best = a; bestTie = tie; }
            }
            return best;
        }

        static bool BearsLocal(Turret t, float cosArc, Vector3 d)
        {
            float el = Vector3.Dot(d, t.localUp);
            if (el < -0.07f) return false;
            Vector3 p = d - t.localUp * el;
            float pm = p.magnitude;
            if (pm < 1e-4f) return true;
            return cosArc < -1f || Vector3.Dot(p / pm, t.localFwd) >= cosArc - 1e-4f;
        }

        // ═════════════════════════════ IBattle ═════════════════════════════
        public Ship Focus(Team team)
        {
            Ship f = team == Team.Blue ? FocusBlue : FocusRed;
            return f != null && f.alive ? f : null;
        }

        public void SetFocusBlue(Ship s) { FocusBlue = s != null && s.alive && s.team == Team.Red ? s : null; }

        public void CraftDocked(Ship craft)
        {
            if (craft == null) return;
            Cap c = craft.carrier != null && capOf.TryGetValue(craft.carrier, out Cap cc) ? cc : null;
            if (c == null) return;
            int slot = SlotOf(craft.cls);
            if (slot < 0) return;
            c.reserve[slot] = Mathf.Min(c.reserve[slot] + 1, Mathf.Max(c.reserveMax[slot], c.reserve[slot] + 1));
        }

        static int SlotOf(ShipClass cls) { return cls == ShipClass.Fighter ? 0 : cls == ShipClass.Interceptor ? 1 : cls == ShipClass.Bomber ? 2 : -1; }

        public bool Damage(Ship v, float amount, Vector3 hitPos, bool torpedo, Ship attacker)
        {
            if (v == null || !v.alive || v.docked) return false;
            if (!(amount > 0f) || float.IsInfinity(amount)) return false;
            if (attacker != null && attacker.team == v.team) return false;      // no friendly fire
            if (v.spawn01 < (v.capital ? 1f : 0.5f)) return false;                // warping in / still in the hangar
            bool god = GodMode && (v == W.flagship || (v.isPlayer && !v.capital));
            bool attackerCraft = attacker != null && !attacker.capital;
            bool heroCraft = attackerCraft && attacker.isPlayer && v.capital;    // the player's own fighter hits capitals harder
            bool wasShield = v.shield > 0f;

            float hullDmg, toShield;
            if (v.capital)
            {
                if (torpedo) { amount *= TorpedoVsCapital * (heroCraft ? HeroTorpedo : 1f); toShield = amount * 0.35f; hullDmg = amount * 0.65f; }
                else if (attackerCraft) { toShield = amount * (heroCraft ? 0.6f : 0.35f); hullDmg = 0f; }   // lasers / missiles barely scratch a capital
                else { toShield = amount; hullDmg = 0f; }
            }
            else { toShield = amount; hullDmg = 0f; }

            float absorbed = Mathf.Min(v.shield, toShield);
            v.shield -= absorbed;
            hullDmg += toShield - absorbed;
            if (v.shield < 0.01f) v.shield = 0f;
            if (hullDmg > 0f) v.hull -= hullDmg;
            v.lastHitTime = G.Time;
            v.lastHitPos = hitPos;
            v.lastHitShield = hullDmg <= 0f;

            if (v.capital)
            {
                if (attacker != null && attacker.capital) Contact = true;
                Cap c;
                if (capOf.TryGetValue(v, out c))
                {
                    // turret damage near the hit: shields down, or small-craft guns (they strafe the mounts)
                    if (v.shield <= 0f || (attackerCraft && !torpedo))
                        DamageTurrets(c, hitPos, attackerCraft && !torpedo ? amount * (heroCraft ? HeroGunVsTurret : 1f) : amount * (torpedo ? 1.2f : 1f));
                    if (wasShield && v.shield <= 0f) c.lastShieldDownT = G.Time;
                }
                if (v == W.flagship) FlagshipHit(wasShield, hullDmg, amount);
            }
            else if (v.isPlayer && v == W.player) PlayerCraftHit(wasShield, hullDmg);

            if (v.hull <= 0f)
            {
                if (god) { v.hull = 1f; return false; }
                Kill(v, attacker);
                return true;
            }
            return false;
        }

        void FlagshipHit(bool wasShield, float hullDmg, float amount)
        {
            Ship f = W.flagship;
            bool commanding = f.isPlayer && W.mode == PlayerMode.Command;
            if (wasShield && f.shield <= 0f)
            {
                if (commanding) G.Audio?.Sfx(Snd.ShieldDown, 0.9f);
                Radio.Chatter(Chat.FlagShieldDown);
            }
            if (commanding && G.Time - lastPlayerHitSfx > 0.3f && amount >= 40f)
            {
                lastPlayerHitSfx = G.Time;
                G.Audio?.Sfx(hullDmg > 0f ? Snd.PlayerHit : Snd.PlayerShieldHit, hullDmg > 0f ? 0.8f : 0.55f, 0.8f);
            }
            if (hullDmg > 300f) Radio.Chatter(Chat.FlagHit);
            if (!FlagCritical && f.hull < f.maxHull * 0.3f && f.hull > 0f)
            {
                FlagCritical = true;
                FlagCriticalEvent = true;
                G.Audio?.Sfx(Snd.Alarm, 1f);
                Radio.Say(Radio.Comms, "旗艦損傷甚大！ 艦体がもちません、司令！", Team.Blue, true);
            }
        }

        void PlayerCraftHit(bool wasShield, float hullDmg)
        {
            if (G.Time - lastPlayerHitSfx < 0.12f) return;
            lastPlayerHitSfx = G.Time;
            Ship p = W.player;
            if (wasShield && p.shield <= 0f) G.Audio?.Sfx(Snd.ShieldDown, 0.8f);
            else G.Audio?.Sfx(hullDmg > 0f ? Snd.PlayerHit : Snd.PlayerShieldHit, hullDmg > 0f ? 1f : 0.7f);
        }

        void DamageTurrets(Cap c, Vector3 hitPos, float amount)
        {
            Ship s = c.s;
            Turret[] ts = s.turrets;
            for (int i = 0; i < ts.Length; i++)
            {
                Turret t = ts[i];
                if (!t.alive) continue;
                float r = t.kind == HpKind.MainGun ? 40f + 40f * t.size : 20f + 15f * t.size;
                Vector3 wp = s.ToWorld(t.localPos);
                if ((wp - hitPos).sqrMagnitude > r * r) continue;
                t.hp -= amount;
                if (t.hp <= 0f)
                {
                    t.hp = 0f;
                    t.alive = false;
                    t.charge01 = 0f;
                    G.Fx?.Explosion(wp, t.kind == HpKind.MainGun ? 14f + 24f * t.size : 7f + 5f * t.size, s.team);
                    if (s.team == Team.Red) Radio.Chatter(Chat.EnemyTurretDown);
                    else if (s == W.flagship) Radio.Chatter(Chat.OwnTurretLost, s.name);
                }
            }
        }

        void Kill(Ship v, Ship attacker)
        {
            v.alive = false;
            v.deadT = 0f;
            if (v.hull < 0f) v.hull = 0f;
            v.shield = 0f;
            bool byPlayer = attacker != null && attacker.isPlayer;
            if (v.capital)
            {
                CapitalKillsTotal++;
                LastCapitalKillTime = G.Time;
                if (FocusBlue == v) FocusBlue = null;
                if (FocusRed == v) FocusRed = null;
                if (v.team == Team.Red)
                {
                    EnemyCapitalsDown++;
                    RedCapLost++;
                    Score += Tables.Stats(v.cls).score * (byPlayer ? 3 : 2) / 2;
                    if (byPlayer) { PlayerKills++; G.Audio?.Sfx(Snd.KillConfirm, 1f); }
                    if (!Over) Radio.Chatter(byPlayer ? Chat.RedCapitalSunkByPlayer : Chat.RedCapitalSunk, v.name, true);
                }
                else
                {
                    CapitalsLost++;
                    if (v != W.flagship) Radio.Chatter(Chat.BlueCapitalLost, v.name, true);
                }
                Cap c;
                if (capOf.TryGetValue(v, out c)) { c.launching = null; for (int i = 0; i < v.turrets.Length; i++) v.turrets[i].charge01 = 0f; }
            }
            else
            {
                if (v.team == Team.Red)
                {
                    EnemyCraftDown++;
                    Score += Tables.Stats(v.cls).score * (byPlayer ? 3 : 2) / 2;
                    if (byPlayer)
                    {
                        PlayerKills++;
                        G.Audio?.Sfx(Snd.KillConfirm, 0.8f);
                        if (PlayerKills % 5 == 0) Radio.Chatter(Chat.PlayerStreak); else Radio.Chatter(Chat.PlayerKill);
                    }
                }
                else
                {
                    CraftLost++;
                    if (v.isPlayer && v == W.player) { PlayerCraftDied = true; PlayerCraftDeaths++; }
                }
            }
        }

        // ═════════════════════════════ tick ═════════════════════════════
        public void Tick(float dt)
        {
            if (!Active) return;
            frame++;
            Time += dt;
            if (SalvoCd > 0f) SalvoCd = Mathf.Max(0f, SalvoCd - dt);
            Stats();
            if (!Over) Waves();
            if (!Over) UpdateRedFocus(dt);

            for (int i = 0; i < Caps.Count; i++) TickCap(Caps[i], dt);
            Separate();
            for (int i = Caps.Count - 1; i >= 0; i--)
            {
                Cap c = Caps[i];
                if (c.s.alive || c.s.deadT < Tables.CapitalDeathTime) continue;
                W.ships.Remove(c.s);
                capOf.Remove(c.s);
                Caps.RemoveAt(i);
            }
            for (int i = 0; i < Caps.Count; i++) Caps[i].index = i;
            CraftShields(dt);
            PruneSquads();

            if (!Over) CheckOutcome();
            else
            {
                OverT += dt;
                if (OverT >= Tables.CapitalDeathTime) ResultDue = true;
            }
        }

        void Stats()
        {
            for (int t = 0; t < 2; t++) { LiveCraft[t] = 0; LiveCapitals[t] = 0; ThreatBombers[t] = 0; Centroid[t] = Vector3.zero; for (int k = 0; k < 3; k++) LiveByClass[t, k] = 0; }
            List<Ship> ships = W.ships;
            for (int i = 0; i < ships.Count; i++)
            {
                Ship s = ships[i];
                if (!s.alive) continue;
                int t = (int)s.team;
                if (s.capital) { LiveCapitals[t]++; Centroid[t] += s.pos; continue; }
                LiveCraft[t]++;
                int slot = SlotOf(s.cls);
                if (slot >= 0) LiveByClass[t, slot]++;
            }
            for (int t = 0; t < 2; t++) if (LiveCapitals[t] > 0) Centroid[t] /= LiveCapitals[t];
            int total = LiveCapitals[0] + LiveCapitals[1];
            if (total > MaxSimultaneousCaps) MaxSimultaneousCaps = total;

            // bombers threatening each team (within 3.2 km of any of its capitals)
            if ((frame & 7) == 0)
            {
                for (int i = 0; i < ships.Count; i++)
                {
                    Ship b = ships[i];
                    if (!b.alive || b.capital || b.cls != ShipClass.Bomber) continue;
                    int victim = 1 - (int)b.team;
                    for (int j = 0; j < Caps.Count; j++)
                    {
                        Ship c = Caps[j].s;
                        if (!c.alive || (int)c.team != victim) continue;
                        if ((c.pos - b.pos).sqrMagnitude < 3200f * 3200f) { ThreatBombers[victim]++; break; }
                    }
                }
                cachedThreat[0] = ThreatBombers[0]; cachedThreat[1] = ThreatBombers[1];
            }
            else { ThreatBombers[0] = cachedThreat[0]; ThreatBombers[1] = cachedThreat[1]; }
        }
        readonly int[] cachedThreat = new int[2];

        void Waves()
        {
            for (int w = 0; w < Def.waves.Length; w++)
            {
                if (waveDone[w]) continue;
                Wave wv = Def.waves[w];
                if (Time < wv.minTime) continue;
                if (Time < wv.time && RedCapLost < wv.afterRedLosses) continue;
                if (LiveCapitals[0] + LiveCapitals[1] + wv.ships.Length > MaxCapitals) continue;
                SpawnWave(wv);
                waveDone[w] = true;
            }
        }

        public bool WavesPending
        {
            get { for (int i = 0; i < waveDone.Length; i++) if (!waveDone[i]) return true; return false; }
        }

        void SpawnWave(Wave wv)
        {
            Ship bf = W.flagship;
            Vector3 anchor = bf != null ? bf.pos : Missions.BlueBase;
            Vector3 dir;
            if (wv.behindBlue && bf != null)
            {
                Vector3 f = bf.Forward; f.y = 0f;
                dir = -SafeDir(f, Vector3.forward);
            }
            else
            {
                Vector3 toRed = (LiveCapitals[1] > 0 ? Centroid[1] : Missions.RedBase) - anchor;
                toRed.y = 0f;
                dir = SafeDir(toRed, Vector3.forward);
            }
            Vector3 lat = Vector3.Cross(Vector3.up, dir);
            Vector3 centre = anchor + dir * 3500f + lat * wv.side;
            centre.y = Mathf.Clamp(anchor.y + 180f, -900f, 900f);
            Vector3 flat = new Vector3(centre.x, 0f, centre.z);
            float lim = W.arenaRadius - 1300f;
            if (flat.magnitude > lim) { flat = flat.normalized * lim; centre.x = flat.x; centre.z = flat.z; }
            Vector3 face = anchor - centre; face.y = 0f;
            Quaternion rot = Quaternion.LookRotation(SafeDir(face, -dir), Vector3.up);
            for (int i = 0; i < wv.ships.Length; i++)
            {
                ShipSpawn sp = wv.ships[i];
                Vector3 p = centre + rot * sp.offset;
                float r = Layouts.Get(Team.Red, sp.cls).radius;
                for (int tries = 0; tries < 8 && Blocked(p, r); tries++) p += rot * new Vector3(tries % 2 == 0 ? 450f : -900f, 60f, 0f);
                Cap c = SpawnCapital(Team.Red, sp, p, rot, true);
                if (sp.flag) { W.enemyFlagship = c.s; EnemyFlagAppearedEvent = true; }
            }
            if (!string.IsNullOrEmpty(wv.banner)) { G.Ui?.Banner(wv.banner, wv.sub ?? "", 3f); G.Audio?.Sfx(Snd.Banner, 0.8f); }
            if (!string.IsNullOrEmpty(wv.line)) Radio.Say(wv.speaker ?? Radio.Comms, wv.line, Team.Blue, true);
        }

        bool Blocked(Vector3 p, float r)
        {
            for (int i = 0; i < Caps.Count; i++)
            {
                Cap o = Caps[i];
                Vector3 op = o.warping ? o.warpTo : o.s.pos;
                float min = r + o.s.radius + 200f;
                if ((op - p).sqrMagnitude < min * min) return true;
            }
            return false;
        }

        void UpdateRedFocus(float dt)
        {
            redFocusT -= dt;
            if (redFocusT > 0f && FocusRed != null && FocusRed.alive) return;
            redFocusT = 5f;
            Ship flag = W.flagship;
            int escorts = 0;
            Ship nearestEscort = null; float best = float.MaxValue;
            for (int i = 0; i < Caps.Count; i++)
            {
                Cap c = Caps[i];
                if (c.team != Team.Blue || !c.s.alive || c.s == flag || c.warping) continue;
                escorts++;
                float d = (c.s.pos - Centroid[1]).sqrMagnitude;
                if (d < best) { best = d; nearestEscort = c.s; }
            }
            bool late = Time > 240f || escorts <= 1 || (flag != null && flag.hull < flag.maxHull * 0.5f);
            FocusRed = late || nearestEscort == null ? (flag != null && flag.alive ? flag : nearestEscort) : nearestEscort;
        }

        void CheckOutcome()
        {
            Ship f = W.flagship;
            if (f == null || !f.alive) { EndBattle(false, f); return; }
            if (WavesPending) return;
            Ship lastKey = null;
            for (int i = 0; i < Caps.Count; i++)
            {
                Cap c = Caps[i];
                if (c.team != Team.Red || !c.key) continue;
                if (c.s.alive) return;
                if (lastKey == null || c.s.deadT < lastKey.deadT) lastKey = c.s;
            }
            EndBattle(true, lastKey);
        }

        void EndBattle(bool victory, Ship decisive)
        {
            Over = true;
            Victory = victory;
            OverT = 0f;
            Decisive = decisive;
            PlayerFire = false;
            G.Fx?.SlowMo(0.3f, 2.5f);
            if (victory)
            {
                for (int i = 0; i < Caps.Count; i++) if (Caps[i].team == Team.Red && Caps[i].s.alive) Caps[i].retreat = true;
                G.Ui?.Banner("作戦成功", Def.name, 3.2f);
                Radio.Say(Radio.Comms, Def.victoryLine, Team.Blue, true);
                if (LiveCapitals[1] > 1) Radio.Chatter(Chat.EnemyRetreat, null, true);
            }
            else
            {
                G.Ui?.Banner("旗艦〈" + FlagName() + "〉撃沈", "作戦失敗", 3.2f);
                Radio.Say(Radio.Comms, Def.defeatLine, Team.Blue, true);
            }
            G.Audio?.Sfx(Snd.Banner, 1f);
        }

        string FlagName() { return W.flagship != null ? W.flagship.name : "大和"; }

        // ═════════════════════════════ per capital ═════════════════════════════
        void TickCap(Cap c, float dt)
        {
            Ship s = c.s;
            if (!s.alive)
            {
                s.deadT += dt;
                s.vel *= Mathf.Exp(-0.25f * dt);
                s.vel.y -= 1.5f * dt;
                s.pos += s.vel * dt;
                s.rot = s.rot * Quaternion.Euler(0.6f * dt, 0f, (c.index % 2 == 0 ? 2.2f : -2.2f) * dt);
                s.throttle01 = Mathf.Max(0f, s.throttle01 - dt);
                return;
            }
            if (c.warping)
            {
                s.spawn01 = Mathf.Min(1f, s.spawn01 + dt / WarpTime);
                Vector3 old = s.pos;
                s.pos = Vector3.Lerp(c.warpFrom, c.warpTo, M.EaseOut(s.spawn01));
                s.vel = dt > 1e-5f ? (s.pos - old) / dt : s.vel;
                s.throttle01 = 1f;
                if (s.spawn01 >= 1f)
                {
                    c.warping = false;
                    s.spawn01 = 1f;
                    c.speed = c.maxSpeed * 0.7f;
                    s.vel = s.Forward * c.speed;
                }
                return;
            }

            if (s.hangarGlow != null) for (int i = 0; i < s.hangarGlow.Length; i++) s.hangarGlow[i] = Mathf.Max(0f, s.hangarGlow[i] - dt / 1.5f);
            if (G.Time - s.lastHitTime > ShieldRegenDelay && s.shield < s.maxShield)
                s.shield = Mathf.Min(s.maxShield, s.shield + s.maxShield * ShieldRegenRate * W.mods[(int)c.team].shieldRegen * dt);

            c.nearT -= dt;
            if (c.nearT <= 0f) { c.nearT = 0.25f; RefreshNear(c); }
            c.retargetT -= dt;
            if (c.retargetT <= 0f) { c.retargetT = 1.5f + rng.Range(0f, 0.6f); Retarget(c); }
            if (c.target != null && (!c.target.alive || c.target.spawn01 < 1f)) { c.target = null; c.retargetT = 0f; }
            s.target = c.retreat ? null : c.target;

            bool playerHelm = s.isPlayer && W.mode == PlayerMode.Command;
            if (playerHelm) PlayerHelm(c, dt); else AiHelm(c, dt);
            s.vel = s.Forward * c.speed;
            s.pos += s.vel * dt;
            s.throttle01 = Mathf.Clamp01(c.speed / Mathf.Max(1f, c.maxSpeed));
            s.boosting = false;

            Turrets(c, dt, playerHelm && !Over);
            Hangar(c, dt, playerHelm);
        }

        void RefreshNear(Cap c)
        {
            Ship s = c.s;
            c.nearCraft.Clear();
            c.nearMis.Clear();
            float R = s.radius + 1350f, R2 = R * R;
            List<Ship> ships = W.ships;
            for (int i = 0; i < ships.Count; i++)
            {
                Ship o = ships[i];
                if (o.capital || !o.alive || o.team == c.team || o.spawn01 < 1f) continue;
                if ((o.pos - s.pos).sqrMagnitude < R2) c.nearCraft.Add(o);
            }
            List<Missile> ms = W.missiles;
            for (int i = 0; i < ms.Count; i++)
            {
                Missile m = ms[i];
                if (!m.alive || m.team == c.team || m.kind != MissileKind.Torpedo) continue;
                if ((m.pos - s.pos).sqrMagnitude < R2) c.nearMis.Add(m);
            }
            c.nearestEnemyCap = null; c.nearestEnemyCapDist = 1e9f;
            for (int i = 0; i < Caps.Count; i++)
            {
                Cap o = Caps[i];
                if (o.team == c.team || !o.s.alive || o.warping) continue;
                float d = Vector3.Distance(o.s.pos, s.pos);
                if (d < c.nearestEnemyCapDist) { c.nearestEnemyCapDist = d; c.nearestEnemyCap = o.s; }
            }
        }

        void Retarget(Cap c)
        {
            Ship s = c.s;
            Ship focus = Focus(c.team);
            if (focus != null && (focus.spawn01 < 1f || !focus.alive)) focus = null;
            Ship best = null; float bestScore = float.MaxValue, nearest = float.MaxValue;
            for (int i = 0; i < Caps.Count; i++)
            {
                Cap o = Caps[i];
                if (o.team == c.team || !o.s.alive || o.warping) continue;
                float d = Vector3.Distance(o.s.pos, s.pos);
                if (d < nearest) nearest = d;
                float score = d;
                if (o.s.cls == s.cls) score -= 450f;
                if (o.s == c.target) score -= 300f;                  // stick with it
                if (score < bestScore) { bestScore = score; best = o.s; }
            }
            if (focus != null)
            {
                float fd = Vector3.Distance(focus.pos, s.pos);
                if (c.team == Team.Blue ? fd < 6500f : fd < nearest * 1.15f + 300f) best = focus;
            }
            if (best != c.target)
            {
                c.target = best;
                if (best != null)
                {
                    // orbit on the side the target already is on (less turning)
                    Vector3 to = best.pos - s.pos;
                    c.side = Vector3.Dot(to, s.Right) >= 0f ? 1 : -1;
                }
            }
        }

        // ───────────── helm ─────────────
        void PlayerHelm(Cap c, float dt)
        {
            Ship s = c.s;
            c.ordered01 = Mathf.Clamp(c.ordered01 + CmdThrottle * 0.4f * dt, -0.25f, 1f);
            float maxYaw = c.turnDeg * 1.6f;
            float turn = Over ? 0f : CmdTurn;
            // out of bounds for long: steer back on its own
            Vector3 flatPos = new Vector3(s.pos.x, 0f, s.pos.z);
            if (s.pos.magnitude > W.arenaRadius) c.outT += dt; else c.outT = 0f;
            if (c.outT > 5f)
            {
                float want = Mathf.Atan2(-flatPos.x, -flatPos.z) * Mathf.Rad2Deg;
                turn = Mathf.Clamp(Mathf.DeltaAngle(c.playerYaw, want) / 20f, -1f, 1f);
            }
            c.yawRate = M.Damp(c.yawRate, turn * maxYaw, 1.3f, dt);
            c.playerYaw += c.yawRate * dt;
            Vector3 fwd = Quaternion.Euler(0f, c.playerYaw, 0f) * Vector3.forward;
            Vector3 up = Vector3.up;
            Vector3 aim = PlayerAimPoint - s.pos;
            if (aim.sqrMagnitude > 1f) up = TiltToward(up, aim.normalized, c.tiltBias, 18f);
            float roll = c.yawRate / Mathf.Max(0.01f, maxYaw) * 7f;
            up = Quaternion.AngleAxis(-roll, fwd) * up;
            Quaternion target = Quaternion.LookRotation(fwd, up);
            s.rot = M.Damp(s.rot, target, 1.6f, dt);
            float wantSpeed = c.ordered01 * c.maxSpeed;
            c.speed = Mathf.MoveTowards(c.speed, wantSpeed, c.accel * dt);
        }

        /// <summary>Tilt the deck so the target direction d sits at `biasDeg` elevation in the deck frame (heel into the broadside).</summary>
        static Vector3 TiltToward(Vector3 up, Vector3 d, float biasDeg, float maxDeg)
        {
            float el = Mathf.Asin(Mathf.Clamp(Vector3.Dot(d, up), -1f, 1f)) * Mathf.Rad2Deg;
            float a = Mathf.Clamp(biasDeg - el, -maxDeg, maxDeg);
            if (Mathf.Abs(a) < 0.5f) return up;
            if (Mathf.Abs(el) > 70f) return up;
            return a > 0f ? Vector3.RotateTowards(up, d, a * Mathf.Deg2Rad, 0f) : Vector3.RotateTowards(up, -d, -a * Mathf.Deg2Rad, 0f);
        }

        void AiHelm(Cap c, float dt)
        {
            Ship s = c.s;
            Vector3 pos = s.pos;
            Ship tg = c.retreat || Over ? null : c.target;
            Vector3 heading;
            float want;
            if (c.retreat)
            {
                Vector3 away = pos - (LiveCapitals[0] > 0 ? Centroid[0] : Vector3.zero);
                away.y = 0f;
                heading = SafeDir(away, s.Forward);
                want = 1f;
            }
            else if (tg != null)
            {
                Vector3 to = tg.pos - pos;
                Vector3 flat = new Vector3(to.x, 0f, to.z);
                float fd = flat.magnitude;
                Vector3 dirFlat = fd > 1f ? flat / fd : s.Forward;
                float R = c.prefRange + tg.radius * 0.6f;
                if (s == W.flagship) R += 700f;                       // flagship under AI (player flying): stand off
                float err = Mathf.Clamp((fd - R) / 900f, -1f, 1f);
                float bearing = c.bestBearing - err * 55f;
                if (fd > R + 2000f) bearing = Mathf.Lerp(bearing, 8f, Mathf.Clamp01((fd - R - 2000f) / 1500f));
                bearing = Mathf.Clamp(bearing, 0f, 165f);
                heading = Quaternion.AngleAxis(-c.side * bearing, Vector3.up) * dirFlat;
                want = fd > R + 900f ? 1f : fd < R - 500f ? 0.85f : 0.55f;
                if (c.s.cls == ShipClass.Frigate) want = Mathf.Max(want, 0.7f);
            }
            else
            {
                int enemy = 1 - (int)c.team;
                Vector3 goal = LiveCapitals[enemy] > 0 ? Centroid[enemy] : (c.team == Team.Blue ? Missions.RedBase : Missions.BlueBase) * 0.3f;
                Vector3 to = goal - pos; to.y = 0f;
                heading = to.sqrMagnitude > 600f * 600f ? to.normalized : s.Forward;
                want = 0.6f;
            }

            // Blue escorts: loose formation on the flagship while the player commands it
            Ship flag = W.flagship;
            if (c.escort && flag != null && flag.alive && flag.isPlayer && W.mode == PlayerMode.Command && !c.retreat)
            {
                Cap fc = FlagCap;
                float fy = fc != null ? fc.playerYaw : 0f;
                Vector3 slot = flag.pos + Quaternion.Euler(0f, fy, 0f) * c.slot;
                Vector3 toSlot = slot - pos;
                Vector3 flatSlot = new Vector3(toSlot.x, 0f, toSlot.z);
                float ds = flatSlot.magnitude;
                float leash = Mathf.Clamp01((ds - 450f) / 900f);
                if (tg == null || Vector3.Distance(tg.pos, pos) > 4300f) leash = Mathf.Max(leash, 0.85f);
                Vector3 slotDir = ds > 200f ? flatSlot / ds : (Quaternion.Euler(0f, fy, 0f) * Vector3.forward);
                heading = Vector3.Slerp(SafeDir(heading, slotDir), slotDir, leash);
                float catchUp = Mathf.Clamp(fc != null ? fc.speed / c.maxSpeed + ds / 1500f : 0.6f, 0.15f, 1f);
                want = Mathf.Lerp(want, catchUp, leash);
                c.prefY = M.Damp(c.prefY, slot.y, 0.3f, dt);
            }

            // altitude
            float desiredY = c.prefY + (tg != null ? (tg.pos.y - c.prefY) * 0.35f : 0f);
            desiredY = Mathf.Clamp(desiredY, -1400f, 1400f);
            float vy = Mathf.Clamp((desiredY - pos.y) / 900f, -0.2f, 0.2f);

            // arena edge
            Vector3 fp = new Vector3(pos.x, 0f, pos.z);
            float hr = fp.magnitude, edge = W.arenaRadius - 1600f;
            if (hr > edge) heading = Vector3.Slerp(SafeDir(heading, -fp / hr), -fp / hr, Mathf.Clamp01((hr - edge) / 1100f));

            // collision avoidance with every other capital (alive or wreck)
            Vector3 avoid = Avoidance(c, ref want);
            heading = new Vector3(heading.x, 0f, heading.z).normalized + new Vector3(avoid.x, 0f, avoid.z);
            vy += Mathf.Clamp(avoid.y * 0.5f, -0.25f, 0.25f);
            heading.y = 0f;
            heading = SafeDir(heading, s.Forward);
            heading.y = Mathf.Clamp(vy, -0.3f, 0.3f);
            heading = heading.normalized;

            Steer(c, heading, tg, dt);
            c.speed = Mathf.MoveTowards(c.speed, Mathf.Clamp01(want) * c.maxSpeed, c.accel * dt);
        }

        Vector3 Avoidance(Cap c, ref float want)
        {
            Ship s = c.s;
            Vector3 sum = Vector3.zero;
            for (int i = 0; i < Caps.Count; i++)
            {
                Cap o = Caps[i];
                if (o == c || o.warping) continue;
                Vector3 rel = o.s.pos - s.pos;
                float d = rel.magnitude;
                float minSep = s.radius + o.s.radius + 220f;
                if (d > minSep + 2000f || d < 1e-3f) continue;
                Vector3 relVel = o.s.vel - s.vel;
                float rv2 = relVel.sqrMagnitude;
                float tca = rv2 > 1e-3f ? Mathf.Clamp(-Vector3.Dot(rel, relVel) / rv2, 0f, 30f) : 0f;
                Vector3 closest = rel + relVel * tca;
                float dc = closest.magnitude;
                if (dc < minSep + 160f)
                {
                    Vector3 away = dc > 1f ? -closest / dc : -s.Right;
                    float w = (1f - tca / 30f) * Mathf.Clamp01((minSep + 160f - dc) / (minSep * 0.5f)) * 2f;
                    sum += away * w;
                }
                if (d < minSep + 300f)
                {
                    sum += -rel / d * ((minSep + 300f - d) / 300f * 2.5f);
                    if (Vector3.Dot(rel, s.Forward) > 0f) want = Mathf.Min(want, 0.3f);
                }
            }
            return sum;
        }

        void Steer(Cap c, Vector3 heading, Ship tg, float dt)
        {
            Ship s = c.s;
            Vector3 f = s.Forward;
            Vector3 ff = new Vector3(f.x, 0f, f.z), hf = new Vector3(heading.x, 0f, heading.z);
            float yawErr = ff.sqrMagnitude > 1e-4f && hf.sqrMagnitude > 1e-4f ? Vector3.SignedAngle(ff, hf, Vector3.up) : 0f;
            Vector3 up = Vector3.up;
            if (tg != null)
            {
                Vector3 d = tg.pos - s.pos;
                if (d.sqrMagnitude > 1f) up = TiltToward(up, d.normalized, c.tiltBias, 22f);
            }
            float roll = Mathf.Clamp(yawErr / 25f, -1f, 1f) * 6f;
            up = Quaternion.AngleAxis(-roll, heading) * up;
            Quaternion target = Quaternion.LookRotation(heading, up);
            float ang = Quaternion.Angle(s.rot, target);
            float step = Mathf.Min(c.turnDeg * dt, ang * 0.9f * dt + 0.02f * dt);
            s.rot = Quaternion.RotateTowards(s.rot, target, step);
        }

        /// <summary>Hard guarantee: bounding spheres of capitals never overlap (positional push, weighted by size).</summary>
        void Separate()
        {
            for (int i = 0; i < Caps.Count; i++)
            {
                Cap a = Caps[i];
                if (a.warping) continue;
                for (int j = i + 1; j < Caps.Count; j++)
                {
                    Cap b = Caps[j];
                    if (b.warping) continue;
                    Vector3 rel = b.s.pos - a.s.pos;
                    float min = a.s.radius + b.s.radius;
                    float d2 = rel.sqrMagnitude;
                    if (d2 >= min * min) continue;
                    float d = Mathf.Sqrt(d2);
                    Vector3 n = d > 1e-3f ? rel / d : Vector3.right;
                    float overlap = min - d + 0.5f;
                    float ma = a.s.radius * a.s.radius * (a.s.isPlayer ? 4f : 1f), mb = b.s.radius * b.s.radius * (b.s.isPlayer ? 4f : 1f);
                    float wa = mb / (ma + mb);
                    a.s.pos -= n * overlap * wa;
                    b.s.pos += n * overlap * (1f - wa);
                }
            }
        }

        // ═════════════════════════════ turrets ═════════════════════════════
        static bool Bears(Vector3 up, Vector3 fwd, float cosArc, Vector3 d)
        {
            float el = Vector3.Dot(d, up);
            if (el < -0.07f) return false;           // below the turret's deck plane (≈ -4°)
            if (cosArc < -1f) return true;
            Vector3 p = d - up * el;
            float pm = p.magnitude;
            if (pm < 1e-4f) return true;
            return Vector3.Dot(p / pm, fwd) >= cosArc - 1e-4f;
        }

        /// <summary>The direction closest to d that the turret can point along: azimuth within the arc, elevation in [-5°, 88°].</summary>
        static Vector3 ClampToArc(Vector3 d, Vector3 up, Vector3 fwd, float arcDeg, float cosArc)
        {
            float el = Mathf.Clamp(Vector3.Dot(d, up), -1f, 1f);
            Vector3 p = d - up * el;
            float pm = p.magnitude;
            Vector3 ph = pm > 1e-4f ? p / pm : fwd;
            if (cosArc >= -1f && Vector3.Dot(ph, fwd) < cosArc)
            {
                float side = Vector3.Dot(Vector3.Cross(fwd, ph), up) >= 0f ? 1f : -1f;
                ph = Quaternion.AngleAxis(side * arcDeg, up) * fwd;
            }
            float ea = Mathf.Clamp(Mathf.Asin(el), -5f * Mathf.Deg2Rad, 88f * Mathf.Deg2Rad);
            return ph * Mathf.Cos(ea) + up * Mathf.Sin(ea);
        }

        void Turrets(Cap c, float dt, bool playerGuns)
        {
            Ship s = c.s;
            Turret[] ts = s.turrets;
            FleetMods m = W.mods[(int)c.team];
            for (int i = 0; i < ts.Length; i++)
            {
                Turret t = ts[i];
                if (!t.alive) continue;
                Vector3 wp = s.pos + s.rot * t.localPos;
                Vector3 up = s.rot * t.localUp;
                Vector3 fwd = s.rot * t.localFwd;
                if (t.kind == HpKind.MainGun) MainTurret(c, i, t, wp, up, fwd, dt, playerGuns, m);
                else PdTurret(c, i, t, wp, up, fwd, dt, m);
            }
        }

        Vector3 AimPointOn(Ship tg, int aim)
        {
            if (aim < 0 && tg.turrets != null)
            {
                int ti = -aim - 1;
                if (ti < tg.turrets.Length && tg.turrets[ti].alive) return tg.ToWorld(tg.turrets[ti].localPos);
                aim = 0;
            }
            if (tg.capital)
            {
                ShipLayout l = Layouts.Get(tg.team, tg.cls);
                if (l != null && l.hull != null && l.hull.Length > 0) return tg.ToWorld(l.hull[Mathf.Clamp(aim, 0, l.hull.Length - 1)].c);
            }
            return tg.pos;
        }

        int RandomHull(Ship tg)
        {
            if (!tg.capital) return 0;
            ShipLayout l = Layouts.Get(tg.team, tg.cls);
            return l != null && l.hull != null && l.hull.Length > 0 ? rng.Range(0, l.hull.Length) : 0;
        }

        int RandomTurretAim(Ship tg)
        {
            if (tg.turrets == null || tg.turrets.Length == 0) return RandomHull(tg);
            for (int k = 0; k < 4; k++)
            {
                int ti = rng.Range(0, tg.turrets.Length);
                if (tg.turrets[ti].alive) return -(ti + 1);
            }
            return RandomHull(tg);
        }

        void MainTurret(Cap c, int i, Turret t, Vector3 wp, Vector3 up, Vector3 fwd, float dt, bool playerGuns, FleetMods m)
        {
            Ship s = c.s;
            if (t.cooldown > -1f) t.cooldown -= dt;
            float reload = c.tReload[i] * m.mainReload;
            Vector3 sol;
            bool intent;
            float dist = 0f;
            if (playerGuns)
            {
                Ship as_ = PlayerAimShip;
                sol = as_ != null && as_.alive ? M.Lead(wp, s.vel, PlayerAimPoint, as_.vel, Tables.MainSpeed) : PlayerAimPoint;
                intent = PlayerFire;
                dist = (sol - wp).magnitude;
            }
            else
            {
                c.tAcq[i] -= dt;
                Ship tg = c.tShip[i];
                if (tg != null && (!tg.alive || tg.spawn01 < 1f || !tg.capital)) { tg = null; c.tShip[i] = null; c.tAcq[i] = 0f; }
                if (c.tAcq[i] <= 0f)
                {
                    c.tAcq[i] = 0.9f + rng.Range(0f, 0.5f);
                    tg = c.retreat || Over ? null : PickMainTarget(c, wp, up, fwd, c.tCosArc[i], c.tRange[i]);
                    if (tg != c.tShip[i]) c.tAim[i] = tg != null ? RandomHull(tg) : 0;
                    c.tShip[i] = tg;
                }
                if (tg != null)
                {
                    Vector3 p = AimPointOn(tg, c.tAim[i]);
                    sol = M.Lead(wp, s.vel, p, tg.vel, Tables.MainSpeed);
                    dist = (sol - wp).magnitude;
                    intent = dist < c.tRange[i];
                }
                else { sol = wp + fwd * 1000f; intent = false; }
            }
            Vector3 desired = sol - wp;
            float dm = desired.magnitude;
            desired = dm > 1e-3f ? desired / dm : fwd;
            bool bears = Bears(up, fwd, c.tCosArc[i], desired);
            Vector3 clamped = ClampToArc(desired, up, fwd, t.arcDeg, c.tCosArc[i]);
            t.aimDir = M.TurnToward(t.aimDir, clamped, c.tTraverse[i] * dt);
            t.aimDir = ClampToArc(t.aimDir, up, fwd, t.arcDeg, c.tCosArc[i]);
            float err = Vector3.Angle(t.aimDir, desired);
            float cd = Mathf.Max(0f, t.cooldown);
            if (bears && intent) t.charge01 = Mathf.Clamp01(1f - cd / 0.6f);
            else t.charge01 = M.Damp(t.charge01, 0f, 4f, dt);

            if (!intent || !bears || t.cooldown > 0f) return;
            if (err > (playerGuns ? 2.5f : 2f) || G.Time < c.mainGate) return;
            FireMain(c, i, t, wp, up, playerGuns ? 0.22f : 0.7f + 0.45f * Mathf.Clamp01(dist / 2000f), 1f, m);
            t.cooldown = reload * rng.Range(0.94f, 1.08f);
            c.mainGate = G.Time + (playerGuns ? 0.16f : 0.28f);
        }

        void FireMain(Cap c, int i, Turret t, Vector3 wp, Vector3 up, float dispDeg, float bonus, FleetMods m)
        {
            Ship s = c.s;
            Vector3 dir = Disperse(t.aimDir, dispDeg);
            Vector3 muzzle = wp + up * (3f + 4f * t.size) + t.aimDir * (10f + 16f * t.size);
            float dmg = c.tDamage[i] * m.mainDamage * bonus;
            G.Shots?.Fire(s, ShotKind.MainBolt, muzzle, dir, Tables.MainSpeed, dmg, Tables.MainLife);
            t.lastFireTime = G.Time;
            t.charge01 = 0f;
            MainShotsFired++;
            if (s.isPlayer) PlayerMainShots++;
            Contact = true;
        }

        Vector3 Disperse(Vector3 dir, float deg)
        {
            if (deg <= 0f) return dir;
            Vector3 r = rng.OnSphere();
            r -= dir * Vector3.Dot(r, dir);
            float t = Mathf.Tan(deg * Mathf.Deg2Rad) * Mathf.Sqrt(rng.Value);
            return (dir + r.normalized * t).normalized;
        }

        Ship PickMainTarget(Cap c, Vector3 wp, Vector3 up, Vector3 fwd, float cosArc, float range)
        {
            Ship pri = c.target;
            if (pri != null && pri.alive && pri.spawn01 >= 1f)
            {
                Vector3 d = pri.pos - wp; float dm = d.magnitude;
                if (dm < range + pri.radius && Bears(up, fwd, cosArc, d / Mathf.Max(1f, dm))) return pri;
            }
            Ship best = null; float bd = float.MaxValue;
            for (int k = 0; k < Caps.Count; k++)
            {
                Cap o = Caps[k];
                if (o.team == c.team || !o.s.alive || o.warping) continue;
                Vector3 d = o.s.pos - wp; float dm = d.magnitude;
                if (dm > range + o.s.radius || dm >= bd) continue;
                if (!Bears(up, fwd, cosArc, d / Mathf.Max(1f, dm))) continue;
                bd = dm; best = o.s;
            }
            return best;
        }

        void PdTurret(Cap c, int i, Turret t, Vector3 wp, Vector3 up, Vector3 fwd, float dt, FleetMods m)
        {
            Ship s = c.s;
            if (t.cooldown > -1f) t.cooldown -= dt;
            bool big = t.size >= 1.6f;
            float range = c.tRange[i];
            c.tAcq[i] -= dt;
            Ship tg = c.tShip[i];
            Missile tm = c.tMis[i];
            if (tg != null && (!tg.alive || tg.spawn01 < 1f)) { tg = null; c.tShip[i] = null; c.tAcq[i] = 0f; }
            if (tm != null && !tm.alive) { tm = null; c.tMis[i] = null; c.tAcq[i] = 0f; }
            if (c.tAcq[i] <= 0f)
            {
                c.tAcq[i] = 0.3f + rng.Range(0f, 0.25f);
                AcquirePd(c, i, wp, up, fwd, range, big);
                tg = c.tShip[i]; tm = c.tMis[i];
            }
            Vector3 tp, tv;
            bool vsCapital = false;
            if (tm != null) { tp = tm.pos; tv = tm.vel; }
            else if (tg != null) { tp = tg.capital ? AimPointOn(tg, c.tAim[i]) : tg.pos; tv = tg.vel; vsCapital = tg.capital; }
            else
            {
                t.aimDir = M.TurnToward(t.aimDir, ClampToArc(fwd, up, fwd, t.arcDeg, c.tCosArc[i]), c.tTraverse[i] * 0.3f * dt);
                t.aimDir = ClampToArc(t.aimDir, up, fwd, t.arcDeg, c.tCosArc[i]);
                return;
            }
            Vector3 sol = M.Lead(wp, s.vel, tp, tv, Tables.FlakSpeed);
            Vector3 desired = sol - wp;
            float dist = desired.magnitude;
            desired = dist > 1e-3f ? desired / dist : fwd;
            bool bears = Bears(up, fwd, c.tCosArc[i], desired);
            t.aimDir = M.TurnToward(t.aimDir, ClampToArc(desired, up, fwd, t.arcDeg, c.tCosArc[i]), c.tTraverse[i] * dt);
            t.aimDir = ClampToArc(t.aimDir, up, fwd, t.arcDeg, c.tCosArc[i]);
            if (c.retreat) return;

            if (c.burstLeft[i] > 0)
            {
                c.burstT[i] -= dt;
                if (c.burstT[i] <= 0f)
                {
                    c.burstLeft[i]--;
                    c.burstT[i] = big ? 0.15f : 0.08f;
                    float disp = tm != null ? 1.6f : vsCapital ? 0.8f : (big ? 2.6f : 2.2f);
                    if (tg != null && tg.isPlayer && !tg.capital) disp *= PdVsPlayerSpread;      // the player's fighter is harder to track
                    Vector3 dir = Disperse(t.aimDir, disp);
                    float dmg = c.tDamage[i] * m.turretDamage * (vsCapital && !big ? AaVsCapital : 1f);
                    float life = Mathf.Max(Tables.FlakLife, range / Tables.FlakSpeed * 1.05f);
                    G.Shots?.Fire(s, ShotKind.Flak, wp + t.aimDir * (3f + 2f * t.size), dir, Tables.FlakSpeed, dmg, life);
                    t.lastFireTime = G.Time;
                    FlakFired++;
                }
                return;
            }
            if (!bears || t.cooldown > 0f || dist > range + (vsCapital ? tg.radius * 0.6f : 0f)) return;
            if (Vector3.Angle(t.aimDir, desired) > 6f) return;
            c.burstLeft[i] = big ? 2 : 4;
            c.burstT[i] = 0f;
            t.cooldown = c.tReload[i] * rng.Range(0.85f, 1.2f) * (vsCapital && !big ? 1.8f : 1f);
        }

        void AcquirePd(Cap c, int i, Vector3 wp, Vector3 up, Vector3 fwd, float range, bool big)
        {
            Ship s = c.s;
            float cosArc = c.tCosArc[i];
            Ship best = null; Missile bestM = null; float bestScore = float.MaxValue;
            float craftRange = big ? Mathf.Min(range, 520f) : range;
            for (int k = 0; k < c.nearMis.Count; k++)
            {
                Missile mm = c.nearMis[k];
                if (!mm.alive) continue;
                Vector3 d = mm.pos - wp; float dm = d.magnitude;
                if (dm > range || dm < 1f) continue;
                if (!Bears(up, fwd, cosArc, d / dm)) continue;
                float score = dm * 0.4f;
                if (score < bestScore) { bestScore = score; bestM = mm; best = null; }
            }
            for (int k = 0; k < c.nearCraft.Count; k++)
            {
                Ship o = c.nearCraft[k];
                if (!o.alive) continue;
                Vector3 d = o.pos - wp; float dm = d.magnitude;
                if (dm > craftRange || dm < 1f) continue;
                if (!Bears(up, fwd, cosArc, d / dm)) continue;
                float score = dm * (o.cls == ShipClass.Bomber ? 0.55f : o.cls == ShipClass.Interceptor ? 1.1f : 1f) * (o.target == s ? 0.75f : 1f) * (o.isPlayer ? 1.4f : 1f);
                if (score < bestScore) { bestScore = score; best = o; bestM = null; }
            }
            if (best == null && bestM == null)
            {
                // nothing small nearby: engage enemy capitals in reach (secondaries aim for their turrets)
                float bd = float.MaxValue;
                for (int k = 0; k < Caps.Count; k++)
                {
                    Cap o = Caps[k];
                    if (o.team == c.team || !o.s.alive || o.warping) continue;
                    Vector3 d = o.s.pos - wp; float dm = d.magnitude;
                    if (dm > range + o.s.radius * 0.6f || dm >= bd || dm < 1f) continue;
                    if (!Bears(up, fwd, cosArc, d / dm)) continue;
                    bd = dm; best = o.s;
                }
                if (best != null && best != c.tShip[i]) c.tAim[i] = big ? RandomTurretAim(best) : RandomHull(best);
            }
            c.tShip[i] = best;
            c.tMis[i] = bestM;
        }

        // ═════════════════════════════ player battery ═════════════════════════════
        /// <summary>0..1: average reload progress of the flagship's live main turrets (1 = all loaded).</summary>
        public float MainReady01(Cap c)
        {
            if (c == null) return 0f;
            FleetMods m = W.mods[(int)c.team];
            float sum = 0f; int n = 0;
            for (int i = 0; i < c.n; i++)
            {
                Turret t = c.s.turrets[i];
                if (t.kind != HpKind.MainGun || !t.alive) continue;
                float r = c.tReload[i] * m.mainReload;
                sum += 1f - Mathf.Clamp01(t.cooldown / Mathf.Max(0.1f, r));
                n++;
            }
            return n > 0 ? sum / n : 0f;
        }

        /// <summary>Full salvo from the player's flagship: every live main turret that bears and is at least 40% reloaded fires at once with a bonus.</summary>
        public int Salvo()
        {
            Cap c = FlagCap;
            if (c == null || !c.s.alive || Over || SalvoCd > 0f) return 0;
            Ship s = c.s;
            FleetMods m = W.mods[(int)c.team];
            int fired = 0;
            for (int i = 0; i < c.n; i++)
            {
                Turret t = s.turrets[i];
                if (t.kind != HpKind.MainGun || !t.alive) continue;
                float reload = c.tReload[i] * m.mainReload;
                if (t.cooldown > reload * 0.6f) continue;
                Vector3 wp = s.pos + s.rot * t.localPos, up = s.rot * t.localUp, fwd = s.rot * t.localFwd;
                Ship as_ = PlayerAimShip;
                Vector3 sol = as_ != null && as_.alive ? M.Lead(wp, s.vel, PlayerAimPoint, as_.vel, Tables.MainSpeed) : PlayerAimPoint;
                Vector3 d = sol - wp; float dm = d.magnitude;
                if (dm < 1f) continue;
                d /= dm;
                if (!Bears(up, fwd, c.tCosArc[i], d)) continue;
                if (Vector3.Angle(t.aimDir, d) < 15f) t.aimDir = ClampToArc(d, up, fwd, t.arcDeg, c.tCosArc[i]);
                else continue;
                FireMain(c, i, t, wp, up, 0.18f, SalvoBonus, m);
                t.cooldown = reload;
                fired++;
            }
            if (fired > 0) { SalvoCd = SalvoCooldown; SalvosFired++; c.mainGate = G.Time + 0.5f; }
            return fired;
        }

        // ═════════════════════════════ hangars / squadrons ═════════════════════════════
        public bool CanLaunch(Cap c, int slot)
        {
            if (c == null || slot < 0 || slot > 2 || !c.s.alive || c.warping || c.hangars <= 0) return false;
            if (c.launching != null || c.launchCd[slot] > 0f || c.reserve[slot] <= 0) return false;
            int team = (int)c.team;
            int cap = c.team == Team.Blue ? Def.blueCraftCap : Def.redCraftCap;
            return LiveCraft[team] + PendingCraft(c.team) < cap;
        }

        int PendingCraft(Team t)
        {
            int n = 0;
            for (int i = 0; i < Caps.Count; i++) if (Caps[i].team == t && Caps[i].launching != null) n += Caps[i].launching.pending;
            return n;
        }

        public bool Launch(Cap c, int slot, bool byPlayer)
        {
            if (!CanLaunch(c, slot) || G.Craft == null) return false;
            FleetMods m = W.mods[(int)c.team];
            int cap = c.team == Team.Blue ? Def.blueCraftCap : Def.redCraftCap;
            int room = cap - LiveCraft[(int)c.team] - PendingCraft(c.team);
            int size = Mathf.Min(4 + m.squadSizeBonus, c.reserve[slot], Mathf.Max(1, room));
            var q = new Squad { id = nextSquadId++, team = c.team, cls = SquadClass[slot], cap = c, pending = size, spawnT = 0f };
            Squads.Add(q);
            c.launching = q;
            c.reserve[slot] -= size;
            c.launchCd[slot] = c.launchCdMax[slot] * m.squadCooldown * (byPlayer ? 1f : 1.25f);
            if (byPlayer) SquadsLaunchedByPlayer++;
            if (c.team == Team.Blue)
                Radio.Chatter(slot == 0 ? Chat.LaunchFighters : slot == 1 ? Chat.LaunchInterceptors : Chat.LaunchBombers, null, byPlayer);
            else if (slot == 2) Radio.Chatter(Chat.EnemyCraftWave);
            return true;
        }

        void Hangar(Cap c, float dt, bool playerHelm)
        {
            for (int k = 0; k < 3; k++) if (c.launchCd[k] > 0f) c.launchCd[k] = Mathf.Max(0f, c.launchCd[k] - dt);
            Squad q = c.launching;
            if (q != null)
            {
                // the whole squadron is handed to SmallCraft at once (it staggers them inside the hangar)
                while (q.pending > 0)
                {
                    Ship k = G.Craft != null ? G.Craft.Spawn(c.team, q.cls, c.s.pos, c.s.rot, c.s, q.id, false) : null;
                    if (k != null) q.members.Add(k);
                    q.pending--;
                }
                c.launching = null;
            }
            if (playerHelm || c.hangars <= 0 || c.retreat || Over) return;
            if (Time < (c.team == Team.Red ? 10f : 6f)) return;
            c.doctrineT -= dt;
            if (c.doctrineT > 0f) return;
            c.doctrineT = 2f + rng.Range(0f, 1.5f);
            Doctrine(c);
        }

        void Doctrine(Cap c)
        {
            int t = (int)c.team, e = 1 - t;
            int threat = ThreatBombers[t];
            int ourF = LiveByClass[t, 0], ourI = LiveByClass[t, 1], ourB = LiveByClass[t, 2];
            int theirCraft = LiveCraft[e];
            if (threat >= 2 && ourI < threat + 2 && CanLaunch(c, 1)) { Launch(c, 1, false); return; }
            if (c.nearestEnemyCapDist < 4300f && ourB < 8 && CanLaunch(c, 2)) { Launch(c, 2, false); return; }
            if ((theirCraft > ourF + ourI || ourF < 4) && c.nearestEnemyCapDist < 6500f && CanLaunch(c, 0)) { Launch(c, 0, false); return; }
            if (threat >= 1 && ourI < 2 && CanLaunch(c, 1)) Launch(c, 1, false);
        }

        void PruneSquads()
        {
            if ((frame & 31) != 0) return;
            for (int i = Squads.Count - 1; i >= 0; i--)
            {
                Squad q = Squads[i];
                if (q.pending > 0) continue;
                if (q.Alive() == 0) Squads.RemoveAt(i);
            }
        }

        /// <summary>HUD squadron slots for a carrier: ready01 = cooldown progress, reserve = craft left in the hangar, active = live craft it launched.</summary>
        public void FillSquads(Cap c, SquadSlot[] slots)
        {
            for (int k = 0; k < 3 && k < slots.Length; k++)
            {
                SquadSlot sl = slots[k];
                sl.cls = SquadClass[k];
                if (c == null) { sl.ready01 = 0f; sl.reserve = 0; sl.active = 0; continue; }
                float max = c.launchCdMax[k] * W.mods[(int)c.team].squadCooldown;
                sl.ready01 = c.launchCd[k] <= 0f ? 1f : 1f - Mathf.Clamp01(c.launchCd[k] / Mathf.Max(0.1f, max));
                if (c.launching != null && c.launching.cls == SquadClass[k]) sl.ready01 = 0f;
                sl.reserve = c.reserve[k];
                int act = 0;
                for (int i = 0; i < Squads.Count; i++)
                {
                    Squad q = Squads[i];
                    if (q.cap == c && q.cls == SquadClass[k]) act += q.Alive();
                }
                sl.active = act;
            }
        }

        void CraftShields(float dt)
        {
            craftRegenT += dt;
            if (craftRegenT < 0.1f) return;
            float step = craftRegenT;
            craftRegenT = 0f;
            List<Ship> ships = W.ships;
            float now = G.Time;
            for (int i = 0; i < ships.Count; i++)
            {
                Ship s = ships[i];
                if (s.capital || !s.alive || s.shield >= s.maxShield) continue;
                if (now - s.lastHitTime < CraftShieldDelay) continue;
                s.shield = Mathf.Min(s.maxShield, s.shield + s.maxShield * CraftShieldRate * step);
            }
        }

        // ═════════════════════════════ queries ═════════════════════════════
        public Cap CapOf(Ship s) { return s != null && capOf.TryGetValue(s, out Cap c) ? c : null; }

        public int CountCapitals(Team t, ShipClass cls)
        {
            int n = 0;
            for (int i = 0; i < Caps.Count; i++) if (Caps[i].team == t && Caps[i].s.alive && Caps[i].s.cls == cls) n++;
            return n;
        }

        public int CountCraft(Team t, ShipClass cls)
        {
            int n = 0;
            List<Ship> ships = W.ships;
            for (int i = 0; i < ships.Count; i++) { Ship s = ships[i]; if (!s.capital && s.alive && s.team == t && s.cls == cls) n++; }
            return n;
        }

        /// <summary>Hull spheres of a capital in world space: closest ray hit (t) along dir from origin, or false.</summary>
        public static bool RayHull(Ship s, Vector3 origin, Vector3 dir, float maxT, out float hitT)
        {
            hitT = maxT;
            Vector3 oc0 = s.pos - origin;
            float along = Vector3.Dot(oc0, dir);
            float br = s.radius + 5f;
            if (along < -br) return false;
            if ((oc0 - dir * along).sqrMagnitude > br * br) return false;
            ShipLayout l = s.capital ? Layouts.Get(s.team, s.cls) : null;
            bool hit = false;
            if (l == null || l.hull == null || l.hull.Length == 0)
            {
                if (RaySphere(origin, dir, s.pos, s.radius, out float t0) && t0 < hitT) { hitT = t0; hit = true; }
                return hit;
            }
            for (int i = 0; i < l.hull.Length; i++)
            {
                Vector3 c = s.ToWorld(l.hull[i].c);
                if (RaySphere(origin, dir, c, l.hull[i].r, out float t1) && t1 < hitT) { hitT = t1; hit = true; }
            }
            return hit;
        }

        static bool RaySphere(Vector3 o, Vector3 d, Vector3 c, float r, out float t)
        {
            t = 0f;
            Vector3 oc = o - c;
            float b = Vector3.Dot(oc, d);
            float cc = oc.sqrMagnitude - r * r;
            float disc = b * b - cc;
            if (disc < 0f) return false;
            float sq = Mathf.Sqrt(disc);
            t = -b - sq;
            if (t < 0f) t = -b + sq;
            return t >= 0f;
        }
    }
}
