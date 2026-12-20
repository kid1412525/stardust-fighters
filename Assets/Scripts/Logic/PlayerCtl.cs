// The player's side of a battle: aim integration (aimDir / aimPoint / reticle target), Command-mode orders to the flagship,
// launching / flying / docking the player's fighter, and filling the HUD.
using UnityEngine;

namespace Star
{
    public sealed class PlayerCtl
    {
        public const float FarAim = 3000f;
        public const float RelaunchDelay = 10f, DockRelaunch = 2f, DownDelay = 1.2f;

        readonly Battle B;
        float yaw, pitch;                 // Command-mode aim angles (deg)
        public float RelaunchT;           // seconds until the fighter can launch again
        float downT;
        bool downPending;
        float launchT, outT, flagOutWarnT;
        Ship lastTarget;
        float prevSalvoCd;

        public Ship AimShip;              // capital the reticle ray hits (or snapped to)
        public Ship Target;
        public bool HasLead;
        public Vector3 LeadPoint;
        public bool CanDock, CanLaunch, OutOfBounds;
        public int Launches, Docks, FocusMarks;
        public float FighterTime;

        static World W => G.W;

        public PlayerCtl(Battle b) { B = b; }

        public void Reset()
        {
            Ship f = W.flagship;
            Vector3 fwd = f != null ? f.Forward : Vector3.forward;
            yaw = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
            pitch = -4f;
            W.aimDir = Quaternion.Euler(-pitch, yaw, 0f) * Vector3.forward;
            W.aimPoint = (f != null ? f.pos : Vector3.zero) + W.aimDir * FarAim;
            W.camZoom01 = 0.5f;
            W.launch01 = 0f;
            RelaunchT = 0f; downT = 0f; downPending = false; launchT = 0f; outT = 0f; flagOutWarnT = 0f;
            lastTarget = null; AimShip = null; Target = null; HasLead = false;
            CanDock = false; CanLaunch = false; OutOfBounds = false;
            Launches = Docks = FocusMarks = 0; FighterTime = 0f;
            prevSalvoCd = 0f;
        }

