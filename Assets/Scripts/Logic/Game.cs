// Top-level state machine: Title → Briefing → Playing ↔ Paused → Result → Choosing (upgrade) → next Briefing / Title.
// Boot: G.Audio/Shots/Craft first, then G.Game = new Game(); G.Game.Init(); AutoTest.Init(); every frame G.Game.Tick(dt, unscaledDt).
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Star
{
    public sealed class Game : IGame
    {
        public static Game I;
        public Battle B;
        public Save Sv;
        public Inputs In;
        public PlayerCtl Pc;

        GameState state = GameState.Title;
        public GameState State => state;
        public bool AutoPilot { get; set; }
        bool god;
        public bool GodMode { get => god; set { god = value; if (B != null) B.GodMode = value; } }

        public int Mission => mission;
        public ResultView LastResult => lastResult;

        readonly HudState hud = new HudState();
        int mission;
        float autoT;
        int frame, pauseFrame = -10, playFrame = -10;
        bool transitioning;
        MusicState music = MusicState.None;
        bool cockpitOn;
        float intensityT;
        ResultView lastResult;
        List<UpgradeCard> cards;
        readonly Rng rng = new Rng(Environment.TickCount);

        // hints / script
        enum Tut { Off, Aim, Salvo, Squads, Mark, Launch, Fly, Dock, Done }
        Tut tut = Tut.Off;
        float tutT, hintT;
        string hintText;
        bool startHintShown, bomberHintShown, dockHintOn, contactSaid, critSaid;
        int scriptIndex;

        // cached delegates (no per-call allocations)
        readonly Action<int> onStartCb, onPickCb;
        readonly Action<Settings> onSettingsCb;
        readonly Action onLaunchCb, onResumeCb, onAbandonCb, onResultCloseCb, buildCb, toTitleCb, toNextCb, nopCb;

        public const string HintAim = "マウスで照準　左クリック長押しで主砲射撃　（W/S 速力　A/D 旋回）";
        public const string HintSalvo = "Space で一斉射撃 — 射界に入った全主砲を同時に撃ち込む";
        public const string HintSquads = "1 戦闘機隊　2 迎撃機隊　3 雷撃機隊　を発艦させる";
        public const string HintMark = "右クリックで目標指示 — 艦隊が集中攻撃する　（R で敵艦を順に指示）";
        public const string HintLaunch = "F で零式に搭乗して出撃";
        public const string HintFly = "マウスで機首を向ける　左クリック 機銃　右クリック ミサイル／魚雷　Shift 加速　Space 回避";
        public const string HintDock = "旗艦〈大和〉に近づいて F で着艦";
        public const string HintDockShort = "F で着艦";
        public const string HintBombers = "敵雷撃機が接近中 — 2 で迎撃機隊を発艦";

        public Game()
        {
            onStartCb = OnStart;
            onPickCb = OnPick;
            onSettingsCb = OnSettings;
            onLaunchCb = OnLaunch;
            onResumeCb = Resume;
            onAbandonCb = Abandon;
            onResultCloseCb = OnResultClose;
            buildCb = BuildFromBriefing;
            toTitleCb = TeardownToTitle;
            toNextCb = TeardownToNextBriefing;
            nopCb = Nop;
        }

        static void Nop() { }

        // ═════════════════════════════ IGame ═════════════════════════════
        public void Init()
        {
            I = this;
            Sv = new Save(); G.Save = Sv;
            In = new Inputs(); G.Input = In;
            B = new Battle(); G.Battle = B;
            B.GodMode = god;
            Pc = new PlayerCtl(B);
            G.Time = 0f;
            ApplySettings();
            GoTitle();
        }

        public void Tick(float dt, float unscaledDt)
        {
            if (!(dt >= 0f)) dt = 0f;
            if (dt > 0.1f) dt = 0.1f;
            if (!(unscaledDt >= 0f)) unscaledDt = 0f;
            if (unscaledDt > 0.25f) unscaledDt = 0.25f;
            frame++;
            Inputs.Dt = unscaledDt;
            G.Input?.Tick();
            InputState s = G.Input != null ? G.Input.State : default;

            switch (state)
            {
                case GameState.Playing:
                    TickPlaying(dt, unscaledDt, s);
                    break;
                case GameState.Paused:
                    if (s.pause && frame != pauseFrame) Resume();
                    else if (AutoPilot) { autoT += unscaledDt; if (autoT > 1.5f) Resume(); }
                    break;
                case GameState.Briefing:
                    if (AutoPilot && !transitioning) { autoT += unscaledDt; if (autoT > 2.5f) OnLaunch(); }
                    break;
                case GameState.Result:
                    TickWorld(dt);
                    if (AutoPilot && !transitioning) { autoT += unscaledDt; if (autoT > 4f) OnResultClose(); }
                    break;
                case GameState.Choosing:
                    TickWorld(dt);
                    if (AutoPilot && !transitioning && cards != null && cards.Count > 0) { autoT += unscaledDt; if (autoT > 2f) OnPick(rng.Range(0, cards.Count)); }
                    break;
            }
            if (state != GameState.Playing && cockpitOn)
            {
                cockpitOn = false;
                G.Audio?.SetCockpit(false, G.W.mode, 0f, false);
            }
        }

        public void DebugStart(int m)
        {
            G.Ui?.HideTitle();
            G.Ui?.HideUpgradeChoice();
            G.Ui?.HidePause();
            transitioning = false;
            BuildBattle(Mathf.Clamp(m, 0, Tables.Missions - 1));
        }

        // ═════════════════════════════ playing ═════════════════════════════
        void TickPlaying(float dt, float udt, InputState s)
        {
            if (s.pause && frame != playFrame && !B.Over) { Pause(); return; }
            G.Time += dt;
            if (frame == playFrame)
            {
                // the click / key that closed a modal screen must not also act on the first frame back
                s.fire = false; s.altFire = false; s.dodge = false; s.switchMode = false; s.targetNext = false; s.launchSquad = 0;
            }
            Radio.Tick();
            Pc.Tick(dt, s, !B.Over);
            B.Tick(dt);
            G.Craft?.Tick(dt);
            G.Shots?.Tick(dt);
            TickScript(udt);
            TickMusic(udt);

            Pc.FillHud(hud);
            G.Ui?.UpdateHud(hud);
            Ship p = G.W.player;
            bool fighter = G.W.mode != PlayerMode.Command && p != null && !p.capital;
            float thr = fighter ? p.throttle01 : hud.throttle01;
            G.Audio?.SetCockpit(true, G.W.mode, thr, fighter && p.boosting);
            cockpitOn = true;

            if (B.ResultDue) ShowResult();
        }

        void TickWorld(float dt)
        {
            if (!B.Active) return;
            G.Time += dt;
            B.PlayerFire = false; B.CmdTurn = 0f; B.CmdThrottle = 0f;
            B.Tick(dt);
            G.Craft?.Tick(dt);
            G.Shots?.Tick(dt);
        }

        void TickMusic(float udt)
        {
            MusicState want;
            if (B.Over) want = B.Victory ? MusicState.Victory : MusicState.Defeat;
            else if (!B.Contact) want = MusicState.Approach;
            else if (B.FlagCritical) want = MusicState.Critical;
            else want = MusicState.Battle;
            SetMusic(want);
            intensityT -= udt;
            if (intensityT <= 0f)
            {
                intensityT = 0.25f;
                float v;
                if (!B.Contact) v = 0.2f;
                else
                {
                    int craft = B.LiveCraft[0] + B.LiveCraft[1];
                    v = 0.35f + G.W.shotCount / 900f + craft / 90f + (B.FlagCritical ? 0.2f : 0f) + (G.W.mode == PlayerMode.Fighter ? 0.1f : 0f);
                }
                G.Audio?.SetIntensity(Mathf.Clamp01(v));
            }
        }

        void SetMusic(MusicState m)
        {
            if (m == music) return;
            music = m;
            G.Audio?.Music(m);
        }

        // ───────────── radio script + hints ─────────────
        void TickScript(float udt)
        {
            MissionDef d = B.Def;
            if (d == null) return;
            // start-of-battle radio beats, one every ~3.5 s
            if (d.startRadio != null && scriptIndex * 3 + 2 < d.startRadio.Length && B.Time >= 1.5f + scriptIndex * 3.6f)
            {
                int k = scriptIndex * 3;
                Radio.Say(d.startRadio[k], d.startRadio[k + 1], d.startRadio[k + 2] == "R" ? Team.Red : Team.Blue, true);
                scriptIndex++;
            }
            if (B.Contact && !contactSaid && B.Time > 12f) { contactSaid = true; Radio.Chatter(Chat.FirstContact, null, true); }
            if (B.FlagCriticalEvent && !critSaid) { critSaid = true; }
            if (B.EnemyFlagAppearedEvent) B.EnemyFlagAppearedEvent = false;

            if (hintT > 0f) { hintT -= udt; if (hintT <= 0f && tut == Tut.Off) SetHint(null, 0f); }
            if (B.Over) { if (hintText != null) SetHint(null, 0f); return; }

            if (tut != Tut.Off && tut != Tut.Done) { TickTutorial(udt); return; }

            if (!startHintShown && B.MissionIndex > 0 && B.Time > 12f && !string.IsNullOrEmpty(d.hintAtStart))
            {
                startHintShown = true;
                SetHint(d.hintAtStart, 9f);
            }
            if (!bomberHintShown && G.W.mode == PlayerMode.Command && B.ThreatBombers[0] >= 3 && B.Time > 20f)
            {
                bomberHintShown = true;
                SetHint(HintBombers, 6f);
                Radio.Chatter(Chat.EnemyBombers, null, true);
            }
            else if (B.ThreatBombers[0] >= 3) Radio.Chatter(Chat.EnemyBombers);
            bool dock = Pc.CanDock && G.W.mode == PlayerMode.Fighter;
            if (dock && !dockHintOn && (hintT <= 0f || hintText == null)) { dockHintOn = true; SetHint(HintDockShort, 0f); }
            else if (!dock && dockHintOn) { dockHintOn = false; if (hintText == HintDockShort) SetHint(null, 0f); }
        }

        void TickTutorial(float udt)
        {
            tutT += udt;
            bool fly = G.W.mode != PlayerMode.Command;
            bool quick = Sv.Data.tutorialDone;
            switch (tut)
            {
                case Tut.Aim:
                    if (B.Time < 6f) return;
                    if (hintText != HintAim) SetHint(HintAim, 0f);
                    if ((B.PlayerMainShots >= 6 && tutT > 6f) || tutT > (quick ? 12f : 28f) || fly) Next(fly ? Tut.Fly : Tut.Salvo);
                    break;
                case Tut.Salvo:
                    if (hintText != HintSalvo) SetHint(HintSalvo, 0f);
                    if (B.SalvosFired > 0 || tutT > (quick ? 10f : 30f) || fly) Next(fly ? Tut.Fly : Tut.Squads);
                    break;
                case Tut.Squads:
                    if (hintText != HintSquads) SetHint(HintSquads, 0f);
                    if (B.SquadsLaunchedByPlayer > 0 || tutT > (quick ? 10f : 30f) || fly) Next(fly ? Tut.Fly : Tut.Mark);
                    break;
                case Tut.Mark:
                    if (hintText != HintMark) SetHint(HintMark, 0f);
                    if (Pc.FocusMarks > 0 || tutT > (quick ? 10f : 30f) || fly) Next(fly ? Tut.Fly : Tut.Launch);
                    break;
                case Tut.Launch:
                    if (hintText != HintLaunch) SetHint(HintLaunch, 0f);
                    if (fly) Next(Tut.Fly);
                    else if (tutT > (quick ? 12f : 45f)) Next(Tut.Done);
                    break;
                case Tut.Fly:
                    if (!fly) { Next(Pc.Docks > 0 ? Tut.Done : Tut.Launch); break; }
                    if (hintText != HintFly) SetHint(HintFly, 0f);
                    if (tutT > 14f || Pc.CanDock && tutT > 6f) Next(Tut.Dock);
                    break;
                case Tut.Dock:
                    if (!fly) { Next(Tut.Done); break; }
                    if (hintText != HintDock) SetHint(HintDock, 0f);
                    break;
            }
            if (tut == Tut.Done)
            {
                SetHint(null, 0f);
                if (!Sv.Data.tutorialDone) { Sv.Data.tutorialDone = true; Sv.SaveNow(); }
            }
        }

        void Next(Tut t) { tut = t; tutT = 0f; }

        void SetHint(string text, float seconds)
        {
            hintText = text;
            hintT = seconds;
            G.Ui?.Hint(text);
        }

        // ═════════════════════════════ battle lifecycle ═════════════════════════════
        void BuildBattle(int m)
        {
            Teardown();
            mission = m;
            var mods = new FleetMods();
            Upgrades.Apply(mods, Sv.Data.picks);
            B.GodMode = god;
            B.Build(m, mods);
            Pc.Reset();
            Radio.Reset();
            state = GameState.Playing;
            playFrame = frame;
            autoT = 0f;
            scriptIndex = 0;
            contactSaid = critSaid = startHintShown = bomberHintShown = dockHintOn = false;
            hintText = null; hintT = 0f;
            tut = m == 0 ? Tut.Aim : Tut.Off;
            tutT = 0f;
            G.Ui?.Hint(null);
            G.Ui?.SetHudVisible(true);
            G.Ui?.Banner(B.Def.name, B.Def.place, 3.2f);
            G.Audio?.Sfx(Snd.Banner, 0.8f);
            G.Audio?.SetMuffled(false);
            music = MusicState.None;
            SetMusic(MusicState.Approach);
        }

        void Teardown()
        {
            G.Craft?.Clear();
            G.Shots?.Clear();
            B.Clear();
            G.W.Clear();
            Radio.Reset();
            B.PlayerFire = false;
        }

        void ShowResult()
        {
            state = GameState.Result;
            autoT = 0f;
            MissionDef d = B.Def;
            bool victory = B.Victory;
            Ship f = G.W.flagship;
            float hull01 = f != null && f.alive ? Mathf.Clamp01(f.hull / Mathf.Max(1f, f.maxHull)) : 0f;
            int score = B.Score;
            if (victory) score += 4000 + 1500 * mission + Mathf.RoundToInt(Mathf.Max(0f, d.par * 1.5f - B.Time) * 10f) + Mathf.RoundToInt(hull01 * 4000f);
            string rank = "C";
            if (victory)
            {
                int pts = 0;
                if (B.Time <= d.par) pts += 2; else if (B.Time <= d.par * 1.4f) pts += 1;
                if (B.CapitalsLost == 0) pts += 2; else if (B.CapitalsLost == 1) pts += 1;
                if (hull01 >= 0.7f) pts += 2; else if (hull01 >= 0.4f) pts += 1;
                if (B.PlayerKills >= d.killTarget) pts += 2; else if (B.PlayerKills * 2 >= d.killTarget) pts += 1;
                rank = pts >= 7 ? "S" : pts >= 5 ? "A" : pts >= 3 ? "B" : "C";
            }
            int prevBest = Sv.Best(mission);
            bool newBest = Sv.RecordScore(mission, score);
            if (victory) { Sv.Unlock(mission + 2); Sv.Data.victories++; } else Sv.Data.defeats++;
            Sv.SaveNow();
            lastResult = new ResultView
            {
                victory = victory,
                campaignComplete = victory && mission >= Tables.Missions - 1,
                hasNext = victory && mission < Tables.Missions - 1,
                newBest = newBest,
                missionName = d.name,
                rank = rank,
                time = B.Time,
                score = score,
                best = Mathf.Max(prevBest, score),
                playerKills = B.PlayerKills,
                enemyCraftDown = B.EnemyCraftDown,
                enemyCapitalsDown = B.EnemyCapitalsDown,
                craftLost = B.CraftLost,
                capitalsLost = B.CapitalsLost,
            };
            SetHint(null, 0f);
            G.Ui?.SetHudVisible(false);
            G.Ui?.ShowResult(lastResult, onResultCloseCb);
            SetMusic(victory ? MusicState.Victory : MusicState.Defeat);
            G.Audio?.SetCockpit(false, G.W.mode, 0f, false);
            cockpitOn = false;
        }

        void OnResultClose()
        {
            if (state != GameState.Result || transitioning) return;
            autoT = 0f;
            if (lastResult != null && lastResult.victory && !lastResult.campaignComplete)
            {
                cards = Upgrades.Offer(Sv.Data.picks, rng);
                if (cards.Count > 0)
                {
                    state = GameState.Choosing;
                    G.Ui?.ShowUpgradeChoice("戦果報酬 — 強化をひとつ選択", cards, onPickCb);
                    return;
                }
            }
            AfterChoice();
        }

        void OnPick(int i)
        {
            if (state != GameState.Choosing || transitioning || cards == null || cards.Count == 0) return;
            i = Mathf.Clamp(i, 0, cards.Count - 1);
            Sv.AddPick(cards[i].id);
            Sv.SaveNow();
            G.Ui?.HideUpgradeChoice();
            AfterChoice();
        }

        void AfterChoice()
        {
            bool next = lastResult != null && lastResult.hasNext;
            FadeThen(next ? toNextCb : toTitleCb);
        }

        void FadeThen(Action covered)
        {
            transitioning = true;
            if (G.Ui != null) G.Ui.Fade(covered, nopCb);
            else covered();
        }

        void TeardownToTitle()
        {
            transitioning = false;
            Teardown();
            GoTitle();
        }

        void TeardownToNextBriefing()
        {
            transitioning = false;
            Teardown();
            GoBriefing(Mathf.Min(mission + 1, Tables.Missions - 1));
        }

        // ═════════════════════════════ menus ═════════════════════════════
        void GoTitle()
        {
            state = GameState.Title;
            autoT = 0f;
            G.Ui?.SetHudVisible(false);
            G.Ui?.Hint(null);
            G.Ui?.ShowTitle(TitleView(), onStartCb, onSettingsCb);
            SetMusic(MusicState.Title);
        }

        /// <summary>AutoTest screen cycle: re-show the title screen (only while on the title).</summary>
        public void ShowTitleAgain() { if (state == GameState.Title && !transitioning) GoTitle(); }

        public TitleView TitleView()
        {
            int[] best = new int[Tables.Missions];
            for (int i = 0; i < best.Length; i++) best[i] = Sv.Best(i);
            return new TitleView { unlocked = Sv.Data.unlocked, best = best, missionNames = Missions.Names(), settings = Sv.Settings };
        }

        void OnStart(int m)
        {
            if (state != GameState.Title || transitioning) return;
            int max = AutoPilot ? Tables.Missions - 1 : Sv.Data.unlocked - 1;
            G.Ui?.HideTitle();
            GoBriefing(Mathf.Clamp(m, 0, Mathf.Max(0, max)));
        }

        void GoBriefing(int m)
        {
            mission = m;
            state = GameState.Briefing;
            autoT = 0f;
            G.Ui?.SetHudVisible(false);
            G.Ui?.ShowBriefing(Briefing(m), onLaunchCb);
            SetMusic(MusicState.Title);
        }

        public static BriefingView Briefing(int m)
        {
            MissionDef d = Missions.Get(m);
            return new BriefingView { index = m, name = d.name, place = d.place, lines = d.lines, blueFleet = d.blueFleet, redFleet = d.redFleet };
        }

        void OnLaunch()
        {
            if (state != GameState.Briefing || transitioning) return;
            FadeThen(buildCb);
        }

        void BuildFromBriefing()
        {
            transitioning = false;
            BuildBattle(mission);
        }

        void Pause()
        {
            state = GameState.Paused;
            pauseFrame = frame;
            autoT = 0f;
            G.Audio?.SetMuffled(true);
            G.Ui?.ShowPause(new PauseView { missionName = B.Def != null ? B.Def.name : "", time = B.Time, score = B.Score, settings = Sv.Settings },
                onResumeCb, onAbandonCb, onSettingsCb);
        }

        void Resume()
        {
            if (state != GameState.Paused) return;
            G.Ui?.HidePause();
            G.Audio?.SetMuffled(false);
            state = GameState.Playing;
            playFrame = frame;
        }

        void Abandon()
        {
            if (state != GameState.Paused || transitioning) return;
            G.Ui?.HidePause();
            G.Audio?.SetMuffled(false);
            G.Audio?.SetCockpit(false, G.W.mode, 0f, false);
            cockpitOn = false;
            FadeThen(toTitleCb);
        }

        void OnSettings(Settings st)
        {
            if (st != null && st != Sv.Settings)
            {
                Settings d = Sv.Settings;
                d.master = st.master; d.music = st.music; d.sfx = st.sfx; d.quality = st.quality;
                d.screenShake = st.screenShake; d.invertY = st.invertY; d.sensitivity = st.sensitivity; d.fullscreen = st.fullscreen;
            }
            ApplySettings();
            Sv.SaveNow();
        }

        void ApplySettings()
        {
            Settings s = Sv.Settings;
            G.Audio?.SetVolumes(s.master, s.music, s.sfx);
        }
    }
}
