// The battle HUD: fleet status, own ship, squadron / weapon slots, radar, and the vector overlay (reticle, brackets, lead markers).
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Star
{
    public sealed partial class Ui
    {
        sealed class Slot { public VisualElement root, fill; public Label key, name, sub; public string lastSub = "", lastName = ""; }
        struct Cmd { public byte type; public Vector2 a, b; public float r, v, w; public Color c; }
        const byte CBracket = 0, CDiamond = 1, CRing = 2, CArc = 3, CArrow = 4, CLine = 5, CCaret = 6, CDot = 7, CCross = 8, CBar = 9, CTicks = 10;

        HudState hs;
        Label fleetBlue, fleetRed, clockLabel, missionLabel, ownName, ownSub, hullNum, shieldNum, enemyName, speedNum, speedCap, scoreNum, reticleNote;
        VisualElement hullFill, shieldFill, flagMini, flagHullFill, flagShieldFill, enemyRoot, enemyHullFill, enemyShieldFill, radar, reticleNoteRoot;
        readonly VisualElement[] pipsB = new VisualElement[8], pipsR = new VisualElement[8];
        readonly Slot[] slots = new Slot[4];
        readonly List<Cmd> cmds = new List<Cmd>(128);
        readonly Label[] marks = new Label[14]; int markN;
        float lastHp = -1f, markTextT, warnPulse;
        bool lowHull;
        int lastClock = -1, lastScore = -1, lastSpeed = -1, lastHull = -1, lastShield = -1, lastBC = -1, lastRC = -1;
        Ship lastOwn;
        string lastMission, lastEnemy, lastNote = "";
        static readonly string[] SquadNames = { "戦闘機隊", "迎撃機隊", "雷撃機隊" };

        void BuildHud()
        {
            hud = E("fill", root);
            overlay = E("fill", hud);
            overlay.generateVisualContent += DrawOverlay;
            markLayer = E("fill", hud);
            for (int i = 0; i < marks.Length; i++) { marks[i] = L("", "mark", markLayer); marks[i].style.display = DisplayStyle.None; }

            // top: fleet balance
            VisualElement top = E("hud-top", hud);
            VisualElement fleet = E("fleet", top);
            VisualElement fb = E("fleet-side", fleet); fb.style.alignItems = Align.FlexEnd;
            fleetBlue = L("蒼星艦隊", "fleet-name blue", fb);
            VisualElement pb = E("pips", fb); pb.style.flexDirection = FlexDirection.RowReverse;
            for (int i = 0; i < 8; i++) pipsB[i] = E("pip", pb);
            VisualElement ck = E("clock", fleet);
            clockLabel = L("00:00", "clock-time", ck);
            missionLabel = L("", "mission", ck);
            VisualElement fr = E("fleet-side", fleet);
            fleetRed = L("赫灼艦隊", "fleet-name red", fr);
            VisualElement pr = E("pips", fr);
            for (int i = 0; i < 8; i++) pipsR[i] = E("pip pip-red", pr);

            // enemy flagship
            enemyRoot = E("enemyflag panel", hud); enemyRoot.style.borderLeftWidth = 4; enemyRoot.style.borderLeftColor = Red;
            L("敵旗艦", "cap red", enemyRoot);
            enemyName = L("", "jp", enemyRoot);
            VisualElement eb = Bar(enemyRoot, out enemyShieldFill, "bar bar-thin"); eb.style.marginTop = 6; enemyShieldFill.style.backgroundColor = new Color(1f, 0.72f, 0.5f);
            VisualElement eh = Bar(enemyRoot, out enemyHullFill); eh.style.marginTop = 4; enemyHullFill.style.backgroundColor = Red;
            enemyRoot.style.display = DisplayStyle.None;

            // own ship
            VisualElement own = E("own panel cut", hud);
            ownSub = L("", "cap", own);
            ownName = L("", "own-name", own);
            VisualElement r1 = E("row", own); r1.style.marginTop = 8;
            L("シールド", "small", r1).style.width = 96;
            VisualElement sb = Bar(r1, out shieldFill); sb.style.flexGrow = 1; shieldFill.style.backgroundColor = new Color(0.55f, 0.9f, 1f);
            shieldNum = L("0", "num", r1); shieldNum.style.width = 96; shieldNum.style.unityTextAlign = TextAnchor.MiddleRight; shieldNum.style.fontSize = 24;
            VisualElement r2 = E("row", own); r2.style.marginTop = 4;
            L("船体", "small", r2).style.width = 96;
            VisualElement hb = Bar(r2, out hullFill); hb.style.flexGrow = 1; hullFill.style.backgroundColor = new Color(0.62f, 1f, 0.72f);
            hullNum = L("0", "num", r2); hullNum.style.width = 96; hullNum.style.unityTextAlign = TextAnchor.MiddleRight; hullNum.style.fontSize = 24;

            flagMini = E("flagmini panel cut", hud);
            L("旗艦", "cap", flagMini);
            VisualElement fs = Bar(flagMini, out flagShieldFill, "bar bar-thin"); fs.style.marginTop = 6; flagShieldFill.style.backgroundColor = new Color(0.55f, 0.9f, 1f);
            VisualElement fh = Bar(flagMini, out flagHullFill); fh.style.marginTop = 4; flagHullFill.style.backgroundColor = new Color(0.62f, 1f, 0.72f);

            // slots
            VisualElement sl = E("slots", hud);
            for (int i = 0; i < 4; i++)
            {
                var s = new Slot { root = E("slot", sl) };
                VisualElement row = E("row", s.root);
                s.key = L("", "slot-key", row);
                s.name = L("", "slot-name", row);
                s.sub = L("", "slot-sub", s.root);
                VisualElement b = Bar(s.root, out s.fill, "bar bar-thin"); b.style.marginTop = 6;
                slots[i] = s;
            }

            // speed + score
            VisualElement sp = E("speed", hud);
            scoreNum = L("0", "num", sp); L("SCORE", "cap", sp);
            speedNum = L("0", "num", sp); speedNum.style.marginTop = 8; speedCap = L("速力 m/s", "cap", sp);

            // radar
            radar = E("radar", hud);
            radar.generateVisualContent += DrawRadar;

            reticleNoteRoot = E("fill", hud); reticleNoteRoot.style.alignItems = Align.Center;
            reticleNote = L("", "cap amber", reticleNoteRoot); reticleNote.style.position = Position.Absolute; reticleNote.style.top = Length.Percent(50); reticleNote.style.marginTop = 74;
        }

        public void SetHudVisible(bool visible)
        {
            if (hudOn == visible) return;
            hudOn = visible;
            Show(hud, visible, 0.3f);
            if (!visible) { warnRoot.style.display = DisplayStyle.None; lowHull = false; }
        }

        public void UpdateHud(HudState s)
        {
            hs = s;
            if (s == null) return;
            float hp = s.hull + s.shield;
            Ship own = G.W.player;
            if (own == lastOwn && lastHp >= 0f && hp < lastHp - 0.5f)
            {
                float lost = (lastHp - hp) / Mathf.Max(1f, s.maxHull + s.maxShield);
                hurtV = Mathf.Min(1f, hurtV + 0.18f + lost * 6f);
                if (s.mode != PlayerMode.Command) Gfx.Shake(0.16f + lost * 2f);
            }
            lastHp = hp; lastOwn = own;
            lowHull = s.maxHull > 0f && s.hull / s.maxHull < 0.3f;
        }

        void SetSlot(int i, string key, string name, string sub, float fill, bool dim, Color col)
        {
            var s = slots[i];
            if (s.lastName != name) { s.lastName = name; s.name.text = name; s.key.text = key; }
            if (s.lastSub != sub) { s.lastSub = sub; s.sub.text = sub; }
            SetBar(s.fill, fill);
            s.fill.style.backgroundColor = col;
            s.root.EnableInClassList("slot-dim", dim);
        }

        bool Proj(Vector3 world, out Vector2 p, out float dist)
        {
            Vector3 vp = Gfx.Cam.WorldToViewportPoint(world);
            dist = vp.z;
            p = new Vector2(vp.x * PanelW, (1f - vp.y) * PanelH);
            return vp.z > 1f;
        }

        void Add(byte type, Vector2 a, float r, Color c, float w = 2f, float v = 0f, Vector2 b = default(Vector2))
        {
            cmds.Add(new Cmd { type = type, a = a, b = b, r = r, c = c, w = w, v = v });
        }

        Label Mark(Vector2 p, Color c, bool refresh, string text)
        {
            if (markN >= marks.Length) return null;
            var l = marks[markN++];
            l.style.display = DisplayStyle.Flex;
            Move(l, p.x, p.y);
            l.style.color = c;
            if (refresh && text != null && l.text != text) l.text = text;
            return l;
        }

        static string Km(float m) { return m >= 1000f ? (m / 1000f).ToString("0.0") + "km" : ((int)m).ToString() + "m"; }

        void TickHud(float udt)
        {
            var s = hs;
            if (s == null || Gfx.Cam == null) return;
            var w = G.W;
            float W = PanelW, H = PanelH;
            Vector2 c = new Vector2(W * 0.5f, H * 0.5f);
            bool cmd = s.mode == PlayerMode.Command;
            bool fly = s.mode == PlayerMode.Fighter;
            markTextT -= udt;
            bool refresh = markTextT <= 0f;
            if (refresh) markTextT = 0.15f;

            // ── text panels ──
            int ck = (int)s.time;
            if (ck != lastClock) { lastClock = ck; clockLabel.text = Clock(s.time); }
            if (s.missionName != lastMission) { lastMission = s.missionName; missionLabel.text = s.missionName ?? ""; }
            if (s.score != lastScore) { lastScore = s.score; scoreNum.text = s.score.ToString("N0"); }
            int spd = (int)s.speed;
            if (spd != lastSpeed) { lastSpeed = spd; speedNum.text = spd.ToString(); }
            for (int i = 0; i < 8; i++) { pipsB[i].EnableInClassList("pip-off", i >= s.blueCapitals); pipsR[i].EnableInClassList("pip-off", i >= s.redCapitals); }
            if (s.blueCraft != lastBC) { lastBC = s.blueCraft; fleetBlue.text = "艦載機 " + s.blueCraft + "　蒼星艦隊"; }
            if (s.redCraft != lastRC) { lastRC = s.redCraft; fleetRed.text = "赫灼艦隊　艦載機 " + s.redCraft; }
            Ship own = w.player;
            if (own != null)
            {
                string nm = own.capital ? "〈" + own.name + "〉" : "自機 " + Tables.ClassName(own.cls);
                if (ownName.text != nm) { ownName.text = nm; ownSub.text = own.capital ? "旗艦　" + Tables.ClassName(own.cls) : "FIGHTER"; }
            }
            SetBar(hullFill, s.maxHull > 0 ? s.hull / s.maxHull : 0f); SetBar(shieldFill, s.maxShield > 0 ? s.shield / s.maxShield : 0f);
            hullFill.style.backgroundColor = lowHull ? Red : new Color(0.62f, 1f, 0.72f);
            int hi = Mathf.CeilToInt(s.hull), si = Mathf.CeilToInt(s.shield);
            if (hi != lastHull) { lastHull = hi; hullNum.text = hi.ToString(); }
            if (si != lastShield) { lastShield = si; shieldNum.text = si.ToString(); }
            flagMini.style.display = cmd ? DisplayStyle.None : DisplayStyle.Flex;
            if (!cmd) { SetBar(flagHullFill, s.flagHull01); SetBar(flagShieldFill, s.flagShield01); }
            if (s.enemyFlagVisible)
            {
                enemyRoot.style.display = DisplayStyle.Flex;
                if (s.enemyFlagName != lastEnemy) { lastEnemy = s.enemyFlagName; enemyName.text = "〈" + (s.enemyFlagName ?? "") + "〉"; }
                SetBar(enemyHullFill, s.enemyFlagHull01); SetBar(enemyShieldFill, s.enemyFlagShield01);
            }
            else enemyRoot.style.display = DisplayStyle.None;

            if (cmd)
            {
                for (int i = 0; i < 3; i++)
                {
                    var q = s.squads[i];
                    bool ready = q.ready01 >= 1f && q.reserve > 0;
                    SetSlot(i, (i + 1).ToString(), SquadNames[i], "予備 " + q.reserve + "　出撃中 " + q.active, q.reserve > 0 ? q.ready01 : 0f, !ready, ready ? Cyan : Amber);
                }
                bool can = s.canLaunch;
                SetSlot(3, "F", "自機で出撃", can ? "発艦準備よし" : (s.relaunchIn > 0.05f ? "再出撃まで " + Mathf.CeilToInt(s.relaunchIn) + " 秒" : "待機"), can ? 1f : 0f, !can, Amber);
            }
            else
            {
                SetSlot(0, "L", "機銃", s.gunHeat01 > 0.85f ? "過熱" : "左クリック", 1f - s.gunHeat01, false, s.gunHeat01 > 0.7f ? Red : Cyan);
                SetSlot(1, "R", "誘導弾", s.missiles + " / " + s.missilesMax, s.missilesMax > 0 ? s.missiles / (float)s.missilesMax : 0f, s.missiles <= 0, Cyan);
                SetSlot(2, "R", "対艦魚雷", s.torpedoes + " / " + s.torpedoesMax, s.torpedoesMax > 0 ? s.torpedoes / (float)s.torpedoesMax : 0f, s.torpedoes <= 0, Amber);
                SetSlot(3, s.canDock ? "F" : "SH", s.canDock ? "着艦" : "ブースト", s.canDock ? "旗艦に着艦できます" : "Shift", s.canDock ? 1f : s.boost01, false, s.canDock ? Amber : Cyan);
            }

            // warnings
            string warn = null;
            if (s.missileWarning) warn = "ミサイル接近";
            else if (s.outOfBounds) warn = "作戦宙域外";
            else if (lowHull) warn = cmd ? "旗艦 損傷甚大" : "機体 損傷甚大";
            if (warn != null)
            {
                if (warnLabel.text != warn) warnLabel.text = warn;
                warnRoot.style.display = DisplayStyle.Flex;
                warnPulse += udt * (s.missileWarning ? 9f : 4f);
                warnRoot.style.opacity = 0.55f + 0.45f * Mathf.Sin(warnPulse);
            }
            else warnRoot.style.display = DisplayStyle.None;

            // ── overlay commands ──
            cmds.Clear();
            for (int i = 0; i < marks.Length; i++) if (i >= 0) marks[i].style.display = DisplayStyle.None;
            markN = 0;
            float tanHalf = Mathf.Tan(Gfx.Cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            Vector3 camPos = Gfx.CamT.position;
            Vector2 p; float d;

            // capitals: carets, names, bars
            for (int i = 0; i < w.ships.Count; i++)
            {
                Ship sh = w.ships[i];
                if (!sh.alive || sh == own) continue;
                bool enemy = sh.team == Team.Red;
                Color col = TeamCol(sh.team);
                if (sh.capital)
                {
                    bool on = Proj(sh.pos, out p, out d);
                    bool inside = on && p.x > 40 && p.x < W - 40 && p.y > 40 && p.y < H - 40;
                    if (inside)
                    {
                        float pr = Mathf.Clamp(sh.radius / (d * tanHalf) * (H * 0.5f), 14f, 260f);
                        bool isTarget = sh == s.target, isFocus = sh == s.focus;
                        float top = p.y - pr * 0.42f - 18f;
                        Add(CCaret, new Vector2(p.x, top), 7f, col, 2f);
                        if (isTarget || isFocus || pr < 120f)
                        {
                            Mark(new Vector2(p.x + 12f, top - 22f), col, refresh, "〈" + sh.name + "〉 " + Km(d));
                            Add(CBar, new Vector2(p.x - 30f, top + 9f), 60f, enemy ? Red : Cyan, 4f, sh.maxHull > 0 ? sh.hull / sh.maxHull : 0f);
                            if (sh.maxShield > 0f && sh.shield > 0f) Add(CBar, new Vector2(p.x - 30f, top + 15f), 60f, Pale, 2f, sh.shield / sh.maxShield);
                        }
                        if (isTarget) Add(CBracket, p, Mathf.Max(26f, pr * 0.62f), col, 2.5f);
                        if (isFocus) { Add(CDiamond, p, Mathf.Max(34f, pr * 0.75f), Amber, 2f); Mark(new Vector2(p.x + 12f, top - 44f), Amber, refresh, "集中目標"); }
                    }
                    else if (enemy && (sh == s.focus || sh == w.enemyFlagship || sh == s.target) || (!enemy && fly && sh == w.flagship))
                    {
                        Vector2 dir = p - c;
                        if (!on) dir = -dir;
                        if (dir.sqrMagnitude < 1f) dir = Vector2.up;
                        dir.Normalize();
                        Vector2 ep = c + new Vector2(dir.x * (W * 0.5f - 70f), dir.y * (H * 0.5f - 70f));
                        Add(CArrow, ep, 13f, sh == s.focus ? Amber : col, 2.5f, Mathf.Atan2(dir.y, dir.x));
                    }
                }
                else if (fly && enemy)
                {
                    if (!Proj(sh.pos, out p, out d) || d > 3200f) continue;
                    if (p.x < 0 || p.x > W || p.y < 0 || p.y > H) continue;
                    if (sh == s.target || sh == s.lockTarget) continue;
                    Add(CBracket, p, 9f, new Color(Red.r, Red.g, Red.b, Mathf.Lerp(0.9f, 0.35f, d / 3200f)), 1.5f);
                }
            }

            // small-craft target bracket + lead
            if (s.target != null && s.target.alive && !s.target.capital && Proj(s.target.pos, out p, out d))
            {
                Color col = TeamCol(s.target.team);
                Add(CBracket, p, 18f, col, 2.5f);
                Mark(new Vector2(p.x + 24f, p.y - 26f), col, refresh, Tables.ClassName(s.target.cls) + " " + Km(d));
                Add(CBar, new Vector2(p.x - 18f, p.y + 26f), 36f, col, 3f, s.target.maxHull > 0 ? s.target.hull / s.target.maxHull : 0f);
            }
            if (s.hasLead && Proj(s.leadPoint, out p, out d))
            {
                Add(CDiamond, p, fly ? 11f : 15f, Amber, 2f);
                Add(CDot, p, 2.2f, Amber);
            }

            // reticle
            string note = "";
            if (cmd)
            {
                Add(CRing, c, 30f, new Color(Cyan.r, Cyan.g, Cyan.b, 0.85f), 2f);
                Add(CTicks, c, 30f, Cyan, 2f);
                Add(CDot, c, 2.2f, Pale);
                Add(CArc, c, 42f, s.mainGun01 >= 1f ? Cyan : Amber, 4f, Mathf.Clamp01(s.mainGun01));
                Add(CArc, c, 52f, s.salvo01 >= 1f ? Pale : new Color(0.6f, 0.7f, 0.8f, 0.7f), 2f, Mathf.Clamp01(s.salvo01));
                note = s.salvo01 >= 1f ? "斉射 準備よし  ［Space］" : (s.mainGun01 >= 1f ? "主砲 装填完了" : "主砲 装填中");
            }
            else if (fly)
            {
                Add(CRing, c, 22f, new Color(Pale.r, Pale.g, Pale.b, 0.8f), 1.6f);
                Add(CDot, c, 2f, Pale);
                if (s.noseDir.sqrMagnitude > 0.5f && Proj(camPos + s.noseDir * 900f, out p, out d))
                {
                    Add(CCross, p, 11f, Cyan, 2.2f);
                    if ((p - c).sqrMagnitude > 30f * 30f) Add(CLine, c + (p - c).normalized * 22f, 0f, new Color(Cyan.r, Cyan.g, Cyan.b, 0.35f), 1.2f, 0f, p - (p - c).normalized * 12f);
                }
                if (s.lockTarget != null && s.lockTarget.alive && Proj(s.lockTarget.pos, out p, out d))
                {
                    bool locked = s.lock01 >= 1f;
                    float rr = Mathf.Lerp(46f, 26f, Mathf.Clamp01(s.lock01));
                    Add(CArc, p, rr, locked ? Red : Amber, locked ? 3f : 2f, locked ? 1f : Mathf.Clamp01(s.lock01));
                    if (locked) { Add(CDiamond, p, rr + 8f, Red, 2f); Mark(new Vector2(p.x - 34f, p.y + rr + 10f), Red, refresh, "LOCK"); }
                }
                if (s.canDock) note = "［F］ 旗艦に着艦";
            }
            if (note != lastNote) { lastNote = note; reticleNote.text = note; }

            overlay.MarkDirtyRepaint();
            radar.MarkDirtyRepaint();
        }

        static void Seg(Painter2D p, Vector2 a, Vector2 b) { p.MoveTo(a); p.LineTo(b); }

        void DrawOverlay(MeshGenerationContext ctx)
        {
            if (!hudOn || hs == null) return;
            var p = ctx.painter2D;
            p.lineCap = LineCap.Butt;
            for (int i = 0; i < cmds.Count; i++)
            {
                Cmd k = cmds[i];
                p.strokeColor = k.c; p.fillColor = k.c; p.lineWidth = k.w;
                Vector2 a = k.a; float r = k.r;
                switch (k.type)
                {
                    case CBracket:
                    {
                        float q = r * 0.4f;
                        p.BeginPath();
                        for (int sx = -1; sx <= 1; sx += 2)
                            for (int sy = -1; sy <= 1; sy += 2)
                            {
                                Vector2 cn = a + new Vector2(sx * r, sy * r);
                                p.MoveTo(cn + new Vector2(-sx * q, 0)); p.LineTo(cn); p.LineTo(cn + new Vector2(0, -sy * q));
                            }
                        p.Stroke();
                        break;
                    }
                    case CDiamond:
                        p.BeginPath(); p.MoveTo(a + new Vector2(0, -r)); p.LineTo(a + new Vector2(r, 0)); p.LineTo(a + new Vector2(0, r)); p.LineTo(a + new Vector2(-r, 0)); p.ClosePath(); p.Stroke();
                        break;
                    case CRing:
                        p.BeginPath(); p.Arc(a, r, 0f, 360f); p.Stroke();
                        break;
                    case CArc:
                        if (k.v > 0.002f) { p.BeginPath(); p.Arc(a, r, -90f, -90f + 360f * Mathf.Min(k.v, 0.9999f)); p.Stroke(); }
                        break;
                    case CTicks:
                        p.BeginPath();
                        Seg(p, a + new Vector2(r, 0), a + new Vector2(r + 14f, 0)); Seg(p, a - new Vector2(r, 0), a - new Vector2(r + 14f, 0));
                        Seg(p, a + new Vector2(0, r), a + new Vector2(0, r + 14f)); Seg(p, a - new Vector2(0, r), a - new Vector2(0, r + 14f));
                        p.Stroke();
                        break;
                    case CArrow:
                    {
                        Vector2 dir = new Vector2(Mathf.Cos(k.v), Mathf.Sin(k.v)), n = new Vector2(-dir.y, dir.x);
                        p.BeginPath(); p.MoveTo(a + dir * r * 1.3f); p.LineTo(a - dir * r * 0.6f + n * r * 0.8f); p.LineTo(a - dir * r * 0.2f); p.LineTo(a - dir * r * 0.6f - n * r * 0.8f); p.ClosePath(); p.Fill();
                        break;
                    }
                    case CLine:
                        p.BeginPath(); Seg(p, a, k.b); p.Stroke();
                        break;
                    case CCaret:
                        p.BeginPath(); p.MoveTo(a + new Vector2(-r, -r)); p.LineTo(a); p.LineTo(a + new Vector2(r, -r)); p.Stroke();
                        break;
                    case CDot:
                        p.BeginPath(); p.Arc(a, r, 0f, 360f); p.Fill();
                        break;
                    case CCross:
                        p.BeginPath();
                        Seg(p, a + new Vector2(-r, 0), a + new Vector2(-r * 0.35f, 0)); Seg(p, a + new Vector2(r, 0), a + new Vector2(r * 0.35f, 0));
                        Seg(p, a + new Vector2(0, -r), a + new Vector2(0, -r * 0.35f)); Seg(p, a + new Vector2(0, r), a + new Vector2(0, r * 0.35f));
                        p.Stroke();
                        break;
                    case CBar:
                        p.lineWidth = k.w;
                        p.strokeColor = new Color(k.c.r, k.c.g, k.c.b, 0.22f);
                        p.BeginPath(); Seg(p, a, a + new Vector2(r, 0)); p.Stroke();
                        if (k.v > 0.002f) { p.strokeColor = k.c; p.BeginPath(); Seg(p, a, a + new Vector2(r * Mathf.Clamp01(k.v), 0)); p.Stroke(); }
                        break;
                }
            }
        }

        void DrawRadar(MeshGenerationContext ctx)
        {
            if (!hudOn || hs == null || Gfx.CamT == null) return;
            var p = ctx.painter2D;
            var w = G.W;
            Ship own = w.player;
            if (own == null) return;
            float R = 118f;
            Vector2 c = new Vector2(125f, 125f);
            p.fillColor = new Color(0.02f, 0.05f, 0.09f, 0.72f);
            p.BeginPath(); p.Arc(c, R, 0f, 360f); p.Fill();
            p.lineWidth = 1.2f; p.strokeColor = new Color(Cyan.r, Cyan.g, Cyan.b, 0.5f);
            p.BeginPath(); p.Arc(c, R, 0f, 360f); p.Stroke();
            p.strokeColor = new Color(Cyan.r, Cyan.g, Cyan.b, 0.18f);
            p.BeginPath(); p.Arc(c, R * 0.5f, 0f, 360f); p.Stroke();
            p.BeginPath(); Seg(p, c - new Vector2(R, 0), c + new Vector2(R, 0)); Seg(p, c - new Vector2(0, R), c + new Vector2(0, R)); p.Stroke();
            Vector3 f = Gfx.CamT.forward; f.y = 0f;
            if (f.sqrMagnitude < 1e-4f) f = Gfx.CamT.up;
            f.y = 0f; f.Normalize();
            Vector3 rt = new Vector3(f.z, 0f, -f.x);
            float range = hs.mode == PlayerMode.Command ? 6000f : 3000f;
            float k = R / range;
            for (int i = 0; i < w.ships.Count; i++)
            {
                Ship s = w.ships[i];
                if (!s.alive || s == own) continue;
                Vector3 rel = s.pos - own.pos;
                Vector2 q = new Vector2(Vector3.Dot(rel, rt), -Vector3.Dot(rel, f)) * k;
                float m = q.magnitude;
                if (m > R - 4f) q *= (R - 4f) / m;
                Color col = TeamCol(s.team);
                if (s.capital)
                {
                    Vector3 hd = s.Forward;
                    Vector2 h = new Vector2(Vector3.Dot(hd, rt), -Vector3.Dot(hd, f));
                    if (h.sqrMagnitude < 1e-4f) h = Vector2.up;
                    h.Normalize();
                    float len = Mathf.Clamp(s.radius * k * 1.4f, 5f, 16f);
                    p.strokeColor = s == hs.focus ? Amber : col; p.lineWidth = 3.4f;
                    p.BeginPath(); Seg(p, c + q - h * len, c + q + h * len); p.Stroke();
                }
                else if (m <= R - 4f)
                {
                    p.fillColor = new Color(col.r, col.g, col.b, 0.9f);
                    p.BeginPath(); p.Arc(c + q, 1.7f, 0f, 360f); p.Fill();
                }
            }
            p.fillColor = Pale;
            p.BeginPath(); p.MoveTo(c + new Vector2(0, -7)); p.LineTo(c + new Vector2(5, 5)); p.LineTo(c + new Vector2(-5, 5)); p.ClosePath(); p.Fill();
        }
    }
}