        // ═════════════════════════════ per frame ═════════════════════════════
        public void Tick(float dt, InputState s, bool allowActions)
        {
            if (RelaunchT > 0f) RelaunchT = Mathf.Max(0f, RelaunchT - dt);
            Ship f = W.flagship;
            Cap fc = B.FlagCap;
            W.camZoom01 = Mathf.Clamp01(W.camZoom01 - s.zoom * 0.08f);

            if (W.mode == PlayerMode.Command)
            {
                CanDock = false;
                yaw = Mathf.Repeat(yaw + s.look.x + 180f, 360f) - 180f;
                pitch = Mathf.Clamp(pitch + s.look.y, -80f, 80f);
                W.aimDir = Quaternion.Euler(-pitch, yaw, 0f) * Vector3.forward;
                ComputeAim(false);
                bool alive = f != null && f.alive && fc != null;
                CanLaunch = alive && allowActions && RelaunchT <= 0f && G.Craft != null;
                OutOfBounds = f != null && f.pos.magnitude > W.arenaRadius;
                if (OutOfBounds) { flagOutWarnT += dt; if (flagOutWarnT > 5f && flagOutWarnT - dt <= 5f) G.Ui?.Toast("作戦宙域外 — 自動操舵で帰還します"); }
                else flagOutWarnT = 0f;

                if (!alive || !allowActions)
                {
                    B.PlayerFire = false; B.CmdThrottle = 0f; B.CmdTurn = 0f;
                    B.PlayerAimPoint = W.aimPoint; B.PlayerAimShip = AimShip;
                    return;
                }
                B.CmdThrottle = s.throttle;
                B.CmdTurn = s.strafe;
                B.PlayerFire = s.fire;
                B.PlayerAimPoint = W.aimPoint;
                B.PlayerAimShip = AimShip;

                if (prevSalvoCd > 0f && B.SalvoCd <= 0f) G.Audio?.Sfx(Snd.SalvoReady, 0.8f);
                prevSalvoCd = B.SalvoCd;

                if (s.dodge)
                {
                    int n = B.Salvo();
                    if (n > 0) { G.Fx?.Shake(0.25f + 0.05f * n); Radio.Chatter(Chat.Salvo); prevSalvoCd = B.SalvoCd; }
                    else Denied(B.SalvoCd > 0f ? "一斉射撃　再装填中" : "射界に目標がない");
                }
                if (s.altFire) Mark();
                if (s.targetNext) CycleFocus();
                if (s.launchSquad >= 1 && s.launchSquad <= 3) OrderSquad(fc, s.launchSquad - 1);
                if (s.switchMode)
                {
                    if (CanLaunch) LaunchFighter();
                    else Denied(RelaunchT > 0f ? "零式　整備中（あと " + Mathf.CeilToInt(RelaunchT) + " 秒）" : "出撃できない");
                }
                return;
            }

            // ───── Launching / Fighter ─────
            B.PlayerFire = false; B.CmdThrottle = 0f; B.CmdTurn = 0f;
            CanLaunch = false;
            Ship k = W.player;
            if (k == null || k.capital) { BackToCommand(RelaunchDelay); return; }
            if (!k.alive || B.PlayerCraftDied)
            {
                if (k.docked) { BackToCommand(DockRelaunch); return; }
                if (!downPending)
                {
                    downPending = true;
                    downT = DownDelay;
                    G.Fx?.Shake(0.9f);
                    G.Audio?.Sfx(Snd.Alarm, 0.7f);
                    Radio.Chatter(Chat.PlayerDown, null, true);
                }
                CanDock = false;
                downT -= dt;
                if (downT <= 0f) BackToCommand(RelaunchDelay);
                return;
            }
            FighterTime += dt;
            RotateAim(k, s.look);

            // arena edge: warn, then pull the aim home, then damage
            OutOfBounds = k.pos.magnitude > W.arenaRadius;
            if (OutOfBounds)
            {
                outT += dt;
                if (outT > 4f) W.aimDir = M.TurnToward(W.aimDir, (-k.pos).normalized, Mathf.Min(60f, 15f + (outT - 4f) * 10f) * dt);
                if (outT > 8f) B.Damage(k, k.maxHull * 0.08f * dt + 0.01f, k.pos, false, null);
            }
            else outT = 0f;

            if (W.mode == PlayerMode.Launching)
            {
                launchT += dt;
                W.launch01 = Mathf.Clamp01(k.spawn01);
                if ((k.spawn01 >= 1f && launchT > 0.05f) || launchT > 8f) { W.mode = PlayerMode.Fighter; W.launch01 = 1f; }
            }
            ComputeAim(true);
            CanDock = W.mode == PlayerMode.Fighter && f != null && f.alive && Vector3.Distance(k.pos, f.pos) < Tables.DockRange + f.radius * 0.5f;
            if (s.switchMode && allowActions)
            {
                if (CanDock) Dock(k);
                else if (W.mode == PlayerMode.Fighter) Denied("旗艦に近づくと着艦できる");
            }
        }

        void RotateAim(Ship k, Vector2 look)
        {
            Vector3 a = W.aimDir;
            Vector3 upRef = k.Up;
            Vector3 u = upRef - a * Vector3.Dot(upRef, a);
            if (u.sqrMagnitude < 1e-4f) { Vector3 alt = k.Forward; u = alt - a * Vector3.Dot(alt, a); }
            u = u.sqrMagnitude > 1e-6f ? u.normalized : Vector3.up;
            if (look.x != 0f) a = Quaternion.AngleAxis(look.x, u) * a;
            if (look.y != 0f)
            {
                Vector3 r = Vector3.Cross(u, a);
                if (r.sqrMagnitude > 1e-6f) a = Quaternion.AngleAxis(-look.y, r.normalized) * a;
            }
            // keep the aim within reach of the nose so the craft can follow it (loops work, no runaway)
            Vector3 nose = k.Forward;
            if (Vector3.Angle(a, nose) > 70f) a = Vector3.RotateTowards(nose, a, 70f * Mathf.Deg2Rad, 0f);
            float m = a.magnitude;
            W.aimDir = m > 1e-4f && !float.IsNaN(m) ? a / m : nose;
        }

