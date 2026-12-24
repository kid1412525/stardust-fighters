// 星屑ファイターズ — screens and shared UI plumbing, built in code with UI Toolkit.
// Input is polled directly (mouse position against element rectangles, keyboard), so menus do not need an event system.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.InputSystem;

namespace Star
{
    public sealed partial class Ui : IUi
    {
        public static Ui I;

        sealed class Btn
        {
            public VisualElement el; public Label label; public Action act; public bool enabled = true;
            // a line of the settings: the keys left and right step its value (side); a click on the scale or on a word sets it (pick, 0 .. 1 along area)
            public VisualElement area; public Action<int> side; public Action<float> pick; public bool slide;
        }
        Btn held;                                      // a slide the mouse has hold of
        sealed class Tween { public float t, dur, delay; public Action<float> f; public Action done; public bool light; }
        sealed class ToastItem { public Label el; public float t; }

        VisualElement panelRoot, root;
        static StyleFontDefinition fontJp, fontJpMed, fontNum;
        static bool fontsReady;
        Texture2D texVig;

        readonly List<Tween> tweens = new List<Tween>();
        readonly Dictionary<VisualElement, int> showGen = new Dictionary<VisualElement, int>();
        VisualElement hud, overlay, markLayer, hintRoot, warnRoot, toastRoot, radioRoot, bannerRoot, vig, titleRoot, briefRoot, upgradeRoot, pauseRoot, resultRoot, flashEl, fadeEl;
        Label hintLabel, warnLabel, radioWho, radioLine, bannerTitle, bannerSub; VisualElement bannerLine;

        Vector2 mousePanel, lastMouse;
        bool click, mouseMoved;
        float lockT;
        List<Btn> activeList; int sel = -1; Btn hot;
        readonly List<Btn> titleBtns = new List<Btn>(), briefBtns = new List<Btn>(), upBtns = new List<Btn>(), pauseBtns = new List<Btn>(), resultBtns = new List<Btn>(), setBtns = new List<Btn>();
        bool titleOn, briefOn, upOn, pauseOn, resultOn, hudOn, setOn, fading;
        public bool Blocking => titleOn || briefOn || upOn || pauseOn || resultOn || fading;

        float flashT = 9f, flashDur = 1f, flashStr; float hurtV, lowPulse;
        readonly List<ToastItem> toasts = new List<ToastItem>(); readonly Queue<string> toastWait = new Queue<string>(); float toastGap;
        /// <summary>A title card is up: everything else that has something to say waits until it has gone.</summary>
        bool CardUp => bannerT < bannerDur - 0.35f;
        struct RadioMsg { public string who, line; public Team team; }
        readonly Queue<RadioMsg> radioQ = new Queue<RadioMsg>();
        float radioT; string radioFull = ""; bool radioOn, radioCut, hintedOn;
        float bannerT = 9f, bannerDur = 1f, bannerK = 1f, hintK = 1f; bool bannerAlarm, alarmOn;
        Action onEscape, onConfirm;
        int seenFor;

        float PanelW { get { float w = root.resolvedStyle.width; return w > 10f ? w : 1920f; } }
        float PanelH { get { float h = root.resolvedStyle.height; return h > 10f ? h : 1080f; } }

        static readonly Color Cyan = new Color(0.42f, 0.82f, 1f), Red = new Color(1f, 0.40f, 0.30f), Amber = new Color(1f, 0.77f, 0.36f), Pale = new Color(0.86f, 0.94f, 1f);
        static Color TeamCol(Team t) { return t == Team.Blue ? Cyan : Red; }

