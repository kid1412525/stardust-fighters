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
        Ship lastTarget, under;           // under: the capital ship on which the sight itself lies
        bool setBridge, setFirst, setManual;      // the settings as last applied
        // automatic aim: the ship and the aircraft the gunnery officer has the guns on, and the enemy ship the captain is looking at
        Ship lay, layAir, gunOn, seen, focusWas; float airT, seenT, noAirT; bool fireWas;
        Ship scopeOn; float scopeYaw, scopePitch, swing;       // what the telescope follows, where that was last frame; seconds left of turning to it
        public int LaySwitches, FightOrders;
        float prevSalvoCd;
        float altT;                       // how long the right button has been down (tap = designate, hold = gun director)
        const float SightHold = 0.24f;
        bool onTarget;
        // order wheel
        /// <summary>Fire and right button are dead until both have been let go once.</summary>
        public bool WaitRelease;
        public bool OrderOpen; public int OrderSel = -1; public Vector2 OrderVec; public int OrdersGiven, ShellSwitches;
        // spoken helm orders
        int saidStep = 3; float stepT, turnT; int turnDir;

        public Ship AimShip;              // capital the reticle ray hits (or snapped to)
        public Ship Target;
        public bool HasLead;
        public Vector3 LeadPoint;
        public bool CanDock, CanLaunch, OutOfBounds;
        public int Launches, Docks, FocusMarks;
        public float FighterTime;
        bool wentOut;                     // the fighter has left the flagship's side since its launch
        bool counting, thrown;            // on the catapult: the count has begun, the catapult has fired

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
            W.camZoom01 = zoomGoal = 0.5f;
            W.launch01 = 0f;
            denyAt = -99f; RelaunchT = 0f; downT = 0f; downPending = false; launchT = 0f; outT = 0f; flagOutWarnT = 0f;
            lastTarget = null; AimShip = null; Target = null; HasLead = false;
            CanDock = false; CanLaunch = false; OutOfBounds = false;
            Launches = Docks = FocusMarks = 0; FighterTime = 0f;
            prevSalvoCd = 0f;
            altT = 0f; onTarget = false; W.scope = false;
            WaitRelease = true; under = null;
            OrderOpen = false; OrderSel = -1; OrderVec = Vector2.zero; OrdersGiven = ShellSwitches = 0; saidStep = 3; stepT = turnT = 0f; turnDir = 0;
            W.onBridge = G.Save == null || G.Save.Settings == null || G.Save.Settings.bridgeView;
            W.firstPerson = G.Save != null && G.Save.Settings != null && G.Save.Settings.firstPerson;
            setBridge = W.onBridge; setFirst = W.firstPerson;
            lay = layAir = gunOn = seen = focusWas = scopeOn = null; airT = seenT = swing = noAirT = 0f; fireWas = false; LaySwitches = FightOrders = 0;
            setManual = G.Save != null && G.Save.Settings != null && G.Save.Settings.manualAim;
            B.AutoLay = !setManual; B.AutoFight = false;
        }

        /// <summary>A view chosen in the settings holds from now on, not only from the next mission.</summary>
        public void ViewSettings()
        {
            Settings st = G.Save != null ? G.Save.Settings : null;
            if (st == null) return;
            if (st.bridgeView != setBridge) W.onBridge = setBridge = st.bridgeView;
            if (st.firstPerson != setFirst) W.firstPerson = setFirst = st.firstPerson;
            if (st.manualAim != setManual) { setManual = st.manualAim; if (B.AutoLay == setManual) SetLay(!setManual); }
        }

        // ═════════════════════════════ per frame ═════════════════════════════
        public void Tick(float dt, InputState s, bool allowActions)
        {
            if (RelaunchT > 0f) RelaunchT = Mathf.Max(0f, RelaunchT - dt);
            Ship f = W.flagship;
            Cap fc = B.FlagCap;
            if (s.viewToggle && allowActions) ToggleView();
            if (W.mode != PlayerMode.Command) { OrderOpen = false; OrderSel = -1; }
            if (W.mode != PlayerMode.Command) W.scope = false;
            else if (W.scope) W.scopeFov = Mathf.Clamp(W.scopeFov * Mathf.Pow(0.86f, s.zoom), 5f, 22f);
            else
            {
                zoomGoal = Mathf.Clamp01(zoomGoal - s.zoom * 0.08f);
                if (s.zoomStep) zoomGoal = zoomGoal < 0.35f ? 0.5f : zoomGoal < 0.7f ? 0.9f : 0.1f;       // near, normal, far
                W.camZoom01 = M.Damp(W.camZoom01, zoomGoal, 8f, dt);
            }

            if (W.mode == PlayerMode.Command)
            {
                CanDock = false;
                bool alive = f != null && f.alive && fc != null;
                OrderWheel(ref s, alive && allowActions, dt);
                // right button: a tap designates the target, holding it looks through the gun director
                bool tap = s.altFire && !s.altHeld;
                if (s.altHeld) altT += Mathf.Max(dt, 1e-3f);
                else { if (altT > 0f && altT <= SightHold) tap = true; altT = 0f; }
                if (alive && allowActions)
                {
                    if (s.aimToggle) ToggleLay();
                    if (s.fightToggle) ToggleFight();
                }
                bool scopeWas = W.scope;
                W.scope = alive && allowActions && altT > SightHold;
                if (W.scope && !scopeWas) RaiseScope();
                // the magnified view turns slower; the captain's own sight also drags a little while it lies on an enemy
                float turn = (W.scope ? Mathf.Clamp(W.scopeFov / 42f, 0.1f, 1f) : 1f) * (onTarget && !B.AutoLay ? 0.62f : 1f);
                yaw = Mathf.Repeat(yaw + s.look.x * turn + 180f, 360f) - 180f;
                pitch = Mathf.Clamp(pitch + s.look.y * turn, -80f, 80f);
                if (W.scope && B.AutoLay) FollowScope(dt);
                W.aimDir = Quaternion.Euler(-pitch, yaw, 0f) * Vector3.forward;
                ComputeAim(false);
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
                Gunnery(s, dt);

                if (prevSalvoCd > 0f && B.SalvoCd <= 0f) G.Audio?.Sfx(Snd.SalvoReady, 0.8f);
                prevSalvoCd = B.SalvoCd;

                if (s.shellToggle)
                {
                    ShellSwitches++; ChangeShell();
                }
                if (s.dodge) FireSalvo();
                HelmTalk(fc, s, dt);
                if (tap) Mark();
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
            if (W.landing)
            {
                // coming home through the hall: nothing left to do but look
                W.aimDir = k.Forward; CanDock = false; OutOfBounds = false;
                landT += dt;
                if (W.land01 >= 1f || landT > 9f || f == null || !f.alive || !allowActions) PutAway(k);
                return;
            }
            FighterTime += dt;
            if (W.mode == PlayerMode.Launching && k.spawn01 < 0.5f) W.aimDir = k.Forward;        // on the rails there is nothing to steer
            else RotateAim(k, s.look);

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
                if (!counting && W.hallOn && W.hallHold > 0f) { counting = true; G.Audio?.Sfx(Snd.BayReady, 0.9f); }
                if (!thrown && (W.hallOn ? W.hallHold >= 1f : launchT > 0.1f)) { thrown = true; G.Audio?.Sfx(Snd.Catapult, 1f, W.hallOn ? Mathf.Clamp(W.mods[0].craftSpeed, 0.8f, 1.35f) : 1f); G.Fx?.Shake(0.42f); }
                if ((k.spawn01 >= 1f && launchT > 0.05f) || launchT > 20f + SmallCraft.TestHold) { W.mode = PlayerMode.Fighter; W.launch01 = 1f; W.hallOn = false; }
            }
            ComputeAim(true);
            CanDock = W.mode == PlayerMode.Fighter && f != null && f.alive && Vector3.Distance(k.pos, f.pos) < Tables.DockRange + f.radius * 0.5f;
            if (f != null && Vector3.Distance(k.pos, f.pos) > Tables.DockRange + f.radius * 0.5f + 320f) wentOut = true;
            if (s.switchMode && allowActions)
            {
                if (CanDock) Dock(k);
                else if (W.mode == PlayerMode.Fighter) Denied("旗艦に近づくと着艦できる");
            }
        }

        void ToggleView()
        {
            Settings st = G.Save != null ? G.Save.Settings : null;
            if (W.mode == PlayerMode.Command)
            {
                W.onBridge = !W.onBridge;
                if (st != null) st.bridgeView = setBridge = W.onBridge;
                G.Ui?.Toast(W.onBridge ? "視点：艦橋" : "視点：艦外");
            }
            else
            {
                W.firstPerson = !W.firstPerson;
                if (st != null) st.firstPerson = setFirst = W.firstPerson;
                G.Ui?.Toast(W.firstPerson ? "視点：操縦席" : "視点：機体後方");
            }
            if (st != null) G.Save.SaveSoon();
            G.Audio?.Sfx(Snd.TargetMark, 0.5f, 1.2f);
        }

        void FireSalvo()
        {
            int n = B.Salvo();
            if (n > 0) { G.Fx?.Shake(0.25f + 0.05f * n); Radio.Chatter(Chat.Salvo); prevSalvoCd = B.SalvoCd; }
            else Denied(B.ShellT > 0f ? "弾種転換中" : B.SalvoCd > 0f ? "一斉射撃　再装填中" : "一斉射撃　射界に目標がない");
        }

        float zoomGoal = 0.5f;

        // ═════════════════════════════ orders ═════════════════════════════
        /// <summary>E held: the mouse moves a pointer round the wheel instead of the sight; letting go gives the order. Number keys pick directly.</summary>
        void OrderWheel(ref InputState s, bool ok, float dt)
        {
            if (!ok) { OrderOpen = false; OrderSel = -1; return; }
            if (s.orderHeld)
            {
                if (!OrderOpen) { OrderOpen = true; OrderVec = Vector2.zero; OrderSel = -1; G.Audio?.Sfx(Snd.TargetMark, 0.4f, 1.5f); }
                float iy = G.Save != null && G.Save.Settings != null && G.Save.Settings.invertY ? -1f : 1f;       // (the pointer is not a sight: up is up)
                OrderVec = Vector2.ClampMagnitude(OrderVec + new Vector2(s.look.x, s.look.y * iy) * 0.11f, 1f);
                int was = OrderSel;
                if (s.digit > 0) { float da = (s.digit - 1) * 45f * Mathf.Deg2Rad; OrderVec = new Vector2(Mathf.Sin(da), Mathf.Cos(da)) * 0.8f; }
                else if (s.launchSquad > 0) { float da = (s.launchSquad - 1) * 45f * Mathf.Deg2Rad; OrderVec = new Vector2(Mathf.Sin(da), Mathf.Cos(da)) * 0.8f; }
                s.launchSquad = 0;
                if (s.altFire || s.altHeld) OrderVec = Vector2.zero;                   // the right button takes it back
                if (OrderVec.magnitude < 0.24f) OrderSel = -1;                         // … and so does the middle of the wheel
                else if (OrderVec.magnitude > 0.34f)
                {
                    float a = Mathf.Repeat(Mathf.Atan2(OrderVec.x, OrderVec.y) * Mathf.Rad2Deg + 22.5f, 360f);
                    OrderSel = Mathf.Clamp((int)(a / 45f), 0, 7);
                }
                if (OrderSel != was) G.Audio?.Sfx(Snd.LockTick, 0.5f, 1.1f);
                s.look = Vector2.zero; s.fire = false; s.altFire = false; s.altHeld = false;
                return;
            }
            if (!OrderOpen) return;
            OrderOpen = false;
            if (OrderSel >= 0) Give(OrderSel);
            OrderSel = -1;
        }

        public void Give(int order)
        {
            OrdersGiven++;
            Chat c;
            switch (order)
            {
                case 0:
                {
                    Ship t = under != null && under.alive ? under : Target != null && Target.capital && Target.team == Team.Red && Target.alive ? Target : B.AutoLay && Fair(lay) ? lay : NearestEnemyCap();
                    if (t == null) { Denied("目標がない"); return; }
                    B.SetFocusBlue(t); FocusMarks++;
                    G.Ui?.Toast("集中攻撃：〈" + t.name + "〉");
                    c = Chat.FocusMarked;
                    break;
                }
                case 1: B.Order = FleetOrder.Charge; c = Chat.OrdCharge; break;
                case 2: B.Secondary = SecMode.AntiShip; c = Chat.OrdSecShip; break;
                case 3: B.Secondary = SecMode.AntiAir; c = Chat.OrdSecAir; break;
                case 4: B.Order = FleetOrder.Free; c = Chat.OrdFree; break;
                case 5: B.Order = FleetOrder.Line; c = Chat.OrdLine; break;
                case 6: B.Order = FleetOrder.Escort; c = Chat.OrdEscort; break;
                default: B.Secondary = SecMode.Auto; c = Chat.OrdSecAuto; break;
            }
            G.Audio?.Sfx(Snd.Telegraph, 0.9f);
            Radio.Chatter(c, B.EscortName(), true);
        }

        Ship NearestEnemyCap()
        {
            Ship best = null; float bd = float.MaxValue; Ship f = W.flagship;
            for (int i = 0; i < B.Caps.Count; i++)
            {
                Ship o = B.Caps[i].s;
                if (o.team != Team.Red || !o.alive || o.spawn01 < 1f || f == null) continue;
                float d = (o.pos - f.pos).sqrMagnitude;
                if (d < bd) { bd = d; best = o; }
            }
            return best;
        }

        /// <summary>The bridge repeats the captain's helm orders: engine telegraph steps, rudder held over.</summary>
        void HelmTalk(Cap fc, InputState s, float dt)
        {
            if (fc == null) return;
            float o = fc.ordered01;
            int step = o < -0.02f ? 0 : o < 0.06f ? 1 : o < 0.25f ? 2 : o < 0.45f ? 3 : o < 0.65f ? 4 : o < 0.9f ? 5 : 6;
            if (B.AutoFight && B.HelmT <= 0f) { saidStep = step; stepT = turnT = 0f; turnDir = 0; return; }      // (the helmsman does not repeat his own orders)
            stepT = Mathf.Abs(s.throttle) > 0.1f ? 0f : stepT + dt;
            if (step != saidStep && stepT > 0.35f)
            {
                saidStep = step;
                G.Audio?.Sfx(Snd.Telegraph, 0.8f);
                Radio.Say("機関科", (step <= 1 ? Tables.Telegraph[step] : "両舷前進、" + Tables.Telegraph[step]) + "、よーそろー！", Team.Blue, false);
            }
            int dir = s.strafe > 0.3f ? 1 : s.strafe < -0.3f ? -1 : 0;
            turnT = dir != 0 && dir == turnDir ? turnT + dt : 0f;
            turnDir = dir;
            if (turnT > 0.9f && turnT - dt <= 0.9f) Radio.Chatter(dir > 0 ? Chat.HelmRight : Chat.HelmLeft);
        }

        /// <summary>"Up" for the hand on the mouse: up on the screen, whatever way the craft is banked.</summary>
        public static Vector3 HandUp(Ship k) { return G.Cam != null ? G.Cam.transform.up : k.rideUp.sqrMagnitude > 0.5f ? k.rideUp : k.Up; }
        const float AimLeadX = 31f, AimLeadY = 21f;      // how far the aim may run ahead of the nose (deg), sideways and up or down on the screen

        void RotateAim(Ship k, Vector2 look)
        {
            Vector3 a = W.aimDir;
            Vector3 upRef = HandUp(k);
            Vector3 u = upRef - a * Vector3.Dot(upRef, a);
            if (u.sqrMagnitude < 1e-4f) { Vector3 alt = k.Forward; u = alt - a * Vector3.Dot(alt, a); }
            u = u.sqrMagnitude > 1e-6f ? u.normalized : Vector3.up;
            if (look.x != 0f) a = Quaternion.AngleAxis(look.x, u) * a;
            if (look.y != 0f)
            {
                Vector3 r = Vector3.Cross(u, a);
                if (r.sqrMagnitude > 1e-6f) a = Quaternion.AngleAxis(-look.y, r.normalized) * a;
            }
            // keep the aim within reach of the nose so the craft can follow it (loops work, no runaway); less far up and down, where the picture is narrow
            Vector3 nose = k.Forward, nu = upRef - nose * Vector3.Dot(upRef, nose);
            nu = nu.sqrMagnitude > 1e-4f ? nu.normalized : k.Up;
            Vector3 nr = Vector3.Cross(nu, nose);
            float ax = Mathf.Atan2(Vector3.Dot(a, nr), Vector3.Dot(a, nose)) * Mathf.Rad2Deg, ay = Mathf.Asin(Mathf.Clamp(Vector3.Dot(a, nu), -1f, 1f)) * Mathf.Rad2Deg;
            float lead = Mathf.Sqrt(ax * ax / (AimLeadX * AimLeadX) + ay * ay / (AimLeadY * AimLeadY));
            if (lead > 1f)
            {
                ax *= Mathf.Deg2Rad / lead; ay *= Mathf.Deg2Rad / lead;
                a = (nose * Mathf.Cos(ax) + nr * Mathf.Sin(ax)) * Mathf.Cos(ay) + nu * Mathf.Sin(ay);
            }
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

            // the big guns forgive a near miss: a sight laid just off the hull settles on the nearest part of it
            onTarget = hit != null;
            Vector3 snap = Vector3.zero; bool snapped = false;
            if (!fighter && hit == null)
            {
                float slack = W.scope ? 0.022f * W.scopeFov : 0.95f;                // degrees
                for (int i = 0; i < B.Caps.Count; i++)
                {
                    Ship s = B.Caps[i].s;
                    if (!s.alive || s.team == Team.Blue || s.spawn01 < 1f) continue;
                    Vector3 to = s.pos - origin; float d = to.magnitude;
                    if (d < 1f || d > 7000f || Vector3.Angle(dir, to) > slack + Mathf.Atan2(s.radius, d) * Mathf.Rad2Deg) continue;
                    Sphere[] hs = Layouts.Get(s.team, s.cls).hull;
                    for (int j = 0; j < hs.Length; j++)
                    {
                        Vector3 c = s.ToWorld(hs[j].c), cv = c - origin; float cd = cv.magnitude;
                        float miss = Vector3.Angle(dir, cv) - Mathf.Atan2(hs[j].r, cd) * Mathf.Rad2Deg;
                        if (miss >= slack) continue;
                        slack = miss; hit = s; best = cd; snapped = true;
                        Vector3 off = origin + dir * Vector3.Dot(cv, dir) - c;
                        snap = c + (off.sqrMagnitude > 1f ? off.normalized * (hs[j].r * 0.55f) : Vector3.zero);
                    }
                }
                onTarget = snapped;
            }

            under = hit;

            // reticle target: the enemy nearest the reticle (angular), ray hit preferred unless a small craft sits closer to it
            Ship tgt = null; float tScore = fighter ? 6f : W.scope ? 1.6f : 3f;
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

            if (!fighter && B.Shell == 1)
            {
                // Type 3 shells: the fire control tracks the aircraft nearest the sight, weighted toward the thick of a formation
                Ship air = null; float bs = W.scope ? 3.2f : 7.5f;
                for (int i = 0; i < W.ships.Count; i++)
                {
                    Ship o = W.ships[i];
                    if (o.capital || !o.alive || o.team == Team.Blue || o.spawn01 < 1f) continue;
                    Vector3 to = o.pos - origin; float d = to.magnitude;
                    if (d < 500f || d > 5600f) continue;
                    float a = Vector3.Angle(dir, to);
                    if (a > 9f) continue;
                    int mates = 0;
                    for (int j = 0; j < W.ships.Count; j++)
                    {
                        Ship q = W.ships[j];
                        if (q != o && !q.capital && q.alive && q.team == Team.Red && (q.pos - o.pos).sqrMagnitude < 220f * 220f) mates++;
                    }
                    float sc = a - Mathf.Min(mates, 5) * 0.35f - (o == lastTarget ? 0.8f : 0f);
                    if (sc < bs) { bs = sc; air = o; }
                }
                Ship fl = W.flagship;
                if (air != null)
                {
                    AimShip = air; Target = air; lastTarget = air; onTarget = true;
                    W.aimPoint = air.pos;
                    HasLead = true;
                    LeadPoint = fl != null ? M.Lead(fl.pos, fl.vel, air.pos, air.vel, Tables.SanSpeed) : air.pos;
                    B.FuseRange = fl != null ? Vector3.Distance(fl.pos, LeadPoint) : 1800f;
                }
                else
                {
                    AimShip = hit; onTarget = false; HasLead = false;
                    float rng01 = hit != null ? best : 2200f;
                    W.aimPoint = origin + dir * rng01; Target = hit; lastTarget = hit;
                    B.FuseRange = fl != null ? Vector3.Distance(fl.pos, W.aimPoint) : rng01;
                }
                return;
            }

            // near an enemy but off its hull: at least shoot to its range
            if (hit == null && tgt != null && tgt.capital && !fighter) best = Mathf.Min(6500f, Vector3.Distance(origin, tgt.pos));
            AimShip = hit;
            W.aimPoint = snapped ? snap : origin + dir * best;
            Target = tgt;
            lastTarget = tgt;
            HasLead = false;
            if (tgt != null && p != null)
            {
                Ship shooter = fighter ? p : (W.flagship != null ? W.flagship : p);
                Vector3 tp = tgt.pos;
                CraftStatus cs = fighter && G.Craft != null ? G.Craft.PlayerStatus : null;
                if (cs != null && tgt.capital && cs.lockTarget == tgt && cs.lockSub >= 0 && tgt.subs != null) tp = tgt.ToWorld(tgt.subs[cs.lockSub].localPos);
                LeadPoint = M.Lead(shooter.pos, shooter.vel, tp, tgt.vel, fighter ? Tables.LaserSpeed : Tables.MainSpeed);
                // the ship's gunnery computer leads the target by itself: only the pilot needs a lead mark
                HasLead = fighter && (!tgt.capital || (cs != null && cs.lockTarget == tgt && cs.lockSub >= 0));
            }
        }

        // ═════════════════════════════ the gunnery officer ═════════════════════════════
        static bool Fair(Ship s) { return s != null && s.alive && s.spawn01 >= 1f && s.team == Team.Red; }

        /// <summary>The enemy ship the captain is looking at: under his eyes or next to them.</summary>
        Ship LookedAt()
        {
            if (Fair(under)) return under;
            Vector3 o = G.Cam != null ? G.Cam.transform.position : W.flagship.pos;
            Ship best = null; float bs = W.scope ? 1.0f : 2.2f;
            for (int i = 0; i < B.Caps.Count; i++)
            {
                Ship s = B.Caps[i].s;
                if (!Fair(s)) continue;
                Vector3 to = s.pos - o; float d = to.magnitude;
                if (d < 1f) continue;
                float a = Vector3.Angle(W.aimDir, to) - Mathf.Atan2(s.radius, d) * Mathf.Rad2Deg * 0.8f;
                if (a < bs) { bs = a; best = s; }
            }
            return best;
        }

        /// <summary>Automatic aim: he keeps the main guns on the ship the captain pointed out last — by designating her, or by looking at her when he gave the
        /// order to fire — and finds the next one himself when she is gone. With Type 3 shells he follows the thickest flight of aircraft.</summary>
        void Gunnery(InputState s, float dt)
        {
            Ship f = W.flagship; Cap fc = B.FlagCap;
            bool press = s.fire && !fireWas; fireWas = s.fire;
            Ship look = LookedAt();
            seenT = look != null && look == seen ? seenT + dt : 0f; seen = look;
            if (!B.AutoLay) { lay = layAir = gunOn = null; B.LayCap = null; focusWas = B.FocusBlue; return; }

            Ship was = lay; bool told = false;
            if (!Fair(lay)) lay = null;
            if (B.FocusBlue != focusWas) { focusWas = B.FocusBlue; if (Fair(focusWas)) lay = focusWas; }
            else if (press && B.Shell == 0 && seen != null && seen != lay && seenT > 0.08f) { lay = seen; told = true; }
            if (lay == null) lay = Fair(B.FocusBlue) ? B.FocusBlue : seen != null ? seen : fc != null && Fair(fc.target) ? fc.target : NearestEnemyCap();
            if (lay != was && lay != null)
            {
                if (told) G.Audio?.Sfx(Snd.TargetMark, 0.8f);
                if (told || (was != null && lay != B.FocusBlue)) Radio.Chatter(Chat.LayOn, lay.name, told);
            }
            B.LayCap = lay;

            Ship on = lay;
            if (B.Shell == 1)
            {
                airT -= dt;
                if (layAir != null) { float d = Vector3.Distance(layAir.pos, f.pos); if (!Fair(layAir) || d > 5600f || d < 350f) { layAir = null; airT = 0f; } }
                if (press && Fair(AimShip) && !AimShip.capital) { layAir = AimShip; airT = 3f; }              // the captain has pointed these out
                else if (airT <= 0f) { airT = 0.6f; layAir = Thickest(f, layAir); }
                on = layAir;
            }
            else layAir = null;
            gunOn = on;
            // she goes on fighting by herself when the aircraft are gone: after a moment without any in reach he takes energy bolts again
            noAirT = B.AutoFight && B.Shell == 1 && on == null && B.ShellT <= 0f && !B.Over ? noAirT + dt : 0f;
            if (noAirT > 4f) { noAirT = 0f; ChangeShell(); }

            HasLead = false;
            if (on == null) W.aimPoint = f.pos + f.Forward * FarAim;
            else if (on.capital) W.aimPoint = Battle.Middle(on);
            else
            {
                W.aimPoint = on.pos; HasLead = true;
                LeadPoint = M.Lead(f.pos, f.vel, on.pos, on.vel, Tables.SanSpeed);
                B.FuseRange = Vector3.Distance(f.pos, LeadPoint);
            }
            B.PlayerAimShip = on; B.PlayerAimPoint = W.aimPoint;
            if (on == null) B.PlayerFire = false;
            if (!press || (B.AutoFight && on != null)) return;
            if (on == null) { Denied(B.Shell == 1 ? "射程内に敵機なし" : "敵艦なし"); return; }
            B.FireOrder();
            G.Audio?.Sfx(Snd.SquadOrder, 0.55f, 0.82f);                                    // the order is heard at once, whatever the guns are doing
            Radio.Chatter(B.Shell == 1 ? Chat.FireSan : Chat.FireAt, lay != null ? lay.name : "");
        }

        void ChangeShell()
        {
            B.SwitchShell();
            G.Audio?.Sfx(Snd.ShellChange, 1f);
            Radio.Chatter(B.Shell == 1 ? Chat.ShellSan : Chat.ShellEnergy, null, true);
        }

        /// <summary>The flight worth a Type 3 shell: many aircraft close together, near, where the guns bear. The one already followed is preferred.</summary>
        Ship Thickest(Ship f, Ship now)
        {
            Ship best = null; float bs = 0f; var ships = W.ships;
            for (int i = 0; i < ships.Count; i++)
            {
                Ship o = ships[i];
                if (o.capital || !Fair(o)) continue;
                float d = Vector3.Distance(o.pos, f.pos);
                if (d < 600f || d > 4600f) continue;
                int guns = B.GunsOn(o.pos);
                if (guns == 0) continue;
                int mates = 0;
                for (int j = 0; j < ships.Count; j++) { Ship q = ships[j]; if (q != o && !q.capital && q.alive && q.team == Team.Red && (q.pos - o.pos).sqrMagnitude < 240f * 240f) mates++; }
                float sc = (1f + 0.6f * Mathf.Min(mates, 8)) * (0.4f + 0.2f * guns) / (d + 900f) * (o.cls == ShipClass.Bomber ? 1.3f : 1f) * (o == now ? 1.5f : 1f);
                if (sc > bs) { bs = sc; best = o; }
            }
            return best;
        }

        void SetLay(bool auto)
        {
            B.AutoLay = auto; B.CeaseFire();
            if (!auto) B.AutoFight = false;
            lay = layAir = gunOn = null; focusWas = B.FocusBlue;
        }
        void KeepLay()
        {
            Settings st = G.Save != null ? G.Save.Settings : null;
            setManual = !B.AutoLay;
            if (st != null && st.manualAim != setManual) { st.manualAim = setManual; G.Save.SaveSoon(); }
        }
        /// <summary>T: the main guns are laid by the gunnery officer, or by the captain with his own sight.</summary>
        void ToggleLay()
        {
            SetLay(!B.AutoLay); KeepLay(); LaySwitches++;
            G.Audio?.Sfx(Snd.Telegraph, 0.9f);
            G.Ui?.Toast(B.AutoLay ? "照準：自動 — 砲術長が目標を追う" : "照準：手動 — 自分で合わせる");
            Radio.Chatter(B.AutoLay ? Chat.LayAuto : Chat.LayOwn, null, true);
        }
        /// <summary>G: she fights on her own — guns, helm, squadrons — until the captain takes that order back. What he orders meanwhile still holds.</summary>
        void ToggleFight() { SetFight(!B.AutoFight, true); }
        public void SetFight(bool on, bool say)
        {
            if (on && !B.AutoLay) { SetLay(true); KeepLay(); }
            B.AutoFight = on; B.HelmT = 0f; B.CeaseFire();
            if (!say) return;
            FightOrders++;
            G.Audio?.Sfx(Snd.Telegraph, 0.9f);
            G.Ui?.Toast(on ? "自動戦闘　開始 — 砲撃も操艦も艦に任せる" : "自動戦闘　終了 — 命令を待って撃つ");
            Radio.Chatter(on ? Chat.FightOn : Chat.FightOff, null, true);
        }

        /// <summary>The telescope comes up on what the captain looks at; if that is nothing, it turns to the ship the guns are on.</summary>
        void RaiseScope()
        {
            scopeOn = null; swing = 0f;
            if (!B.AutoLay) return;
            if (seen != null && B.Shell == 0) { scopeOn = seen; if (seen != under) swing = 0.45f; }        // (he looked beside her: it settles on her)
            else if (gunOn != null && gunOn.alive) { scopeOn = gunOn; swing = 0.45f; }
            Bearing(out scopeYaw, out scopePitch);
        }
        void Bearing(out float y, out float p)
        {
            y = yaw; p = pitch;
            if (scopeOn == null) return;
            Vector3 d = (scopeOn.capital ? Battle.Middle(scopeOn) : scopeOn.pos) - (G.Cam != null ? G.Cam.transform.position : W.flagship.pos);
            float m = d.magnitude;
            if (m < 1f) return;
            y = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; p = Mathf.Asin(Mathf.Clamp(d.y / m, -1f, 1f)) * Mathf.Rad2Deg;
        }
        /// <summary>It is carried along with the ship it is on; the hand on the mouse moves it from there.</summary>
        void FollowScope(float dt)
        {
            if (scopeOn != null && !scopeOn.alive) scopeOn = null;
            if (scopeOn == null) return;
            float y, p; Bearing(out y, out p);
            if (swing > 0f)
            {
                swing -= dt; float k = 1f - Mathf.Exp(-13f * dt);
                yaw = Mathf.Repeat(yaw + Mathf.DeltaAngle(yaw, y) * k + 180f, 360f) - 180f; pitch = Mathf.Clamp(Mathf.Lerp(pitch, p, k), -80f, 80f);
            }
            else
            {
                yaw = Mathf.Repeat(yaw + Mathf.DeltaAngle(scopeYaw, y) + 180f, 360f) - 180f; pitch = Mathf.Clamp(pitch + p - scopePitch, -80f, 80f);
            }
            scopeYaw = y; scopePitch = p;
        }

        // ═════════════════════════════ command actions ═════════════════════════════
        void Mark()
        {
            Ship t = under != null ? under : Target;                    // (with Type 3 shells the target is an aircraft; the order means the ship behind it)
            if (B.AutoLay && (t == null || !t.capital) && Fair(lay)) t = lay;       // nothing before his eyes: the ship the guns are on
            if (t != null && t.capital && t.team == Team.Red && t.alive)
            {
                if (B.FocusBlue == t) { B.SetFocusBlue(null); G.Audio?.Sfx(Snd.TargetMark, 0.6f, 0.8f); G.Ui?.Toast("集中攻撃　解除"); }
                else
                {
                    B.SetFocusBlue(t);
                    FocusMarks++;
                    G.Audio?.Sfx(Snd.TargetMark, 0.9f);
                    G.Ui?.Toast("集中攻撃：〈" + t.name + "〉");
                    Radio.Chatter(Chat.FocusMarked);
                }
            }
            else if (B.FocusBlue != null) { B.SetFocusBlue(null); G.Audio?.Sfx(Snd.TargetMark, 0.6f, 0.8f); G.Ui?.Toast("集中攻撃　解除"); }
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
                G.Ui?.Toast("集中攻撃：〈" + c.s.name + "〉");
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

        string denyText = ""; float denyAt = -99f;
        void Denied(string toast)
        {
            G.Audio?.Sfx(Snd.Denied, 0.7f);
            if (toast == null) return;
            if (W.mode == PlayerMode.Command) { denyText = toast; denyAt = G.Time; }      // said where the captain is looking: under the sight
            else G.Ui?.Toast(toast);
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
            launchT = 0f; outT = 0f; downPending = false; wentOut = false; counting = thrown = false;
            W.hallOn = false; W.hallHold = 0f; W.landing = false;
            B.PlayerCraftDied = false;
            B.BridgeShellsT = G.Time + Tables.MainLife;                  // what is still in flight was fired by the captain
            if (B.Shell == 1) { B.SwitchShell(); G.Ui?.Toast("主砲は砲術長が指揮 — エネルギー弾に戻す"); }
            fc.retargetT = 0f;
            // look along the catapult so the camera does not snap
            W.aimDir = k.Forward;
            Launches++;
            Radio.Chatter(Chat.PlayerLaunch, null, true);
            return true;
        }

        void Dock(Ship k)
        {
            Docks++;
            G.Audio?.Sfx(Snd.Dock, 1f);
            Radio.Chatter(Chat.PlayerDock, null, true);
            if (G.Craft != null && G.Craft.Land(k, W.flagship)) { W.mode = PlayerMode.Launching; W.launch01 = 0f; W.landing = true; W.land01 = 0f; landT = 0f; }
            else PutAway(k);
        }
        float landT;
        void PutAway(Ship k)
        {
            k.alive = false;
            k.docked = true;
            W.ships.Remove(k);
            BackToCommand(DockRelaunch);
        }
        /// <summary>Test: comes home from wherever he is.</summary>
        public void TestDock() { if (W.mode == PlayerMode.Fighter && W.player != null && !W.player.capital && W.player.alive) Dock(W.player); }

        public void BackToCommand(float relaunch)
        {
            Ship f = W.flagship;
            W.mode = PlayerMode.Command;
            W.launch01 = 0f; W.hallOn = false; W.landing = false; WaitRelease = true;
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
            if (f != null)
            {
                Ship tg = B.Focus(Team.Blue);
                float bd = float.MaxValue;
                if (tg == null || !tg.alive)
                    for (int i = 0; i < W.ships.Count; i++)
                    {
                        Ship o = W.ships[i];
                        if (!o.capital || !o.alive || o.team != Team.Red) continue;
                        float d = (o.pos - f.pos).sqrMagnitude;
                        if (d < bd) { bd = d; tg = o; }
                    }
                a = tg != null && tg.alive ? (tg.pos - f.pos).normalized : f.Forward;
            }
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
            bool auto = B.AutoLay && W.mode == PlayerMode.Command, held = gunOn != null && gunOn.alive;
            h.target = auto ? (held ? gunOn : null) : Target;
            h.autoLay = B.AutoLay; h.autoFight = B.AutoFight; h.fireOrder = B.Ordered; h.orders = B.FireOrders; h.ownHelm = !B.AutoFight || B.HelmT > 0f;
            h.looked = auto && B.Shell == 0 && seen != null && seen != gunOn && seenT > 0.08f ? seen : null;
            h.hasLead = HasLead;
            h.leadPoint = LeadPoint;
            h.outOfBounds = OutOfBounds;
            h.canDock = CanDock; h.dockCue = CanDock && wentOut;
            h.scope = W.scope; h.onTarget = W.mode == PlayerMode.Command && (auto ? held && B.GunsLaid : onTarget);
            Ship ranged = auto ? (h.looked != null ? h.looked : held ? gunOn : null) : AimShip;
            h.aimDist = ranged != null && f != null ? Vector3.Distance(f.pos, ranged.pos) : 0f;
            h.orderOpen = OrderOpen; h.orderSel = OrderSel; h.orderVec = OrderVec;
            B.FillGuns(h);

            if (W.mode == PlayerMode.Command || p == null || p.capital)
            {
                Ship s = f;
                h.hull = s != null ? s.hull : 0f; h.maxHull = s != null ? s.maxHull : 1f;
                h.shield = s != null ? s.shield : 0f; h.maxShield = s != null ? s.maxShield : 1f;
                h.speed = fc != null ? fc.speed : 0f;
                h.throttle01 = fc != null ? Mathf.Clamp01(fc.ordered01) : 0f;
                h.boost01 = 0f; h.lock01 = 0f; h.gunHeat01 = 0f;
                h.missiles = h.missilesMax = h.torpedoes = h.torpedoesMax = 0;
                h.lockTarget = null; h.missileWarning = false; h.lockSub = -1; h.chaser = null; h.braking = h.tailing = false;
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
                    h.lockSub = cs.lockSub; h.chaser = cs.chaser; h.braking = cs.braking; h.tailing = cs.tailing;
                    h.missileReload01 = cs.missileReload01; h.torpedoReload01 = cs.torpedoReload01;
                }
                h.noseDir = p.Forward;
            }

            h.blueLost = B.CapitalsLost; h.redLost = B.EnemyCapitalsDown; h.goal = B.Goal(); h.deny = denyText; h.denyAt = denyAt;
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