        // ═════════════════════════════ aiming ═════════════════════════════
        void ComputeAim(bool fighter)
        {
            Ship p = W.player;
            Vector3 origin = G.Cam != null ? G.Cam.transform.position : (p != null ? p.pos : Vector3.zero);
            Vector3 dir = W.aimDir;
            float best = FarAim;
            Ship hit = null;
            for (int i = 0; i < B.Caps.Count; i++)
            {
                Ship s = B.Caps[i].s;
                if (!s.alive || s.team == Team.Blue || s.spawn01 < 0.5f) continue;
                if (Battle.RayHull(s, origin, dir, best, out float t)) { best = t; hit = s; }
            }

            // reticle target: the enemy nearest the reticle (angular), ray hit preferred unless a small craft sits closer to it
            Ship tgt = null; float tScore = fighter ? 6f : 4f;
            var ships = W.ships;
            float craftRange = fighter ? 2600f : 3600f;
            for (int i = 0; i < ships.Count; i++)
            {
                Ship s = ships[i];
                if (!s.alive || s.team == Team.Blue || s.spawn01 < 1f) continue;
                Vector3 to = s.pos - origin;
                float d = to.magnitude;
                if (d < 1f || (!s.capital && d > craftRange)) continue;
                float ang = Vector3.Angle(dir, to);
                if (ang > 25f) continue;
                float angR = Mathf.Atan2(s.radius, d) * Mathf.Rad2Deg;
                float score = ang - angR * 0.8f + (s.capital ? 0.4f : 0f) - (s == lastTarget ? 0.5f : 0f);
                if (score < tScore) { tScore = score; tgt = s; }
            }
            if (hit != null && (tgt == null || tgt.capital)) tgt = hit;

            // aim assist: reticle just off a capital's hull → converge the guns at its range
            if (hit == null && tgt != null && tgt.capital && !fighter)
            {
                float d = Vector3.Distance(origin, tgt.pos);
                if (d < 5200f) { best = d; hit = tgt; }
            }
            AimShip = hit;
            W.aimPoint = origin + dir * best;
            Target = tgt;
            lastTarget = tgt;
            HasLead = false;
            if (tgt != null && p != null)
            {
                Ship shooter = fighter ? p : (W.flagship != null ? W.flagship : p);
                LeadPoint = M.Lead(shooter.pos, shooter.vel, tgt.pos, tgt.vel, fighter ? Tables.LaserSpeed : Tables.MainSpeed);
                HasLead = true;
            }
        }

        // ═════════════════════════════ command actions ═════════════════════════════
        void Mark()
        {
            Ship t = Target;
            if (t != null && t.capital && t.team == Team.Red && t.alive)
            {
                if (B.FocusBlue == t) { B.SetFocusBlue(null); G.Audio?.Sfx(Snd.TargetMark, 0.6f, 0.8f); G.Ui?.Toast("目標指示　解除"); }
                else
                {
                    B.SetFocusBlue(t);
                    FocusMarks++;
                    G.Audio?.Sfx(Snd.TargetMark, 0.9f);
                    G.Ui?.Toast("目標指示：〈" + t.name + "〉");
                    Radio.Chatter(Chat.FocusMarked);
                }
            }
            else if (B.FocusBlue != null) { B.SetFocusBlue(null); G.Audio?.Sfx(Snd.TargetMark, 0.6f, 0.8f); G.Ui?.Toast("目標指示　解除"); }
            else Denied(null);
        }

