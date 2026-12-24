using UnityEngine;

namespace Star
{
    /// <summary>Entry point. The scene is empty: everything is created here, then driven from one Update.</summary>
    public sealed class Boot : MonoBehaviour
    {
        Fx fx; Ui ui; Views views;
        bool ready;
        int backdrop = -1;
        readonly System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
        long msGame, msViews, msFx, msUi; int perfFrames; float perfT;
        readonly FrameTiming[] ft = new FrameTiming[20];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Launch()
        {
            if (FindAnyObjectByType<Boot>() != null) return;
            var go = new GameObject("Stardust");
            DontDestroyOnLoad(go);
            go.AddComponent<Boot>();
        }

        void Awake()
        {
            QualitySettings.vSyncCount = 1;
            Application.targetFrameRate = 120;
            try
            {
                // Silence first: -mute (and every automated run unless -sound is given) plays no audio at all.
                string cl = System.Environment.CommandLine ?? "";
                bool auto = cl.Contains("-autotest");
                if (cl.Contains("-mute") || (auto && !cl.Contains("-sound"))) AudioListener.volume = 0f;

                // automated runs are capped so the machine stays usable (-uncapped for performance measurements)
                if (auto && !cl.Contains("-uncapped")) { QualitySettings.vSyncCount = 0; Application.targetFrameRate = 60; }

                Warm.Init();
                Mats.Init();
                Gfx.Init();
                SeatCam.Init();
                new Cockpit();
                new Bridge();
                new LaunchBay();
                new KillCam();
                G.Fx = fx = new Fx();
                G.Ui = ui = new Ui();
                views = new Views();
                G.HullRay = views.HullRay;
                G.Audio = new AudioMan();
                G.Shots = new Shots();
                G.Craft = new SmallCraft();
                G.Game = new Game();
                G.Game.Init();
                AutoTest.Init();
                if (AutoTest.Quality >= 0 && G.Save != null) G.Save.Settings.quality = AutoTest.Quality;
                var own = G.Save as Save;
                if (own != null && own.Fresh && !AutoTest.Enabled)
                {
                    string chip = SystemInfo.graphicsDeviceName ?? "";
                    if ((chip.Contains("Intel") && !chip.Contains("Arc")) || (SystemInfo.graphicsMemorySize > 0 && SystemInfo.graphicsMemorySize < 2200)) own.Settings.quality = 1;
                }
                if (G.Save != null && G.Save.Settings != null) ApplySettings(G.Save.Settings, true);
                ready = true;
                ModelLib.Ahead();
            }
            catch (System.Exception e)
            {
                Debug.LogError("[Stardust] boot failed: " + e);
            }
        }

        /// <summary>The picture is at its smallest and still comes late: one step down in quality, and the player is told.</summary>
        public static void Lower()
        {
            if (AutoTest.Enabled || G.Save == null || G.Save.Settings.quality <= 0) return;
            G.Save.Settings.quality--;
            ApplySettings(G.Save.Settings, false);
            G.Ui?.Toast("動作が重いため、画質を「" + (G.Save.Settings.quality == 1 ? "中" : "低") + "」に下げました");
        }
        static int quality = -1;
        static double shownHz; float hzT;
        static readonly int testSky = Gfx.ArgInt("-sky", -1);
        public static void ApplySettings(Settings s, bool screen)
        {
            int q = Mathf.Clamp(s.quality, 0, 2);
            if (q != quality) { quality = q; Gfx.ApplyQuality(q); Warm.For(q); }
            Gfx.ShakeScale = s.screenShake ? 1f : 0f;
            if (!AutoTest.Enabled)
            {
                // whole refreshes per frame keep the picture free of tearing: every second one of a 120 Hz display makes 60
                double hz = Screen.currentResolution.refreshRateRatio.value; shownHz = hz;
                // 144 and 165 Hz have no whole divisor for 60: every second refresh (72, 82) looks steadier than frames that stand two and three refreshes by turns
                int n = s.frameCap > 0 && hz > s.frameCap * 1.05 ? Mathf.Clamp((int)System.Math.Floor(hz / (s.frameCap * 0.95)), 1, 6) : 1;
                bool even = s.frameCap <= 0 || hz <= s.frameCap * 1.45;
                if (!even) even = hz / n <= s.frameCap * 1.45;
                QualitySettings.vSyncCount = even ? n : 0;
                Application.targetFrameRate = even ? -1 : s.frameCap;
            }
            if (screen && !Application.isEditor && !AutoTest.Enabled && Screen.fullScreen != s.fullscreen)
            {
                if (s.fullscreen) Screen.SetResolution(Display.main.systemWidth, Display.main.systemHeight, FullScreenMode.FullScreenWindow);
                else { int w = Mathf.Min(1600, Mathf.Min(Display.main.systemWidth * 5 / 6, Display.main.systemHeight * 4 / 3)); Screen.SetResolution(w, w * 9 / 16, FullScreenMode.Windowed); }
            }
        }