        public Ui()
        {
            I = this;
            AutoTest.OpenPage = TestPage; Hands.Where = TestWhere;
            texVig = Tex(128, 128, (u, v) => { float dx = (u - 0.5f) * 2f, dy = (v - 0.5f) * 2f; float r = Mathf.Pow(Mathf.Pow(Mathf.Abs(dx), 2.6f) + Mathf.Pow(Mathf.Abs(dy), 2.6f), 1f / 2.6f); float k = Mathf.Clamp01((r - 0.86f) / 0.45f); return new Color(1f, 1f, 1f, k * k * (3f - 2f * k) * 0.92f); });      // gathers in the corners, hardly touches the sides
            GameObject go = new GameObject("Ui");
            go.SetActive(false);
            UnityEngine.Object.DontDestroyOnLoad(go);
            PanelSettings ps = Resources.Load<PanelSettings>("UI/Panel");
            if (ps == null) { ps = ScriptableObject.CreateInstance<PanelSettings>(); ps.themeStyleSheet = Resources.Load<ThemeStyleSheet>("UI/Theme"); }
            ps.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            ps.referenceResolution = new Vector2Int(1920, 1080);
            ps.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            ps.match = 1f;
            ps.sortingOrder = 10;
            UIDocument doc = go.AddComponent<UIDocument>();
            doc.panelSettings = ps;
            go.SetActive(true);
            panelRoot = doc.rootVisualElement;
            if (panelRoot == null) { Debug.LogError("Ui: no root element"); panelRoot = new VisualElement(); }
            panelRoot.pickingMode = PickingMode.Ignore;
            StyleSheet sheet = Resources.Load<StyleSheet>("UI/Main");
            if (sheet != null) panelRoot.styleSheets.Add(sheet); else Debug.LogError("Ui: Resources/UI/Main.uss missing");

            fontJp = MakeFont("Fonts/ZenKakuGothicNew-Bold");
            fontJpMed = MakeFont("Fonts/ZenKakuGothicNew-Medium");
            fontNum = MakeFont("Fonts/Rajdhani-Bold", fontJp);
            fontsReady = true;

            root = E("root", panelRoot);
            root.style.unityFontDefinition = fontJp;
            BuildScope();
            BuildHud();
            hintRoot = E("hint", root); hintLabel = L("", "hint-box", hintRoot); hintRoot.style.display = DisplayStyle.None;
            warnRoot = E("warn", root); warnLabel = L("", "warn-box", warnRoot); warnRoot.style.display = DisplayStyle.None;
            toastRoot = E("toasts", root);
            BuildFilm();
            radioRoot = E("radio", root); radioWho = L("", "radio-who", radioRoot); radioLine = L("", "radio-line", radioRoot); radioRoot.style.display = DisplayStyle.None;
            bannerRoot = E("banner", root);
            bannerTitle = L("", "banner-title", bannerRoot); bannerLine = E("banner-line", bannerRoot); bannerSub = L("", "banner-sub", bannerRoot);
            bannerRoot.style.display = DisplayStyle.None;
            vig = E("fill", root); vig.style.backgroundImage = new StyleBackground(texVig); vig.style.unityBackgroundImageTintColor = new Color(0.85f, 0.06f, 0.04f); vig.style.opacity = 0f;
            titleRoot = E("fill", root); titleRoot.style.display = DisplayStyle.None;
            briefRoot = E("fill dim center", root); briefRoot.style.display = DisplayStyle.None;
            upgradeRoot = E("fill dim center", root); upgradeRoot.style.display = DisplayStyle.None;
            resultRoot = E("fill dim center", root); resultRoot.style.display = DisplayStyle.None;
            pauseRoot = E("fill dim center", root); pauseRoot.style.display = DisplayStyle.None;
            flashEl = E("fill", root); flashEl.style.opacity = 0f;
            fadeEl = E("fill", root); fadeEl.style.backgroundColor = Color.black; fadeEl.style.opacity = 0f; fadeEl.style.display = DisplayStyle.None;
            hud.style.display = DisplayStyle.None;
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-noui") >= 0) root.style.opacity = 0f;      // pictures of the game alone (the icon, the press kit)
        }

