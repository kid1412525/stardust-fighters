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
        Texture2D texSide;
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

        // ───────────────────────── title ─────────────────────────
        public void ShowTitle(TitleView view, Action<int> onStart, Action<Settings> onSettings)
        {
            HideBriefing(); HideResult(); HideUpgradeChoice(); HidePause();
            titleBtns.Clear();
            titleRoot.Clear();
            if (texSide == null) texSide = Tex(64, 4, (u, v) => new Color(0.01f, 0.025f, 0.055f, Mathf.SmoothStep(0.86f, 0f, u) * 0.86f));
            VisualElement shade = E("fill", titleRoot);
            shade.style.backgroundImage = new StyleBackground(texSide); shade.style.right = Length.Percent(38);
            VisualElement wrap = E("title-wrap", titleRoot);
            Enter(L("星屑ファイターズ", "logo-jp", wrap), 0.15f, -40f, 0f, 0.7f);
            Enter(L("STARDUST FIGHTERS", "logo-en", wrap), 0.3f, -40f, 0f, 0.7f);
            Enter(L("艦隊決戦 × 艦載機ドッグファイト", "logo-sub", wrap), 0.45f, -40f, 0f, 0.7f);
            int n = view != null && view.missionNames != null ? view.missionNames.Length : 0;
            int unlocked = view != null ? Mathf.Max(1, view.unlocked) : 1;
            for (int i = 0; i < n; i++)
            {
                int idx = i;
                bool open = i < unlocked;
                Btn b = AddBtn(titleBtns, wrap, null, "btn btn-wide", () => { if (onStart != null) onStart(idx); });
                b.enabled = open;
                if (!open) b.el.AddToClassList("off");
                L((i + 1).ToString("00"), "ms-no", b.el);
                Label nm = L(open ? view.missionNames[i] : "未解放", "ms-name", b.el); nm.style.flexGrow = 1;
                int best = view.best != null && i < view.best.Length ? view.best[i] : 0;
                if (open) L(best > 0 ? "BEST  " + best.ToString("N0") : "未出撃", "ms-best", b.el);
                Enter(b.el, 0.55f + i * 0.06f, -50f, 0f, 0.5f);
            }
            VisualElement row = E("row", wrap); row.style.marginTop = 14;
            Btn bs = AddBtn(titleBtns, row, "設定", "btn btn-mid", () => OpenSettings(view != null ? view.settings : null, onSettings)); bs.el.style.width = 310; bs.el.style.marginRight = 20;
            Btn bq = AddBtn(titleBtns, row, "終了", "btn btn-mid", () => Application.Quit()); bq.el.style.width = 310;
            Enter(row, 0.95f, -50f, 0f, 0.5f);

            VisualElement keys = E("keys panel cut", titleRoot);
            L("操作", "cap", keys);
            string[] lines =
            {
                "マウス　　照準 ／ 視点",
                "左クリック　主砲・機銃　　右クリック　目標指示・誘導弾",
                "W / S　速力　　A / D　旋回・ロール　　Shift　ブースト",
                "Space　主砲斉射（艦） ／ 回避機動（機）",
                "1 / 2 / 3　戦闘機隊・迎撃機隊・雷撃機隊を発艦",
                "F　自機で発艦 ／ 旗艦に着艦　　R　目標切替",
                "ホイール　ズーム　　Esc　一時停止",
            };
            for (int i = 0; i < lines.Length; i++) Body(L(lines[i], "key-line", keys));
            Enter(keys, 1.0f, 40f, 0f, 0.6f);

            titleOn = true; onEscape = null; onConfirm = null;
            Show(titleRoot, true, 0.5f);
        }

        public void HideTitle()
        {
            if (!titleOn) return;
            titleOn = false;
            if (setOn) CloseSettings();
            Show(titleRoot, false, 0.3f);
        }

        // ───────────────────────── briefing ─────────────────────────
        public void ShowBriefing(BriefingView view, Action onLaunch)
        {
            HideTitle(); HideResult(); HideUpgradeChoice(); HidePause();
            briefBtns.Clear();
            Modal(briefRoot, new Color(0.008f, 0.02f, 0.045f, 0.45f));
            VisualElement sheet = E("sheet", briefRoot);
            L("MISSION " + (view.index + 1).ToString("00") + "　—　" + (view.place ?? ""), "sheet-sub", sheet);
            L(view.name ?? "", "sheet-title", sheet);
            E("rule", sheet);
            if (view.lines != null) for (int i = 0; i < view.lines.Length; i++) Body(L(view.lines[i], "para", sheet));
            E("rule", sheet);
            VisualElement cols = E("row", sheet); cols.style.alignItems = Align.FlexStart;
            VisualElement cb = E(null, cols); cb.style.width = Length.Percent(50);
            L("蒼星艦隊（自軍）", "cap blue", cb); Body(L(view.blueFleet ?? "", "para", cb)).style.fontSize = 20;
            VisualElement cr = E(null, cols); cr.style.width = Length.Percent(50);
            L("赫灼艦隊（敵軍）", "cap red", cr); Body(L(view.redFleet ?? "", "para", cr)).style.fontSize = 20;
            VisualElement foot = E("row", sheet); foot.style.justifyContent = Justify.FlexEnd; foot.style.marginTop = 22;
            Btn go = AddBtn(briefBtns, foot, "出撃　［Enter］", "btn btn-mid", () => { if (onLaunch != null) onLaunch(); });
            go.el.style.marginBottom = 0; go.el.style.borderLeftColor = Amber;
            Enter(sheet, 0f, 0f, 30f, 0.45f);
            briefOn = true; onEscape = null; onConfirm = onLaunch;
            Show(briefRoot, true, 0.3f);
        }
        void HideBriefing()
        {
            if (!briefOn) return;
            briefOn = false; onConfirm = null;
            Show(briefRoot, false, 0.25f);
        }

        // ───────────────────────── upgrade choice ─────────────────────────
        public void ShowUpgradeChoice(string title, List<UpgradeCard> cards, Action<int> onPick)
        {
            HideResult(); HideBriefing();
            upBtns.Clear();
            Modal(upgradeRoot, Dim);
            L("REWARD", "sheet-sub", upgradeRoot);
            L(title ?? "", "sheet-title", upgradeRoot).style.fontSize = 40;
            VisualElement row = E("cards", upgradeRoot);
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
            Body(L("← →  で選択　　Enter / クリックで決定", "small", upgradeRoot)).style.marginTop = 26;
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
            AddBtn(pauseBtns, sheet, "作戦を続行", "btn btn-mid", () => { if (onResume != null) onResume(); });
            AddBtn(pauseBtns, sheet, "設定", "btn btn-mid", () => OpenSettings(view != null ? view.settings : null, onSettings));
            AddBtn(pauseBtns, sheet, "作戦を中止", "btn btn-mid", () => { if (onAbandon != null) onAbandon(); }).el.style.borderLeftColor = Red;
            pauseOn = true; onEscape = onResume; onConfirm = null;
            Show(pauseRoot, true, 0.18f);
        }
        public void HidePause()
        {
            if (!pauseOn) return;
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
            Label rank = L(view.rank ?? "C", "rank", rk); rank.style.marginTop = -34; rank.style.marginBottom = -20;
            if (!view.victory) rank.style.color = new Color(0.72f, 0.78f, 0.86f);
            rank.style.opacity = 0f;
            Tw(0.5f, k => { rank.style.opacity = Mathf.Clamp01(k * 2f); Zoom(rank, Mathf.Lerp(2.4f, 1f, M.EaseOut(k))); }, () => Sfx(Snd.UiConfirm), 0.9f);
            VisualElement st = E(null, row); st.style.marginLeft = 40;
            VisualElement sr = E("stat", st);
            Body(L("スコア", "stat-k", sr));
            Label sv = L("0", "num stat-v", sr); sv.style.fontSize = 40;
            int score = view.score;
            Tw(1.0f, k => sv.text = Mathf.RoundToInt(score * M.EaseOut(k)).ToString("N0"), null, 0.2f);
            Stat(st, "自己ベスト", view.newBest ? "NEW RECORD  " + view.best.ToString("N0") : view.best.ToString("N0"), 0.30f, view.newBest);
            Stat(st, "作戦時間", Clock(view.time), 0.38f);
            Stat(st, "自機による撃墜", view.playerKills.ToString(), 0.46f);
            Stat(st, "敵艦載機 撃墜", view.enemyCraftDown.ToString(), 0.54f);
            Stat(st, "敵艦 撃沈", view.enemyCapitalsDown.ToString(), 0.62f);
            Stat(st, "味方艦載機 損失", view.craftLost.ToString(), 0.70f);
            Stat(st, "味方艦 損失", view.capitalsLost.ToString(), 0.78f);
            VisualElement foot = E("row", sheet); foot.style.justifyContent = Justify.FlexEnd; foot.style.marginTop = 24;
            Btn b = AddBtn(resultBtns, foot, view.hasNext ? "次の作戦へ　［Enter］" : "タイトルへ　［Enter］", "btn btn-mid", () => { if (onClose != null) onClose(); });
            b.el.style.marginBottom = 0; b.el.style.borderLeftColor = Amber;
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
            setPrevEscape = onEscape; setPrevConfirm = onConfirm;
            if (setRoot == null) { setRoot = E("fill", root); setRoot.style.display = DisplayStyle.None; flashEl.BringToFront(); fadeEl.BringToFront(); }
            BuildSettings();
            setOn = true; onEscape = CloseSettings; onConfirm = null;
            Show(setRoot, true, 0.18f);
        }
        void CloseSettings()
        {
            if (!setOn) return;
            setOn = false; onEscape = setPrevEscape; onConfirm = setPrevConfirm;
            Show(setRoot, false, 0.15f);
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
        void SetRow(VisualElement parent, string name, Func<string> get, Action<int> step)
        {
            VisualElement r = E("set-row", parent);
            Body(L(name, "set-k", r));
            Label val = null;
            AddBtn(setBtns, r, "<", "btn btn-small", () => { step(-1); val.text = get(); Changed(); });
            val = L(get(), "set-v", r);
            AddBtn(setBtns, r, ">", "btn btn-small", () => { step(1); val.text = get(); Changed(); });
        }
        static float Step01(float v, int d, float step, float lo, float hi) { return Mathf.Clamp(Mathf.Round((v + d * step) / step) * step, lo, hi); }
        static string Pct(float v) { return Mathf.RoundToInt(v * 100f) + "%"; }

        void BuildSettings()
        {
            setBtns.Clear();
            Modal(setRoot, new Color(0.008f, 0.02f, 0.045f, 0.86f));
            VisualElement sheet = E("sheet", setRoot); sheet.style.width = 760; sheet.style.alignItems = Align.Center;
            L("SETTINGS", "sheet-sub", sheet);
            L("設定", "sheet-title", sheet);
            E("rule", sheet).style.alignSelf = Align.Stretch;
            Settings s = setData;
            SetRow(sheet, "全体音量", () => Pct(s.master), d => s.master = Step01(s.master, d, 0.1f, 0f, 1f));
            SetRow(sheet, "音楽", () => Pct(s.music), d => s.music = Step01(s.music, d, 0.1f, 0f, 1f));
            SetRow(sheet, "効果音", () => Pct(s.sfx), d => s.sfx = Step01(s.sfx, d, 0.1f, 0f, 1f));
            SetRow(sheet, "画質", () => QualityNames[Mathf.Clamp(s.quality, 0, 2)], d => s.quality = Mathf.Clamp(s.quality + d, 0, 2));
            SetRow(sheet, "マウス感度", () => s.sensitivity.ToString("0.0"), d => s.sensitivity = Step01(s.sensitivity, d, 0.1f, 0.4f, 2f));
            SetRow(sheet, "上下反転", () => s.invertY ? "ON" : "OFF", d => s.invertY = !s.invertY);
            SetRow(sheet, "画面の揺れ", () => s.screenShake ? "ON" : "OFF", d => s.screenShake = !s.screenShake);
            SetRow(sheet, "フルスクリーン", () => s.fullscreen ? "ON" : "OFF", d => s.fullscreen = !s.fullscreen);
            E("rule", sheet).style.alignSelf = Align.Stretch;
            AddBtn(setBtns, sheet, "閉じる　［Esc］", "btn btn-mid", CloseSettings).el.style.marginBottom = 0;
        }
    }
}