        void Update()
        {
            if (!ready) return;
            Warm.Tick();
            ModelLib.Tick();
            // moved to another display, or the display changed its rate to save power: the frames are divided anew
            if ((hzT += Time.unscaledDeltaTime) > 1f)
            {
                hzT = 0f;
                if (!AutoTest.Enabled && G.Save != null && System.Math.Abs(Screen.currentResolution.refreshRateRatio.value - shownHz) > 1.0) ApplySettings(G.Save.Settings, false);
            }
            float udt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            fx.TickTime(udt);
            GameState st = G.Game.State;
            bool paused = st == GameState.Paused;
            float speed = AutoTest.Enabled ? Mathf.Max(0.1f, AutoTest.Speed) : 1f;
            float dt = paused ? 0f : udt * G.TimeScale * speed;
            Time.timeScale = paused ? 0f : Mathf.Clamp(G.TimeScale * speed, 0.01f, 20f);      // trails follow slow motion

            // One failing system must not take the others down with it.
            int steps = speed > 1.01f ? Mathf.Clamp(Mathf.CeilToInt(dt / 0.034f), 1, 8) : 1;   // sub-steps only for sped-up test runs (input is polled per step)
            for (int i = 0; i < steps; i++)
                { long t0 = sw.ElapsedTicks; try { G.Game.Tick(dt / steps, udt / steps); } catch (System.Exception e) { Report("game", e); } msGame += sw.ElapsedTicks - t0; }
            try { AutoTest.Tick(udt); } catch (System.Exception e) { Report("autotest", e); }

            // backdrop follows the mission (title has its own); swapped while the fade covers the screen
            int want = G.Game.State == GameState.Title ? 5 : Mathf.Clamp(G.Game.State == GameState.Briefing && Game.I != null ? Game.I.Mission : G.W.mission, 0, 4);
            if (testSky >= 0) want = testSky;
            if (want != backdrop)
            {
                backdrop = want;
                try { Gfx.SetBackdrop(want); fx.ClearAll(); } catch (System.Exception e) { Report("backdrop", e); }
            }

            long t1 = sw.ElapsedTicks;
            try { views.Tick(dt); } catch (System.Exception e) { Report("views", e); }
            long t2 = sw.ElapsedTicks;
            try { Gfx.Tick(dt, udt); } catch (System.Exception e) { Report("gfx", e); }
            long t3 = sw.ElapsedTicks;
            try { fx.Tick(dt); } catch (System.Exception e) { Report("fx", e); }
            try { KillCam.I?.Tick(udt); } catch (System.Exception e) { Report("telescope", e); }
            long t4 = sw.ElapsedTicks;
            try { ui.Tick(udt); } catch (System.Exception e) { Report("ui", e); }
            msViews += t2 - t1; msFx += t4 - t3; msUi += sw.ElapsedTicks - t4; perfFrames++; perfT += udt;
            if (perfT >= 5f)
            {
                // autotest only: where the frame goes (CPU, ms per frame) and how much the effects are carrying
                if (AutoTest.Enabled)
                {
                    double k = 1000.0 / System.Diagnostics.Stopwatch.Frequency / Mathf.Max(1, perfFrames);
                    FrameTimingManager.CaptureFrameTimings();
                    uint nt = FrameTimingManager.GetLatestTimings((uint)ft.Length, ft);
                    double gpu = 0; for (int i = 0; i < nt; i++) gpu += ft[i].gpuFrameTime; if (nt > 0) gpu /= nt;
                    Debug.Log("[Perf] fps=" + (perfFrames / perfT).ToString("F0") + " gpu=" + gpu.ToString("F1") + " scale=" + Gfx.RenderScale.ToString("F2") + " game=" + (msGame * k).ToString("F2") + " views=" + (msViews * k).ToString("F2") +
                              " fx=" + (msFx * k).ToString("F2") + " ui=" + (msUi * k).ToString("F2") + " " + fx.Stats());
                }
                msGame = msViews = msFx = msUi = 0; perfFrames = 0; perfT = 0f;
            }
            try { if (G.Audio != null) G.Audio.Tick(udt); } catch (System.Exception e) { Report("audio", e); }
        }

        void OnApplicationFocus(bool focus) { if (!focus && ready && !AutoTest.Enabled) Game.I?.FocusLost(); }
        void OnApplicationQuit() { Warm.Quit(); if (ready) Game.I?.Quit(); }

        static int reported;
        static void Report(string where, System.Exception e)
        {
            if (reported++ < 30) Debug.LogError("[Stardust] " + where + ": " + e);
        }
    }
}