        /// <summary>spare: where characters come from that this font does not have.</summary>
        StyleFontDefinition MakeFont(string path, StyleFontDefinition spare = default(StyleFontDefinition))
        {
            Font f = Resources.Load<Font>(path);
            if (f == null) { Debug.LogWarning("Ui: font missing " + path); return new StyleFontDefinition(StyleKeyword.Null); }
            try
            {
                var fa = UnityEngine.TextCore.Text.FontAsset.CreateFontAsset(f, 72, 8, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 2048, 2048, UnityEngine.TextCore.Text.AtlasPopulationMode.Dynamic, true);
                if (fa != null)
                {
                    var sp = spare.value.fontAsset;
                    if (sp != null) fa.fallbackFontAssetTable = new List<UnityEngine.TextCore.Text.FontAsset> { sp };
                    return new StyleFontDefinition(FontDefinition.FromSDFFont(fa));
                }
            }
            catch (Exception e) { Debug.LogWarning("Ui: SDF font failed, using plain font. " + e.Message); }
            return new StyleFontDefinition(FontDefinition.FromFont(f));
        }

        static Texture2D Tex(int w, int h, Func<float, float, Color> f)
        {
            Texture2D t = new Texture2D(w, h, TextureFormat.RGBA32, false, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
            Color[] px = new Color[w * h];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) px[y * w + x] = f((x + 0.5f) / w, (y + 0.5f) / h);
            t.SetPixels(px); t.Apply(false, true);
            return t;
        }

        // ───────────────────────── helpers ─────────────────────────
        static VisualElement E(string cls, VisualElement parent = null)
        {
            VisualElement e = new VisualElement();
            AddCls(e, cls); e.pickingMode = PickingMode.Ignore;
            if (parent != null) parent.Add(e);
            return e;
        }
        /// <summary>Label in the Japanese face. Classes containing "num" use the Latin display face.</summary>
        static Label L(string text, string cls, VisualElement parent = null)
        {
            Label l = new Label(text);
            AddCls(l, cls); l.pickingMode = PickingMode.Ignore;
            if (fontsReady) l.style.unityFontDefinition = (cls != null && (cls.Contains("num") || cls.Contains("logo-en") || cls.Contains("clock-time") || cls.Contains("rank") || cls.Contains("slot-key") || cls.Contains("ms-no"))) ? fontNum : fontJp;
            l.style.unityTextGenerator = TextGeneratorType.Standard;
            if (parent != null) parent.Add(l);
            return l;
        }
        static Label Body(Label l) { l.style.unityFontDefinition = fontJpMed; return l; }
        static void AddCls(VisualElement e, string cls)
        {
            if (string.IsNullOrEmpty(cls)) return;
            if (cls.IndexOf(' ') < 0) { e.AddToClassList(cls); return; }
            string[] parts = cls.Split(' ');
            for (int i = 0; i < parts.Length; i++) if (parts[i].Length > 0) e.AddToClassList(parts[i]);
        }
        static void Move(VisualElement e, float x, float y) { e.style.translate = new Translate(x, y, 0f); }
        static void Zoom(VisualElement e, float s) { e.style.scale = new Scale(new Vector3(s, s, 1f)); }
        static void Sfx(string name, float vol = 1f) { if (G.Audio != null) G.Audio.Sfx(name, vol); }
        static string Clock(float sec) { int s = Mathf.Max(0, (int)sec); return (s / 60).ToString("00") + ":" + (s % 60).ToString("00"); }

