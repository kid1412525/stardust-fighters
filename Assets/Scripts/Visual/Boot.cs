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

                Mats.Init();
                Gfx.Init();
                G.Fx = fx = new Fx();
                G.Ui = ui = new Ui();
                views = new Views();
                G.Audio = new AudioMan();
                G.Shots = new Shots();
                G.Craft = new SmallCraft();
                G.Game = new Game();
                G.Game.Init();
                AutoTest.Init();
                if (G.Save != null && G.Save.Settings != null) ApplySettings(G.Save.Settings, true);
                ready = true;
            }
            catch (System.Exception e)
            {
                Debug.LogError("[Stardust] boot failed: " + e);
            }
        }

        public static void ApplySettings(Settings s, bool screen)
        {
            Gfx.ApplyQuality(Mathf.Clamp(s.quality, 0, 2));
            Gfx.ShakeScale = s.screenShake ? 1f : 0f;
            if (screen && !Application.isEditor && !AutoTest.Enabled && Screen.fullScreen != s.fullscreen)
            {
                if (s.fullscreen) Screen.SetResolution(Display.main.systemWidth, Display.main.systemHeight, FullScreenMode.FullScreenWindow);
                else Screen.SetResolution(1600, 900, FullScreenMode.Windowed);
            }
        }

        void Update()
        {
            if (!ready) return;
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
            int want = G.Game.State == GameState.Title ? 5 : Mathf.Clamp(G.W.mission, 0, 4);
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
            long t4 = sw.ElapsedTicks;
            try { ui.Tick(udt); } catch (System.Exception e) { Report("ui", e); }
            msViews += t2 - t1; msFx += t4 - t3; msUi += sw.ElapsedTicks - t4; perfFrames++; perfT += udt;
            if (perfT >= 5f)
            {
                // autotest only: where the frame goes (CPU, ms per frame) and how much the effects are carrying
                if (AutoTest.Enabled)
                {
                    double k = 1000.0 / System.Diagnostics.Stopwatch.Frequency / Mathf.Max(1, perfFrames);
                    Debug.Log("[Perf] fps=" + (perfFrames / perfT).ToString("F0") + " game=" + (msGame * k).ToString("F2") + " views=" + (msViews * k).ToString("F2") +
                              " fx=" + (msFx * k).ToString("F2") + " ui=" + (msUi * k).ToString("F2") + " " + fx.Stats());
                }
                msGame = msViews = msFx = msUi = 0; perfFrames = 0; perfT = 0f;
            }
            try { if (G.Audio != null) G.Audio.Tick(udt); } catch (System.Exception e) { Report("audio", e); }
        }

        static int reported;
        static void Report(string where, System.Exception e)
        {
            if (reported++ < 30) Debug.LogError("[Stardust] " + where + ": " + e);
        }
    }
}