        void CycleFocus()
        {
            var caps = B.Caps;
            int start = -1;
            for (int i = 0; i < caps.Count; i++) if (caps[i].s == B.FocusBlue) { start = i; break; }
            for (int k = 1; k <= caps.Count; k++)
            {
                Cap c = caps[(start + k + caps.Count) % caps.Count];
                if (c.team != Team.Red || !c.s.alive || c.warping) continue;
                if (c.s == B.FocusBlue) break;
                B.SetFocusBlue(c.s);
                FocusMarks++;
                G.Audio?.Sfx(Snd.TargetMark, 0.9f);
                G.Ui?.Toast("目標指示：〈" + c.s.name + "〉");
                Radio.Chatter(Chat.FocusMarked);
                return;
            }
            Denied(null);
        }

        void OrderSquad(Cap fc, int slot)
        {
            if (B.Launch(fc, slot, true)) { G.Audio?.Sfx(Snd.SquadOrder, 0.9f); return; }
            if (fc == null) { Denied(null); return; }
            string why;
            if (fc.reserve[slot] <= 0) why = Tables.ClassName(slot == 0 ? ShipClass.Fighter : slot == 1 ? ShipClass.Interceptor : ShipClass.Bomber) + "　残機なし";
            else if (fc.launching != null) why = "発艦作業中";
            else if (fc.launchCd[slot] > 0f) why = "整備中（あと " + Mathf.CeilToInt(fc.launchCd[slot]) + " 秒）";
            else why = "艦載機の展開数が上限";
            Denied(why);
        }

        void Denied(string toast)
        {
            G.Audio?.Sfx(Snd.Denied, 0.7f);
            if (toast != null) G.Ui?.Toast(toast);
        }

        // ═════════════════════════════ launch / dock ═════════════════════════════
        public bool LaunchFighter()
        {
            Ship f = W.flagship;
            Cap fc = B.FlagCap;
            if (f == null || !f.alive || fc == null || G.Craft == null) return false;
            Ship k = G.Craft.Spawn(Team.Blue, ShipClass.Fighter, f.pos, f.rot, f, 0, true);
            if (k == null) return false;
            k.isPlayer = true;
            f.isPlayer = false;
            W.player = k;
            W.mode = PlayerMode.Launching;
            W.launch01 = Mathf.Clamp01(k.spawn01 >= 1f ? 0f : k.spawn01);
            launchT = 0f; outT = 0f; downPending = false;
            B.PlayerCraftDied = false;
            fc.retargetT = 0f;
            // look along the catapult so the camera does not snap
            Vector3 ld = f.Forward;
            ShipLayout lay = Layouts.Get(f.team, f.cls);
            if (lay != null && lay.points != null)
                for (int i = 0; i < lay.points.Length; i++)
                    if (lay.points[i].kind == HpKind.Hangar) { ld = f.rot * lay.points[i].fwd; break; }
            W.aimDir = ld.sqrMagnitude > 1e-4f ? ld.normalized : f.Forward;
            Launches++;
            G.Audio?.Sfx(Snd.Catapult, 1f);
            Radio.Chatter(Chat.PlayerLaunch, null, true);
            return true;
        }

        void Dock(Ship k)
        {
            k.alive = false;
            k.docked = true;
            W.ships.Remove(k);
            Docks++;
            G.Audio?.Sfx(Snd.Dock, 1f);
            Radio.Chatter(Chat.PlayerDock, null, true);
            BackToCommand(DockRelaunch);
        }

