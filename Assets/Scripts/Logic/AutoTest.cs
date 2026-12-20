// Automated playtest harness. Active only with the command-line flag -autotest.
//   -shotdir <dir>       screenshots folder (default: Application.persistentDataPath/autotest)
//   -mission <0..4>      start this mission directly (default 0); -1 = stay on the title / menus
//   -screens             with -mission -1: cycle briefing → result → upgrade choice → pause → HUD messages through the real IUi calls
//   -mode command|fighter|both   bot behaviour (default both: command for the first 40%, then fly, dock near the end)
//   -duration <s>        quit after this many simulated seconds (unscaled frame time × Speed; default 60)
//   -shotevery <s>       periodic screenshot interval (default 5; 0 = off)
//   -god                 Blue flagship and the player's fighter cannot die
//   -speed <x>           AutoTest.Speed (Boot multiplies the game's dt by it; default 1)
//   -nobot               no input override       -fps <n>   Time.captureFramerate (default 0 = off)
// Boot calls AutoTest.Init() once after G.Game.Init() and AutoTest.Tick(unscaledDt) every frame.
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Star
{
    public static class AutoTest
    {
        public static bool Enabled;
        /// <summary>Game-speed multiplier requested on the command line; Boot applies it to dt (default 1).</summary>
        public static float Speed = 1f;

        // ───── options ─────
        static string shotDir = "";
        static int optMission, optFps;
        static string optMode = "both";
        static float optDuration = 60f, optShotEvery = 5f;
        static bool optGod, optScreens, optNoBot;

        // ───── harness state ─────
        static float t, nextShot, nextLog, eventShotAt = -1f, titleSince, startT = 0.5f, errLogCd, lastEventShot = -9f;
        static string eventReason = "";
        static int shotIndex, exceptions, errors, battlesStarted, victories, defeats, capShots, screensStep;
        static bool done, started;
        static int lastState = -1, lastCapKills, lastMission = -1;
        static PlayerMode lastMode;
        static Ship lastEnemyFlag;
        static System.Diagnostics.Stopwatch wall;
        static double lastWall;
        static float fpsNow, fpsMin = float.MaxValue, fpsSum, fpsWin;
        static int fpsN, fpsFrames;
        static readonly List<string> results = new List<string>();

        // ───── bot state ─────
        static readonly Func<InputState> botFn = BotInput;
        static readonly Rng botRng = new Rng(4242);
        static float botT, salvoCd, markCd, squadCd, switchCd, missileCd, dodgeCd, retargetCd;
        static Ship fTarget;
        static readonly SquadSlot[] botSquads = { new SquadSlot(), new SquadSlot(), new SquadSlot() };
        static readonly Action nop = Nop;
        static readonly Action<int> nopInt = NopInt;
        static readonly Action<Settings> nopSettings = NopSettings;
        static void Nop() { }
        static void NopInt(int i) { }
        static void NopSettings(Settings s) { }

        // ═════════════════════════════ lifecycle ═════════════════════════════
        public static void Init()
        {
            string[] args;
            try { args = Environment.GetCommandLineArgs(); } catch { args = new string[0]; }
            Enabled = Has(args, "-autotest");
            if (!Enabled) return;

            shotDir = Str(args, "-shotdir", null);
            if (string.IsNullOrEmpty(shotDir)) shotDir = Path.Combine(Application.persistentDataPath, "autotest");
            optMission = Mathf.Clamp(Int(args, "-mission", 0), -1, Tables.Missions - 1);
            optMode = (Str(args, "-mode", "both") ?? "both").ToLowerInvariant();
            if (optMode != "command" && optMode != "fighter") optMode = "both";
            optDuration = Mathf.Max(1f, Flt(args, "-duration", 60f));
            optShotEvery = Flt(args, "-shotevery", 5f);
            optGod = Has(args, "-god");
            optScreens = Has(args, "-screens");
            optNoBot = Has(args, "-nobot");
            optFps = Int(args, "-fps", 0);
            Speed = Mathf.Clamp(Flt(args, "-speed", 1f), 0.1f, 16f);

            try { Directory.CreateDirectory(shotDir); } catch (Exception e) { Log("cannot create shot dir: " + e.Message); }
            try { if (optFps > 0) Time.captureFramerate = optFps; } catch (Exception e) { Log("captureFramerate failed: " + e.Message); }
            Application.logMessageReceived += OnLog;
            wall = System.Diagnostics.Stopwatch.StartNew();
            ApplyFlags();
            if (!optNoBot) InstallBot();
            nextShot = optShotEvery > 0f ? 1.5f : float.MaxValue;
            nextLog = 5f;
            Log("start shotdir=" + shotDir + " mission=" + optMission + " mode=" + optMode + " duration=" + optDuration +
                " shotevery=" + optShotEvery + " god=" + optGod + " speed=" + Speed + " screens=" + optScreens + " nobot=" + optNoBot);
        }

        public static void Tick(float unscaledDt)
        {
            if (!Enabled || done) return;
            errLogCd -= unscaledDt;
            try { TickInner(unscaledDt); }
            catch (Exception e)
            {
                exceptions++;
                if (errLogCd <= 0f) { Debug.LogWarning("[AutoTest] harness exception: " + e); errLogCd = 1f; }
            }
        }

        static void TickInner(float unscaledDt)
        {
            float dt = Mathf.Clamp(unscaledDt, 0f, 0.25f) * Speed;
            t += dt;
            MeasureFps();
            Game game = Game.I;
            GameState gs = game != null ? game.State : GameState.Title;

            // ── run control ──
            if (game != null)
            {
                if (optMission < 0) Screens();
                else if (!started) { if (t >= startT) StartBattle(); }
                else
                {
                    if (gs == GameState.Title) titleSince += dt; else titleSince = 0f;
                    if (titleSince > 4f && t < optDuration - 8f) StartBattle();
                }
                if (!optNoBot && G.Input != null && G.Input.Override == null) InstallBot();
            }

            // ── events → screenshots ──
            if ((int)gs != lastState)
            {
                if (lastState >= 0)
                {
                    Log("state " + (GameState)lastState + " -> " + gs);
                    QueueShot("state_" + gs, gs == GameState.Result ? 1.0f : 0.5f, true);
                    if (gs == GameState.Result && game != null && game.LastResult != null)
                    {
                        ResultView r = game.LastResult;
                        if (r.victory) victories++; else defeats++;
                        string line = "RESULT mission=" + game.Mission + " victory=" + r.victory + " rank=" + r.rank + " time=" + r.time.ToString("F0") +
                            " score=" + r.score + " kills=" + r.playerKills + " enemyCraftDown=" + r.enemyCraftDown + " enemyCapitalsDown=" + r.enemyCapitalsDown +
                            " craftLost=" + r.craftLost + " capitalsLost=" + r.capitalsLost;
                        results.Add(line);
                        Log(line);
                    }
                }
                lastState = (int)gs;
            }
            if (gs == GameState.Playing && game != null)
            {
                Battle b = game.B;
                if (game.Mission != lastMission) { lastMission = game.Mission; lastCapKills = 0; lastEnemyFlag = null; capShots = 0; }
                if (G.W.mode != lastMode)
                {
                    if (G.W.mode == PlayerMode.Launching) { Log("player launched"); QueueShot("launch", 0.6f, true); }
                    else if (G.W.mode == PlayerMode.Fighter) QueueShot("fighter", 3f, false);
                    else if (lastMode != PlayerMode.Command) { Log("player back on the bridge (docks=" + game.Pc.Docks + ")"); QueueShot("bridge", 0.8f, false); }
                    lastMode = G.W.mode;
                }
                if (b.CapitalKillsTotal != lastCapKills)
                {
                    lastCapKills = b.CapitalKillsTotal;
                    if (capShots < 5) { capShots++; QueueShot("capital_kill", 0.7f, true); }
                }
                if (G.W.enemyFlagship != lastEnemyFlag)
                {
                    if (G.W.enemyFlagship != null && G.W.enemyFlagship.spawn01 < 1f) QueueShot("enemy_flag_warp", 0.9f, true);
                    lastEnemyFlag = G.W.enemyFlagship;
                }
            }

            if (t >= nextShot) { Shot("periodic"); nextShot = t + Mathf.Max(0.5f, optShotEvery); }
            if (eventShotAt >= 0f && t >= eventShotAt) { eventShotAt = -1f; Shot(eventReason); }
            if (t >= nextLog) { nextLog = t + 5f; Log(Status(gs)); }

            double real = wall != null ? wall.Elapsed.TotalSeconds : 0.0;
            if (t >= optDuration) Finish("duration");
            else if (real > optDuration / Mathf.Max(0.1f, Speed) * 6f + 180f) Finish("wall-clock timeout");
        }

        static void StartBattle()
        {
            started = true;
            titleSince = 0f;
            battlesStarted++;
            ApplyFlags();
            Log("DebugStart mission=" + optMission);
            G.Game?.DebugStart(optMission);
            ApplyFlags();
            ResetBot();
        }

        static void ApplyFlags()
        {
            IGame g = G.Game;
            if (g == null) return;
            g.AutoPilot = true;
            if (optGod) g.GodMode = true;
        }

        static void InstallBot() { if (G.Input != null) G.Input.Override = botFn; }

        static void Screens()
        {
            IUi ui = G.Ui;
            if (!optScreens)
            {
                if (screensStep == 0 && t >= 2f) { screensStep = 1; Shot("title"); }
                return;
            }
            switch (screensStep)
            {
                case 0: if (t >= 2f) { Shot("title"); screensStep++; } break;
                case 1: if (t >= 3f) { ui?.HideTitle(); ui?.ShowBriefing(Game.Briefing(Mathf.Min(4, (int)(t * 7) % 5)), nop); screensStep++; } break;
                case 2: if (t >= 5f) { Shot("briefing"); screensStep++; } break;
                case 3:
                    if (t >= 6f)
                    {
                        ui?.ShowResult(new ResultView
                        {
                            victory = true, hasNext = true, newBest = true, missionName = Missions.Get(0).name, rank = "A", time = 384f,
                            score = 48250, best = 48250, playerKills = 9, enemyCraftDown = 23, enemyCapitalsDown = 3, craftLost = 7, capitalsLost = 0,
                        }, nop);
                        screensStep++;
                    }
                    break;
                case 4: if (t >= 8f) { Shot("result"); screensStep++; } break;
                case 5: if (t >= 9f) { ui?.ShowUpgradeChoice("戦果報酬 — 強化をひとつ選択", Upgrades.Offer(new List<string>(), botRng), nopInt); screensStep++; } break;
                case 6: if (t >= 11f) { Shot("upgrade"); screensStep++; } break;
                case 7:
                    if (t >= 12f)
                    {
                        ui?.HideUpgradeChoice();
                        ui?.ShowPause(new PauseView { missionName = Missions.Get(2).name, time = 201f, score = 15300, settings = G.Save != null ? G.Save.Settings : new Settings() }, nop, nop, nopSettings);
                        screensStep++;
                    }
                    break;
                case 8: if (t >= 14f) { Shot("pause"); screensStep++; } break;
                case 9:
                    if (t >= 15f)
                    {
                        ui?.HidePause();
                        ui?.ShowResult(new ResultView
                        {
                            victory = false, missionName = Missions.Get(4).name, rank = "C", time = 512f, score = 21800, best = 30400,
                            playerKills = 4, enemyCraftDown = 31, enemyCapitalsDown = 2, craftLost = 19, capitalsLost = 4,
                        }, nop);
                        screensStep++;
                    }
                    break;
                case 10: if (t >= 17f) { Shot("result_defeat"); screensStep++; } break;
                case 11:
                    if (t >= 18f)
                    {
                        Game.I?.ShowTitleAgain();
                        ui?.Banner("第一作戦　環外縁の遭遇戦", "土星圏・環外縁", 4f);
                        ui?.Hint(Game.HintAim);
                        ui?.Radio("通信士", "敵哨戒部隊、距離四千五百。全艦、砲戦用意！", Team.Blue);
                        ui?.Toast("目標指示：〈プリンツ・オイゲン〉");
                        screensStep++;
                    }
                    break;
                case 12: if (t >= 19f) { Shot("messages"); screensStep++; } break;
                case 13: if (t >= 21f) { ui?.Hint(null); Shot("title_again"); screensStep++; } break;
            }
        }

        static void Finish(string why)
        {
            done = true;
            float avg = fpsN > 0 ? fpsSum / fpsN : fpsNow;
            double real = wall != null ? wall.Elapsed.TotalSeconds : 0.0;
            Game g = Game.I;
            Battle b = g != null ? g.B : null;
            Log("DONE reason=" + why + " t=" + t.ToString("F1") + " real=" + real.ToString("F1") + "s shots=" + shotIndex +
                " battles=" + battlesStarted + " victories=" + victories + " defeats=" + defeats +
                " launches=" + (g != null ? g.Pc.Launches : 0) + " docks=" + (g != null ? g.Pc.Docks : 0) +
                " playerKills=" + (b != null ? b.PlayerKills : 0) + " score=" + (b != null ? b.Score : 0) +
                " fpsAvg=" + avg.ToString("F1") + " fpsMin=" + (fpsMin == float.MaxValue ? 0f : fpsMin).ToString("F1") +
                " errors=" + errors + " EXCEPTIONS=" + exceptions);
            for (int i = 0; i < results.Count; i++) Log("summary " + results[i]);
            try { if (G.Input != null && G.Input.Override == botFn) G.Input.Override = null; } catch { }
            Application.logMessageReceived -= OnLog;
            Application.Quit();
        }

        // ═════════════════════════════ screenshots / logging ═════════════════════════════
        static void QueueShot(string reason, float delay, bool important)
        {
            if (eventShotAt >= 0f && !important) return;
            if (t - lastEventShot < 0.6f) return;
            eventShotAt = t + delay;
            eventReason = reason;
            lastEventShot = t;
        }

        static void Shot(string reason)
        {
            string path = Path.Combine(shotDir, "shot_" + shotIndex.ToString("000") + "_" + reason + ".png");
            try { ScreenCapture.CaptureScreenshot(path); }
            catch (Exception e) { Log("screenshot failed: " + e.Message); }
            Log("shot " + shotIndex.ToString("000") + " " + reason + " t=" + t.ToString("F1"));
            shotIndex++;
        }

        static void Log(string msg) { Debug.Log("[AutoTest] " + msg); }

        static void OnLog(string condition, string stack, LogType type)
        {
            if (type == LogType.Exception)
            {
                exceptions++;
                if (exceptions <= 12) Debug.Log("[AutoTest] EXCEPTION #" + exceptions + ": " + condition + "\n" + stack);
            }
            else if (type == LogType.Error || type == LogType.Assert) errors++;
        }

        static void MeasureFps()
        {
            if (wall == null) return;
            double now = wall.Elapsed.TotalSeconds;
            float realDt = (float)(now - lastWall);
            lastWall = now;
            fpsWin += realDt;
            fpsFrames++;
            if (fpsWin >= 0.5f)
            {
                fpsNow = fpsFrames / fpsWin;
                fpsWin = 0f;
                fpsFrames = 0;
                if (t > 3f) { if (fpsNow < fpsMin) fpsMin = fpsNow; fpsSum += fpsNow; fpsN++; }
            }
        }

        static string Status(GameState gs)
        {
            Game g = Game.I;
            Battle b = g != null ? g.B : null;
            float avg = fpsN > 0 ? fpsSum / fpsN : fpsNow;
            string s = "t=" + t.ToString("F1") + " state=" + gs + " mode=" + G.W.mode + " gameT=" + G.Time.ToString("F1") +
                       " fps=" + avg.ToString("F0") + "/" + (fpsMin == float.MaxValue ? 0f : fpsMin).ToString("F0");
            if (b == null || !b.Active) return s + " EXCEPTIONS=" + exceptions;
            s += " m" + b.MissionIndex + " bt=" + b.Time.ToString("F0") +
                 " blue[" + Fleet(b, Team.Blue) + "] red[" + Fleet(b, Team.Red) + "]" +
                 " shots=" + G.W.shotCount + " missiles=" + G.W.missiles.Count +
                 " flag=" + Pct(G.W.flagship) + " eflag=" + Pct(G.W.enemyFlagship) +
                 " kills=" + b.PlayerKills + " score=" + b.Score + " EXCEPTIONS=" + exceptions;
            return s;
        }

        static string Fleet(Battle b, Team t)
        {
            return "BB" + (b.CountCapitals(t, ShipClass.Battleship) + b.CountCapitals(t, ShipClass.Dreadnought)) +
                   " CA" + b.CountCapitals(t, ShipClass.Cruiser) + " DD" + b.CountCapitals(t, ShipClass.Frigate) +
                   " F" + b.CountCraft(t, ShipClass.Fighter) + " I" + b.CountCraft(t, ShipClass.Interceptor) + " B" + b.CountCraft(t, ShipClass.Bomber);
        }

        static string Pct(Ship s)
        {
            if (s == null) return "-";
            if (!s.alive) return "dead";
            return (s.hull / Mathf.Max(1f, s.maxHull) * 100f).ToString("F0") + "%/" + (s.maxShield > 0f ? s.shield / s.maxShield * 100f : 0f).ToString("F0") + "%";
        }

        // ═════════════════════════════ the bot ═════════════════════════════
        static void ResetBot()
        {
            botT = 0f; salvoCd = 0f; markCd = 4f; squadCd = 3f; switchCd = 0f; missileCd = 0f; dodgeCd = 0f; retargetCd = 0f;
            fTarget = null;
        }

        static InputState BotInput()
        {
            try { return BotThink(); }
            catch (Exception e)
            {
                exceptions++;
                if (errLogCd <= 0f) { Debug.LogWarning("[AutoTest] bot exception: " + e); errLogCd = 1f; }
                return default;
            }
        }

        /// <summary>What the bot wants to be doing now: true = flying.</summary>
        static bool WantFly()
        {
            if (optMode == "command") return false;
            if (optMode == "fighter") return true;
            float dockAt = optDuration - Mathf.Max(14f, optDuration * 0.12f);
            return t >= optDuration * 0.4f && t < dockAt;
        }

        static InputState BotThink()
        {
            InputState s = default;
            Game g = Game.I;
            if (g == null || g.State != GameState.Playing) return s;
            Battle b = g.B;
            if (b == null || !b.Active) return s;
            float dt = Mathf.Clamp(G.Time - botT, 0f, 0.1f);
            botT = G.Time;
            salvoCd -= dt; markCd -= dt; squadCd -= dt; switchCd -= dt; missileCd -= dt; dodgeCd -= dt; retargetCd -= dt;
            if (G.W.mode == PlayerMode.Command) return BotCommand(g, b, s);
            return BotFighter(g, b, s);
        }

        static InputState BotCommand(Game g, Battle b, InputState s)
        {
            Ship f = G.W.flagship;
            Cap fc = b.FlagCap;
            if (f == null || !f.alive || fc == null) return s;

            if (WantFly() && g.Pc.CanLaunch && switchCd <= 0f) { s.switchMode = true; switchCd = 1f; return s; }

            Ship tg = b.Focus(Team.Blue);
            if (tg == null || tg.spawn01 < 1f)
            {
                float bd = float.MaxValue;
                for (int i = 0; i < b.Caps.Count; i++)
                {
                    Ship o = b.Caps[i].s;
                    if (o.team != Team.Red || !o.alive || o.spawn01 < 1f) continue;
                    float d = (o.pos - f.pos).sqrMagnitude;
                    if (d < bd) { bd = d; tg = o; }
                }
            }
            if (tg == null) return s;

            Vector3 origin = G.Cam != null ? G.Cam.transform.position : f.pos;
            Vector3 lead = M.Lead(f.pos, f.vel, tg.pos, tg.vel, Tables.MainSpeed);
            Vector3 want = (lead - origin).normalized;
            Vector3 a = G.W.aimDir;
            float cy = Mathf.Atan2(a.x, a.z) * Mathf.Rad2Deg, cp = Mathf.Asin(Mathf.Clamp(a.y, -1f, 1f)) * Mathf.Rad2Deg;
            float wy = Mathf.Atan2(want.x, want.z) * Mathf.Rad2Deg, wp = Mathf.Asin(Mathf.Clamp(want.y, -1f, 1f)) * Mathf.Rad2Deg;
            s.look = new Vector2(Mathf.Clamp(Mathf.DeltaAngle(cy, wy) * 0.35f, -8f, 8f), Mathf.Clamp((wp - cp) * 0.35f, -8f, 8f));
            float err = Vector3.Angle(a, want);
            float dist = Vector3.Distance(f.pos, tg.pos);
            s.fire = err < 3f && dist < 4500f;
            if (err < 1.5f && dist < 4200f && salvoCd <= 0f && b.SalvoCd <= 0f && b.MainReady01(fc) > 0.7f) { s.dodge = true; salvoCd = 1f; }
            if (markCd <= 0f && b.FocusBlue == null && g.Pc.Target == tg && tg.capital) { s.altFire = true; markCd = 8f; }

            if (squadCd <= 0f)
            {
                squadCd = 2.5f;
                SquadSlot[] sq = botSquads;
                b.FillSquads(fc, sq);
                int redB = b.CountCraft(Team.Red, ShipClass.Bomber), redAll = b.LiveCraft[1];
                if (redB >= 2 && sq[1].ready01 >= 1f && sq[1].reserve > 0) s.launchSquad = 2;
                else if (dist < 4000f && sq[2].ready01 >= 1f && sq[2].reserve > 0) s.launchSquad = 3;
                else if (redAll > b.LiveByClass[0, 0] && sq[0].ready01 >= 1f && sq[0].reserve > 0) s.launchSquad = 1;
            }

            // helm: close in, then hold a broadside around 1.8–2.6 km
            Vector3 ff = f.Forward; ff.y = 0f;
            Vector3 to = tg.pos - f.pos; to.y = 0f;
            float rel = ff.sqrMagnitude > 1e-4f && to.sqrMagnitude > 1f ? Vector3.SignedAngle(ff, to, Vector3.up) : 0f;
            float absRel = Mathf.Abs(rel), sgn = Mathf.Sign(rel);
            if (dist > 3600f) s.strafe = absRel > 25f ? sgn : 0f;
            else if (absRel < 65f) s.strafe = -sgn;
            else if (absRel > 115f) s.strafe = sgn;
            float ord = fc.ordered01;
            float wantOrd = dist > 3200f ? 0.8f : dist < 1700f ? 0.25f : 0.45f;
            s.throttle = ord < wantOrd - 0.05f ? 1f : ord > wantOrd + 0.05f ? -1f : 0f;
            return s;
        }

        static InputState BotFighter(Game g, Battle b, InputState s)
        {
            Ship k = G.W.player;
            if (k == null || !k.alive || k.capital) return s;
            Ship f = G.W.flagship;
            CraftStatus cs = G.Craft != null ? G.Craft.PlayerStatus : null;
            bool goHome = !WantFly();

            if (goHome && f != null && f.alive)
            {
                if (g.Pc.CanDock && switchCd <= 0f) { s.switchMode = true; switchCd = 1f; return s; }
                Steer(ref s, k, f.pos + f.Up * (f.radius * 0.3f));
                s.throttle = 1f;
                s.boost = Vector3.Distance(k.pos, f.pos) > 1500f;
                return s;
            }

            if (retargetCd <= 0f || fTarget == null || !fTarget.alive)
            {
                retargetCd = 1f;
                fTarget = null;
                float best = float.MaxValue;
                Vector3 home = f != null ? f.pos : k.pos;
                var ships = G.W.ships;
                for (int i = 0; i < ships.Count; i++)
                {
                    Ship o = ships[i];
                    if (o.capital || !o.alive || o.team == Team.Blue || o.spawn01 < 1f) continue;
                    float d = Vector3.Distance(o.pos, k.pos);
                    float score = d * (o.cls == ShipClass.Bomber ? 0.6f : 1f) + Vector3.Distance(o.pos, home) * 0.3f;
                    if (score < best) { best = score; fTarget = o; }
                }
                if (fTarget == null)
                {
                    for (int i = 0; i < b.Caps.Count; i++)
                    {
                        Ship o = b.Caps[i].s;
                        if (o.team != Team.Red || !o.alive || o.spawn01 < 1f) continue;
                        float d = Vector3.Distance(o.pos, k.pos);
                        if (d < best) { best = d; fTarget = o; }
                    }
                }
            }
            Ship tg = fTarget;
            if (tg == null) { s.throttle = 0.5f; return s; }
            Vector3 aimAt = tg.capital ? tg.pos + tg.Up * 40f : M.Lead(k.pos, k.vel, tg.pos, tg.vel, Tables.LaserSpeed);
            float dist = Vector3.Distance(k.pos, tg.pos);
            Vector3 desired = (aimAt - k.pos).normalized;

            // keep clear of capital hulls
            for (int i = 0; i < b.Caps.Count; i++)
            {
                Ship c = b.Caps[i].s;
                Vector3 ahead = k.pos + k.vel * 2.5f;
                Vector3 rel = ahead - c.pos;
                float lim = c.radius + 220f;
                float d = rel.magnitude;
                if (d < lim && d > 1f && !(tg.capital && tg == c && dist > lim)) desired = Vector3.Slerp(desired, rel / d, Mathf.Clamp01((lim - d) / 200f + 0.3f));
            }
            Steer(ref s, k, k.pos + desired * 500f);
            float nose = Vector3.Angle(k.Forward, (aimAt - k.pos).normalized);
            s.fire = nose < 5f && dist < (tg.capital ? 1400f : 950f);
            s.throttle = tg.capital ? (dist < 700f ? 0.3f : 1f) : (dist < 250f ? 0.4f : 1f);
            if (cs != null)
            {
                if (!tg.capital && cs.lock01 >= 1f && cs.missiles > 0 && missileCd <= 0f) { s.altFire = true; missileCd = 2f; }
                else if (tg.capital && cs.torpedoes > 0 && dist < 1300f && nose < 8f && missileCd <= 0f) { s.altFire = true; missileCd = 3f; }
                s.boost = dist > 1300f || cs.missileWarning;
                if (cs.missileWarning && dodgeCd <= 0f) { s.dodge = true; dodgeCd = 2.5f; }
            }
            return s;
        }

        /// <summary>Proportional controller: look (deg/frame) that turns aimDir toward a world point, in the aim frame (aimDir, craft up).</summary>
        static void Steer(ref InputState s, Ship k, Vector3 point)
        {
            Vector3 desired = point - k.pos;
            if (desired.sqrMagnitude < 1f) return;
            desired.Normalize();
            Vector3 a = G.W.aimDir;
            Vector3 up = k.Up;
            if (Mathf.Abs(Vector3.Dot(up, a)) > 0.98f) up = k.Forward;
            Quaternion fr = Quaternion.LookRotation(a, up);
            Vector3 l = Quaternion.Inverse(fr) * desired;
            float yawErr = Mathf.Atan2(l.x, l.z) * Mathf.Rad2Deg;
            float pitchErr = Mathf.Atan2(l.y, Mathf.Sqrt(l.x * l.x + l.z * l.z)) * Mathf.Rad2Deg;
            s.look = new Vector2(Mathf.Clamp(yawErr * 0.3f, -10f, 10f), Mathf.Clamp(pitchErr * 0.3f, -10f, 10f));
        }

        // ═════════════════════════════ args ═════════════════════════════
        static bool Has(string[] a, string k)
        {
            for (int i = 0; i < a.Length; i++) if (string.Equals(a[i], k, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static string Str(string[] a, string k, string def)
        {
            for (int i = 0; i < a.Length - 1; i++) if (string.Equals(a[i], k, StringComparison.OrdinalIgnoreCase)) return a[i + 1];
            return def;
        }

        static int Int(string[] a, string k, int def)
        {
            string v = Str(a, k, null);
            return v != null && int.TryParse(v, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int r) ? r : def;
        }

        static float Flt(string[] a, string k, float def)
        {
            string v = Str(a, k, null);
            return v != null && float.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float r) ? r : def;
        }
    }
}