        void Tw(float dur, Action<float> f, Action done = null, float delay = 0f)
        {
            tweens.Add(new Tween { dur = Mathf.Max(0.0001f, dur), f = f, done = done, delay = delay });
            if (delay <= 0f) f(0f);
        }
        void Show(VisualElement e, bool on, float dur = 0.22f)
        {
            int gen; showGen.TryGetValue(e, out gen); gen++; showGen[e] = gen;
            float from = on ? 0f : e.resolvedStyle.opacity;
            if (on) { if (e.style.display != DisplayStyle.None) from = e.resolvedStyle.opacity; e.style.display = DisplayStyle.Flex; }
            float to = on ? 1f : 0f;
            Tw(dur, k => { if (showGen[e] == gen) e.style.opacity = Mathf.Lerp(from, to, k); },
                () => { if (showGen[e] == gen && !on) e.style.display = DisplayStyle.None; });
        }
        void Enter(VisualElement e, float delay, float dx, float dy, float dur = 0.45f)
        {
            e.style.opacity = 0f; Move(e, dx, dy);
            Tw(dur, k => { float q = M.EaseOut(k); e.style.opacity = Mathf.Clamp01(k * 1.6f); Move(e, dx * (1f - q), dy * (1f - q)); }, null, delay);
        }
        Btn AddBtn(List<Btn> list, VisualElement parent, string text, string cls, Action act)
        {
            VisualElement e = E(cls, parent);
            Btn b = new Btn { el = e, act = act };
            if (text != null) b.label = L(text, "btn-label", e);
            list.Add(b);
            return b;
        }
        VisualElement Bar(VisualElement parent, out VisualElement fill, string cls = "bar")
        {
            VisualElement b = E(cls, parent);
            fill = E("bar-fill", b);
            return b;
        }
        static void SetBar(VisualElement fill, float v) { fill.style.width = Length.Percent(Mathf.Clamp01(v) * 100f); }