        public void BackToCommand(float relaunch)
        {
            Ship f = W.flagship;
            W.mode = PlayerMode.Command;
            W.launch01 = 0f;
            W.player = f;
            Cap fc = B.FlagCap;
            if (f != null && f.alive)
            {
                f.isPlayer = true;
                if (fc != null)
                {
                    Vector3 ff = f.Forward;
                    fc.playerYaw = Mathf.Atan2(ff.x, ff.z) * Mathf.Rad2Deg;
                    fc.ordered01 = Mathf.Clamp(fc.speed / Mathf.Max(1f, fc.maxSpeed), 0f, 1f);
                    fc.yawRate = 0f;
                }
            }
            RelaunchT = relaunch;
            Vector3 a = W.aimDir;
            yaw = Mathf.Atan2(a.x, a.z) * Mathf.Rad2Deg;
            pitch = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(a.y, -1f, 1f)) * Mathf.Rad2Deg, -80f, 80f);
            W.aimDir = Quaternion.Euler(-pitch, yaw, 0f) * Vector3.forward;
            downPending = false; outT = 0f; CanDock = false;
            B.PlayerCraftDied = false;
        }

        // ═════════════════════════════ HUD ═════════════════════════════
        public void FillHud(HudState h)
        {
            Ship f = W.flagship, p = W.player;
            Cap fc = B.FlagCap;
            h.mode = W.mode;
            h.flagHull01 = f != null ? Mathf.Clamp01(f.hull / Mathf.Max(1f, f.maxHull)) : 0f;
            h.flagShield01 = f != null && f.maxShield > 0f ? Mathf.Clamp01(f.shield / f.maxShield) : 0f;
            h.mainGun01 = B.MainReady01(fc);
            h.salvo01 = 1f - Mathf.Clamp01(B.SalvoCd / Battle.SalvoCooldown);
            B.FillSquads(fc, h.squads);
            h.canLaunch = CanLaunch;
            h.relaunchIn = RelaunchT;
            h.focus = B.Focus(Team.Blue);
            h.target = Target;
            h.hasLead = HasLead;
            h.leadPoint = LeadPoint;
            h.outOfBounds = OutOfBounds;
            h.canDock = CanDock;

            if (W.mode == PlayerMode.Command || p == null || p.capital)
            {
                Ship s = f;
                h.hull = s != null ? s.hull : 0f; h.maxHull = s != null ? s.maxHull : 1f;
                h.shield = s != null ? s.shield : 0f; h.maxShield = s != null ? s.maxShield : 1f;
                h.speed = fc != null ? fc.speed : 0f;
                h.throttle01 = fc != null ? Mathf.Clamp01(fc.ordered01) : 0f;
                h.boost01 = 0f; h.lock01 = 0f; h.gunHeat01 = 0f;
                h.missiles = h.missilesMax = h.torpedoes = h.torpedoesMax = 0;
                h.lockTarget = null; h.missileWarning = false;
                h.noseDir = W.aimDir;
            }
            else
            {
                h.hull = p.hull; h.maxHull = p.maxHull; h.shield = p.shield; h.maxShield = p.maxShield;
                h.speed = p.vel.magnitude;
                h.throttle01 = p.throttle01;
                CraftStatus cs = G.Craft != null ? G.Craft.PlayerStatus : null;
                if (cs != null)
                {
                    h.boost01 = cs.boost01; h.lock01 = cs.lock01; h.gunHeat01 = cs.gunHeat01;
                    h.missiles = cs.missiles; h.missilesMax = cs.missilesMax; h.torpedoes = cs.torpedoes; h.torpedoesMax = cs.torpedoesMax;
                    h.lockTarget = cs.lockTarget; h.missileWarning = cs.missileWarning;
                }
                h.noseDir = p.Forward;
            }

            h.blueCapitals = B.LiveCapitals[0]; h.redCapitals = B.LiveCapitals[1];
            h.blueCraft = B.LiveCraft[0]; h.redCraft = B.LiveCraft[1];
            Ship ef = W.enemyFlagship;
            h.enemyFlagVisible = ef != null && ef.alive && ef.spawn01 > 0f;
            h.enemyFlagName = ef != null ? ef.name : null;
            h.enemyFlagHull01 = ef != null ? Mathf.Clamp01(ef.hull / Mathf.Max(1f, ef.maxHull)) : 0f;
            h.enemyFlagShield01 = ef != null && ef.maxShield > 0f ? Mathf.Clamp01(ef.shield / ef.maxShield) : 0f;
            h.score = B.Score;
            h.mission = B.MissionIndex;
            h.missionName = B.Def != null ? B.Def.name : "";
            h.time = B.Time;
        }
    }
}
