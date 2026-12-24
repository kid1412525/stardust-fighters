// Automated playtest harness. Active only with the command-line flag -autotest.
//   -shotdir <dir>       screenshots folder (default: Application.persistentDataPath/autotest)
//   -mission <0..4>      start this mission directly (default 0); -1 = stay on the title / menus
//   -screens             with -mission -1: cycle briefing → result → upgrade choice → pause → HUD messages through the real IUi calls
//   -mode command|fighter|both|strike   bot behaviour (default both: command for the first 40%, then fly, dock near the end;
//                        strike = fly and go for the weak points of enemy capitals)
//                        tour = one sortie played the way a person would: look round the bridge, telescope, designate, fire, Type 3 shells,
//                        an order, the outside view, launch, dogfight in both views, dock (needs about 75 s)
//   -view 0|1            fighter view: from behind / from the cockpit          -scope   the bot keeps looking through the gun director
//   -bridge 0|1          command view: from outside / inside the bridge        -look <yaw> <pitch>   on the bridge, look this way (degrees off the bow)
//   -shell 1             fight with Type 3 shells against aircraft             -orders  give one order after another on the wheel
//   -aim auto|manual|fight   who lays the main guns: the gunnery officer, the bot with its own sight, or an automatic battle in which the bot does nothing
//   -gaze                with -aim auto or fight: the bot looks about like a captain and gives single orders to fire
//   -hands               no bot: the pages and the battle worked with a mouse, a keyboard and a gamepad (Hands.cs; -handsfrom <part>)
//   -hallhold <s>        the count on the catapult takes this long     -hallcam <x> <y> <z> <yaw> <pitch>   fixed camera in the launch hall (Gfx)
//   -sink <s>            at that moment the nearest enemy capital that does not decide the battle goes down; -win <s>: all of them
//   -sky <0..5>          this mission's sky and light instead of the battle's own (5: the title's) (Boot)
//   -land <s>            from that moment on the fighter comes home as soon as it can
//   -burstat <s> -burst <n>   screenshots of n consecutive frames from that moment on (use with -fps 60)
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
        /// <summary>Picture quality for this run (-quality 0 .. 2), -1 as saved.</summary>
        public static int Quality { get; private set; } = -1;
        public static bool Enabled;
        /// <summary>Game-speed multiplier requested on the command line; Boot applies it to dt (default 1).</summary>
        public static float Speed = 1f;

        // ───── options ─────
        static string shotDir = "";
        static int optMission, optFps;
        static string optMode = "both";
        static float optDuration = 60f, optShotEvery = 5f;
        static bool optGod, optScreens, optNoBot, optScope, optGaze; static string optAim;
        static int optView = -1, optBridge = -1, optShell, burstLeft; static bool optLook, optOrders; static int optCls = -1; static float lookYaw, lookPitch, burstAt = -1f, sinkAt = -1f, winAt = -1f, landAt = -1f, orderT; static int orderN;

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
        public static Action<int> OpenPage;                                                              // set by the interface: 1 how to play, 2 settings, 0 close
        static float pagesT;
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
            if (optMode != "command" && optMode != "fighter" && optMode != "strike" && optMode != "tour") optMode = "both";
            optView = Int(args, "-view", -1);
            optScope = Has(args, "-scope"); optGaze = Has(args, "-gaze"); optAim = Str(args, "-aim", null);
            optBridge = Int(args, "-bridge", -1); optShell = Int(args, "-shell", 0); optOrders = Has(args, "-orders");
            startT = Flt(args, "-startat", 0.5f); burstLeft = Int(args, "-burst", 0); burstAt = Flt(args, "-burstat", -1f);
            sinkAt = Flt(args, "-sink", -1f); winAt = Flt(args, "-win", -1f); landAt = Flt(args, "-land", -1f); optCls = Int(args, "-cls", -1);
            int li = Array.IndexOf(args, "-look");
            if (li >= 0 && li + 2 < args.Length) { optLook = true; float.TryParse(args[li + 1], out lookYaw); float.TryParse(args[li + 2], out lookPitch); }
            optDuration = Mathf.Max(1f, Flt(args, "-duration", 60f));
            optShotEvery = Flt(args, "-shotevery", 5f);
            optGod = Has(args, "-god");
            optScreens = Has(args, "-screens");
            SmallCraft.TestHold = Flt(args, "-hallhold", 0f);
            optNoBot = Has(args, "-nobot");
            optFps = Int(args, "-fps", 0);
            Quality = Mathf.Clamp(Int(args, "-quality", -1), -1, 2);
            Speed = Mathf.Clamp(Flt(args, "-speed", 1f), 0.1f, 16f);
            if (Has(args, "-hands")) { optNoBot = true; optMission = -1; optScreens = false; Hands.Init(Int(args, "-handsfrom", 1)); }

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
            Hands.Tick(unscaledDt);
            Game game = Game.I;
            GameState gs = game != null ? game.State : GameState.Title;

            // ── run control ──
            if (game != null)
            {
                if (Hands.On) { }
                else if (optMission < 0) Screens();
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

            if (sinkAt >= 0f && t >= sinkAt && game != null && gs == GameState.Playing) { sinkAt = -1f; game.B.TestSink(false, optCls); }
            if (winAt >= 0f && t >= winAt && game != null && gs == GameState.Playing) { winAt = -1f; game.B.TestSink(true); }
            if (landAt >= 0f && t >= landAt && game != null && gs == GameState.Playing && G.W.mode == PlayerMode.Fighter) { landAt = -1f; game.Pc.TestDock(); }
            if (burstLeft > 0 && burstAt >= 0f && t >= burstAt) { burstLeft--; Shot("burst"); }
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
            if (optView >= 0 && G.Save != null && G.Save.Settings != null) G.Save.Settings.firstPerson = optView == 1;
            if (optBridge >= 0 && G.Save != null && G.Save.Settings != null) G.Save.Settings.bridgeView = optBridge == 1;
            if (optAim != null && G.Save != null && G.Save.Settings != null) G.Save.Settings.manualAim = optAim == "manual";
            Log("DebugStart mission=" + optMission);
            G.Game?.DebugStart(optMission);
            ApplyFlags();
            if (optAim == "fight") Game.I?.Pc.SetFight(true, false);
            ResetBot();
        }

        static void ApplyFlags()
        {
            IGame g = G.Game;
            if (g == null) return;
            g.AutoPilot = !Hands.On;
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
                case 0: if (t >= 2f) { Shot("title"); screensStep = 20; pagesT = t; } break;
                case 20: if (t >= pagesT + 0.6f) { OpenPage?.Invoke(1); screensStep++; } break;
                case 21: if (t >= pagesT + 1.6f) { Shot("help"); screensStep++; } break;
                case 22: if (t >= pagesT + 2.0f) { OpenPage?.Invoke(2); screensStep++; } break;
                case 23: if (t >= pagesT + 3.0f) { Shot("settings"); screensStep++; } break;
                case 24: if (t >= pagesT + 3.4f) { OpenPage?.Invoke(0); screensStep = 1; t = 2.6f; } break;
                case 1: if (t >= 3f) { ui?.HideTitle(); ui?.ShowBriefing(Game.Briefing(Mathf.Min(4, (int)(t * 7) % 5)), nop, nop); screensStep++; } break;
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
                        ui?.Radio("通信士", "敵哨戒部隊、距離二千六百。全艦、砲戦用意！", Team.Blue);
                        ui?.Toast("集中攻撃：〈プリンツ・オイゲン〉");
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
            if (Lens() != "") Log("FRAMES" + Lens());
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

        static readonly bool noShots = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-noshots") >= 0;
        static void Shot(string reason)
        {
            if (noShots) return;                                      // (writing a picture holds the game up: not while frame rates are measured)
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

        static int hitchN, hitchAsk, gcSeen, knownSeen; static float hitchMax; static readonly FrameTiming[] ft = new FrameTiming[12];
        static void Hitch(float ms)
        {
            // (the graphics side reports a frame about four frames late)
            FrameTimingManager.CaptureFrameTimings();
            int gc = System.GC.CollectionCount(0), known = Star.Warm.Known;
            if (ms > 50f) { hitchAsk = 6; if (hitchN <= 40) Log("  … garbage collections +" + (gc - gcSeen) + ", new graphics states +" + (known - knownSeen)); }
            gcSeen = gc; knownSeen = known;
            if (hitchAsk <= 0 || --hitchAsk > 0 || hitchN > 40) return;
            uint n = FrameTimingManager.GetLatestTimings(12, ft); double cpu = 0, main = 0, wait = 0, ren = 0, gpu = 0;
            for (int i = 0; i < n; i++)
            {
                if (ft[i].cpuFrameTime < cpu) continue;
                cpu = ft[i].cpuFrameTime; main = ft[i].cpuMainThreadFrameTime; wait = ft[i].cpuMainThreadPresentWaitTime; ren = ft[i].cpuRenderThreadFrameTime; gpu = ft[i].gpuFrameTime;
            }
            Log("  … longest frame " + cpu.ToString("F0") + " ms: main thread " + main.ToString("F0") + ", waiting " + wait.ToString("F0") + ", render thread " + ren.ToString("F0") + ", graphics chip " + gpu.ToString("F0"));
        }
        // every frame of the battle by its length, in tenths of a millisecond; and how large the picture was drawn
        static readonly int[] lens = new int[4000]; static int lensN; static double lensSum, scaleSum; static float scaleMin = 9f;
        static string Lens()
        {
            if (lensN < 100) return "";
            int worst = Mathf.Max(1, lensN / 100), left = worst, half = 0, mid = 0; double sum = 0;
            for (int i = lens.Length - 1; i >= 0 && left > 0; i--) { int c = Mathf.Min(left, lens[i]); sum += c * (i + 0.5) * 0.1; left -= c; }
            while (mid < lens.Length - 1 && (half += lens[mid]) < lensN / 2) mid++;
            return " frames=" + lensN + " mean=" + (1000.0 * lensN / lensSum).ToString("F1") + " median=" + (1000.0 / ((mid + 0.5) * 0.1)).ToString("F1") + " low1%=" + (1000.0 * worst / sum).ToString("F1") +
                   " hitches=" + hitchN + "/" + (hitchMax * 1000f).ToString("F0") + "ms scale=" + (scaleSum / lensN).ToString("F2") + " (least " + scaleMin.ToString("F2") + ")";
        }
        static void MeasureFps()
        {
            if (wall == null) return;
            double now = wall.Elapsed.TotalSeconds;
            float realDt = (float)(now - lastWall);
            lastWall = now;
            if (realDt > 0.05f && t > 3f)
            {
                hitchN++; if (realDt > hitchMax) hitchMax = realDt;
                if (hitchN <= 40) Log("hitch " + (realDt * 1000f).ToString("F0") + " ms t=" + t.ToString("F1") + " " + (Game.I != null ? Game.I.State + "/" + G.W.mode : ""));
            }
            Hitch(t > 3f ? realDt * 1000f : 0f);
            if (t > 3f && Game.I != null && Game.I.State == GameState.Playing)
            {
                float ms = realDt * 1000f, sc = Star.Gfx.RenderScale;
                lens[Mathf.Clamp((int)(ms * 10f), 0, lens.Length - 1)]++; lensN++; lensSum += ms; scaleSum += sc; if (sc < scaleMin) scaleMin = sc;
            }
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
                       " fps=" + avg.ToString("F0") + "/" + (fpsMin == float.MaxValue ? 0f : fpsMin).ToString("F0") + " hitches=" + hitchN + "/" + (hitchMax * 1000f).ToString("F0") + "ms";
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
            fTarget = null; tourT = tourLast = 0f; hand = Vector2.zero;
        }

        /// <summary>For Hands.cs: what the bot would do in the fighter now, among the enemy or on the way home.</summary>
        internal static InputState Head(bool home) { optMode = home ? "command" : "fighter"; return BotInput(); }
        internal static void Snap(string name) { Shot(name); }
        internal static void End(string why) { Finish(why); }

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
            if (optMode == "fighter" || optMode == "strike") return true;
            if (optMode == "tour") return tourT >= 36f && tourT < 60f;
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
            if (optMode == "tour") return Tour(g, b, s, dt);
            if (G.W.mode == PlayerMode.Command) return BotCommand(g, b, s);
            return BotFighter(g, b, s);
        }

        static float tourT, tourLast; static Vector2 hand;
        static bool Once(float at) { return tourLast < at && tourT >= at; }
        static bool Span(float a, float b) { return tourT >= a && tourT < b; }

        /// <summary>One sortie at a person's pace. The hand on the mouse has weight: it speeds up and slows down, never faster than about 150 degrees a second.</summary>
        static InputState Tour(Game g, Battle b, InputState s, float dt)
        {
            tourLast = tourT; tourT += dt;
            Vector2 want;
            if (G.W.mode == PlayerMode.Command)
            {
                optShell = Span(17f, 25f) ? 1 : 0;
                InputState c = BotCommand(g, b, default);
                want = c.look;
                if (Span(0f, 6f))
                {
                    // a look round the room first: port, starboard, down at the table
                    float ty = Mathf.Sin(tourT * 1.05f) * 62f, tp = tourT > 4.2f ? -24f : -3f;
                    Vector3 l = Quaternion.Inverse(G.W.flagship.rot) * G.W.aimDir;
                    want = new Vector2(Mathf.DeltaAngle(Mathf.Atan2(l.x, l.z) * Mathf.Rad2Deg, ty), tp - Mathf.Asin(Mathf.Clamp(l.y, -1f, 1f)) * Mathf.Rad2Deg) * 0.12f;
                }
                s.altHeld = Span(8f, 11.5f) || Span(12.2f, 12.29f);                      // the telescope, then a short press to designate
                if (Once(9f) || Once(9.5f) || Once(10f)) s.zoom = 1f;
                s.fire = (Span(12.8f, 16f) || Span(18.5f, 24.5f) || Span(29f, 31.5f)) && c.fire;
                s.dodge = Once(15.5f);
                s.shellToggle = Once(17f) || Once(25f);
                if (Span(26f, 27.6f)) { s.orderHeld = true; want = tourT > 26.4f ? new Vector2(1f, 0.9f) : Vector2.zero; }
                s.viewToggle = Once(28f) || Once(32f);
                s.aimToggle = Once(18f) || Once(28.6f);                                  // the captain takes the sight himself for a while, gives it back …
                s.fightToggle = Once(31.6f);                                              // … and in the end lets her fight alone
                s.throttle = Span(33f, 34.5f) ? 1f : 0f; s.strafe = Span(33.5f, 36f) ? 1f : 0f;
                if (Once(34.6f)) s.launchSquad = 1; else if (Once(35.4f)) s.launchSquad = 3;
                s.switchMode = c.switchMode;
            }
            else
            {
                s = BotFighter(g, b, s);
                want = s.look;
                if (Once(46f) || Once(53f)) s.viewToggle = true;
                if (Span(49f, 50.2f)) s.throttle = -1f;
            }
            float top = 150f * Mathf.Max(dt, 1f / 240f);
            hand = Vector2.Lerp(hand, Vector2.ClampMagnitude(want, top), 1f - Mathf.Exp(-9f * dt));
            s.look = hand;
            return s;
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
            if (b.AutoLay && optGaze) return Gaze(g, b, s, f, origin);
            if (b.AutoFight) return s;                                    // she fights alone
            // orders on the wheel: open it, swing the pointer out, let go
            if (optOrders)
            {
                float dt = Mathf.Clamp(Time.deltaTime, 0f, 0.05f);
                orderT += dt;
                float ph = Mathf.Repeat(orderT, 6f);
                if (orderT > 4f && ph < 1.6f)
                {
                    s.orderHeld = true;
                    float a0 = orderN % 8 * 45f * Mathf.Deg2Rad;
                    s.look = ph > 0.5f ? new Vector2(Mathf.Sin(a0), Mathf.Cos(a0)) * 1.2f : Vector2.zero;
                    if (ph + dt >= 1.6f) orderN++;
                    return s;
                }
            }
            if (optShell == 1 && b.Shell == 0 && G.Time > 2.5f && b.ShellT <= 0f) { s.shellToggle = true; return s; }
            bool air = false;
            if (b.Shell == 1)
            {
                // the thickest group of enemy aircraft
                float bs = 0f; Ship at = null;
                for (int i = 0; i < G.W.ships.Count; i++)
                {
                    Ship o = G.W.ships[i];
                    if (o.capital || !o.alive || o.team == Team.Blue || o.spawn01 < 1f) continue;
                    float od = Vector3.Distance(o.pos, f.pos);
                    if (od < 700f || od > 4200f) continue;
                    float sc = 1f / od;
                    for (int j = 0; j < G.W.ships.Count; j++) { Ship q = G.W.ships[j]; if (q != o && !q.capital && q.team == Team.Red && q.alive && (q.pos - o.pos).sqrMagnitude < 90000f) sc += 0.6f / od; }
                    if (o == fTarget) sc *= 1.5f;
                    if (sc > bs) { bs = sc; at = o; }
                }
                fTarget = at;
                if (at != null) { tg = at; air = true; }
            }
            Vector3 lead = M.Lead(f.pos, f.vel, tg.pos, tg.vel, air ? Tables.SanSpeed : Tables.MainSpeed);
            Vector3 want = ((air ? tg.pos : lead) - origin).normalized;
            if (optLook) want = f.rot * (Quaternion.Euler(-lookPitch, lookYaw, 0f) * Vector3.forward);
            Vector3 a = G.W.aimDir;
            float cy = Mathf.Atan2(a.x, a.z) * Mathf.Rad2Deg, cp = Mathf.Asin(Mathf.Clamp(a.y, -1f, 1f)) * Mathf.Rad2Deg;
            float wy = Mathf.Atan2(want.x, want.z) * Mathf.Rad2Deg, wp = Mathf.Asin(Mathf.Clamp(want.y, -1f, 1f)) * Mathf.Rad2Deg;
            s.look = new Vector2(Mathf.Clamp(Mathf.DeltaAngle(cy, wy) * 0.35f, -8f, 8f), Mathf.Clamp((wp - cp) * 0.35f, -8f, 8f));
            float err = Vector3.Angle(a, want);
            float dist = Vector3.Distance(f.pos, tg.pos);
            s.fire = err < 3f && dist < 4500f;
            if (err < 1.5f && dist < 4200f && salvoCd <= 0f && b.SalvoCd <= 0f && b.MainReady01(fc) > 0.7f) { s.dodge = true; salvoCd = 1f; }
            s.altHeld = optScope && G.Time > 4f;
            if (optScope) s.look *= Mathf.Max(1f, 1f / Mathf.Clamp(G.W.scopeFov / 42f, 0.1f, 1f)) * 0.5f;
            if (air && err < 6f) s.fire = true;
            if (!optScope && markCd <= 0f && b.FocusBlue == null && g.Pc.Target == tg && tg.capital) { s.altFire = true; markCd = 8f; }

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

            // helm: close in, then hold the target in the windows, forward of the beam, around 1.0–1.9 km
            Vector3 ff = f.Forward; ff.y = 0f;
            Vector3 to = tg.pos - f.pos; to.y = 0f;
            float rel = ff.sqrMagnitude > 1e-4f && to.sqrMagnitude > 1f ? Vector3.SignedAngle(ff, to, Vector3.up) : 0f;
            float absRel = Mathf.Abs(rel), sgn = Mathf.Sign(rel);
            if (dist > 2000f) s.strafe = absRel > 25f ? sgn : 0f;
            else if (absRel < 50f) s.strafe = -sgn;
            else if (absRel > 90f) s.strafe = sgn;
            float ord = fc.ordered01;
            float wantOrd = dist > 1900f ? 0.8f : dist < 1000f ? 0.25f : 0.45f;
            s.throttle = ord < wantOrd - 0.05f ? 1f : ord > wantOrd + 0.05f ? -1f : 0f;
            return s;
        }

        /// <summary>A captain who lets the guns be laid for him: he looks at the target, at the bow, at another enemy, orders fire by single clicks, now at the ship before
        /// his eyes, and holds the telescope up for a while.</summary>
        static InputState Gaze(Game g, Battle b, InputState s, Ship f, Vector3 origin)
        {
            const float Round = 21f;
            float ph = Mathf.Repeat(b.Time, Round);
            Ship on = b.LayCap, other = null; float od = float.MaxValue;
            for (int i = 0; i < b.Caps.Count; i++)
            {
                Ship o = b.Caps[i].s;
                if (o == on || o.team != Team.Red || !o.alive || o.spawn01 < 1f) continue;
                float a = Vector3.Angle(f.Forward, o.pos - f.pos);
                if (a < od) { od = a; other = o; }
            }
            Vector3 way = f.Forward - Vector3.up * 0.06f;
            if (ph < 7f && on != null) way = Quaternion.Euler(2.5f * Mathf.Sin(b.Time * 0.9f), 7f * Mathf.Sin(b.Time * 0.6f), 0f) * (on.pos - origin);
            else if (ph > 10f && ph < 14f && other != null) way = other.pos - origin;
            way.Normalize();
            Vector3 l = Quaternion.Inverse(f.rot) * way;                 // no further round than the windows go
            float ly = Mathf.Clamp(Mathf.Atan2(l.x, l.z) * Mathf.Rad2Deg, -78f, 78f), lp = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(l.y, -1f, 1f)) * Mathf.Rad2Deg, -14f, 24f);
            way = f.rot * (Quaternion.Euler(-lp, ly, 0f) * Vector3.forward);
            Vector3 v = G.W.aimDir;
            s.altHeld = ph > 15f && ph < 20f;
            float dt = Mathf.Clamp(Time.deltaTime, 1f / 240f, 0.05f);
            Vector2 want = new Vector2(Mathf.DeltaAngle(Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg, Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg), (Mathf.Asin(Mathf.Clamp(way.y, -1f, 1f)) - Mathf.Asin(Mathf.Clamp(v.y, -1f, 1f))) * Mathf.Rad2Deg) * (4.5f * dt);
            if (s.altHeld) want = Vector2.zero;
            hand = Vector2.Lerp(hand, Vector2.ClampMagnitude(want, 110f * dt), 1f - Mathf.Exp(-8f * dt));
            s.look = hand;
            if (!b.AutoFight) s.fire = Mathf.Repeat(ph, 5f) > 3.2f && Mathf.Repeat(ph, 5f) < 3.35f;
            if (b.SalvoCd <= 0f && ph > 6f && ph < 6.1f) s.dodge = true;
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

            if (optMode == "strike" && Strike(ref s, k, b, cs)) return s;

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

        static float awayT; static Vector3 awayDir;

        /// <summary>Attack runs on the weak points of the nearest enemy capital: in with guns and torpedoes, over the top, round again.</summary>
        static bool Strike(ref InputState s, Ship k, Battle b, CraftStatus cs)
        {
            Ship cap = null; float bd = float.MaxValue;
            for (int i = 0; i < b.Caps.Count; i++)
            {
                Ship o = b.Caps[i].s;
                if (o.team != Team.Red || !o.alive || o.spawn01 < 1f || o.subs == null) continue;
                bool any = false;
                for (int j = 0; j < o.subs.Length; j++) any |= o.subs[j].alive;
                float d = Vector3.Distance(o.pos, k.pos);
                if (any && d < bd) { bd = d; cap = o; }
            }
            if (cap == null) return false;
            Subsystem sub = cap.subs[1].alive ? cap.subs[1] : cap.subs[0].alive ? cap.subs[0] : cap.subs[2];
            Vector3 at = cap.ToWorld(sub.localPos);
            float dist = Vector3.Distance(at, k.pos);
            awayT -= Mathf.Clamp(Time.deltaTime, 0f, 0.05f);
            if (awayT > 0f)
            {
                Steer(ref s, k, k.pos + awayDir * 500f);
                s.boost = true;
                return true;
            }
            if (dist < 95f + sub.radius)
            {
                Vector3 up = cap.rot * sub.localUp;
                awayDir = (k.Forward + up * 0.55f).normalized; awayT = 5.5f;
                return true;
            }
            // come in from above the weak point rather than through the ship
            Vector3 n = cap.rot * (sub.kind == SubKind.Engine ? new Vector3(0.35f, 0.3f, -0.9f) : sub.localUp);
            Vector3 aim = dist > 900f ? at + n * Mathf.Min(500f, dist * 0.45f) : at;
            Steer(ref s, k, dist > 900f ? aim : M.Lead(k.pos, k.vel, at, cap.vel, Tables.LaserSpeed));
            float nose = Vector3.Angle(k.Forward, (at - k.pos).normalized);
            s.fire = nose < 4f && dist < 800f;
            s.boost = dist > 1500f;
            if (cs != null && cs.torpedoes > 0 && nose < 7f && dist < 850f && cs.lockTarget == cap && missileCd <= 0f) { s.altFire = true; missileCd = 2f; }
            if (cs != null && cs.missileWarning && dodgeCd <= 0f) { s.dodge = true; dodgeCd = 2.5f; }
            return true;
        }

        /// <summary>Proportional controller: look (deg/frame) that turns aimDir toward a world point, in the aim frame (aimDir, craft up).</summary>
        static void Steer(ref InputState s, Ship k, Vector3 point)
        {
            Vector3 desired = point - k.pos;
            if (desired.sqrMagnitude < 1f) return;
            desired.Normalize();
            Vector3 a = G.W.aimDir;
            Vector3 up = PlayerCtl.HandUp(k);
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