        // ───────────────────────── small notices ─────────────────────────
        public void ScreenFlash(Color c, float strength, float seconds)
        {
            flashEl.style.backgroundColor = c; flashStr = Mathf.Clamp01(strength); flashDur = Mathf.Max(0.05f, seconds); flashT = 0f;
        }
        public void Banner(string title, string subtitle, float seconds = 2.6f, bool alarm = false)
        {
            bannerAlarm = alarm; bannerRoot.EnableInClassList("banner-alarm", alarm);
            bannerTitle.text = title ?? ""; bannerSub.text = subtitle ?? "";
            bannerSub.style.display = string.IsNullOrEmpty(subtitle) ? DisplayStyle.None : DisplayStyle.Flex;
            bannerRoot.style.display = DisplayStyle.Flex;
            bannerT = 0f; bannerDur = Mathf.Max(1f, seconds);
        }
        public void Toast(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (CardUp || toastWait.Count > 0) { if (toastWait.Count < 4 && !toastWait.Contains(text)) toastWait.Enqueue(text); return; }
            PutToast(text);
        }
        void PutToast(string text)
        {
            // said already and still up: it stays a little longer instead of standing there twice
            for (int i = 0; i < toasts.Count; i++) if (toasts[i].el.text == text) { toasts[i].t = Mathf.Min(toasts[i].t, 0.5f); toasts[i].el.style.opacity = 1f; return; }
            while (toasts.Count >= 4) { toasts[0].el.RemoveFromHierarchy(); toasts.RemoveAt(0); }
            var t = new ToastItem { el = L(text, "toast", toastRoot) };
            Enter(t.el, 0f, -30f, 0f, 0.25f);
            toasts.Add(t);
        }
        /// <summary>Breaks a line of Japanese after at most per full-width characters, never leaving closing punctuation at the head of a line.</summary>
        static string Wrap(string s, int per)
        {
            const string Close = "！？。、」〉）…ー";
            if (s.IndexOf('\n') < 0)
            {
                float all = 0f;
                for (int i = 0; i < s.Length; i++) all += s[i] < 0x80 ? 0.55f : 1f;
                if (all <= per) return s;
                if (all <= per * 1.9f)
                {
                    int best = -1; float bestV = 1e9f, x = 0f;
                    for (int i = 0; i < s.Length - 1; i++)
                    {
                        x += s[i] < 0x80 ? 0.55f : 1f;
                        char c = s[i], n = s[i + 1];
                        if (x > per || all - x > per || Close.IndexOf(n) >= 0 || c == '〈' || c == '「' || (c < 0x80 && n < 0x80)) continue;
                        bool stop = c == '。' || c == '！' || c == '？' || c == '　' || c == ' ', pause = c == '、' || c == '〉';
                        // failing that, after a particle: between hiragana and a kanji or katakana the phrase usually turns
                        bool turn = c >= 0x3041 && c <= 0x309F && !(n >= 0x3041 && n <= 0x309F);
                        float v = Mathf.Abs(x - all * 0.5f) + (stop ? 0f : pause ? 2.5f : turn ? 4f : 12f);
                        if (v < bestV) { bestV = v; best = i; }
                    }
                    if (best >= 0) return s.Substring(0, best + 1).TrimEnd(' ', '　') + "\n" + s.Substring(best + 1).TrimStart(' ', '　');
                }
            }
            var sb = new System.Text.StringBuilder(s.Length + 4);
            float w = 0f;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                float cw = c < 0x80 ? 0.55f : 1f;
                if (c == '\n') { sb.Append(c); w = 0f; continue; }
                if (w + cw > per && Close.IndexOf(c) < 0) { sb.Append('\n'); w = 0f; if (c == ' ' || c == '　') continue; }
                sb.Append(c); w += cw;
            }
            return sb.ToString();
        }
        string hintRaw;
        public void Hint(string textOrNull)
        {
            hintRaw = textOrNull;
            if (string.IsNullOrEmpty(textOrNull)) { hintRoot.style.display = DisplayStyle.None; return; }
            string shown = Prompt.Text(textOrNull);
            if (hintLabel.text != shown) { hintLabel.text = shown; Enter(hintLabel, 0f, 0f, 12f, 0.3f); }
            hintRoot.style.display = DisplayStyle.Flex;
        }
        public void Radio(string speaker, string line, Team team)
        {
            if (string.IsNullOrEmpty(line)) return;
            // the battle is decided: what was still waiting to be said does not matter any more
            bool over = Game.I != null && Game.I.B.Over;
            if (over && !radioCut) { radioQ.Clear(); if (radioOn) radioT = 1e3f; }
            radioCut = over;
            if (radioQ.Count >= 3) return;
            radioQ.Enqueue(new RadioMsg { who = speaker ?? "", line = line, team = team });
        }
        // the next page takes keys and clicks as soon as it begins to appear; a new fade may then start from wherever the old one is
        bool covering; float fadeA, settleT; int fadeGen, settle;
        public void Fade(Action onCovered, Action onDone)
        {
            int gen = ++fadeGen; float from = fadeA;
            fading = covering = true;
            fadeEl.style.display = DisplayStyle.Flex;
            Tw(0.45f, k => { if (gen == fadeGen) fadeEl.style.opacity = fadeA = Mathf.Lerp(from, 1f, k); }, () =>
            {
                try { if (onCovered != null) onCovered(); } catch (Exception e) { Debug.LogException(e); }
                covering = false; settle = 3; settleT = 0f;
                Tw(0.6f, k => { if (gen == fadeGen) fadeEl.style.opacity = fadeA = 1f - k; }, () =>
                {
                    if (gen != fadeGen) return;
                    fadeEl.style.display = DisplayStyle.None; fading = false;
                    try { if (onDone != null) onDone(); } catch (Exception e) { Debug.LogException(e); }
                }, 0.10f);
                tweens[tweens.Count - 1].light = true;
            });
        }

