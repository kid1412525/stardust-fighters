// The battle HUD: one strip of instruments along the bottom edge, the balance of the fleets at the top, the target at the top right, and the
// vector overlay (sights, brackets, labels). Nothing sits in a box over the picture; soft dark grounds keep the text readable.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Star
{
    public sealed partial class Ui
    {
        sealed class Slot { public VisualElement root, fill, cap, mouse; public Label key, name, sub; public int button = -1; public string lastKey = "", lastSub = "", lastName = ""; }
        struct Cmd { public byte type; public Vector2 a, b; public float r, v, w; public Color c; public bool o, s; }          // o: with a dark seam; s: with the broad one of a sight
        const byte CBracket = 0, CDiamond = 1, CRing = 2, CArc = 3, CArrow = 4, CLine = 5, CCaret = 6, CDot = 7, CCross = 8, CBar = 9, CSeg = 10, CTri = 11, CBox = 12, CHex = 13, CSeam = 14;
        static readonly Color Hot = new Color(1f, 0.36f, 0.20f), Dark = new Color(0f, 0.01f, 0.02f, 0.62f);

        // target block (name, class, range, bars, weak points), kill notes, gun-director overlay
        VisualElement tgtRoot, tgtHull, tgtShield, tgtSubs, scopeRoot; Label tgtName, tgtSub, scopeInfo;
        readonly VisualElement[] subFill = new VisualElement[3]; readonly Label[] subName = new Label[3];
        sealed class Note { public VisualElement row; public Label text, score; public float t = 99f; public bool major; }
        readonly Note[] notes = new Note[2];
        float hitT = 9f; HitKind hitKind;
        bool seatOn, bridgeOn, flyOn, chaseOn, hallOn; float blindK;
        // order wheel, ammunition line
        VisualElement wheelRoot, wheelEl; readonly Label[] whGlyph = new Label[8], whName = new Label[8]; Label whTitle, whPick, shellLabel;
        float wheelK; string lastShell = "";
        // labels out in the world: asked for by anyone, placed in order of importance where there is room
        sealed class TagState { public Label l; public object key; public float a; public int cand; public bool want; public string text = ""; public Rect r; }
        struct TagReq { public Vector2 at; public string name; public float km, gap, d; public Color c; public int prio; public object key; public bool must, fix, side, big; }
        readonly TagState[] tags = new TagState[26]; readonly List<TagReq> reqs = new List<TagReq>(64);
        readonly List<Rect> tagRects = new List<Rect>(32); int sightRect = -1;
        // the marks of the ships: a label may stand beside its own, never across another's
        struct ShipMark { public Rect r; public object key; }
        readonly List<ShipMark> shipMarks = new List<ShipMark>(32);
        bool Free(Rect r, object key, bool overSight)
        {
            for (int i = 0; i < tagRects.Count; i++) if (!(overSight && i == sightRect) && tagRects[i].Overlaps(r)) return false;
            for (int i = 0; i < shipMarks.Count; i++) if (!ReferenceEquals(shipMarks[i].key, key) && shipMarks[i].r.Overlaps(r)) return false;
            return true;
        }
        // the opaque blocks of the HUD: nothing is drawn underneath them
        readonly List<Rect> solid = new List<Rect>(8); VisualElement strip, slotRoot, fleetRoot, scoreRoot, cmdCols, flyCols; Vector2 sightAt;
        void Solid(VisualElement e)
        {
            if (e == null || e.resolvedStyle.display == DisplayStyle.None) return;
            Rect r = e.worldBound;
            if (r.width > 4f && r.height > 4f) solid.Add(r);
        }
        bool Under(Vector2 p, float m = 5f)
        {
            for (int i = 0; i < solid.Count; i++) { Rect r = solid[i]; if (p.x > r.xMin - m && p.x < r.xMax + m && p.y > r.yMin - m && p.y < r.yMax + m) return true; }
            return false;
        }

        HudState hs;
        Label fleetBlue, fleetRed, clockLabel, missionLabel, goalLabel, whHelp, ownName, ownSub, hullNum, shieldNum, enemyName, speedNum, scoreNum, reticleNote, colSpeed, colFleet, colSec, colLay, colFight, flagCap;
        VisualElement hullFill, shieldFill, flagHullFill, flagShieldFill, enemyRoot, enemyHullFill, enemyShieldFill, radar, reticleNoteRoot;
        readonly VisualElement[] pipsB = new VisualElement[8], pipsR = new VisualElement[8];
        readonly Slot[] slots = new Slot[4];
        readonly List<Cmd> cmds = new List<Cmd>(128);
        float lastHp = -1f, markTextT, warnPulse, onK;
        static readonly Color ShieldCol = new Color(0.55f, 0.90f, 1f), HullCol = new Color(0.62f, 1f, 0.72f), EnemyShield = new Color(1f, 0.72f, 0.5f);
        bool lowHull;
        int lastClock = -1, lastScore = -1, lastSpeed = -1, lastHull = -1, lastShield = -1, lastBC = -1, lastRC = -1;
        Ship lastOwn, textOwn;
        string lastMission, lastEnemy, lastNote = "";
        static readonly string[] SquadNames = { "戦闘機隊", "迎撃機隊", "雷撃機隊" };

        static Texture2D Shade(int w, int h, System.Func<float, float, float> a) { return Tex(w, h, (u, v) => new Color(0.003f, 0.010f, 0.022f, Mathf.Clamp01(a(u, v)))); }
        static float S01(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

        VisualElement Gauge(VisualElement parent, string cap, out VisualElement fill, out Label num, Color c)
        {
            VisualElement g = E("gauge", parent), r = E("gauge-row", g);
            L(cap, "cap", r); num = L("0", "num gauge-num", r);
            Bar(g, out fill, "bar bar-mid"); fill.style.backgroundColor = c;
            return g;
        }
        Label Column(VisualElement parent, string cap, float width, string cls)
        {
            VisualElement c = E("strip-col", parent); c.style.width = width;
            L(cap, "cap", c);
            return L("", cls, c);
        }

        /// <summary>A switch on the strip: its key, and how it stands.</summary>
        Label KeyColumn(VisualElement parent, string cap, string key, float width)
        {
            VisualElement c = E("strip-col strip-switch", parent); c.style.minWidth = width; c.style.flexShrink = 0;      // (a gamepad's caps are wider)
            L(cap, "cap", c);
            VisualElement r = E("row", c); r.style.alignItems = Align.Center;
            Prompt.Keep(L(key, "num keycap-text", E("keycap", r)), key);
            return L("", "strip-val", r);
        }

        void BuildHud()
        {
            hud = E("fill", root);
            // the grounds under the instruments: darkest at the edge of the screen, gone a hand's breadth further in
            VisualElement low = E("strip-shade", hud); low.style.backgroundImage = new StyleBackground(Shade(4, 64, (u, v) => 0.82f * S01((1f - v) * 1.35f)));
            VisualElement high = E("top-shade", hud); high.style.backgroundImage = new StyleBackground(Shade(96, 48, (u, v) => 0.74f * S01(v * 1.25f) * S01((1f - Mathf.Abs(u - 0.5f) * 2f) * 1.9f)));
            BuildSight();
            overlay = E("fill", hud);
            overlay.generateVisualContent += DrawOverlay;
            markLayer = E("fill", hud);
            for (int i = 0; i < tags.Length; i++) { tags[i] = new TagState { l = L("", "mark", markLayer) }; tags[i].l.style.display = DisplayStyle.None; }

            // top: fleet balance
            VisualElement top = E("hud-top", hud);
            VisualElement fleet = fleetRoot = E("fleet", top);
            VisualElement fb = E("fleet-side", fleet); fb.style.alignItems = Align.FlexEnd;
            fleetBlue = L("蒼星艦隊", "fleet-name blue", fb);
            VisualElement pb = E("pips", fb); pb.style.flexDirection = FlexDirection.RowReverse;
            for (int i = 0; i < 8; i++) pipsB[i] = E("pip", pb);
            VisualElement ck = E("clock", fleet);
            clockLabel = L("00:00", "clock-time", ck);
            missionLabel = L("", "mission", ck);
            goalLabel = L("", "goal", E("goal-line", ck)); goalLabel.style.display = DisplayStyle.None;
            VisualElement fr = E("fleet-side", fleet);
            fleetRed = L("赫灼艦隊", "fleet-name red", fr);
            VisualElement pr = E("pips", fr);
            for (int i = 0; i < 8; i++) pipsR[i] = E("pip pip-red", pr);

            scoreRoot = E("score", hud);
            L("SCORE", "cap", scoreRoot); scoreNum = L("0", "num", scoreRoot);

            // enemy flagship, top right
            var side = new StyleBackground(Shade(64, 4, (u, v) => 0.82f * S01(u * 9f)));
            enemyRoot = E("tcard", hud); enemyRoot.style.backgroundImage = side;
            VisualElement er = E("tcard-row", enemyRoot);
            L("敵旗艦", "cap red", er); enemyName = L("", "tcard-name", er);
            Bar(enemyRoot, out enemyShieldFill, "bar bar-thin"); enemyShieldFill.style.backgroundColor = EnemyShield;
            VisualElement eh = Bar(enemyRoot, out enemyHullFill, "bar bar-mid"); eh.style.marginTop = 3; enemyHullFill.style.backgroundColor = Red;
            enemyRoot.style.display = DisplayStyle.None;

            // the strip: own ship and what she is doing on the left, squadrons or weapons on the right
            strip = E("strip", hud);
            VisualElement left = E("strip-side", strip);
            VisualElement id = E("strip-id", left);
            ownSub = L("", "cap", id); ownName = L("", "strip-name", id);
            Gauge(left, "シールド", out shieldFill, out shieldNum, ShieldCol);
            Gauge(left, "船体", out hullFill, out hullNum, HullCol);
            cmdCols = E("strip-side", left);
            colSpeed = Column(cmdCols, "速力", 76f, "strip-val"); colFleet = KeyColumn(cmdCols, "艦隊 長押し", "E", 104f); colSec = Column(cmdCols, "副砲", 56f, "strip-val");
            colSpeed.parent.AddToClassList("strip-speed");
            colLay = KeyColumn(cmdCols, "照準", "T", 78f); colFight = KeyColumn(cmdCols, "自動戦闘", "G", 84f);
            flyCols = E("strip-side", left);
            speedNum = Column(flyCols, "速度 m/s", 88f, "num gauge-num");
            VisualElement fm = E("strip-flag", flyCols); flagCap = L("旗艦", "cap", fm);
            VisualElement fs = Bar(fm, out flagShieldFill, "bar bar-thin"); fs.style.marginTop = 8; flagShieldFill.style.backgroundColor = ShieldCol;
            VisualElement fh = Bar(fm, out flagHullFill, "bar bar-mid"); fh.style.marginTop = 3; flagHullFill.style.backgroundColor = HullCol;

            VisualElement sl = slotRoot = E("strip-side", strip);
            for (int i = 0; i < 4; i++)
            {
                var s = new Slot { root = E("slot", sl) };
                VisualElement row = E("row", s.root);
                s.cap = E("keycap", row); s.key = L("", "num keycap-text", s.cap);
                s.mouse = E("mouse", row); s.mouse.style.display = DisplayStyle.None; s.mouse.generateVisualContent += c => DrawMouse(c.painter2D, s.button);
                VisualElement tx = E("slot-text", row);
                s.name = L("", "slot-name", tx); s.sub = L("", "slot-sub", tx);
                VisualElement b = Bar(s.root, out s.fill, "bar bar-thin"); b.style.marginTop = 5;
                slots[i] = s;
            }

            // radar
            radar = E("radar", hud);
            radar.generateVisualContent += DrawRadar;

            reticleNoteRoot = E("fill", hud);
            reticleNote = L("", "sight-note", reticleNoteRoot);
            shellLabel = L("", "sight-note sight-shell", reticleNoteRoot);

            // the target's particulars, under the enemy flagship
            tgtRoot = E("tcard target", hud); tgtRoot.style.backgroundImage = side;
            VisualElement tr = E("tcard-row", tgtRoot);
            tgtSub = L("", "target-sub", tr); tgtName = L("", "tcard-name", tr);
            Bar(tgtRoot, out tgtShield, "bar bar-thin"); tgtShield.style.backgroundColor = EnemyShield;
            VisualElement th = Bar(tgtRoot, out tgtHull, "bar bar-mid"); th.style.marginTop = 3; tgtHull.style.backgroundColor = Red;
            tgtSubs = E(null, tgtRoot); tgtSubs.style.marginTop = 6;
            for (int i = 0; i < 3; i++)
            {
                VisualElement r = E("row", tgtSubs); r.style.marginTop = 2;
                subName[i] = L("", "target-weak", r);
                VisualElement b = Bar(r, out subFill[i], "bar bar-thin"); b.style.flexGrow = 1; subFill[i].style.backgroundColor = Amber;
            }
            tgtRoot.style.display = DisplayStyle.None;

            VisualElement noteRoot = E("notes", hud);
            for (int i = 0; i < notes.Length; i++)
            {
                var n = new Note { row = E("note", noteRoot) };
                n.text = L("", "note-text", n.row); n.score = L("", "num note-score", n.row);
                n.row.style.display = DisplayStyle.None;
                notes[i] = n;
            }
            BuildFeed();
            BuildWheel();
        }

        /// <summary>A mouse with the button to press filled in.</summary>
        static void DrawMouse(Painter2D p, int button)
        {
            if (button < 0) return;
            const float x0 = 3f, y0 = 2f, w = 17f, h = 25f, r = 8.5f, cut = y0 + 10.5f; float cx = x0 + w * 0.5f;
            p.fillColor = new Color(1f, 0.81f, 0.44f);
            p.BeginPath(); p.MoveTo(new Vector2(cx, y0));
            if (button == 0) { p.LineTo(new Vector2(cx, cut)); p.LineTo(new Vector2(x0, cut)); p.LineTo(new Vector2(x0, y0 + r)); p.Arc(new Vector2(x0 + r, y0 + r), r, 180f, 270f); }
            else { p.Arc(new Vector2(x0 + w - r, y0 + r), r, 270f, 360f); p.LineTo(new Vector2(x0 + w, cut)); p.LineTo(new Vector2(cx, cut)); }
            p.ClosePath(); p.Fill();
            p.strokeColor = new Color(1f, 0.81f, 0.44f, 0.9f); p.lineWidth = 1.6f;
            p.BeginPath(); p.MoveTo(new Vector2(x0, y0 + r)); p.Arc(new Vector2(x0 + r, y0 + r), r, 180f, 270f); p.Arc(new Vector2(x0 + w - r, y0 + r), r, 270f, 360f);
            p.LineTo(new Vector2(x0 + w, y0 + h - r)); p.Arc(new Vector2(x0 + w - r, y0 + h - r), r, 0f, 90f); p.Arc(new Vector2(x0 + r, y0 + h - r), r, 90f, 180f); p.ClosePath(); p.Stroke();
            p.BeginPath(); Seg(p, new Vector2(x0, cut), new Vector2(x0 + w, cut)); Seg(p, new Vector2(cx, y0), new Vector2(cx, cut)); p.Stroke();
        }

        // ───────────────────────── order wheel ─────────────────────────
        const float WhIn = 88f, WhOut = 200f, WhC = 300f;
        void BuildWheel()
        {
            wheelRoot = E("fill center", hud); wheelRoot.style.display = DisplayStyle.None;
            wheelEl = E(null, wheelRoot); wheelEl.style.width = WhC * 2f; wheelEl.style.height = WhC * 2f; wheelEl.style.flexShrink = 0;
            wheelEl.generateVisualContent += DrawWheel;
            for (int i = 0; i < 8; i++)
            {
                float a = i * 45f * Mathf.Deg2Rad; var d = new Vector2(Mathf.Sin(a), -Mathf.Cos(a));
                Label g = whGlyph[i] = L(Tables.OrderGlyphs[i], "wheel-glyph", wheelEl);
                Vector2 at = new Vector2(WhC, WhC) + d * ((WhIn + WhOut) * 0.5f);
                g.style.left = at.x - 40f; g.style.top = at.y - 32f;
                Label n = whName[i] = L((i + 1) + "　" + Tables.OrderNames[i], "wheel-name", wheelEl);
                at = new Vector2(WhC, WhC) + d * (WhOut + 22f);
                VisualElement box = E("wheel-box", wheelEl); box.style.width = 300;
                box.style.alignItems = Mathf.Abs(d.x) < 0.1f ? Align.Center : d.x > 0f ? Align.FlexStart : Align.FlexEnd;
                box.style.left = Mathf.Abs(d.x) < 0.1f ? at.x - 150f : d.x > 0f ? at.x : at.x - 300f;
                box.style.top = Mathf.Abs(d.x) < 0.1f ? (d.y < 0f ? at.y - 32f : at.y) : at.y - 15f;
                n.RemoveFromHierarchy(); box.Add(n);
            }
            whTitle = L("命令", "wheel-title", wheelEl); whTitle.style.left = WhC - 80f; whTitle.style.top = WhC - 40f;
            whHelp = L("", "wheel-help", wheelEl); whHelp.style.left = WhC - 380f; whHelp.style.top = WhC * 2f + 2f;
            whPick = L("", "wheel-pick", wheelEl); whPick.style.left = WhC - 80f; whPick.style.top = WhC - 6f;
        }

        static bool OrderActive(HudState s, int i)
        {
            switch (i)
            {
                case 1: return s.fleetOrder == FleetOrder.Charge;
                case 4: return s.fleetOrder == FleetOrder.Free;
                case 5: return s.fleetOrder == FleetOrder.Line;
                case 6: return s.fleetOrder == FleetOrder.Escort;
                case 2: return s.secMode == SecMode.AntiShip;
                case 3: return s.secMode == SecMode.AntiAir;
                case 7: return s.secMode == SecMode.Auto;
                default: return false;
            }
        }

        Ship wheelMark;
        static readonly string[] OrderDoes = { "艦隊の攻撃を、この艦に集める", "僚艦が敵に肉薄して撃つ。被弾も増える", "副砲は敵艦を優先して狙う", "副砲は敵機を優先して狙う",
                                               "僚艦がそれぞれの判断で戦う", "僚艦が本艦に続いて一列に並ぶ", "僚艦が本艦を囲んで守る", "副砲は砲術長の判断で目標を選ぶ" };
        void TickWheel(HudState s, float udt)
        {
            wheelK = Mathf.MoveTowards(wheelK, s.orderOpen ? 1f : 0f, udt / (s.orderOpen ? 0.09f : 0.13f));
            if (wheelK <= 0f) { if (wheelRoot.style.display != DisplayStyle.None) wheelRoot.style.display = DisplayStyle.None; return; }
            wheelRoot.style.display = DisplayStyle.Flex;
            wheelRoot.style.opacity = wheelK;
            Zoom(wheelEl, Mathf.Lerp(0.86f, 1f, M.EaseOut(wheelK)));
            for (int i = 0; i < 8; i++)
            {
                bool sel = i == s.orderSel, act = OrderActive(s, i);
                whGlyph[i].style.color = sel ? new Color(0.10f, 0.05f, 0.01f) : act ? Cyan : Pale;
                whName[i].style.color = sel ? Amber : act ? Cyan : new Color(0.84f, 0.92f, 0.98f, 0.92f);
            }
            Ship mark = s.looked != null ? s.looked : s.target != null && s.target.capital && s.target.team == Team.Red ? s.target : null;
            if (mark != wheelMark || whName[0].text.Length == 0) { wheelMark = mark; whName[0].text = "1　" + (mark != null ? "〈" + mark.name + "〉を集中攻撃" : Tables.OrderNames[0]); }
            string help = s.orderSel < 0 ? (Prompt.Pad ? "右スティックで選ぶ　そのまま離すと取り消し" : "マウスか数字キーで選ぶ　そのまま離すと取り消し") : OrderDoes[Mathf.Clamp(s.orderSel, 0, 7)] + "　—　" + (Prompt.Pad ? "SELECT を離して決定　中央に戻すと取り消し" : "E を離して決定　右クリックで取り消し");
            if (whHelp.text != help) whHelp.text = help;
            string pick = s.orderSel < 0 ? "取り消し" : s.orderSel == 0 ? "艦隊へ" : s.orderSel == 1 || (s.orderSel >= 4 && s.orderSel <= 6) ? "艦隊へ" : "副砲へ";
            if (whPick.text != pick) whPick.text = pick;
            wheelEl.MarkDirtyRepaint();
        }

        void DrawWheel(MeshGenerationContext ctx)
        {
            if (hs == null) return;
            var p = ctx.painter2D;
            var c = new Vector2(WhC, WhC);
            for (int i = 0; i < 8; i++)
            {
                float a0 = i * 45f - 90f - 21.2f, a1 = a0 + 42.4f;                       // painter angles: 0 = right, clockwise
                bool sel = i == hs.orderSel;
                float o = sel ? WhOut + 7f : WhOut;
                p.fillColor = sel ? new Color(1f, 0.74f, 0.30f, 0.94f) : new Color(0.012f, 0.035f, 0.062f, 0.94f);
                p.BeginPath(); p.Arc(c, o, a0, a1); p.Arc(c, WhIn, a1, a0, ArcDirection.CounterClockwise); p.ClosePath(); p.Fill();
                p.strokeColor = sel ? new Color(1f, 0.88f, 0.60f) : new Color(0.42f, 0.78f, 0.98f, 0.42f); p.lineWidth = sel ? 2.4f : 1.4f;
                p.BeginPath(); p.Arc(c, o, a0, a1); p.Arc(c, WhIn, a1, a0, ArcDirection.CounterClockwise); p.ClosePath(); p.Stroke();
                if (OrderActive(hs, i)) { p.strokeColor = Cyan; p.lineWidth = 5f; p.BeginPath(); p.Arc(c, o + 6f, a0 + 6f, a1 - 6f); p.Stroke(); }      // the order now in force
            }
            p.fillColor = new Color(0.012f, 0.035f, 0.062f, 0.94f);
            p.BeginPath(); p.Arc(c, WhIn - 8f, 0f, 360f); p.Fill();
            Vector2 v = new Vector2(hs.orderVec.x, -hs.orderVec.y) * (WhIn - 14f);
            p.strokeColor = new Color(1f, 0.77f, 0.36f, 0.55f); p.lineWidth = 2f;
            if (v.sqrMagnitude > 16f) { p.BeginPath(); p.MoveTo(c); p.LineTo(c + v); p.Stroke(); }
            p.fillColor = Amber; p.BeginPath(); p.Arc(c + v, 6f, 0f, 360f); p.Fill();
        }

        /// <summary>The telescope's black surround, under the rest of the HUD.</summary>
        void BuildScope()
        {
            scopeRoot = E("fill", root); scopeRoot.style.flexDirection = FlexDirection.Row; scopeRoot.style.display = DisplayStyle.None;
            var side = new Color(0.004f, 0.008f, 0.014f, 0.90f);
            VisualElement l = E("grow", scopeRoot); l.style.backgroundColor = side; l.style.height = Length.Percent(100);
            VisualElement m = E(null, scopeRoot); m.style.width = 1080; m.style.height = Length.Percent(100); m.style.flexShrink = 0;
            m.style.backgroundImage = new StyleBackground(Tex(512, 512, (u, v) =>
            {
                float dx = (u - 0.5f) * 2f, dy = (v - 0.5f) * 2f, d = Mathf.Sqrt(dx * dx + dy * dy);
                float outside = Mathf.SmoothStep(0f, 1f, (d - 0.925f) / 0.02f);
                float rim = Mathf.Exp(-Mathf.Pow((d - 0.915f) / 0.010f, 2f)) * 0.35f, shade = Mathf.Clamp01((d - 0.62f) / 0.30f);
                return new Color(Mathf.Lerp(0.30f * rim, side.r, outside), Mathf.Lerp(0.42f * rim, side.g, outside), Mathf.Lerp(0.50f * rim, side.b, outside), Mathf.Max(outside * side.a, Mathf.Max(rim, shade * shade * 0.42f)));
            }));
            VisualElement q = E("grow", scopeRoot); q.style.backgroundColor = side; q.style.height = Length.Percent(100);
        }

        // ───────────────────────── the telescope picture ─────────────────────────
        VisualElement feedRoot, feedPic, feedBar, feedFlash; Label feedName, feedWord; Ship feedShip;
        void BuildFeed()
        {
            feedRoot = E("feed", hud); feedRoot.style.display = DisplayStyle.None;
            feedPic = E("feed-pic", feedRoot);
            feedFlash = E("fill", feedPic); feedFlash.style.backgroundColor = new Color(0.012f, 0.030f, 0.050f);      // (the glass is dark until the picture comes up)
            VisualElement marks = E("fill", feedPic); marks.generateVisualContent += DrawMarks;
            feedBar = E("feed-bar", feedRoot);
            L("望遠", "feed-cap", feedBar); feedName = L("", "feed-name", feedBar); E("grow", feedBar); feedWord = L("", "feed-word", feedBar);
        }
        /// <summary>The graticule of the telescope: corners, a scale along the lower edge, marks half way up the sides.</summary>
        static void DrawMarks(MeshGenerationContext ctx)
        {
            Rect r = ctx.visualElement.contentRect; float w = r.width, h = r.height;
            if (w < 20f || h < 20f) return;
            var p = ctx.painter2D;
            p.strokeColor = new Color(0.72f, 0.90f, 1f, 0.85f); p.lineWidth = 2f;
            const float m = 9f, a = 20f;
            p.BeginPath();
            for (int i = 0; i < 4; i++)
            {
                float x = (i & 1) == 0 ? m : w - m, y = (i & 2) == 0 ? m : h - m, sx = (i & 1) == 0 ? a : -a, sy = (i & 2) == 0 ? a : -a;
                p.MoveTo(new Vector2(x + sx, y)); p.LineTo(new Vector2(x, y)); p.LineTo(new Vector2(x, y + sy));
            }
            p.Stroke();
            p.strokeColor = new Color(0.72f, 0.90f, 1f, 0.55f); p.lineWidth = 1.2f;
            p.BeginPath();
            for (int i = -10; i <= 10; i++) Seg(p, new Vector2(w * 0.5f + i * 13f, h - m), new Vector2(w * 0.5f + i * 13f, h - m - (i == 0 ? 13f : i % 5 == 0 ? 9f : 5f)));
            Seg(p, new Vector2(m, h * 0.5f), new Vector2(m + 11f, h * 0.5f)); Seg(p, new Vector2(w - m, h * 0.5f), new Vector2(w - m - 11f, h * 0.5f));
            p.Stroke();
        }
        bool relayOn;
        void TickFeed()
        {
            var k = KillCam.I;
            bool on = k != null && k.Subject != null && k.Picture != null && k.Open > 0f;
            feedRoot.style.display = on ? DisplayStyle.Flex : DisplayStyle.None; if (on != relayOn) { relayOn = on; root.EnableInClassList("relay", on); }      // (the notes go below the picture)
            if (!on) { feedShip = null; return; }
            if (feedShip != k.Subject)
            {
                feedShip = k.Subject;
                bool foe = k.Side == Team.Red;
                feedPic.style.backgroundImage = Background.FromRenderTexture(k.Picture);
                feedName.text = "〈" + k.Name + "〉"; feedWord.text = foe ? "撃沈" : "喪失";
                feedRoot.EnableInClassList("feed-own", !foe);
            }
            float o = M.EaseOut(k.Open), w = Mathf.Clamp01(k.Broken / 0.28f);
            feedPic.style.scale = new Scale(new Vector3(Mathf.Lerp(0.80f, 1f, o), Mathf.Max(0.012f, o), 1f));
            feedFlash.style.opacity = Mathf.Clamp01(1.25f - k.Open * 1.6f);
            feedBar.style.opacity = o; feedRoot.style.opacity = Mathf.Clamp01(k.Open * 4f);
            feedWord.style.opacity = w; Zoom(feedWord, Mathf.Lerp(1.7f, 1f, M.EaseOut(w)));
        }

        // ───────────────────────── the last shot ─────────────────────────
        VisualElement filmRoot, filmTop, filmBot, filmShade, filmText; Label filmCap, filmName, filmWord; float filmK, filmT, filmGone; bool filmUp;
        void BuildFilm()
        {
            filmRoot = E("fill", root); filmRoot.style.display = DisplayStyle.None;
            filmTop = E("film-bar", filmRoot); filmTop.style.top = 0f; filmBot = E("film-bar", filmRoot); filmBot.style.bottom = 0f;
            filmShade = E("film-shade", filmRoot); filmShade.style.backgroundImage = new StyleBackground(Shade(64, 32, (u, v) => 0.80f * S01(1.15f - u * 1.15f) * S01(1.25f - v * 1.25f)));
            filmText = E("film-text", filmRoot);
            filmCap = L("", "film-cap", filmText); filmName = L("", "film-name", filmText); filmWord = L("", "film-word", filmText);
        }
        /// <summary>The screen while the ship that decided the battle goes down: no instruments, a wide picture, her name, what is said as a line underneath.</summary>
        void TickFilm(float udt)
        {
            Ship s = Game.I != null ? Game.I.B.Decisive : null;
            bool on = Gfx.Film && hudOn && s != null;
            if (on && !filmUp)
            {
                filmUp = true; filmK = 0f; filmT = 0f; filmGone = 1f;
                bool foe = s.team == Team.Red;
                filmCap.text = !foe ? "我が旗艦" : s == G.W.enemyFlagship ? "敵旗艦" : "敵" + Tables.ClassName(s.cls);
                filmName.text = "〈" + s.name + "〉"; filmWord.text = foe ? "撃沈" : "沈没";
                filmRoot.style.display = DisplayStyle.Flex;
            }
            if (!filmUp) return;
            root.EnableInClassList("film", on);
            filmK = Mathf.MoveTowards(filmK, on ? 1f : 0f, udt / (on ? 0.55f : 0.30f)); filmT += udt;
            filmTop.style.height = filmBot.style.height = 118f * M.Ease(filmK);
            if (on) hud.style.opacity = 0f;
            float broke = s != null ? s.deadT - 2.4f : 9f;
            filmGone = Mathf.MoveTowards(filmGone, CardUp || !on ? 0f : 1f, udt / 0.35f);
            float a = M.Ease((filmT - 0.55f) / 0.7f), w = Mathf.Clamp01(broke / 0.30f);
            filmText.style.opacity = filmGone; filmShade.style.opacity = filmGone * a;
            filmCap.style.opacity = a; filmName.style.opacity = a; filmName.style.letterSpacing = Mathf.Lerp(16f, 6f, M.EaseOut(a));
            filmWord.style.opacity = w; filmWord.style.letterSpacing = Mathf.Lerp(34f, 16f, M.EaseOut(w));
            if (!on && filmK <= 0f)
            {
                filmUp = false; filmRoot.style.display = DisplayStyle.None;
                if (hudOn) hud.style.opacity = 1f;
            }
        }

        public void HitMark(HitKind kind)
        {
            // a kill is not overwritten by the next stray hit
            if (hitKind == HitKind.Kill && hitT < 0.35f && kind != HitKind.Kill) return;
            hitKind = kind; hitT = 0f;
            Sfx(kind == HitKind.Kill ? Snd.HitTickKill : Snd.HitTick, kind == HitKind.Shield ? 0.35f : 0.55f);
        }

        public void KillNote(string text, int score, bool major)
        {
            // newest on top
            Note last = notes[notes.Length - 1];
            for (int i = notes.Length - 1; i > 0; i--) notes[i] = notes[i - 1];
            notes[0] = last;
            last.t = 0f; last.major = major;
            last.text.text = text; last.score.text = "+" + score;
            last.row.EnableInClassList("note-major", major);
            last.row.style.display = DisplayStyle.Flex;
            last.row.SendToBack();
        }

        void TickNotes(float udt)
        {
            for (int i = 0; i < notes.Length; i++)
            {
                Note n = notes[i];
                if (n.t > 90f) continue;
                n.t += udt;
                float life = n.major ? 3.2f : 2.0f;
                if (n.t > life) { n.t = 99f; n.row.style.display = DisplayStyle.None; continue; }
                n.row.style.opacity = Mathf.Clamp01(n.t / 0.07f) * Mathf.Clamp01((life - n.t) / 0.4f) * (i == 0 ? 1f : 0.62f);
                Zoom(n.row, Mathf.Lerp(1.35f, 1f, M.EaseOut(n.t / 0.16f)));
            }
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
            hs = s; Bridge.Hud = s;
            if (s == null) return;
            float hp = s.hull + s.shield;
            Ship own = G.W.player;
            if (own == lastOwn && lastHp >= 0f && hp < lastHp - 0.5f)
            {
                float lost = (lastHp - hp) / Mathf.Max(1f, s.maxHull + s.maxShield);
                hurtV = Mathf.Min(1f, hurtV + 0.18f + lost * 6f);
                if (s.mode != PlayerMode.Command) Gfx.Shake(0.16f + lost * 2f);
            }
            if (own != lastOwn) hurtV = 0f;                         // out of the cockpit, back on the bridge: another skin
            lastHp = hp; lastOwn = own;
            lowHull = s.maxHull > 0f && s.hull / s.maxHull < 0.3f;
        }

        /// <summary>key "@L" / "@R": the left / right mouse button.</summary>
        void SetSlot(int i, string key, string name, string sub)
        {
            var s = slots[i]; key = Prompt.Key(key);
            if (s.lastKey != key)
            {
                s.lastKey = key; s.button = key == "@L" ? 0 : key == "@R" ? 1 : -1;
                s.mouse.style.display = s.button >= 0 ? DisplayStyle.Flex : DisplayStyle.None;
                s.cap.style.display = s.button >= 0 ? DisplayStyle.None : DisplayStyle.Flex;
                if (s.button < 0) s.key.text = key; else s.mouse.MarkDirtyRepaint();
            }
            if (s.lastName != name) { s.lastName = name; s.name.text = name; }
            if (s.lastSub != sub) { s.lastSub = sub; s.sub.text = sub; }
        }
        void SlotBar(int i, float fill, bool dim, Color col)
        {
            var s = slots[i];
            SetBar(s.fill, fill); s.fill.style.backgroundColor = col;
            s.root.EnableInClassList("slot-dim", dim);
        }
        static void Say(Label l, string text) { if (l.text != text) l.text = text; }

        /// <summary>The strip's words and figures, a few times a second.</summary>
        void TickText(HudState s, Ship own, bool cmd)
        {
            if (own != null) { Say(ownName, own.capital ? own.name : Tables.ClassName(own.cls)); Say(ownSub, own.capital ? "旗艦" : "自機"); }
            if (cmd)
            {
                Say(colSpeed, Tables.Telegraph[Mathf.Clamp(s.telegraph, 0, 6)]);
                Say(colFleet, s.fleetOrder == FleetOrder.Charge ? "突撃" : s.fleetOrder == FleetOrder.Free ? "自由" : s.fleetOrder == FleetOrder.Line ? "単縦陣" : "輪形陣");
                Say(colSec, s.secGuns == 0 ? "全損" : s.secMode == SecMode.AntiShip ? "対艦" : s.secMode == SecMode.AntiAir ? "対空" : "自動");
                colSec.style.color = s.secGuns == 0 ? Red : s.secFiring > 0 ? Amber : Pale;
                Say(colLay, s.autoLay ? "自動" : "手動"); colLay.style.color = s.autoLay ? Cyan : Amber;
                Say(colFight, s.autoFight ? "ON" : "OFF"); colFight.style.color = s.autoFight ? HullCol : new Color(0.72f, 0.80f, 0.88f, 0.85f);
                colSpeed.style.color = s.ownHelm ? Pale : Cyan;                      // (the helmsman has the ship)
                for (int i = 0; i < 3; i++) SetSlot(i, i == 0 ? "1" : i == 1 ? "2" : "3", SquadNames[i], "予備 " + s.squads[i].reserve + "　出撃 " + s.squads[i].active);
                SetSlot(3, "F", "自機で出撃", s.canLaunch ? "発艦準備よし" : s.relaunchIn > 0.05f ? "あと " + Mathf.CeilToInt(s.relaunchIn) + " 秒" : "待機");
            }
            else
            {
                if (G.W.flagship != null) Say(flagCap, "旗艦 " + G.W.flagship.name);
                float mr = s.missiles < s.missilesMax ? s.missileReload01 : 0f, tr = s.torpedoes < s.torpedoesMax ? s.torpedoReload01 : 0f;
                SetSlot(0, "@L", "機銃", s.gunHeat01 > 0.85f ? "過熱" : "発射");
                SetSlot(1, "@R", "誘導弾", s.missiles + " / " + s.missilesMax + (mr > 0f ? "　装填中" : ""));
                SetSlot(2, "@R", "対艦魚雷", s.torpedoes + " / " + s.torpedoesMax + (tr > 0f ? "　装填中" : ""));
                if (s.canDock) SetSlot(3, "F", "着艦", "旗艦へ戻る"); else SetSlot(3, "Shift", "ブースト", own != null && own.boosting ? "噴射中" : "加速");
            }
        }
        void TickBars(HudState s, bool cmd)
        {
            SetBar(hullFill, s.maxHull > 0 ? s.hull / s.maxHull : 0f); SetBar(shieldFill, s.maxShield > 0 ? s.shield / s.maxShield : 0f);
            hullFill.style.backgroundColor = lowHull ? Red : HullCol;
            if (cmd)
            {
                for (int i = 0; i < 3; i++) { var q = s.squads[i]; bool ready = q.ready01 >= 1f && q.reserve > 0; SlotBar(i, q.reserve > 0 ? q.ready01 : 0f, !ready, ready ? Cyan : Amber); }
                SlotBar(3, s.canLaunch ? 1f : 0f, !s.canLaunch, Amber);
                return;
            }
            SetBar(flagHullFill, s.flagHull01); SetBar(flagShieldFill, s.flagShield01);
            float mr = s.missiles < s.missilesMax ? s.missileReload01 : 0f, tr = s.torpedoes < s.torpedoesMax ? s.torpedoReload01 : 0f;
            SlotBar(0, 1f - s.gunHeat01, false, s.gunHeat01 > 0.7f ? Red : Cyan);
            // both hang on the right button: the one it would let go now is bright
            bool big = s.lockTarget != null && s.lockTarget.capital && s.torpedoes > 0;
            SlotBar(1, s.missilesMax > 0 ? (s.missiles + mr) / s.missilesMax : 0f, s.missiles <= 0 || big, Cyan);
            SlotBar(2, s.torpedoesMax > 0 ? (s.torpedoes + tr) / s.torpedoesMax : 0f, !big, Amber);
            SlotBar(3, s.canDock ? 1f : s.boost01, false, s.canDock ? Amber : Cyan);
        }

        bool Proj(Vector3 world, out Vector2 p, out float dist)
        {
            Vector3 vp = Gfx.Cam.WorldToViewportPoint(world);
            dist = vp.z;
            p = new Vector2(vp.x * PanelW, (1f - vp.y) * PanelH);
            return vp.z > 1f;
        }

        void Add(byte type, Vector2 a, float r, Color c, float w = 2f, float v = 0f, Vector2 b = default(Vector2), bool o = false)
        {
            c.a *= fadeK;
            (into ?? cmds).Add(new Cmd { type = type, a = a, b = b, r = r, c = c, w = w, v = v, o = o, s = heavy });
        }

        // ── labels ──
        static readonly System.Comparison<TagReq> ByWeight = (a, b) => a.prio != b.prio ? a.prio.CompareTo(b.prio) : a.d.CompareTo(b.d);
        static float TextW(string s, float size) { float w = 0f; for (int i = 0; i < s.Length; i++) w += s[i] < 0x80 ? 0.52f : 1f; return w * size; }

        /// <summary>A label at a fixed place. km ≥ 0 adds a range. key: whom it is about.</summary>
        void Mark(Vector2 p, Color c, string name, object key, float km = -1f, bool big = false) { reqs.Add(new TagReq { at = p, c = c, name = name, km = km, key = key, prio = -1, must = true, fix = true, big = big }); }

        /// <summary>A label for the point `at`, set down where it covers nothing more important; dropped when there is no room. side: beside the point, else above it.</summary>
        void Tagged(Vector2 at, float gap, Color c, string name, object key, int prio, float d, float km = -1f, bool side = false, bool must = false)
        {
            reqs.Add(new TagReq { at = at, gap = gap, c = c, name = name, km = km, key = key, prio = prio, d = d, side = side, must = must });
        }
        static Vector2 Spot(TagReq q, int k, float w)
        {
            float x = q.at.x, y = q.at.y, g = q.gap;
            if (q.side) k = k == 0 ? 3 : k == 1 ? 4 : k == 2 ? 0 : k == 3 ? 1 : 2;
            switch (k)
            {
                case 0: return new Vector2(x + g, y - 23f);
                case 1: return new Vector2(x - g - w, y - 23f);
                case 2: return new Vector2(x - w * 0.5f, y - 25f - g);
                case 3: return new Vector2(x + g, y - 11f);
                default: return new Vector2(x - g - w, y - 11f);
            }
        }
        void PlaceTags(float udt, bool refresh, float W, float H)
        {
            for (int i = 0; i < tags.Length; i++) tags[i].want = false;
            reqs.Sort(ByWeight);
            for (int n = 0; n < reqs.Count; n++)
            {
                TagReq q = reqs[n];
                TagState t = null;
                for (int i = 0; i < tags.Length; i++) if (tags[i].key != null && !tags[i].want && ReferenceEquals(tags[i].key, q.key)) { t = tags[i]; break; }
                string text = t != null && !refresh ? t.text : q.km >= 0f ? q.name + Km(q.km) : q.name;
                float w = TextW(text, q.big ? 22f : 18f) + 14f, high = q.big ? 28f : 23f;
                Vector2 at = q.at; int cand = 0;
                if (!q.fix)
                {
                    int first = t != null ? t.cand : 0; bool ok = false;          // where it stood a moment ago, if that is still free: labels do not hop about
                    // (what has to be shown may stand in the sight if there is no other room)
                    for (int pass = 0; pass < (q.must ? 2 : 1) && !ok; pass++)
                    for (int k = -1; k < 5 && !ok; k++)
                    {
                        cand = k < 0 ? first : k;
                        if (k == first) continue;
                        at = Spot(q, cand, w);
                        var r = new Rect(at.x, at.y, w, 23f);
                        if (r.xMin < 10f || r.xMax > W - 10f || r.yMin < 10f || r.yMax > H - 84f) continue;
                        ok = Free(r, q.key, pass == 1);
                    }
                    if (!ok) { if (!q.must) continue; cand = 0; at = Spot(q, 0, w); }
                }
                if (t == null)
                {
                    float low = 9f;
                    for (int i = 0; i < tags.Length; i++) if (!tags[i].want && tags[i].a < low) { low = tags[i].a; t = tags[i]; }
                    if (t == null) return;
                    t.key = q.key; t.a = 0f; t.text = "";
                }
                t.want = true; t.cand = cand;
                t.r = new Rect(at.x - 2f, at.y - 1f, w + 4f, high + 2f);
                tagRects.Add(t.r);
                if (t.text != text) { t.text = text; t.l.text = text; }
                t.l.style.color = q.c; t.l.EnableInClassList("mark-big", q.big);
                Move(t.l, at.x, at.y);
            }
            for (int i = 0; i < tags.Length; i++)
            {
                TagState t = tags[i];
                if (t.key == null) continue;
                if (!t.want) for (int j = 0; j < tags.Length; j++) if (tags[j].want && tags[j].r.Overlaps(t.r)) { t.a = 0f; break; }       // (it makes room at once)
                t.a = Mathf.MoveTowards(t.a, t.want ? 1f : 0f, udt / (t.want ? 0.10f : 0.16f));
                if (t.a <= 0f) { t.key = null; t.l.style.display = DisplayStyle.None; continue; }
                t.l.style.display = DisplayStyle.Flex; t.l.style.opacity = t.a;
            }
            reqs.Clear();
        }
        // ("〈大和〉 " and the like are asked for every frame: made once)
        static readonly Dictionary<string, string> plates = new Dictionary<string, string>();
        static readonly Color Gold = new Color(1f, 0.83f, 0.40f);
        static readonly Dictionary<string, string> keyPlates = new Dictionary<string, string>(), shootPlates = new Dictionary<string, string>();
        static string KeyPlate(Ship s) { string t; if (!keyPlates.TryGetValue(s.name, out t)) keyPlates[s.name] = t = "撃沈目標〈" + s.name + "〉 "; return t; }
        static string ShootPlate(Ship s) { string t; if (!shootPlates.TryGetValue(s.name, out t)) shootPlates[s.name] = t = "左クリックで〈" + s.name + "〉を撃つ"; return t; }
        static string Plate(Ship s) { string t; if (!plates.TryGetValue(s.name, out t)) plates[s.name] = t = "〈" + s.name + "〉 "; return t; }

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
            string goal = s.goal ?? ""; if (goalLabel.text != goal) { goalLabel.text = goal; goalLabel.style.display = goal.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None; }
            if (s.missionName != lastMission) { lastMission = s.missionName; missionLabel.text = s.missionName ?? ""; }
            if (s.score != lastScore) { lastScore = s.score; scoreNum.text = s.score.ToString("N0"); }
            int spd = (int)s.speed;
            if (spd != lastSpeed) { lastSpeed = spd; speedNum.text = spd.ToString(); }
            for (int i = 0; i < 8; i++) 
            {
                // as many marks as there are ships; the hollow ones are lost
                pipsB[i].EnableInClassList("pip-off", i >= s.blueCapitals); pipsR[i].EnableInClassList("pip-off", i >= s.redCapitals);
                pipsB[i].EnableInClassList("pip-none", i >= s.blueCapitals + s.blueLost); pipsR[i].EnableInClassList("pip-none", i >= s.redCapitals + s.redLost);
            }
            if (s.blueCraft != lastBC) { lastBC = s.blueCraft; fleetBlue.text = "艦載機 " + s.blueCraft + "　蒼星艦隊"; }
            if (s.redCraft != lastRC) { lastRC = s.redCraft; fleetRed.text = "赫灼艦隊　艦載機 " + s.redCraft; }
            Ship own = w.player;
            if (refresh || own != textOwn) { textOwn = own; TickText(s, own, cmd); }
            TickBars(s, cmd);
            int hi = Mathf.CeilToInt(s.hull), si = Mathf.CeilToInt(s.shield);
            if (hi != lastHull) { lastHull = hi; hullNum.text = hi.ToString(); }
            if (si != lastShield) { lastShield = si; shieldNum.text = si.ToString(); }
            cmdCols.style.display = cmd ? DisplayStyle.Flex : DisplayStyle.None; flyCols.style.display = cmd ? DisplayStyle.None : DisplayStyle.Flex;
            hud.EnableInClassList("narrow", W < (cmd ? 1840f : 1580f)); hud.EnableInClassList("tight", cmd && W < 1530f);
            Ship aimed = cmd ? s.target : s.lockTarget;
            if (s.enemyFlagVisible && !(aimed != null && aimed == w.enemyFlagship))       // (when she is the target her particulars are up anyway)
            {
                enemyRoot.style.display = DisplayStyle.Flex;
                if (s.enemyFlagName != lastEnemy) { lastEnemy = s.enemyFlagName; enemyName.text = s.enemyFlagName ?? ""; }
                SetBar(enemyHullFill, s.enemyFlagHull01); SetBar(enemyShieldFill, s.enemyFlagShield01);
            }
            else enemyRoot.style.display = DisplayStyle.None;

            // warnings
            string warn = null;
            if (s.missileWarning) warn = "ミサイル接近";
            else if (s.outOfBounds) warn = "作戦宙域外";
            else if (lowHull) warn = cmd ? "旗艦 損傷甚大" : "機体 損傷甚大";
            if (Gfx.Film) warn = null;
            if (warn != null)
            {
                if (warnLabel.text != warn) warnLabel.text = warn;
                warnRoot.style.display = DisplayStyle.Flex;
                warnPulse += udt * (s.missileWarning ? 9f : 4f);
                warnRoot.style.opacity = 0.55f + 0.45f * Mathf.Sin(warnPulse);
            }
            else warnRoot.style.display = DisplayStyle.None;

            // ── overlay commands ──
            cmds.Clear(); tagRects.Clear(); shipMarks.Clear(); bodies.Clear(); sightRect = -1; lookBox = default(Rect);
            if (refresh || solid.Count == 0)
            {
                solid.Clear();
                Solid(strip); Solid(enemyRoot); Solid(tgtRoot); Solid(feedRoot); Solid(radar); Solid(fleetRoot); Solid(scoreRoot);
                if (radioOn) Solid(radioRoot);
                if (warnRoot.style.display == DisplayStyle.Flex) Solid(warnLabel);
                for (int i = 0; i < notes.Length; i++) if (notes[i].t < 90f) Solid(notes[i].row);
            }
            tagRects.AddRange(solid);
            bool seat = !cmd && w.firstPerson;                         // in the cockpit
            if (seat != seatOn) { seatOn = seat; hud.EnableInClassList("seat", seat); root.EnableInClassList("seated", seat); }
            if (cmd == flyOn) { flyOn = !cmd; root.EnableInClassList("flying", flyOn); }
            bool chase = !cmd && !w.firstPerson;
            if (chase != chaseOn) { chaseOn = chase; hud.EnableInClassList("chase", chase); }
            bool hall = !cmd && LaunchBay.I != null && LaunchBay.I.On;        // on the catapult: nothing but the hall; the instruments come up outside
            if (hall != hallOn) { hallOn = hall; hud.EnableInClassList("in-hall", hall); }
            bool room = cmd && w.onBridge && w.flagship != null && w.flagship.alive;
            if (room != bridgeOn) { bridgeOn = room; root.EnableInClassList("on-bridge", room); }
            bool glass = cmd && Gfx.ScopeK > 0.35f;                          // (the foot of the glass is for the guns)
            if (glass != glassOn) { glassOn = glass; root.EnableInClassList("glass", glass); }
            TickWheel(s, udt);
            TickFeed();
            float tanHalf = Mathf.Tan(Gfx.Cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            Vector3 camPos = Gfx.CamT.position;
            Vector2 p; float d;
            Vector2 mid = c;
            // in flight the aim floats off the middle of the view, ahead of the nose; if it leaves the picture its ring waits at the edge
            if (fly && Proj(camPos + w.aimDir * 3000f, out p, out d)) c = new Vector2(Mathf.Clamp(p.x, 90f, W - 90f), Mathf.Clamp(p.y, 90f, H - 90f));
            sightAt = c;
            hitT += udt;
            TickNotes(udt);
            float sk = cmd ? Gfx.ScopeK : 0f;
            scopeRoot.style.display = sk > 0.02f ? DisplayStyle.Flex : DisplayStyle.None;
            scopeRoot.style.opacity = sk;

            // keep the middle of the sight clear of labels
            if (cmd) PlaceRing(s, c, W, H, udt);
            Vector2 sc = cmd && sk < 0.5f ? ringAt : c;
            float sz = SightZ(Opt), clear = cmd ? (s.scope ? 330f : (RingR + 28f) * sz * ringS + 8f) : (PilotR + 16f) * sz + 24f;
            sightRect = tagRects.Count;
            tagRects.Add(new Rect(sc.x - clear, sc.y - clear * 0.8f, clear * 2f, clear * (cmd ? 2.2f : 1.7f)));

            Ship near = null; float nearD = 1e9f; bool enemyInView = false;
            // the title card has the picture to itself: no sight, no labels across it (news in the middle of a fight stands above and hides nothing)
            bool card = !bannerAlarm && bannerT < bannerDur - 0.2f;
            if (card && bannerT < 0.1f) { marksK = 0f; marksSet = false; }
            float mk = Mathf.MoveTowards(marksK, card ? 0f : 1f, udt / (card ? 0.25f : 0.5f));
            if (mk != marksK || !marksSet) { marksK = mk; marksSet = true; overlay.style.opacity = markLayer.style.opacity = mk; }
            bool panes = seat && own != null && Cockpit.I != null && Cockpit.I.On;
            for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < w.ships.Count; i++)
            {
                Ship sh = w.ships[i];
                if (!sh.alive || sh == own || (sh.capital && (sh == s.focus || sh == s.target || sh == s.lockTarget)) != (pass == 0)) continue;
                bool enemy = sh.team == Team.Red;
                Color col = TeamCol(sh.team);
                if (hall || (cmd && s.orderOpen)) continue;        // the wheel has the screen to itself
                if (sh.capital) { CapitalMark(s, sh, enemy, col, cmd, fly, mid, W, H, tanHalf, refresh); continue; }
                if (!fly) continue;
                bool on = Proj(sh.pos, out p, out d);
                if (on && (Under(p) || (panes && Cockpit.I.Hides(own, sh.pos - camPos)))) { if (enemy && d < 2400f) enemyInView = true; continue; }
                bool inView = on && p.x > 0f && p.x < W && p.y > 0f && p.y < H;
                if (enemy)
                {
                    float dist = Vector3.Distance(sh.pos, own != null ? own.pos : camPos);
                    if (dist < nearD) { nearD = dist; near = sh; }
                    if (!inView || d > 3400f) continue;
                    if (d < 2400f) enemyInView = true;
                    if (sh == s.target || sh == s.lockTarget) continue;
                    float k = Mathf.Clamp01(1f - d / 3400f);
                    Add(CTri, new Vector2(p.x, p.y - 15f - 6f * k), 5.5f + 3f * k, new Color(Hot.r, Hot.g, Hot.b, 0.55f + 0.45f * k), 1f, 0f, default(Vector2), true);
                }
                else if (inView && d < 1500f) Add(CTri, new Vector2(p.x, p.y - 14f), 4.5f, new Color(Cyan.r, Cyan.g, Cyan.b, 0.62f), 1f, 0f, default(Vector2), true);
            }
            if (fly && own != null)
            {
                // someone on the tail; otherwise, with nothing in sight, the way to the nearest enemy
                if (s.chaser != null && s.chaser.alive && EdgeArrow(s.chaser.pos, mid, 250f, Hot, 15f, out p)) Mark(p + new Vector2(-50f, 20f), Hot, "後方に敵機", "tail");
                else if (!enemyInView && near != null && EdgeArrow(near.pos, mid, 210f, Amber, 13f, out p)) Mark(p + new Vector2(-42f, 18f), Amber, "敵機 ", "near", nearD);
            }

            // small-craft target bracket + lead
            if (!hall && s.target != null && s.target.alive && !s.target.capital && Proj(s.target.pos, out p, out d) && !Under(p) && !(panes && Cockpit.I.Hides(own, s.target.pos - camPos)))
            {
                Color col = TeamCol(s.target.team);
                float tr = TargetR(s.target, d);
                heavy = true; Add(CBracket, p, tr, Hot, 3.4f, 0f, new Vector2(tr, tr * 0.80f), true); heavy = false;
                Tagged(p, tr + 8f, col, ClassTag(s.target.cls), s.target, 0, 0f, own != null ? Vector3.Distance(own.pos, s.target.pos) : d, true, true);
                Add(CBar, new Vector2(p.x - tr, p.y + tr * 0.80f + 11f), tr * 2f, col, 5f, s.target.maxHull > 0 ? s.target.hull / s.target.maxHull : 0f);
            }
            if (cmd && !s.orderOpen && !card) CommandSight(s, c, W, H, tanHalf, refresh, udt);
            else if (fly && !hall && !card) PilotSight(s, own, c, camPos, panes, udt);
            else { SightLine("", Pale, "", Pale, 0f, 0f); Shade(c, 1f, 0f); }
            TickOutline(udt, W, H);
            TargetBlock(s, cmd, fly, W);
            HitMark(cmd ? ringAt : c, cmd);

            PlaceTags(udt, refresh, W, H);
            overlay.MarkDirtyRepaint();
            if (!seat && !bridgeOn) radar.MarkDirtyRepaint();
        }

        float marksK = 1f; bool marksSet, glassOn;

        /// <summary>Arrow on a circle round the middle of the view, toward something out of sight. False if it is comfortably in view.</summary>
        bool EdgeArrow(Vector3 world, Vector2 mid, float r, Color col, float size, out Vector2 at)
        {
            Vector2 p; float d;
            bool on = Proj(world, out p, out d);
            Vector2 dir = p - mid;
            if (!on) dir = -dir;
            if (on && dir.sqrMagnitude < r * r) { at = p; return false; }
            if (dir.sqrMagnitude < 1f) dir = Vector2.up;
            dir.Normalize();
            at = mid + dir * r;
            for (int k = 0; k < 7 && ((at - sightAt).sqrMagnitude < 78f * 78f || Under(at, 24f)); k++) at += dir * 26f;        // not across the sight, not under a panel
            at.x = Mathf.Clamp(at.x, 60f, PanelW - 60f); at.y = Mathf.Clamp(at.y, 60f, PanelH - 60f);
            Add(CArrow, at, size, col, 1f, Mathf.Atan2(dir.y, dir.x), default(Vector2), true);
            return true;
        }

        /// <summary>Where a capital ship lies on the screen: middle and half size of the box round her hull and masts.</summary>
        void Extent(Ship sh, Vector2 mid, out Vector2 centre, out Vector2 half)
        {
            float L = sh.radius; Vector2 lo = mid, hi = mid, q; float qd; Bounds b;
            if (Views.I == null || !Views.I.Box(sh, out b)) b = new Bounds(new Vector3(0f, L * 0.12f, 0f), new Vector3(L * 0.30f, L * 0.44f, L * 1.94f));
            Vector3 a = b.min, z = b.max; float cx = (a.x + z.x) * 0.5f;
            // stem and stern where they really end, the masts over the middle of the ship, the beam at the water line
            for (int i = 0; i < 8; i++)
            {
                Vector3 o = i < 4 ? new Vector3(cx, (i & 1) == 0 ? z.y * 0.34f : a.y * 0.8f, i < 2 ? z.z : a.z) : i < 6 ? new Vector3(i == 4 ? a.x : z.x, 0f, 0f) : new Vector3(cx, i == 6 ? z.y : a.y, 0f);
                if (Proj(sh.ToWorld(o), out q, out qd)) { lo = Vector2.Min(lo, q); hi = Vector2.Max(hi, q); }
            }
            centre = (lo + hi) * 0.5f; half = (hi - lo) * 0.5f;
        }

        void CapitalMark(HudState s, Ship sh, bool enemy, Color col, bool cmd, bool fly, Vector2 mid, float W, float H, float tanHalf, bool refresh)
        {
            Vector2 p; float d;
            bool on = Proj(sh.pos, out p, out d);
            bool inside = on && p.x > 40f && p.x < W - 40f && p.y > 40f && p.y < H - 40f;
            bool isFocus = sh == s.focus, isTarget = cmd ? sh == s.target : sh == s.lockTarget;
            float range = G.W.player != null ? Vector3.Distance(G.W.player.pos, sh.pos) : d;
            // on the bridge, a ship hidden by the deckhead or the bulkheads gets no marks; what matters is pointed out at the edge
            bool ringed = cmd && s.autoLay && isTarget;                         // (the gunnery officer's ring says where she is)
            if (inside && bridgeOn && Gfx.ScopeK < 0.5f && !Bridge.I.SeesOut(G.W.flagship, sh.pos - Gfx.CamT.position)) { if ((!isFocus && !isTarget) || ringed) return; col.a = 0.4f; Add(CCaret, p, 7f, new Color(Hot.r, Hot.g, Hot.b, 0.45f), 2f); return; }
            if (inside && seatOn && Cockpit.I != null && Cockpit.I.On && Cockpit.I.Hides(G.W.player, sh.pos - Gfx.CamT.position)) { if (isTarget) Add(CCaret, p, 7f, new Color(Hot.r, Hot.g, Hot.b, 0.45f), 2f); return; }
            if (!inside)
            {
                if (ringed) return;
                if ((enemy && (isFocus || sh == G.W.enemyFlagship || isTarget)) || (!enemy && fly && sh == G.W.flagship))
                {
                    Vector2 dir = p - mid;
                    if (!on) dir = -dir;
                    if (dir.sqrMagnitude < 1f) dir = Vector2.up;
                    dir.Normalize();
                    Vector2 at = mid;
                    for (float t = 1f; t > 0.3f; t -= 0.05f) { at = mid + new Vector2(dir.x * (W * 0.5f - 70f), dir.y * (H * 0.5f - 70f)) * t; if (!Under(at, 20f)) break; }
                    Add(CArrow, at, 13f, isFocus || (!enemy && lowHull) ? Amber : col, 2.5f, Mathf.Atan2(dir.y, dir.x), default(Vector2), true);
                    if (!enemy)
                    {
                        // the way home, by name
                        string nm = lowHull ? "帰還 " + Plate(sh) : Plate(sh); float nw = TextW(nm, 18f) + 60f;
                        Mark(new Vector2(Mathf.Clamp(at.x - nw * 0.5f, 14f, W - nw - 14f), dir.y > 0.4f ? at.y - 44f : at.y + 20f), lowHull ? Amber : col, nm, sh, range);
                    }
                }
                return;
            }
            float pr = Mathf.Clamp(sh.radius / (d * tanHalf) * (H * 0.5f), 12f, 420f);
            float top = p.y - Mathf.Min(pr * 0.40f, 150f) - 16f, boxTop = top;
            if (enemy && isTarget && cmd)
            {
                // the ship under the sight: a line of light round her, particulars beside the sight
                Vector2 bm, bh; Extent(sh, p, out bm, out bh);
                Outline(sh, bm, bh * 1.04f + new Vector2(16f, 14f));
                bh.x = Mathf.Clamp(bh.x + 16f, 30f, 560f); bh.y = Mathf.Clamp(bh.y + 14f, 24f, 380f);
                boxTop = bm.y - bh.y;
                if (silBad == sh) Add(CBracket, bm, bh.x, Hot, 3f, 0f, bh, true);
            }
            else if (!Under(new Vector2(p.x, top)))
            {
                bool must = enemy && Game.I != null && Game.I.B.IsKey(sh);
                Add(CCaret, new Vector2(p.x, top), must ? 9f : 7f, must ? Gold : enemy ? Hot : col, 2.4f, 0f, default(Vector2), true);
                shipMarks.Add(new ShipMark { r = new Rect(p.x - 26f, top - 8f, 52f, enemy && pr < 200f ? 24f : 14f), key = sh });
                if (cmd && pr < 460f)
                {
                    Vector2 bm, bh; Extent(sh, p, out bm, out bh);
                    bodies.Add(new Rect(bm.x - bh.x, bm.y - bh.y, bh.x * 2f, bh.y * 2f));
                    // another enemy the captain looks at while the guns are on theirs: corners in the colour of the sight, she can be had for a click
                    if (sh == s.looked) { bh += new Vector2(14f, 12f); lookBox = new Rect(bm.x - bh.x, bm.y - bh.y, bh.x * 2f, bh.y * 2f); heavy = true; Add(CBracket, bm, Mathf.Clamp(bh.x, 26f, 520f), SightCol(Opt), 3f, 0f, new Vector2(Mathf.Clamp(bh.x, 26f, 520f), Mathf.Clamp(bh.y, 20f, 340f)), true); heavy = false; }
                }
                if (pr < 200f)
                {
                    Tagged(new Vector2(p.x, top), 12f, must ? Gold : enemy ? new Color(1f, 0.60f, 0.50f) : col, must ? KeyPlate(sh) : Plate(sh), sh, must || isFocus || isTarget || sh == G.W.enemyFlagship ? 2 : enemy ? 3 : 4, d, range);
                    if (enemy)
                    {
                        Add(CBar, new Vector2(p.x - 24f, top + 7f), 48f, Red, 4f, sh.maxHull > 0 ? sh.hull / sh.maxHull : 0f);
                        if (sh.maxShield > 0f && sh.shield > 0f) Add(CBar, new Vector2(p.x - 24f, top + 12f), 48f, EnemyShield, 2f, sh.shield / sh.maxShield);
                    }
                }
            }
            if (isFocus)
            {
                float fy = enemy && isTarget && cmd ? boxTop - 16f : top - 13f;
                if (!Under(new Vector2(p.x, fy)))
                {
                    Add(CDiamond, new Vector2(p.x, fy), 8f, Amber, 2.6f, 0f, default(Vector2), true);
                    Add(CDot, new Vector2(p.x, fy), 2.6f, Amber);
                    tagRects.Add(new Rect(p.x - 13f, fy - 13f, 26f, 26f));
                }
            }

            // weak points, once close enough to go for them
            if (!enemy || !fly || sh.subs == null || (sh != s.lockTarget && d > 1500f) || d > 3400f) return;
            for (int i = 0; i < sh.subs.Length; i++)
            {
                Subsystem sb = sh.subs[i];
                if (!sb.alive) continue;
                float sd;
                if (!Proj(sh.ToWorld(sb.localPos), out p, out sd) || Under(p)) continue;
                bool pick = sh == s.lockTarget && i == s.lockSub;
                float r = Mathf.Clamp(sb.radius / (sd * tanHalf) * (H * 0.5f) * 0.8f, pick ? 17f : 9f, 90f);
                bool fresh = G.Time - sb.lastHitTime < 0.15f;
                Color cc = fresh ? Color.white : pick ? Amber : new Color(Amber.r, Amber.g, Amber.b, 0.62f);
                Add(CHex, p, r, cc, pick ? 2.8f : 1.8f, 0f, default(Vector2), true);
                if (pick || sb.hp < sb.maxHp) Add(CArc, p, r + 7f, Hot, 3.4f, sb.hp / sb.maxHp, default(Vector2), true);
                if (pick || (sd < 1100f && r > 17f)) Tagged(p, r + 9f, cc, Subsystem.Name(sb.kind), sb, pick ? 0 : 1, sd, -1f, true, pick);
            }
        }

        static readonly Dictionary<ShipClass, string> classTags = new Dictionary<ShipClass, string>();
        static string ClassTag(ShipClass c) { string t; if (!classTags.TryGetValue(c, out t)) classTags[c] = t = Tables.ClassName(c) + " "; return t; }

        void TargetBlock(HudState s, bool cmd, bool fly, float W)
        {
            Ship t = cmd ? (s.target != null && s.target.capital && s.target.team == Team.Red ? s.target : null) : fly && s.lockTarget != null && s.lockTarget.capital ? s.lockTarget : null;
            if (t == null || !t.alive) { tgtRoot.style.display = DisplayStyle.None; return; }
            tgtRoot.style.display = DisplayStyle.Flex;
            if (t != cardOf || markTextT >= 0.149f)
            {
                cardOf = t;
                Say(tgtName, t.name);
                Ship from = G.W.player;
                Say(tgtSub, (t == s.focus ? "集中目標" : Tables.ClassName(t.cls)) + "　" + (from != null ? Km(Vector3.Distance(from.pos, t.pos)) : ""));
            }
            SetBar(tgtHull, t.maxHull > 0f ? t.hull / t.maxHull : 0f); SetBar(tgtShield, t.maxShield > 0f ? t.shield / t.maxShield : 0f);
            tgtSubs.style.display = t.subs != null && feedShip == null ? DisplayStyle.Flex : DisplayStyle.None;          // (the telescope picture takes their place)
            for (int i = 0; t.subs != null && i < 3 && i < t.subs.Length; i++)
            {
                Subsystem sb = t.subs[i];
                string tx = Subsystem.Name(sb.kind) + (sb.alive ? "" : "　破壊");
                if (subName[i].text != tx) subName[i].text = tx;
                subName[i].style.color = !sb.alive ? new Color(0.62f, 0.66f, 0.70f, 0.8f) : fly && i == s.lockSub ? Amber : Pale;
                SetBar(subFill[i], sb.alive ? sb.hp / sb.maxHp : 0f);
            }
            // always in the same corner: at the top, or under the enemy flagship when that is another ship
            tgtRoot.style.top = enemyRoot.style.display == DisplayStyle.None ? 14f : 88f;
        }
        Ship cardOf;

        static void Seg(Painter2D p, Vector2 a, Vector2 b) { p.MoveTo(a); p.LineTo(b); }

        void DrawOverlay(MeshGenerationContext ctx)
        {
            if (!hudOn || hs == null) return;
            var p = ctx.painter2D;
            p.lineCap = LineCap.Butt;
            Flush(p, cmds);
        }
        static void Flush(Painter2D p, List<Cmd> l)
        {
            // dark edges first, so bright strokes stay readable over ships, planets and explosions alike
            for (int i = 0; i < l.Count; i++)
                if (l[i].o) Paint(p, l[i], new Color(Dark.r, Dark.g, Dark.b, (l[i].s ? 0.90f : Dark.a) * l[i].c.a), l[i].s ? 2.4f : 1.5f);
            for (int i = 0; i < l.Count; i++) if (l[i].type != CSeam) Paint(p, l[i], l[i].c, 0f);
        }

        /// <summary>grow: how far the stroke reaches out beyond itself on every side (0: the stroke, else its dark seam).</summary>
        static void Paint(Painter2D p, Cmd k, Color col, float grow)
        {
            bool edge = grow > 0f;
            p.strokeColor = col; p.fillColor = col; p.lineWidth = k.w + 2f * grow;
            Vector2 a = k.a; float r = k.r;
            switch (k.type)
            {
                case CBracket:
                {
                    float hh = k.b.y > 0f ? k.b.y : r * 0.72f, q = Mathf.Min(Mathf.Min(r, hh * 1.4f) * 0.4f, 26f);
                    p.BeginPath();
                    for (int sx = -1; sx <= 1; sx += 2)
                        for (int sy = -1; sy <= 1; sy += 2)
                        {
                            Vector2 cn = a + new Vector2(sx * r, sy * hh);
                            p.MoveTo(cn + new Vector2(-sx * q, 0)); p.LineTo(cn); p.LineTo(cn + new Vector2(0, -sy * q));
                        }
                    p.Stroke();
                    break;
                }
                case CDiamond:
                    p.BeginPath(); p.MoveTo(a + new Vector2(0, -r)); p.LineTo(a + new Vector2(r, 0)); p.LineTo(a + new Vector2(0, r)); p.LineTo(a + new Vector2(-r, 0)); p.ClosePath(); p.Stroke();
                    break;
                case CHex:
                    p.BeginPath();
                    for (int i = 0; i < 6; i++)
                    {
                        float an = (i * 60f - 30f) * Mathf.Deg2Rad; var q = a + new Vector2(Mathf.Cos(an), Mathf.Sin(an)) * r;
                        if (i == 0) p.MoveTo(q); else p.LineTo(q);
                    }
                    p.ClosePath(); p.Stroke();
                    break;
                case CRing:
                    p.BeginPath(); p.Arc(a, r, 0f, 360f); p.Stroke();
                    break;
                case CArc:
                    if (k.v > 0.002f) { p.BeginPath(); p.Arc(a, r, -90f, -90f + 360f * Mathf.Min(k.v, 0.9999f)); p.Stroke(); }
                    break;
                case CSeg:
                case CSeam:
                {
                    float m = edge ? grow / Mathf.Max(1f, r) * Mathf.Rad2Deg : 0f;
                    p.BeginPath(); p.Arc(a, r, k.v - m, k.v + k.b.x + m); p.Stroke();
                    break;
                }
                case CArrow:
                {
                    r += grow * 1.35f;
                    Vector2 dir = new Vector2(Mathf.Cos(k.v), Mathf.Sin(k.v)), n = new Vector2(-dir.y, dir.x);
                    p.BeginPath(); p.MoveTo(a + dir * r * 1.3f); p.LineTo(a - dir * r * 0.6f + n * r * 0.8f); p.LineTo(a - dir * r * 0.2f); p.LineTo(a - dir * r * 0.6f - n * r * 0.8f); p.ClosePath(); p.Fill();
                    break;
                }
                case CTri:
                    r += grow * 1.35f;
                    p.BeginPath(); p.MoveTo(a + new Vector2(-r, -r * 0.8f)); p.LineTo(a + new Vector2(r, -r * 0.8f)); p.LineTo(a + new Vector2(0, r * 0.9f)); p.ClosePath(); p.Fill();
                    break;
                case CLine:
                {
                    Vector2 on = edge ? (k.b - a).normalized * grow : Vector2.zero;           // (the seam goes round the ends as well)
                    p.BeginPath(); Seg(p, a - on, k.b + on); p.Stroke();
                    break;
                }
                case CCaret:
                    p.BeginPath(); p.MoveTo(a + new Vector2(-r, -r)); p.LineTo(a); p.LineTo(a + new Vector2(r, -r)); p.Stroke();
                    break;
                case CDot:
                    p.BeginPath(); p.Arc(a, r + grow, 0f, 360f); p.Fill();
                    break;
                case CCross:
                    p.BeginPath();
                    Seg(p, a + new Vector2(-r, 0), a + new Vector2(-r * 0.35f, 0)); Seg(p, a + new Vector2(r, 0), a + new Vector2(r * 0.35f, 0));
                    Seg(p, a + new Vector2(0, -r), a + new Vector2(0, -r * 0.35f)); Seg(p, a + new Vector2(0, r), a + new Vector2(0, r * 0.35f));
                    p.Stroke();
                    break;
                case CBar:
                    p.strokeColor = new Color(0f, 0.01f, 0.02f, 0.55f);
                    p.lineWidth = k.w + 2f;
                    p.BeginPath(); Seg(p, a - new Vector2(1f, 0f), a + new Vector2(r + 1f, 0)); p.Stroke();
                    p.lineWidth = k.w;
                    if (k.v > 0.002f) { p.strokeColor = k.c; p.BeginPath(); Seg(p, a, a + new Vector2(r * Mathf.Clamp01(k.v), 0)); p.Stroke(); }
                    break;
                case CBox:
                {
                    // turret lamp: frame b.x wide, r high, filled to v
                    float w = k.b.x;
                    if (edge)
                    {
                        p.BeginPath(); p.MoveTo(a + new Vector2(-2f, -2f)); p.LineTo(a + new Vector2(w + 2f, -2f)); p.LineTo(a + new Vector2(w + 2f, r + 2f)); p.LineTo(a + new Vector2(-2f, r + 2f)); p.ClosePath(); p.Fill();
                        break;
                    }
                    p.BeginPath(); p.MoveTo(a); p.LineTo(a + new Vector2(w, 0)); p.LineTo(a + new Vector2(w, r)); p.LineTo(a + new Vector2(0, r)); p.ClosePath(); p.Stroke();
                    if (k.v > 0.01f)
                    {
                        float x = 2f + (w - 4f) * Mathf.Clamp01(k.v);
                        p.BeginPath(); p.MoveTo(a + new Vector2(2f, 2f)); p.LineTo(a + new Vector2(x, 2f)); p.LineTo(a + new Vector2(x, r - 2f)); p.LineTo(a + new Vector2(2f, r - 2f)); p.ClosePath(); p.Fill();
                    }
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
            float R = Mathf.Max(60f, radar.resolvedStyle.width * 0.5f - 6f);
            Vector2 c = new Vector2(R + 6f, R + 6f);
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
