// Modal screens: title, briefing, upgrade choice, pause, result, settings.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Star
{
    public sealed partial class Ui
    {
        VisualElement setRoot;
        Texture2D texSide, texFoot, texLit;
        Settings setData; Action<Settings> setCb; Action setPrevEscape, setPrevConfirm;
        static readonly Color Dim = new Color(0.008f, 0.02f, 0.045f, 0.72f);
        static readonly string[] QualityNames = { "低", "中", "高" };

        VisualElement Modal(VisualElement layer, Color bg)
        {
            layer.Clear();
            layer.style.backgroundColor = bg;
            layer.style.alignItems = Align.Center; layer.style.justifyContent = Justify.Center;
            return layer;
        }

        /// <summary>Darkness from the left for the text to stand on, and a little from below; the picture stays open on the right.</summary>
        void Shades(VisualElement layer, float rightPercent)
        {
            if (texSide == null) texSide = Tex(128, 4, (u, v) => { float k = 1f - u; k = k * k * (3f - 2f * k); return new Color(0.006f, 0.014f, 0.032f, 0.93f * Mathf.Pow(k, 0.85f)); });
            if (texFoot == null) texFoot = Tex(4, 64, (u, v) => new Color(0.006f, 0.014f, 0.032f, 0.80f * (1f - v) * (1f - v)));
            VisualElement shade = E("fill", layer); shade.style.backgroundImage = new StyleBackground(texSide); shade.style.right = Length.Percent(rightPercent);
            VisualElement foot = E("fill", layer); foot.style.backgroundImage = new StyleBackground(texFoot); foot.style.top = Length.Percent(80);
        }
        /// <summary>The bar of light behind the line one has chosen (shown by the class "hover").</summary>
        void Lit(VisualElement e)
        {
            if (texLit == null) texLit = Tex(64, 4, (u, v) => new Color(1f, 0.78f, 0.40f, 0.30f * (1f - u) * (1f - u)));
            VisualElement l = E("lit", e); l.style.backgroundImage = new StyleBackground(texLit); l.SendToBack();
            E("tick", l);
        }
        void Padlock(VisualElement parent)
        {
            VisualElement e = E("lock", parent);
            e.generateVisualContent += c =>
            {
                var p = c.painter2D; Color k = new Color(0.72f, 0.82f, 0.92f, 0.75f);
                p.fillColor = k; p.strokeColor = k; p.lineWidth = 2.2f;
                p.BeginPath(); p.MoveTo(new Vector2(2f, 11f)); p.LineTo(new Vector2(18f, 11f)); p.LineTo(new Vector2(18f, 24f)); p.LineTo(new Vector2(2f, 24f)); p.ClosePath(); p.Fill();
                p.BeginPath(); p.MoveTo(new Vector2(5f, 11f)); p.LineTo(new Vector2(5f, 8f)); p.Arc(new Vector2(10f, 7.5f), 5f, 180f, 360f); p.LineTo(new Vector2(15f, 11f)); p.Stroke();
            };
        }

        /// <summary>A dial for the rank: two rings and sixty marks.</summary>
        VisualElement Seal(VisualElement parent, Color c)
        {
            VisualElement e = E("seal", parent);
            e.generateVisualContent += g =>
            {
                var p = g.painter2D; Vector2 o = new Vector2(124f, 124f);
                p.strokeColor = c; p.lineWidth = 2.6f; p.BeginPath(); p.Arc(o, 104f, 0f, 360f); p.Stroke();
                p.strokeColor = new Color(c.r, c.g, c.b, 0.40f); p.lineWidth = 1.2f; p.BeginPath(); p.Arc(o, 95f, 0f, 360f); p.Stroke();
                for (int i = 0; i < 60; i++)
                {
                    float a = i * Mathf.PI / 30f; bool big = i % 5 == 0; Vector2 d = new Vector2(Mathf.Sin(a), -Mathf.Cos(a));
                    p.strokeColor = new Color(c.r, c.g, c.b, big ? 0.95f : 0.45f); p.lineWidth = big ? 2.2f : 1.2f;
                    p.BeginPath(); p.MoveTo(o + d * 110f); p.LineTo(o + d * (big ? 121f : 116f)); p.Stroke();
                }
            };
            return e;
        }
        /// <summary>A button with its key drawn on a cap at the right end.</summary>
        Btn KeyBtn(List<Btn> list, VisualElement parent, string text, string key, Action act)
        {
            Btn b = AddBtn(list, parent, text, "btn btn-mid btn-key", act); Lit(b.el);
            Prompt.Keep(L(key, "num keycap-text", E("keycap", b.el)), key); b.el.style.marginBottom = 0;
            return b;
        }
        /// <summary>For the test tour: 1 how to play, 2 settings, 0 closes both.</summary>
        void TestPage(int which)
        {
            if (helpOn) CloseHelp(); if (setOn) CloseSettings();
            if (which == 1) OpenHelp(); else if (which == 2) OpenSettings(G.Save != null ? G.Save.Settings : new Settings(), null);
        }

        /// <summary>For the test that works the pages with a mouse: see Hands.Where.</summary>
        Vector3 TestWhere(string what, float along)
        {
            for (int i = 0; activeList != null && !covering && i < activeList.Count; i++)
            {
                Btn b = activeList[i]; VisualElement e = what == "#" + i ? b.el : null;
                if (e == null) b.el.Query<Label>().ForEach(l => { if (e == null && l.text == what) e = l; });
                if (e == null) continue;
                Rect r = along >= 0f && b.area != null ? b.area.worldBound : e.worldBound;
                return new Vector3((along >= 0f ? r.x + r.width * along : r.center.x) / PanelW * Screen.width, (1f - r.center.y / PanelH) * Screen.height, b.enabled ? 1f : 0f);
            }
            return new Vector3(0f, 0f, -1f);
        }

        // ───────────────────────── how to play ─────────────────────────
        VisualElement helpRoot; bool helpOn; readonly List<Btn> helpBtns = new List<Btn>(); Action helpPrevEscape, helpPrevConfirm;
        // what it does | keys and mouse ([x] = a key cap) | gamepad
        static readonly string[] HelpBridge =
        {
            "見回す・照準を動かす|マウス|右スティック", "主砲を撃つ・「撃て」の命令|左クリック|RT", "照準　自動 ⇄ 手動|[T]|LB", "自動戦闘　砲撃も操艦も任せる|[G]|RB", "全主砲 一斉射撃|[Space]|A", "弾種の切替　エネルギー弾 ⇄ 三式弾|[Q]|左スティック押込",
            "艦隊の集中攻撃を指示　／　順に切替|右クリック ／ [R]|LT ／ B", "望遠照準|右クリック 長押し|LT 長押し", "艦隊への命令|[E] 長押し|SELECT 長押し", "艦載機隊の発艦　戦闘・迎撃・雷撃|[1] [2] [3]|十字キー ← ↑ →", "速力・舵|[W] [S] ・ [A] [D]|左スティック", "零式で自ら出撃|[F]|Y",
        };
        static readonly string[] HelpFighter =
        {
            "機首を向ける|マウス|右スティック", "機銃|左クリック|RT", "誘導弾・対艦魚雷|右クリック|LT / RB", "ブースト|[Shift]|LB", "急旋回（減速）|[S]|左スティック 下", "ロール|[A] [D]|左スティック 左右", "回避機動|[Space]|A", "旗艦に着艦（近くで）|[F]|Y",
        };
        static readonly string[] HelpBoth = { "視点の切替　艦橋・操縦席 ⇄ 外|[V]|右スティック押込", "外の視点の距離・望遠の倍率|ホイール|十字 ↓・LT＋↑↓", "一時停止|[Esc]|START" };

        void HelpList(VisualElement parent, string title, string[] rows)
        {
            VisualElement hd = E("help-head", parent);
            L(title, "help-title", hd); Body(L("キーボード・マウス", "help-col help-key", hd)); Body(L("ゲームパッド", "help-col help-pad", hd));
            for (int i = 0; i < rows.Length; i++)
            {
                string[] p = rows[i].Split('|');
                VisualElement r = E("help-row", parent);
                Body(L(p[0], "help-name", r));
                VisualElement k = E("help-key", r);
                string[] part = p[1].Split(' ');
                for (int j = 0; j < part.Length; j++)
                {
                    if (part[j].Length > 2 && part[j][0] == '[') L(part[j].Substring(1, part[j].Length - 2), "num keycap-text", E("keycap", k));
                    else Body(L(part[j], "help-word", k));
                }
                Body(L(p[2], "help-pad", r));
            }
        }
        void OpenHelp()
        {
            if (helpOn || setOn) return;
            helpPrevEscape = onEscape; helpPrevConfirm = onConfirm;
            if (helpRoot == null) { helpRoot = E("fill", root); helpRoot.style.display = DisplayStyle.None; flashEl.BringToFront(); fadeEl.BringToFront(); }
            helpBtns.Clear();
            Modal(helpRoot, new Color(0.006f, 0.014f, 0.032f, 0.90f));
            VisualElement sheet = E("sheet", helpRoot); sheet.style.width = 1640;
            L("HOW TO PLAY", "sheet-sub", sheet);
            L("操作方法", "sheet-title", sheet);
            VisualElement cols = E("row", sheet); cols.style.alignItems = Align.FlexStart; cols.style.marginTop = 18;
            VisualElement a = E(null, cols), b = E(null, cols);
            a.style.width = b.style.width = 740; a.style.marginRight = 56;
            HelpList(a, "艦橋で指揮する", HelpBridge);
            HelpList(b, "零式で飛ぶ", HelpFighter);
            VisualElement gap = E(null, b); gap.style.height = 26;
            HelpList(b, "どちらでも", HelpBoth);
            VisualElement foot = E("row", sheet); foot.style.justifyContent = Justify.SpaceBetween; foot.style.alignItems = Align.Center; foot.style.marginTop = 20;
            SightLegend(foot);
            KeyBtn(helpBtns, foot, "閉じる", "Esc", CloseHelp);
            Zoom(sheet, Mathf.Min(1f, PanelW / 1680f));
            Enter(sheet, 0f, 0f, 24f, 0.35f);
            helpOn = G.SettingsOpen = true; onEscape = CloseHelp; onConfirm = CloseHelp;
            Show(helpRoot, true, 0.18f); Under(false);
        }
        void CloseHelp()
        {
            if (!helpOn) return;
            helpOn = G.SettingsOpen = false; onEscape = helpPrevEscape; onConfirm = helpPrevConfirm;
            Show(helpRoot, false, 0.15f); Under(true);
        }
        /// <summary>The page from which settings or how-to-play were opened makes way for them and comes back afterwards.</summary>
        VisualElement under;
        void Under(bool back)
        {
            if (back) { if (under != null) Show(under, true, 0.2f); under = null; return; }
            under = titleRoot.style.display == DisplayStyle.Flex ? titleRoot : pauseRoot.style.display == DisplayStyle.Flex ? pauseRoot : null;
            if (under != null) Show(under, false, 0.15f);
        }

        // ───────────────────────── title ─────────────────────────
        public void ShowTitle(TitleView view, Action<int> onStart, Action<Settings> onSettings)
        {
            HideBriefing(); HideResult(); HideUpgradeChoice(); HidePause();
            bannerT = 99f; bannerRoot.style.display = DisplayStyle.None;
            titleBtns.Clear();
            titleRoot.Clear();
            Shades(titleRoot, 36f);
            VisualElement logo = E("logo", titleRoot);
            Texture2D lt = Resources.Load<Texture2D>("UI/Logo");
            if (lt != null) logo.style.backgroundImage = new StyleBackground(lt); else L("星屑ファイターズ", "logo-jp", logo);
            Enter(logo, 0.10f, -46f, 0f, 0.9f);
            VisualElement wrap = E("title-wrap", titleRoot);
            int n = view != null && view.missionNames != null ? view.missionNames.Length : 0;
            int unlocked = view != null ? Mathf.Max(1, view.unlocked) : 1;
            for (int i = 0; i < n; i++)
            {
                int idx = i;
                bool open = i < unlocked;
                Btn b = AddBtn(titleBtns, wrap, null, "mrow", () => { if (onStart != null) onStart(idx); });
                b.enabled = open;
                if (!open) b.el.AddToClassList("locked");
                Lit(b.el);
                L((i + 1).ToString("00"), "num ms-no", b.el);
                VisualElement tx = E("ms-text", b.el);
                L(view.missionNames[i], "ms-name", tx);
                string place = view.places != null && i < view.places.Length ? view.places[i] : "";
                Body(L(open ? place : place + "　—　前の作戦に勝てば出撃できる", "ms-place", tx));
                int best = view.best != null && i < view.best.Length ? view.best[i] : 0;
                if (!open) Padlock(b.el);
                else if (best > 0) { VisualElement bb = E("ms-best", b.el); L("BEST", "cap", bb); L(best.ToString("N0"), "num ms-score", bb); }
                else L(i == unlocked - 1 ? "NEXT" : "—", "num ms-next", b.el);
                Enter(b.el, 0.45f + i * 0.07f, -50f, 0f, 0.5f);
            }
            VisualElement row = E("tfoot", wrap);
            Lit(AddBtn(titleBtns, row, "設定", "tbtn", () => OpenSettings(view != null ? view.settings : null, onSettings)).el);
            Lit(AddBtn(titleBtns, row, "操作方法", "tbtn", OpenHelp).el);
            Lit(AddBtn(titleBtns, row, "終了", "tbtn", () => Application.Quit()).el);
            Enter(row, 0.90f, -50f, 0f, 0.5f);
            Enter(Body(L("v" + Application.version + "　　惑星地図 Solar System Scope (CC BY 4.0)　　天の川 NASA/GSFC SVS・ESA Gaia　　人体 MakeHuman　　質感 ambientCG", "credit", titleRoot)), 1.2f, 0f, 0f, 0.8f);

            titleOn = true; onEscape = null; onConfirm = null;
            Show(titleRoot, true, 0.5f);
        }

        public void HideTitle()
        {
            if (!titleOn) return;
            titleOn = false;
            if (setOn) CloseSettings();
            CloseHelp();
            Show(titleRoot, false, 0.3f);
        }

        // ───────────────────────── briefing ─────────────────────────
        public void ShowBriefing(BriefingView view, Action onLaunch, Action onBack)
        {
            HideTitle(); HideResult(); HideUpgradeChoice(); HidePause();
            briefBtns.Clear();
            briefRoot.Clear();
            Shades(briefRoot, 26f);
            VisualElement sheet = E("brief", briefRoot);
            VisualElement hd = E("row", sheet);
            L((view.index + 1).ToString("00"), "num brief-no", hd);
            VisualElement ht = E(null, hd);
            L(view.place ?? "", "sheet-sub", ht).style.marginBottom = 0;
            L(view.name ?? "", "sheet-title", ht);
            E("rule", sheet);
            if (view.lines != null) for (int i = 0; i < view.lines.Length; i++) Enter(Body(L(view.lines[i], "para", sheet)), 0.15f + i * 0.08f, -24f, 0f, 0.4f);
            VisualElement cols = E("row", sheet); cols.style.alignItems = Align.FlexStart; cols.style.marginTop = 34;
            VisualElement cb = E("fleet-list fleet-blue", cols);
            L("蒼星艦隊", "fleet-head blue", cb); Body(L(view.blueFleet ?? "", "fleet-lines", cb));
            VisualElement cr = E("fleet-list fleet-red", cols);
            L("赫灼艦隊", "fleet-head red", cr); Body(L(view.redFleet ?? "", "fleet-lines", cr));
            Enter(cols, 0.55f, -24f, 0f, 0.4f);
            VisualElement foot = E("row", sheet); foot.style.marginTop = 40;
            Btn go = AddBtn(briefBtns, foot, "出撃", "btn btn-go", () => { if (onLaunch != null) onLaunch(); });
            Lit(go.el); Prompt.Keep(L("Enter", "num keycap-text", E("keycap", go.el)), "Enter");
            Btn back = KeyBtn(briefBtns, foot, "タイトルへ戻る", "Esc", () => { if (onBack != null) onBack(); }); back.el.style.marginLeft = 30; back.el.style.width = 330;
            Enter(foot, 0.75f, -24f, 0f, 0.4f);
            Enter(hd, 0f, -30f, 0f, 0.45f);
            briefOn = true; onEscape = onBack; onConfirm = onLaunch;
            Show(briefRoot, true, 0.3f);
        }
        void HideBriefing()
        {
            if (!briefOn) return;
            briefOn = false; onConfirm = null; onEscape = null;
            Show(briefRoot, false, 0.25f);
        }

        // ───────────────────────── upgrade choice ─────────────────────────
        public void ShowUpgradeChoice(string title, List<UpgradeCard> cards, Action<int> onPick)
        {
            HideResult(); HideBriefing();
            upBtns.Clear();
            Modal(upgradeRoot, Dim);
            VisualElement sheet = E("sheet", upgradeRoot); sheet.style.width = 1180; sheet.style.alignItems = Align.Center;
            L("REWARD", "sheet-sub", sheet);
            L(title ?? "", "sheet-title", sheet).style.fontSize = 40;
            VisualElement row = E("cards", sheet);
            int n = cards != null ? cards.Count : 0;
            for (int i = 0; i < n; i++)
            {
                int idx = i; UpgradeCard c = cards[i];
                Btn b = AddBtn(upBtns, row, null, "card", () => { if (onPick != null) onPick(idx); });
                if (!c.fleet) b.el.style.borderTopColor = Amber;
                L(c.fleet ? "艦隊強化" : "艦載機強化", "card-tag", b.el);
                L(c.glyph ?? "", "card-glyph", b.el);
                L(c.name ?? "", "card-name", b.el);
                Body(L(c.desc ?? "", "card-desc", b.el));
                Enter(b.el, 0.1f + i * 0.09f, 0f, 50f, 0.45f);
            }
            Body(Prompt.Keep(L("", "small", sheet), "← →  で選択　　Enter / クリックで決定")).style.marginTop = 22;
            upOn = true; onEscape = null; onConfirm = null;
            Show(upgradeRoot, true, 0.3f);
        }
        public void HideUpgradeChoice()
        {
            if (!upOn) return;
            upOn = false;
            Show(upgradeRoot, false, 0.25f);
        }

        // ───────────────────────── pause ─────────────────────────
        public void ShowPause(PauseView view, Action onResume, Action onAbandon, Action<Settings> onSettings)
        {
            pauseBtns.Clear();
            Modal(pauseRoot, Dim);
            VisualElement sheet = E("sheet", pauseRoot); sheet.style.width = 560; sheet.style.alignItems = Align.Center;
            L("PAUSED", "sheet-sub", sheet);
            L("一時停止", "sheet-title", sheet);
            if (view != null) Body(L((view.missionName ?? "") + "　　" + Clock(view.time) + "　　SCORE " + view.score.ToString("N0"), "small", sheet)).style.marginTop = 6;
            E("rule", sheet).style.alignSelf = Align.Stretch;
            Lit(AddBtn(pauseBtns, sheet, "作戦を続行", "prow", () => { if (onResume != null) onResume(); }).el);
            Lit(AddBtn(pauseBtns, sheet, "設定", "prow", () => OpenSettings(view != null ? view.settings : null, onSettings)).el);
            Lit(AddBtn(pauseBtns, sheet, "操作方法", "prow", OpenHelp).el);
            Btn ab = AddBtn(pauseBtns, sheet, "作戦を中止", "prow", () => { if (onAbandon != null) onAbandon(); }); Lit(ab.el); ab.label.style.color = Red;
            pauseOn = true; onEscape = onResume; onConfirm = null;
            Show(pauseRoot, true, 0.18f);
        }
        public void HidePause()
        {
            if (!pauseOn) return;
            if (helpOn) CloseHelp();
            pauseOn = false; onEscape = null;
            if (setOn) CloseSettings();
            Show(pauseRoot, false, 0.15f);
        }

        // ───────────────────────── result ─────────────────────────
        void Stat(VisualElement parent, string k, string v, float delay, bool hi = false)
        {
            VisualElement r = E("stat", parent);
            Body(L(k, "stat-k", r));
            Label lv = L(v, "num stat-v", r);
            if (hi) lv.style.color = Amber;
            Enter(r, delay, 30f, 0f, 0.35f);
        }

        public void ShowResult(ResultView view, Action onClose)
        {
            HideBriefing(); HideUpgradeChoice(); HidePause();
            bannerT = 99f; bannerRoot.style.display = DisplayStyle.None;
            resultBtns.Clear();
            Modal(resultRoot, Dim);
            VisualElement sheet = E("sheet", resultRoot);
            Color main = view.victory ? Cyan : Red;
            sheet.style.borderTopColor = main;
            Label sub = L(view.victory ? (view.campaignComplete ? "CAMPAIGN COMPLETE" : "MISSION COMPLETE") : "MISSION FAILED", "sheet-sub", sheet); sub.style.color = main;
            L(view.victory ? (view.campaignComplete ? "全作戦完了 — 蒼星艦隊の勝利" : "作戦成功") : "作戦失敗", "sheet-title", sheet);
            Body(L(view.missionName ?? "", "small", sheet));
            E("rule", sheet);
            VisualElement row = E("row", sheet); row.style.alignItems = Align.Center;
            VisualElement rk = E(null, row); rk.style.alignItems = Align.Center; rk.style.width = 300;
            L("RANK", "cap", rk);
            Color rc = view.victory ? new Color(1f, 0.815f, 0.47f) : new Color(0.66f, 0.73f, 0.82f);
            VisualElement seal = Seal(rk, rc);
            Label rank = L(view.rank ?? "C", "rank", seal); rank.style.color = rc;
            rank.style.opacity = 0f;
            Tw(0.5f, k => { rank.style.opacity = Mathf.Clamp01(k * 2f); Zoom(rank, Mathf.Lerp(2.4f, 1f, M.EaseOut(k))); }, () => Sfx(Snd.UiConfirm), 0.9f);
            VisualElement st = E(null, row); st.style.marginLeft = 40;
            VisualElement sr = E("stat stat-first", st);
            Body(L("スコア", "stat-k", sr));
            Label sv = L("0", "num stat-v", sr); sv.style.fontSize = 40;
            int score = view.score;
            Tw(1.0f, k => sv.text = Mathf.RoundToInt(score * M.EaseOut(k)).ToString("N0"), null, 0.2f);
            Stat(st, "自己ベスト", view.newBest ? "NEW RECORD  " + view.best.ToString("N0") : view.best.ToString("N0"), 0.30f, view.newBest);
            Stat(st, "作戦時間", Clock(view.time), 0.38f);
            Stat(st, "自機・旗艦の戦果", view.playerKills.ToString(), 0.46f);
            Stat(st, "敵艦載機 撃墜", view.enemyCraftDown.ToString(), 0.54f);
            Stat(st, "敵艦 撃沈", view.enemyCapitalsDown.ToString(), 0.62f);
            Stat(st, "味方艦載機 損失", view.craftLost.ToString(), 0.70f);
            Stat(st, "味方艦 損失", view.capitalsLost.ToString(), 0.78f);
            VisualElement foot = E("row", sheet); foot.style.justifyContent = Justify.FlexEnd; foot.style.marginTop = 24;
            KeyBtn(resultBtns, foot, view.hasNext ? "次の作戦へ" : "タイトルへ", "Enter", () => { if (onClose != null) onClose(); });
            Enter(sheet, 0f, 0f, 30f, 0.45f);
            resultOn = true; onEscape = null; onConfirm = onClose;
            Show(resultRoot, true, 0.4f);
        }
        void HideResult()
        {
            if (!resultOn) return;
            resultOn = false; onConfirm = null;
            Show(resultRoot, false, 0.1f);
        }

        // ───────────────────────── settings ─────────────────────────
        void OpenSettings(Settings s, Action<Settings> cb)
        {
            if (setOn) return;
            setData = s ?? new Settings(); setCb = cb;
            if (!AutoTest.Enabled && !Application.isEditor) setData.fullscreen = Screen.fullScreen;      // (may have been changed with the system's own keys)
            setPrevEscape = onEscape; setPrevConfirm = onConfirm;
            if (setRoot == null) { setRoot = E("fill", root); setRoot.style.display = DisplayStyle.None; flashEl.BringToFront(); fadeEl.BringToFront(); }
            BuildSettings();
            setOn = G.SettingsOpen = true; onEscape = CloseSettings; onConfirm = null;
            Show(setRoot, true, 0.18f); Under(false);
        }
        void CloseSettings()
        {
            if (!setOn) return;
            setOn = G.SettingsOpen = false; onEscape = setPrevEscape; onConfirm = setPrevConfirm;
            Show(setRoot, false, 0.15f); Under(true);
        }
        void Changed()
        {
            try
            {
                Boot.ApplySettings(setData, true);
                if (setCb != null) setCb(setData);
            }
            catch (Exception e) { Debug.LogException(e); }
        }
        /// <summary>One line: a few words to choose from, the one in force lit.</summary>
        void SetWords(VisualElement parent, string name, string[] words, Func<int> at, Action<int> put, Color[] tint = null)
        {
            Btn b = AddBtn(setBtns, parent, null, "set-row", null); Lit(b.el);
            Body(L(name, "set-k", b.el));
            b.area = E("set-words", b.el);
            var cell = new Label[words.Length];
            for (int i = 0; i < words.Length; i++) cell[i] = L(words[i], "set-word", b.area);
            Action show = () => { int k = at(); for (int i = 0; i < cell.Length; i++) { cell[i].EnableInClassList("on", i == k); if (tint != null) cell[i].style.color = new Color(tint[i].r, tint[i].g, tint[i].b, i == k ? 1f : 0.55f); } };
            Action<int> set = k => { if (k == at()) return; put(k); show(); Changed(); };
            b.pick = x => set(Mathf.Clamp((int)(x * cell.Length), 0, cell.Length - 1));
            b.side = d => set(Mathf.Clamp(at() + d, 0, cell.Length - 1));
            b.act = () => set((at() + 1) % cell.Length);
            show();
        }
        /// <summary>One line: a scale to pull along, its value beside it.</summary>
        void SetSlide(VisualElement parent, string name, float lo, float hi, float step, Func<float> get, Action<float> put, Func<float, string> text)
        {
            Btn b = AddBtn(setBtns, parent, null, "set-row", null); Lit(b.el);
            Body(L(name, "set-k", b.el));
            b.area = E("set-slide", b.el); b.slide = true;
            VisualElement area = b.area;
            int marks = Mathf.RoundToInt((hi - lo) / step);
            area.generateVisualContent += c =>
            {
                float w = area.contentRect.width, h = area.contentRect.height * 0.5f, k = Mathf.InverseLerp(lo, hi, get());
                var p = c.painter2D;
                p.lineWidth = 1f; p.strokeColor = new Color(0.59f, 0.80f, 0.94f, 0.34f);
                for (int i = 0; i <= marks; i++) { float x = Mathf.Round(w * i / marks); p.BeginPath(); p.MoveTo(new Vector2(x, h + 7f)); p.LineTo(new Vector2(x, h + (i % 5 == 0 ? 13f : 10f))); p.Stroke(); }
                p.lineWidth = 4f; p.strokeColor = new Color(0.47f, 0.78f, 1f, 0.18f); p.BeginPath(); p.MoveTo(new Vector2(0f, h)); p.LineTo(new Vector2(w, h)); p.Stroke();
                p.strokeColor = new Color(0.42f, 0.82f, 1f, 0.95f); p.BeginPath(); p.MoveTo(new Vector2(0f, h)); p.LineTo(new Vector2(w * k, h)); p.Stroke();
                p.fillColor = new Color(1f, 0.87f, 0.62f); p.BeginPath(); p.Arc(new Vector2(w * k, h), 7.5f, 0f, 360f); p.Fill();
            };
            Label v = L(text(get()), "num set-num", b.el);
            Action<float> set = x =>
            {
                x = Mathf.Clamp(Mathf.Round(x / step) * step, lo, hi);
                if (Mathf.Abs(x - get()) < step * 0.25f) return;
                put(x); v.text = text(x); area.MarkDirtyRepaint(); Changed();
            };
            b.pick = x => set(Mathf.Lerp(lo, hi, x));
            b.side = d => set(get() + d * step);
        }
        static string Pct(float v) { return Mathf.RoundToInt(v * 100f) + " %"; }
        static readonly string[] OffOn = { "OFF", "ON" };
        static void SetHead(VisualElement parent, string text, bool first)
        {
            VisualElement h = E("help-head", parent); L(text, "help-title", h);
            if (!first) h.style.marginTop = 34;
        }

        void BuildSettings()
        {
            setBtns.Clear(); held = null;
            Modal(setRoot, new Color(0.006f, 0.014f, 0.032f, 0.90f));
            VisualElement sheet = E("sheet", setRoot); sheet.style.width = 1440;
            L("SETTINGS", "sheet-sub", sheet);
            L("設定", "sheet-title", sheet);
            VisualElement cols = E("row", sheet); cols.style.alignItems = Align.FlexStart; cols.style.marginTop = 18;
            VisualElement a = E(null, cols), b = E(null, cols);
            a.style.width = b.style.width = 644; a.style.marginRight = 56;
            Settings s = setData;
            SetHead(a, "音", true);
            SetSlide(a, "全体の音量", 0f, 1f, 0.1f, () => s.master, v => s.master = v, Pct);
            SetSlide(a, "音楽", 0f, 1f, 0.1f, () => s.music, v => s.music = v, Pct);
            SetSlide(a, "効果音", 0f, 1f, 0.1f, () => s.sfx, v => s.sfx = v, Pct);
            SetHead(a, "はじめの視点", false);
            SetWords(a, "戦艦", new[] { "艦橋から", "艦の外から" }, () => s.bridgeView ? 0 : 1, k => s.bridgeView = k == 0);
            SetWords(a, "艦載機", new[] { "操縦席から", "機体の後ろから" }, () => s.firstPerson ? 0 : 1, k => s.firstPerson = k == 0);
            SetHead(a, "照準", false);
            VisualElement sample = null;
            SetWords(a, "主砲の照準", new[] { "自動（砲術長）", "手動（自分）" }, () => s.manualAim ? 1 : 0, k => s.manualAim = k == 1);
            SetWords(a, "大きさ", SightSizes, () => Mathf.Clamp(s.sightSize, 0, 2), k => { s.sightSize = k; sample.MarkDirtyRepaint(); });
            SetWords(a, "色", SightNames, () => Mathf.Clamp(s.sightColor, 0, 4), k => { s.sightColor = k; sample.MarkDirtyRepaint(); }, SightTint);
            SetHead(b, "画面", true);
            SetWords(b, "画質", QualityNames, () => Mathf.Clamp(s.quality, 0, 2), k => s.quality = k);
            SetWords(b, "フレームの上限", new[] { "60", "120", "なし" }, () => s.frameCap == 0 ? 2 : s.frameCap == 120 ? 1 : 0, k => s.frameCap = k == 2 ? 0 : k == 1 ? 120 : 60);
            SetWords(b, "フルスクリーン", OffOn, () => s.fullscreen ? 1 : 0, k => s.fullscreen = k == 1);
            SetWords(b, "画面の揺れ", OffOn, () => s.screenShake ? 1 : 0, k => s.screenShake = k == 1);
            SetHead(b, "操作", false);
            SetSlide(b, "マウスの感度", 0.4f, 2f, 0.1f, () => s.sensitivity, v => s.sensitivity = v, v => v.ToString("0.0"));
            SetWords(b, "上下の反転", OffOn, () => s.invertY ? 1 : 0, k => s.invertY = k == 1);
            sample = SightSample(b, s);
            VisualElement foot = E("row", sheet); foot.style.justifyContent = Justify.SpaceBetween; foot.style.marginTop = 26;
            Body(L("↑ ↓  で選択　　← →  で変更", "small", foot));
            KeyBtn(setBtns, foot, "閉じる", "Esc", CloseSettings);
            Enter(sheet, 0f, 0f, 24f, 0.35f);
        }
    }
}