        // ───────────────────────── frame ─────────────────────────
        public void Tick(float udt)
        {
            if (Prompt.Tick() && !string.IsNullOrEmpty(hintRaw)) hintLabel.text = Prompt.Text(hintRaw);
            click = false; mouseMoved = false;
            Mouse ms = Mouse.current;
            bool haveMouse = ms != null && panelRoot.panel != null;
            if (haveMouse)
            {
                Vector2 sp = ms.position.ReadValue();
                mousePanel = new Vector2(sp.x / Mathf.Max(1, Screen.width) * PanelW, (1f - sp.y / Mathf.Max(1, Screen.height)) * PanelH);
                click = ms.leftButton.wasPressedThisFrame;
                if ((mousePanel - lastMouse).sqrMagnitude > 1f) { mouseMoved = true; lastMouse = mousePanel; }
            }
            if (lockT > 0f) lockT -= udt;

            // what was just built is drawn for the first time in the dark: it grows light only when three frames have come on time
            if (settle > 0)
            {
                settleT += udt; settle = Time.unscaledDeltaTime < 0.025f ? settle - 1 : 3;
                if (settleT > 0.8f) settle = 0;
            }
            for (int i = 0; i < tweens.Count; i++)
            {
                Tween t = tweens[i];
                if (t.light && settle > 0) continue;
                if (t.delay > 0f) { t.delay -= udt; if (t.delay > 0f) continue; t.f(0f); continue; }
                t.t += udt;
                float k = Mathf.Clamp01(t.t / t.dur);
                t.f(k);
                if (k >= 1f) { tweens.RemoveAt(i); i--; if (t.done != null) t.done(); }
            }

            // screens the game leaves without telling us (automated runs)
            GameState st = G.Game != null ? G.Game.State : GameState.Title;
            // (only once the game has actually been in the matching state, so a screen shown early is not dropped)
            if (briefOn) { if (st == GameState.Briefing) seenFor |= 1; else if ((seenFor & 1) != 0) HideBriefing(); } else seenFor &= ~1;
            if (resultOn) { if (st == GameState.Result) seenFor |= 2; else if ((seenFor & 2) != 0) HideResult(); } else seenFor &= ~2;
            if (upOn) { if (st == GameState.Choosing) seenFor |= 4; else if ((seenFor & 4) != 0) HideUpgradeChoice(); } else seenFor &= ~4;
            if (pauseOn) { if (st == GameState.Paused) seenFor |= 8; else if ((seenFor & 8) != 0) HidePause(); } else seenFor &= ~8;

            TickButtons();
            if (hudOn) TickHud(udt);
            TickFilm(udt);

            // toasts
            toastGap -= udt;
            if (!hudOn) toastWait.Clear();
            else if (toastWait.Count > 0 && !CardUp && toastGap <= 0f) { PutToast(toastWait.Dequeue()); toastGap = 0.45f; }
            for (int i = toasts.Count - 1; i >= 0; i--)
            {
                toasts[i].t += udt;
                if (toasts[i].t > 3.4f) { toasts[i].el.RemoveFromHierarchy(); toasts.RemoveAt(i); }
                else if (toasts[i].t > 2.9f) toasts[i].el.style.opacity = 1f - (toasts[i].t - 2.9f) / 0.5f;
            }
            // radio
            if (radioOn)
            {
                radioT += udt;
                int n = Mathf.Min(radioFull.Length, (int)(radioT * 46f));
                if (radioLine.text.Length != n) radioLine.text = radioFull.Substring(0, n);
                float life = 2.4f + radioFull.Length * 0.075f;
                if (radioT > life) { radioOn = false; Show(radioRoot, false, 0.3f); }
            }
            else if (radioQ.Count > 0 && hudOn && !Blocking && !CardUp)
            {
                var m = radioQ.Dequeue();
                radioWho.text = m.who; radioWho.style.color = TeamCol(m.team);
                radioRoot.style.borderLeftColor = TeamCol(m.team);
                radioFull = Wrap(m.line, bridgeOn ? 23 : 25); radioLine.text = ""; radioT = 0f; radioOn = true;
                Show(radioRoot, true, 0.15f);
            }
            if (!hudOn) { if (radioOn) { radioOn = false; radioRoot.style.display = DisplayStyle.None; } radioQ.Clear(); }
            bool hinted = hintRoot.style.display == DisplayStyle.Flex && !CardUp && !Gfx.Film;
            if (hinted != hintedOn) { hintedOn = hinted; root.EnableInClassList("hinted", hinted); }              // (on the bridge the advice stands at the top: the radio makes room)
            hintRoot.style.opacity = hintK = Mathf.MoveTowards(hintK, CardUp || hallOn || (hs != null && hs.orderOpen) ? 0f : 1f, udt / 0.2f);
            // banner
            if (bannerT < bannerDur)
            {
                bannerT += udt;
                float a = Mathf.Clamp01(bannerT / 0.35f) * Mathf.Clamp01((bannerDur - bannerT) / 0.5f);
                bannerK = Mathf.MoveTowards(bannerK, hs != null && hs.orderOpen ? 0f : 1f, udt / 0.12f);      // (the wheel has the screen to itself)
                bannerRoot.style.opacity = a * bannerK;
                float open = M.EaseOut(Mathf.Clamp01(bannerT / 0.6f));
                bannerLine.style.width = (bannerAlarm ? 560f : 760f) * open;
                bannerTitle.style.letterSpacing = bannerAlarm ? Mathf.Lerp(24f, 8f, open) : Mathf.Lerp(40f, 14f, open);
                if (bannerT >= bannerDur) bannerRoot.style.display = DisplayStyle.None;
            }
            bool al = bannerAlarm && bannerT < bannerDur;
            if (al != alarmOn) { alarmOn = al; root.EnableInClassList("alarmed", al); }           // (warnings and kills make room below it)
            // flash + damage vignette
            if (flashT < flashDur)
            {
                flashT += udt;
                float k = 1f - Mathf.Clamp01(flashT / flashDur);
                flashEl.style.opacity = flashStr * k * k;
            }
            else flashEl.style.opacity = 0f;
            hurtV = Mathf.MoveTowards(hurtV, 0f, udt * 1.6f);
            if (Gfx.Film) hurtV = 0f;                              // the last shot is a picture, not a warning
            float lowA = lowHull && hudOn && !Gfx.Film ? 0.15f + 0.06f * Mathf.Sin(Time.unscaledTime * 4.2f) : 0f;
            lowPulse = M.Damp(lowPulse, lowA, 6f, udt);
            vig.style.opacity = Mathf.Clamp01(Mathf.Max(hurtV * 0.21f, lowPulse));      // a warning at the edges, never a red curtain

            // cursor: locked while flying / commanding with a real mouse
            bool aiming = hudOn && !Blocking && st == GameState.Playing;
            bool realMouse = !AutoTest.Enabled && (G.Input == null || G.Input.Override == null);
            if (realMouse)
            {
                var want = aiming ? CursorLockMode.Locked : CursorLockMode.None;
                if (UnityEngine.Cursor.lockState != want) UnityEngine.Cursor.lockState = want;
                UnityEngine.Cursor.visible = !aiming;
            }
        }

        // ───────────────────────── polled buttons ─────────────────────────
        /// <summary>How far along an element the mouse is, 0 .. 1.</summary>
        float Along(VisualElement e) { Rect r = e.worldBound; return Mathf.Clamp01((mousePanel.x - r.x) / Mathf.Max(1f, r.width)); }
        bool Inside(VisualElement e) { Rect r = e.worldBound; return mousePanel.x > r.xMin - 14f && mousePanel.x < r.xMax + 14f; }
        bool Pressed(Key k) { Keyboard kb = Keyboard.current; return kb != null && kb[k].wasPressedThisFrame; }

        void TickButtons()
        {
            List<Btn> list = setOn ? setBtns : helpOn ? helpBtns : pauseOn ? pauseBtns : resultOn ? resultBtns : upOn ? upBtns : briefOn ? briefBtns : titleOn ? titleBtns : null;
            if (covering) list = null;
            if (list != activeList)
            {
                if (hot != null) hot.el.RemoveFromClassList("hover");
                hot = null; sel = -1; activeList = list; lockT = list == resultBtns ? 1.1f : 0.25f;            // (the salvo key is still going when the result comes up)
            }
            if (list == null || list.Count == 0) return;
            Mouse ms = Mouse.current;
            if (held != null)
            {
                if (ms != null && ms.leftButton.isPressed && list == setBtns) { held.pick(Along(held.area)); return; }
                held = null;
            }
            Btn over = null;
            for (int i = 0; i < list.Count; i++)
            {
                Btn b = list[i];
                if (!b.enabled || b.el.panel == null) continue;
                if (b.el.worldBound.Contains(mousePanel)) { over = b; if (mouseMoved) sel = i; }
            }
            int move = 0;
            if (Pressed(Key.DownArrow) || Pressed(Key.S)) move = 1;
            if (Pressed(Key.UpArrow) || Pressed(Key.W)) move = -1;
            Gamepad gp = Gamepad.current;
            if (gp != null)
            {
                if (gp.dpad.down.wasPressedThisFrame || gp.leftStick.down.wasPressedThisFrame || (upOn && (gp.dpad.right.wasPressedThisFrame || gp.leftStick.right.wasPressedThisFrame))) move = 1;
                if (gp.dpad.up.wasPressedThisFrame || gp.leftStick.up.wasPressedThisFrame || (upOn && (gp.dpad.left.wasPressedThisFrame || gp.leftStick.left.wasPressedThisFrame))) move = -1;
            }
            if (upOn && !setOn) { if (Pressed(Key.RightArrow) || Pressed(Key.D)) move = 1; if (Pressed(Key.LeftArrow) || Pressed(Key.A)) move = -1; }
            int side = 0;
            if (!upOn || setOn)
            {
                if (Pressed(Key.RightArrow) || Pressed(Key.D) || (gp != null && (gp.dpad.right.wasPressedThisFrame || gp.leftStick.right.wasPressedThisFrame))) side = 1;
                if (Pressed(Key.LeftArrow) || Pressed(Key.A) || (gp != null && (gp.dpad.left.wasPressedThisFrame || gp.leftStick.left.wasPressedThisFrame))) side = -1;
                if (side != 0 && move == 0 && sel >= 0 && sel < list.Count && list[sel].side == null && list[sel].el.ClassListContains("tbtn")) { move = side; side = 0; }      // the row at the foot of the title
            }
            if (move != 0)
            {
                int n = list.Count, s = sel;
                for (int k = 0; k < n; k++) { s = ((s + move) % n + n) % n; if (list[s].enabled) break; }
                sel = s; Sfx(Snd.UiMove, 0.6f);
            }
            Btn cur = sel >= 0 && sel < list.Count ? list[sel] : null;
            if (cur != hot)
            {
                if (hot != null) hot.el.RemoveFromClassList("hover");
                hot = cur;
                if (hot != null) { hot.el.AddToClassList("hover"); if (mouseMoved) Sfx(Snd.UiMove, 0.4f); }
            }
            if (lockT > 0f) return;
            bool enter = Pressed(Key.Enter) || Pressed(Key.Space) || (gp != null && gp.buttonSouth.wasPressedThisFrame), esc = Pressed(Key.Escape) || (gp != null && gp.buttonEast.wasPressedThisFrame);
            if (side != 0 && cur != null && cur.side != null) { cur.side(side); Sfx(Snd.UiMove, 0.6f); }
            else if (click && over != null && over.enabled && over.pick != null && Inside(over.area)) { Sfx(Snd.UiClick, 0.7f); over.pick(Along(over.area)); if (over.slide) held = over; }
            else if (click && over != null && over.enabled) { if (over.act != null) { Sfx(Snd.UiClick); lockT = 0.2f; over.act(); } }
            else if (enter && cur != null && cur.enabled) { if (cur.act != null) { Sfx(Snd.UiClick); lockT = 0.2f; cur.act(); } }
            else if (enter && cur == null && onConfirm != null && !setOn) { Sfx(Snd.UiConfirm); lockT = 0.2f; onConfirm(); }
            else if (esc && onEscape != null) { Sfx(Snd.UiBack); lockT = 0.25f; onEscape(); }
        }
    }
}
