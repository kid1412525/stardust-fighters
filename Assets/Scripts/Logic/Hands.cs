// Test only (-autotest -hands): the game worked the way a person does it. A mouse, a keyboard and later a gamepad are plugged into the Input System, moved and
// pressed, and after every action it is looked up whether the game did what was meant. No bot, no page that goes on by itself, the save of a new player.
//   -handsfrom <n>   begin with part n: 1 title and settings, 2 the bridge, 3 the fighter, 4 pause, 5 keyboard only (win, reward, defeat), 6 gamepad
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Star
{
    public static class Hands
    {
        public static bool On { get; private set; }
        /// <summary>Set by the interface: where something on the open page stands (pixels of the screen, y up). z: 1 can be pressed, 0 locked, -1 not there.
        /// Asked for by the words on it or as "#n", the n-th; along: 0 .. 1 along the scale of a line of the settings, less than 0 = its middle.</summary>
        public static Func<string, float, Vector3> Where;

        static Keyboard kb; static Mouse ms; static Gamepad pad;
        static KeyboardState ks; static MouseState mst; static GamepadState gs;
        static Vector2 at, hand;
        static readonly Stack<IEnumerator> doing = new Stack<IEnumerator>();
        static float wait, dt; static bool met, keep;
        static int from, good, bad;

        static Battle B { get { return Game.I.B; } }
        static PlayerCtl Pc { get { return Game.I.Pc; } }
        static World W { get { return G.W; } }
        static Settings Set { get { return G.Save.Settings; } }
        static GameState State { get { return Game.I.State; } }

        // ═════════════════════════════ the devices ═════════════════════════════
        public static void Init(int part)
        {
            On = true; from = part;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;           // the window of a test lies behind the others
            foreach (InputDevice d in InputSystem.devices.ToArray()) Unplug(d);
            InputSystem.onDeviceChange += (d, c) => { if (c == InputDeviceChange.Added) Unplug(d); };
            kb = InputSystem.AddDevice<Keyboard>("HandsKeyboard"); ms = InputSystem.AddDevice<Mouse>("HandsMouse");
            at = new Vector2(Screen.width * 0.62f, Screen.height * 0.4f);
            doing.Push(All());
        }
        /// <summary>The real devices of this computer have no say in the test.</summary>
        static void Unplug(InputDevice d)
        {
            if (d.name.StartsWith("Hands") || !(d is Keyboard || d is Pointer || d is Gamepad || d is Joystick)) return;
            InputSystem.DisableDevice(d);
        }

        public static void Tick(float udt)
        {
            if (!On) return;
            dt = Mathf.Clamp(udt, 1e-4f, 0.05f);
            if (keep) Keep();
            if (wait > 0f) wait -= dt; else Step();
            kb.MakeCurrent(); ms.MakeCurrent(); if (pad != null) pad.MakeCurrent();
            mst.position = at;
            InputSystem.QueueStateEvent(kb, ks); InputSystem.QueueStateEvent(ms, mst);
            if (pad != null) InputSystem.QueueStateEvent(pad, gs);
            mst.delta = mst.scroll = Vector2.zero;
        }

        static void Step()
        {
            while (doing.Count > 0)
            {
                IEnumerator e = doing.Peek(); bool more;
                try { more = e.MoveNext(); }
                catch (Exception x) { Check("a step of the test ran through", false, x.ToString()); doing.Pop(); Let(); continue; }
                if (!more) { doing.Pop(); continue; }
                IEnumerator inner = e.Current as IEnumerator;
                if (inner != null) { doing.Push(inner); continue; }
                if (e.Current is float) wait = (float)e.Current;
                return;
            }
            On = false;
            Debug.Log("[Hands] END " + good + " ok, " + bad + " FAILED");
            AutoTest.End("hands");
        }

        static void Check(string what, bool ok, string detail = null)
        {
            if (ok) good++; else bad++;
            Debug.Log("[Hands] " + (ok ? "ok      " : "FAILED  ") + what + (detail != null ? "   (" + detail + ")" : ""));
            if (!ok) AutoTest.Snap("FAILED_" + bad.ToString("00"));
        }
        static void Snap(string name) { AutoTest.Snap(name); }
        static string N(float v) { return v.ToString("0.##"); }

        /// <summary>The enemy lasts until the test is through with him; the flagship likewise.</summary>
        static void Keep()
        {
            if (State != GameState.Playing || !B.Active) return;
            for (int i = 0; i < B.Caps.Count; i++) { Ship s = B.Caps[i].s; if (s.alive) s.hull = Mathf.Max(s.hull, s.maxHull * 0.55f); }
        }

        // ═════════════════════════════ what hands do ═════════════════════════════
        static IEnumerator Until(Func<bool> f, float max) { float t = 0f; while (!(met = f()) && t < max) { t += dt; yield return null; } }

        static void Press(Key k, bool down) { ks.Set(k, down); }
        static void Press(MouseButton b, bool down) { mst = mst.WithButton(b, down); }
        static void Press(GamepadButton b, bool down) { gs = gs.WithButton(b, down); }
        static void Let() { ks = new KeyboardState(); mst = new MouseState { position = at }; gs = new GamepadState(); hand = Vector2.zero; }
        static IEnumerator Tap(Key k, float s = 0.08f) { Press(k, true); yield return s; Press(k, false); yield return 0.06f; }
        static IEnumerator Tap(MouseButton b, float s = 0.08f) { Press(b, true); yield return s; Press(b, false); yield return 0.06f; }
        static IEnumerator Tap(GamepadButton b, float s = 0.08f) { Press(b, true); yield return s; Press(b, false); yield return 0.06f; }
        static IEnumerator Hold(Key k, float s) { Press(k, true); yield return s; Press(k, false); yield return null; }

        /// <summary>Sets off and arrives gently.</summary>
        static IEnumerator Go(Func<Vector2> to, float seconds)
        {
            Vector2 a = at; float t = 0f;
            while (t < seconds)
            {
                t += dt; float k = Mathf.Clamp01(t / seconds); k = k * k * (3f - 2f * k);
                Vector2 n = Vector2.Lerp(a, to(), k); mst.delta += n - at; at = n;
                yield return null;
            }
        }
        /// <summary>The mouse pushed over the table by so many counts.</summary>
        static IEnumerator Swipe(Vector2 counts, float seconds)
        {
            float t = 0f, was = 0f;
            while (t < seconds)
            {
                t += dt; float k = Mathf.Clamp01(t / seconds); k = k * k * (3f - 2f * k);
                mst.delta += counts * (k - was); was = k;
                yield return null;
            }
        }
        static IEnumerator Wheel(int notches) { for (int i = 0; i < Mathf.Abs(notches); i++) { mst.scroll = new Vector2(0f, Mathf.Sign(notches)); yield return 0.09f; } }

        static IEnumerator Point(string what, float along = -1f)
        {
            yield return Until(() => Where(what, along).z >= 0f, 2.5f);
            if (!met) { Check("〔" + what + "〕 is on the page", false); yield break; }
            yield return Go(() => Where(what, along), 0.4f);
            yield return 0.1f;
            met = true;
        }
        static IEnumerator Click(string what, float along = -1f)
        {
            yield return Point(what, along);
            if (met) yield return Tap(MouseButton.Left);
        }
        static IEnumerator Drag(string what, float a, float b)
        {
            yield return Point(what, a);
            if (!met) yield break;
            Press(MouseButton.Left, true); yield return 0.1f;
            yield return Go(() => Where(what, b), 0.6f);
            yield return 0.1f;
            Press(MouseButton.Left, false); yield return 0.1f;
        }

        static float Yaw(Vector3 v) { return Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg; }
        static float Pitch(Vector3 v) { return Mathf.Asin(Mathf.Clamp(v.normalized.y, -1f, 1f)) * Mathf.Rad2Deg; }
        static Vector3 Eye { get { return G.Cam.transform.position; } }

        /// <summary>Turns by so many degrees this frame, with a hand that has weight.</summary>
        static void Turn(Vector2 deg)
        {
            hand = Vector2.Lerp(hand, Vector2.ClampMagnitude(deg, 160f * dt), 1f - Mathf.Exp(-14f * dt));
            mst.delta += new Vector2(hand.x, hand.y * (Set.invertY ? -1f : 1f)) / (0.1f * Set.sensitivity);
        }
        /// <summary>On the bridge: the sight goes to a point of the world and stays on it.</summary>
        static IEnumerator Follow(Func<Vector3> point, float seconds)
        {
            float t = 0f; hand = Vector2.zero;
            while (t < seconds && State == GameState.Playing)
            {
                t += dt; Vector3 to = point() - Eye;
                Turn(new Vector2(Mathf.DeltaAngle(Yaw(W.aimDir), Yaw(to)), Pitch(to) - Pitch(W.aimDir)) * Mathf.Min(1f, 7f * dt));
                yield return null;
            }
        }
        /// <summary>In the air: does what the bot would do, but with the hands.</summary>
        static void Fly(bool home)
        {
            InputState s = AutoTest.Head(home);
            Turn(s.look);
            Press(Key.W, s.throttle > 0.3f); Press(Key.S, s.throttle < -0.3f); Press(Key.D, s.strafe > 0.3f); Press(Key.A, s.strafe < -0.3f);
            Press(Key.LeftShift, s.boost); Press(Key.Space, s.dodge); Press(MouseButton.Left, s.fire); Press(MouseButton.Right, s.altFire);
        }
        static IEnumerator Fight(float seconds, bool home, Func<bool> until = null)
        {
            float t = 0f; hand = Vector2.zero;
            while (t < seconds && State == GameState.Playing && W.mode == PlayerMode.Fighter && !(until != null && until())) { t += dt; Fly(home); yield return null; }
            Let();
        }
        static Ship Enemy()
        {
            Ship f = W.flagship, best = null; float bd = 1e12f;
            for (int i = 0; i < B.Caps.Count; i++)
            {
                Ship o = B.Caps[i].s;
                if (o.team != Team.Red || !o.alive || o.spawn01 < 1f) continue;
                float d = (o.pos - f.pos).sqrMagnitude;
                if (d < bd) { bd = d; best = o; }
            }
            return best;
        }
        static Ship EnemyCraft()
        {
            Ship f = W.flagship, best = null; float bd = 1e12f;
            for (int i = 0; i < W.ships.Count; i++)
            {
                Ship o = W.ships[i];
                if (o.capital || o.team != Team.Red || !o.alive || o.spawn01 < 1f) continue;
                float d = (o.pos - f.pos).sqrMagnitude;
                if (d < bd) { bd = d; best = o; }
            }
            return best;
        }

        // ═════════════════════════════ the sitting ═════════════════════════════
        static IEnumerator All()
        {
            if (from <= 1) yield return Part("title and settings", Title());
            if (from <= 4) { yield return Part("to the first battle", Begin()); if (State != GameState.Playing) yield break; }
            if (from <= 2) yield return Part("the bridge", Bridge());
            if (from <= 3) yield return Part("the fighter", Fighter());
            if (from <= 4) yield return Part("pause", Pause());
            if (from <= 5) yield return Part("keyboard only", Keys());
            yield return Part("gamepad", Pad());
        }
        static IEnumerator Part(string name, IEnumerator what) { Debug.Log("[Hands] ── " + name); yield return what; Let(); yield return 0.3f; }

        static IEnumerator Title()
        {
            yield return Until(() => State == GameState.Title && Where("設定", -1f).z > 0f, 6f); Check("the title page is up", met);
            yield return 1.6f; Snap("title");
            yield return Click("02"); yield return 0.9f; Check("a locked battle stays shut", State == GameState.Title && Where("設定", -1f).z > 0f);
            yield return Tap(Key.Escape); yield return 0.3f; Check("Esc on the title does nothing", State == GameState.Title && !G.SettingsOpen);

            yield return Click("操作方法"); yield return 0.6f; Check("how to play opens", G.SettingsOpen); Snap("help");
            yield return Tap(Key.Escape); yield return 0.4f; Check("Esc closes it", !G.SettingsOpen && State == GameState.Title);

            yield return Click("設定"); yield return 0.6f; Check("the settings open", G.SettingsOpen);
            yield return Drag("マウスの感度", 0.375f, 1f); Check("sensitivity pulled to the end", Mathf.Abs(Set.sensitivity - 2f) < 0.01f, N(Set.sensitivity));
            yield return Drag("マウスの感度", 1f, 0.375f); Check("… and back", Mathf.Abs(Set.sensitivity - 1f) < 0.01f, N(Set.sensitivity));
            yield return Click("手動（自分）"); Check("aim: by hand", Set.manualAim);
            yield return Click("自動（砲術長）"); Check("aim: automatic", !Set.manualAim);
            yield return Click("特大"); Check("sight very large", Set.sightSize == 2); yield return Click("黄"); Check("sight yellow", Set.sightColor == 2); yield return 0.3f; Snap("settings");
            yield return Click("標準"); yield return Click("緑"); Check("sight as it was", Set.sightSize == 0 && Set.sightColor == 0);
            yield return Click("画面の揺れ", 0.2f); Check("shake off", !Set.screenShake); yield return Click("画面の揺れ", 0.8f); Check("shake on", Set.screenShake);
            string was = JsonUtility.ToJson(Set);
            yield return Tap(Key.UpArrow); yield return Tap(Key.LeftArrow); yield return 0.1f;
            string now = JsonUtility.ToJson(Set); Check("arrow keys change the line above", now != was);
            yield return Tap(Key.RightArrow); yield return 0.1f; Check("… and put it back", JsonUtility.ToJson(Set) == was);
            yield return Click("閉じる"); yield return 0.4f; Check("the settings close", !G.SettingsOpen && State == GameState.Title);
        }

        static IEnumerator Begin()
        {
            yield return Until(() => State == GameState.Title && Where("01", -1f).z > 0f, 6f); yield return 1.2f;
            yield return Click("01"); yield return Until(() => State == GameState.Briefing, 4f); Check("the first battle: its briefing", met);
            yield return 1.6f; Snap("briefing");
            if (from <= 1)
            {
                yield return Click("タイトルへ戻る"); yield return Until(() => State == GameState.Title && Where("01", -1f).z > 0f, 4f); Check("back to the title from the briefing", met);
                yield return 1.0f; yield return Click("01"); yield return Until(() => State == GameState.Briefing, 4f); yield return 1.2f;
            }
            // a person in a hurry clicks twice
            yield return Point("出撃"); yield return Tap(MouseButton.Left, 0.05f); yield return Tap(MouseButton.Left, 0.05f);
            yield return Until(() => State == GameState.Playing, 5f); Check("the battle begins", met && B.MissionIndex == 0, State + " mission " + B.MissionIndex);
            Game.I.GodMode = true; keep = true;
        }

        static IEnumerator Bridge()
        {
            Check("inside the bridge, the gunnery officer lays the guns", W.mode == PlayerMode.Command && W.onBridge && B.AutoLay && !B.AutoFight);
            Check("keys and mouse are named on the screen", !Prompt.Pad);
            yield return 1.5f; Snap("bridge_card"); yield return 2.5f;

            float y0 = Yaw(W.aimDir), p0 = Pitch(W.aimDir);
            yield return Swipe(new Vector2(500f, 0f), 0.8f); yield return 0.15f; float y1 = Mathf.DeltaAngle(y0, Yaw(W.aimDir)); Check("mouse to the right: view to the right", Mathf.Abs(y1 - 50f) < 6f, N(y1) + " deg");
            yield return Swipe(new Vector2(-1000f, 0f), 1.3f); yield return 0.15f; Snap("look_port");
            yield return Swipe(new Vector2(500f, 120f), 0.8f); yield return 0.15f; float p1 = Pitch(W.aimDir) - p0; Check("mouse up: view up", p1 > 8f, N(p1) + " deg"); yield return Swipe(new Vector2(0f, -120f), 0.4f);

            // an order to fire
            Ship e = Enemy(); Check("an enemy ship is there", e != null); if (e == null) yield break;
            yield return Follow(() => e.pos, 1.2f); Snap("bridge_target");
            int shots = B.PlayerMainShots, orders = B.FireOrders;
            yield return Tap(MouseButton.Left); yield return 0.1f; Check("left click: the order to fire", B.FireOrders == orders + 1, "" + B.FireOrders);
            yield return Until(() => B.PlayerMainShots > shots, 10f); Check("the guns obey", met, (B.PlayerMainShots - shots) + " shots"); yield return 0.25f; Snap("bridge_fire");
            yield return 5f;

            // the captain's own sight
            yield return Tap(Key.T); yield return 0.2f; Check("T: aimed by hand", !B.AutoLay && Set.manualAim); yield return 0.6f; Snap("manual_on");
            shots = B.PlayerMainShots; Press(MouseButton.Left, true); yield return Follow(() => Battle.Middle(e), 9f); Press(MouseButton.Left, false);
            Check("held button and own sight: shots", B.PlayerMainShots > shots, (B.PlayerMainShots - shots) + " shots"); Check("the sight has the ship", Pc.AimShip == e, Pc.AimShip != null ? Pc.AimShip.name : "nothing");
            Snap("manual_fire");

            // telescope
            Press(MouseButton.Right, true); yield return Follow(() => Battle.Middle(e), 0.8f); Check("right button held: telescope", W.scope); float fov = W.scopeFov;
            yield return Wheel(3); yield return Follow(() => Battle.Middle(e), 1.2f); Check("wheel: closer", W.scopeFov < fov - 1f, N(fov) + " → " + N(W.scopeFov)); Snap("telescope");
            Press(MouseButton.Right, false); yield return 0.2f; Check("let go: telescope down", !W.scope);
            yield return Follow(() => Battle.Middle(e), 0.8f);
            yield return Tap(MouseButton.Right, 0.06f); yield return 0.2f; Check("short right click: target designated", B.FocusBlue == e, B.FocusBlue != null ? B.FocusBlue.name : "none");
            int marks = Pc.FocusMarks; yield return Tap(Key.R); yield return 0.2f; Check("R: next enemy ship", Pc.FocusMarks > marks || B.LiveCapitals[1] < 2, B.FocusBlue != null ? B.FocusBlue.name : "none");

            // the whole battery
            yield return Tap(Key.T); yield return 0.2f; Check("T: the officer lays again", B.AutoLay && !Set.manualAim);
            yield return Until(() => B.SalvoCd <= 0f && B.MainReady01(B.FlagCap) > 0.7f, 25f); yield return 1.5f;
            int salvos = B.SalvosFired; yield return Tap(Key.Space); yield return 0.12f; Check("Space: the whole battery", B.SalvosFired == salvos + 1); Snap("salvo"); yield return 1f;

            // the other ammunition
            yield return Tap(Key.Q); yield return Until(() => B.Shell == 1 && B.ShellT <= 0f, 4f); Check("Q: Type 3 shells", met);
            Ship a = EnemyCraft(); if (a != null) yield return Follow(() => a.pos, 1.5f);
            int san = B.SanFired; yield return Tap(MouseButton.Left); yield return Until(() => B.SanFired > san, 8f); Check("they are fired at aircraft", met || EnemyCraft() == null, (B.SanFired - san) + " shells"); yield return 1.2f; Snap("type3");
            yield return Tap(Key.Q); yield return Until(() => B.Shell == 0 && B.ShellT <= 0f, 4f); Check("Q: back to energy bolts", met);

            // orders to the fleet
            float yaw = Yaw(W.aimDir); int given = Pc.OrdersGiven;
            Press(Key.E, true); yield return 0.35f; yield return Swipe(new Vector2(70f, 70f), 0.3f); yield return 0.35f; Check("E held: the wheel is open", Pc.OrderOpen && Pc.OrderSel == 1, "" + Pc.OrderSel); Snap("orders");
            Press(Key.E, false); yield return 0.2f; Check("let go: order given", Pc.OrdersGiven == given + 1 && B.Order == FleetOrder.Charge, "" + B.Order);
            Check("the view stood still meanwhile", Mathf.Abs(Mathf.DeltaAngle(yaw, Yaw(W.aimDir))) < 1f);
            int sq = B.SquadsLaunchedByPlayer; Press(Key.E, true); yield return 0.3f; yield return Tap(Key.Digit1); yield return 0.2f; Press(Key.E, false); yield return 0.2f;
            Check("a number on the wheel: an order, no squadron", Pc.OrdersGiven == given + 2 && B.SquadsLaunchedByPlayer == sq, Pc.OrdersGiven + " / " + B.SquadsLaunchedByPlayer);
            Press(Key.E, true); yield return 0.3f; yield return Tap(Key.Escape); yield return 0.3f; Press(Key.E, false); Check("Esc with the wheel open: pause", State == GameState.Paused && !Pc.OrderOpen);
            yield return 0.4f; yield return Tap(Key.Escape); yield return 0.3f; Check("… on, and no order slipped out", State == GameState.Playing && Pc.OrdersGiven == given + 2);

            // squadrons, helm
            yield return Until(() => Ready(0), 12f); yield return Tap(Key.Digit1); yield return 0.2f; Check("1: fighters away", B.SquadsLaunchedByPlayer == sq + 1); yield return 0.8f; Snap("squadron");
            yield return Until(() => Ready(2), 12f); yield return Tap(Key.Digit3); yield return 0.2f; Check("3: bombers away", B.SquadsLaunchedByPlayer == sq + 2);
            Cap f = B.FlagCap; float o = f.ordered01; yield return Hold(Key.S, 1.0f); Check("S: slower", f.ordered01 < o - 0.05f, N(o) + " → " + N(f.ordered01));
            o = f.ordered01; yield return Hold(Key.W, 1.5f); Check("W: faster", f.ordered01 > o + 0.05f, N(o) + " → " + N(f.ordered01));
            Vector3 h = f.s.Forward; yield return Hold(Key.D, 4f); float r = Vector3.SignedAngle(h, f.s.Forward, Vector3.up); Check("D: turns to starboard", r > 1f, N(r) + " deg");
            h = f.s.Forward; yield return Hold(Key.A, 7f); r = Vector3.SignedAngle(h, f.s.Forward, Vector3.up); Check("A: turns to port", r < -0.5f, N(r) + " deg");

            // from outside
            yield return Tap(Key.V); yield return 0.8f; Check("V: seen from outside", !W.onBridge); Snap("outside"); float z = W.camZoom01;
            yield return Wheel(4); yield return 0.6f; Check("wheel: nearer", W.camZoom01 < z - 0.1f, N(z) + " → " + N(W.camZoom01)); Snap("outside_near"); yield return Wheel(-9); yield return 0.6f; Check("wheel: farther", W.camZoom01 > z + 0.1f, N(W.camZoom01)); Snap("outside_far"); yield return Wheel(5);
            yield return Tap(Key.V); yield return 0.5f; Check("V: back on the bridge", W.onBridge);

            // she fights alone
            yield return Tap(Key.G); yield return 0.3f; Check("G: automatic battle", B.AutoFight); shots = B.PlayerMainShots; yield return 1f; Snap("autofight");
            yield return Until(() => B.PlayerMainShots > shots, 14f); Check("she fires without being told", met);
            yield return Tap(Key.G); yield return 0.3f; Check("G: under orders again", !B.AutoFight && B.AutoLay);
        }
        static readonly SquadSlot[] slots = { new SquadSlot(), new SquadSlot(), new SquadSlot() };
        static bool Ready(int i) { B.FillSquads(B.FlagCap, slots); return slots[i].ready01 >= 1f && slots[i].reserve > 0 && B.FlagCap.launching == null; }

        static IEnumerator Fighter()
        {
            yield return Until(() => Pc.CanLaunch, 12f); yield return Tap(Key.F); yield return 0.3f; Check("F: into the fighter", W.mode == PlayerMode.Launching);
            bool first = W.firstPerson; yield return 0.8f; Snap("hall"); yield return Tap(Key.V); yield return 0.4f; Check("V in the hall: the other view", W.firstPerson != first); Snap("hall_v"); yield return Tap(Key.V);
            yield return Tap(Key.F); yield return Tap(Key.F);                                                      // (an impatient pilot)
            yield return Until(() => W.mode == PlayerMode.Fighter, 25f); Check("in the air", met); if (!met) yield break;
            yield return 1.2f; Snap("fighter_out");

            Ship k = W.player; Vector3 h = k.Forward; yield return Swipe(new Vector2(420f, 0f), 0.7f); yield return 1.4f; float r = Vector3.Angle(h, k.Forward); Check("mouse to the right: she turns", r > 15f, N(r) + " deg");
            Press(Key.W, true); Press(Key.LeftShift, true); yield return 1.2f; Check("Shift: boost", k.boosting, N(k.vel.magnitude) + " m/s"); Snap("boost"); Press(Key.LeftShift, false); Press(Key.W, false); yield return 0.3f;
            Press(Key.S, true); yield return Swipe(new Vector2(300f, 0f), 0.6f); Check("S: brakes into the turn", G.Craft.PlayerStatus.braking, N(k.vel.magnitude) + " m/s"); Press(Key.S, false);
            Vector3 u = k.Up; float top = 0f; yield return Tap(Key.Space); for (float t = 0f; t < 0.5f; t += dt) { top = Mathf.Max(top, Vector3.Angle(u, k.Up)); yield return null; } Check("Space: a roll", top > 60f, N(top) + " deg");

            float heat = 0f; int kills = B.PlayerKills, mis = G.Craft.PlayerStatus.missiles + G.Craft.PlayerStatus.torpedoes, low = mis;
            for (int i = 0; i < 9 && W.mode == PlayerMode.Fighter; i++) { yield return Fight(2f, false, () => { heat = Mathf.Max(heat, G.Craft.PlayerStatus.gunHeat01); low = Mathf.Min(low, G.Craft.PlayerStatus.missiles + G.Craft.PlayerStatus.torpedoes); return false; }); if (i % 3 == 1) Snap("dogfight"); }
            Check("the guns fire", heat > 0.02f, "heat " + N(heat) + ", kills " + (B.PlayerKills - kills)); Check("a missile left the rail", low < mis, mis + " → " + low);
            yield return Tap(Key.V); yield return 0.3f; Check("V: from the cockpit", W.firstPerson); yield return Fight(4f, false); Snap("cockpit"); yield return Fight(4f, false); Snap("cockpit");
            yield return Tap(Key.V); yield return 0.2f; Check("V: from behind", !W.firstPerson);

            if (W.mode == PlayerMode.Fighter)
            {
                yield return Tap(Key.Escape); yield return 0.3f; Check("Esc in the air: pause", State == GameState.Paused); Vector3 p = k.pos; yield return 0.7f; Check("the fighter hangs still", (k.pos - p).magnitude < 0.01f); Snap("pause_air");
                yield return Tap(Key.Escape); yield return 0.3f; Check("Esc: on", State == GameState.Playing);
                yield return Fight(60f, true, () => Pc.CanDock); Check("home in reach", Pc.CanDock, W.mode + ""); yield return Tap(Key.F); yield return 0.3f; Check("F: she lands", W.landing); yield return 1.6f; Snap("landing");
                yield return Until(() => W.mode == PlayerMode.Command, 14f); Check("back on the bridge", met && Pc.Docks == 1); yield return 0.5f; Snap("bridge_again");
            }
            // out once more, and shot down
            yield return Tap(Key.F); yield return 0.2f; bool early = W.mode == PlayerMode.Command; yield return Until(() => Pc.CanLaunch, 12f); Check("F again at once: not before she is ready", early && met);
            yield return Tap(Key.F); yield return Until(() => W.mode == PlayerMode.Fighter, 25f); Check("out again", met); yield return Fight(3f, false);
            Game.I.GodMode = false; Ship foe = Enemy(); B.Damage(W.player, 1e6f, W.player.pos, false, foe); Game.I.GodMode = true; yield return 0.5f; Snap("shot_down");
            yield return Until(() => W.mode == PlayerMode.Command, 5f); Check("shot down: back on the bridge", met && Pc.RelaunchT > 3f, N(Pc.RelaunchT) + " s to the next"); yield return 1f; Snap("after_loss");
        }

        static IEnumerator Pause()
        {
            yield return Tap(Key.Escape); yield return 0.4f; Check("Esc: pause", State == GameState.Paused); float t = B.Time; yield return 0.8f; Check("the battle stands still", B.Time == t); Snap("pause");
            yield return Click("設定"); yield return 0.5f; Check("settings from the pause", G.SettingsOpen);
            if (AutoTest.Quality < 0)                                                                                  // (a run for one quality level keeps to it)
            {
                yield return Click("低"); yield return 0.8f; Check("picture quality low", Set.quality == 0); Snap("quality_low"); yield return Click("高"); yield return 0.8f; Check("… high", Set.quality == 2);
            }
            yield return Tap(Key.Escape); yield return 0.4f; Check("Esc closes only the settings", !G.SettingsOpen && State == GameState.Paused);
            yield return Click("操作方法"); yield return 0.5f; Check("how to play from the pause", G.SettingsOpen); yield return Click("閉じる"); yield return 0.4f; Check("closed again", !G.SettingsOpen && State == GameState.Paused);
            int orders = B.FireOrders; yield return Click("作戦を続行"); yield return 0.6f; Check("on with the battle, and the click was no order to fire", State == GameState.Playing && B.FireOrders == orders);
            yield return Tap(Key.Escape); yield return 0.3f; bool p = State == GameState.Paused; yield return Tap(Key.Escape); yield return 0.3f; Check("Esc, Esc", p && State == GameState.Playing);
            yield return Tap(Key.Escape); yield return 0.4f; yield return Click("作戦を中止"); yield return Until(() => State == GameState.Title && Where("01", -1f).z > 0f, 5f); Check("abandoned: the title", met);
            keep = false; Game.I.GodMode = false; yield return 1.2f; Snap("title_again"); Check("nothing was won by that", Where("02", -1f).z == 0f);
        }

        static IEnumerator Keys()
        {
            yield return Until(() => State == GameState.Title && Where("01", -1f).z > 0f, 6f); yield return 1f; at = new Vector2(Screen.width * 0.9f, Screen.height * 0.9f); yield return 0.2f;
            yield return Tap(Key.DownArrow); yield return Tap(Key.Enter); yield return Until(() => State == GameState.Briefing, 4f); Check("arrow, Enter: the briefing", met);
            yield return 0.8f; yield return Tap(Key.Escape); yield return Until(() => State == GameState.Title && Where("01", -1f).z > 0f, 4f); Check("Esc: back to the title", met); yield return 0.8f;
            yield return Tap(Key.DownArrow); yield return Tap(Key.Enter); yield return Until(() => State == GameState.Briefing, 4f); yield return 0.8f;
            yield return Tap(Key.Enter); yield return Until(() => State == GameState.Playing, 5f); Check("Enter: the battle", met && B.MissionIndex == 0); yield return 4f;
            for (int i = 0; i < 6 && !B.Over; i++) { B.TestSink(true); yield return 2.5f; }
            Snap("won"); yield return Until(() => State == GameState.Result, 25f); Check("won: the result", met && Game.I.LastResult.victory);
            yield return 0.15f; yield return Tap(Key.Space); yield return 0.2f; Check("the salvo key does not wipe the result away", State == GameState.Result); yield return 1.8f; Snap("result");
            yield return Tap(Key.Enter); yield return Until(() => State == GameState.Choosing, 2f); Check("Enter: the reward", met); yield return 1f; Snap("reward");
            int picks = Game.I.Sv.Data.picks.Count; yield return Tap(Key.RightArrow); yield return Tap(Key.RightArrow); yield return Tap(Key.Enter); yield return 0.3f; Check("arrows, Enter: one is taken", Game.I.Sv.Data.picks.Count == picks + 1, string.Join(",", Game.I.Sv.Data.picks));
            yield return Until(() => State == GameState.Briefing && Game.I.Mission == 1, 5f); Check("the next briefing", met); yield return 1.2f; Snap("briefing_2");
            yield return Tap(Key.Enter); yield return Until(() => State == GameState.Playing, 5f); Check("the second battle", met && B.MissionIndex == 1); yield return 4f;
            Ship foe = Enemy(); W.flagship.shield = 0f; B.Damage(W.flagship, 1e7f, W.flagship.pos, false, foe); yield return 1.5f; Snap("flagship_lost");
            yield return Until(() => State == GameState.Result, 25f); Check("flagship lost: defeat", met && !Game.I.LastResult.victory); yield return 2f; Snap("defeat");
            yield return Tap(Key.Enter); yield return Until(() => State == GameState.Title && Where("02", -1f).z >= 0f, 5f); Check("Enter: the title, the second battle open", met && Where("02", -1f).z > 0f && Where("03", -1f).z == 0f); yield return 1.2f; Snap("title_2");
        }

        static IEnumerator Pad()
        {
            yield return Until(() => State == GameState.Title && Where("01", -1f).z > 0f, 6f); yield return 0.8f;
            pad = InputSystem.AddDevice<Gamepad>("HandsPad"); yield return 0.3f; Check("a gamepad alone changes nothing", !Prompt.Pad);
            yield return Tap(GamepadButton.DpadDown); yield return 0.1f; Check("touched: its buttons are named", Prompt.Pad); yield return Tap(GamepadButton.South); yield return Until(() => State == GameState.Briefing, 4f); Check("cross, A: the briefing", met); yield return 1.2f; Snap("pad_briefing");
            yield return Tap(GamepadButton.East); yield return Until(() => State == GameState.Title && Where("01", -1f).z > 0f, 4f); Check("B: back", met); yield return 0.8f;
            yield return Tap(GamepadButton.DpadDown); yield return Tap(GamepadButton.South); yield return Until(() => State == GameState.Briefing, 4f); yield return 0.8f; yield return Tap(GamepadButton.South);
            yield return Until(() => State == GameState.Playing, 5f); Check("A: the battle", met); if (!met) yield break; Game.I.GodMode = true; keep = true; yield return 4.5f; Snap("pad_bridge");

            float y = Yaw(W.aimDir); gs.rightStick = new Vector2(1f, 0f); yield return 0.4f; gs.rightStick = Vector2.zero; yield return 0.1f; float d = Mathf.DeltaAngle(y, Yaw(W.aimDir)); Check("right stick: view to the right", d > 30f && d < 90f, N(d) + " deg"); gs.rightStick = new Vector2(-1f, 0f); yield return 0.4f; gs.rightStick = Vector2.zero;
            int orders = B.FireOrders; gs.rightTrigger = 1f; yield return 0.12f; gs.rightTrigger = 0f; yield return 0.1f; Check("RT: the order to fire", B.FireOrders == orders + 1);
            yield return Tap(GamepadButton.LeftShoulder); yield return 0.1f; bool own = !B.AutoLay; yield return 0.4f; yield return Tap(GamepadButton.LeftShoulder); yield return 0.1f; Check("LB: by hand and back", own && B.AutoLay);
            yield return Tap(GamepadButton.RightShoulder); yield return 0.1f; bool alone = B.AutoFight; yield return 0.4f; yield return Tap(GamepadButton.RightShoulder); yield return 0.1f; Check("RB: automatic battle and back", alone && !B.AutoFight);
            gs.leftTrigger = 1f; yield return 0.6f; bool up = W.scope; float fov = W.scopeFov; yield return Tap(GamepadButton.DpadUp); yield return Tap(GamepadButton.DpadUp); yield return 0.2f; Snap("pad_telescope"); Check("LT held: telescope, cross: closer", up && W.scopeFov < fov - 0.5f, N(fov) + " → " + N(W.scopeFov)); gs.leftTrigger = 0f; yield return 0.3f; Check("LT let go: down", !W.scope);
            Ship was = B.FocusBlue; gs.leftTrigger = 1f; yield return 0.07f; gs.leftTrigger = 0f; yield return 0.2f; Check("LT short: target designated", B.FocusBlue != was, B.FocusBlue != null ? B.FocusBlue.name : "none");
            yield return Tap(GamepadButton.LeftStick); yield return Until(() => B.Shell == 1 && B.ShellT <= 0f, 4f); Check("left stick pressed: Type 3 shells", met); yield return Tap(GamepadButton.LeftStick); yield return Until(() => B.Shell == 0 && B.ShellT <= 0f, 4f);
            int given = Pc.OrdersGiven; Press(GamepadButton.Select, true); yield return 0.3f; gs.rightStick = new Vector2(-0.7f, 0.7f); yield return 0.5f; Snap("pad_orders"); int sel = Pc.OrderSel; Press(GamepadButton.Select, false); yield return 0.1f; gs.rightStick = Vector2.zero; yield return 0.1f; Check("SELECT and right stick: an order", sel == 7 && Pc.OrdersGiven == given + 1, "" + sel);
            int sq = B.SquadsLaunchedByPlayer; yield return Until(() => Ready(0), 12f); yield return Tap(GamepadButton.DpadLeft); yield return 0.2f; Check("cross left: fighters away", B.SquadsLaunchedByPlayer == sq + 1);
            float o = B.FlagCap.ordered01; gs.leftStick = new Vector2(0f, -1f); yield return 1f; gs.leftStick = Vector2.zero; Check("left stick down: slower", B.FlagCap.ordered01 < o - 0.05f); gs.leftStick = new Vector2(0f, 1f); yield return 1f; gs.leftStick = Vector2.zero;
            yield return Tap(GamepadButton.RightStick); yield return 0.7f; bool outside = !W.onBridge; float z = W.camZoom01; yield return Tap(GamepadButton.DpadDown); yield return 0.7f; Snap("pad_outside"); Check("right stick pressed: outside; cross down: other distance", outside && Mathf.Abs(W.camZoom01 - z) > 0.1f); yield return Tap(GamepadButton.RightStick); yield return 0.3f;

            yield return Until(() => Pc.CanLaunch, 12f); yield return Tap(GamepadButton.North); yield return Until(() => W.mode == PlayerMode.Fighter, 25f); Check("Y: out in the fighter", met); if (!met) yield break; yield return 1f; Snap("pad_fighter");
            Ship k = W.player; Vector3 h = k.Forward; gs.rightStick = new Vector2(0.8f, 0.2f); yield return 1.4f; gs.rightStick = Vector2.zero; float r = Vector3.Angle(h, k.Forward); Check("right stick: she turns", r > 15f, N(r) + " deg");
            Press(GamepadButton.LeftShoulder, true); yield return 0.8f; Check("LB: boost", k.boosting); Press(GamepadButton.LeftShoulder, false); yield return 0.2f;
            gs.leftStick = new Vector2(0f, -1f); yield return 0.6f; Check("left stick down: brakes", G.Craft.PlayerStatus.braking); gs.leftStick = Vector2.zero;
            gs.rightTrigger = 1f; yield return 0.8f; Check("RT: guns", G.Craft.PlayerStatus.gunHeat01 > 0.01f, N(G.Craft.PlayerStatus.gunHeat01)); gs.rightTrigger = 0f;
            Vector3 u = k.Up; float top = 0f; yield return Tap(GamepadButton.South); for (float t = 0f; t < 0.5f; t += dt) { top = Mathf.Max(top, Vector3.Angle(u, k.Up)); yield return null; } Check("A: a roll", top > 60f, N(top) + " deg");
            yield return Tap(GamepadButton.RightStick); yield return 1f; Check("right stick pressed: cockpit", W.firstPerson); Snap("pad_cockpit"); yield return Tap(GamepadButton.RightStick);
            yield return Tap(GamepadButton.Start); yield return 0.5f; Check("START: pause", State == GameState.Paused); Snap("pad_pause");
            for (int i = 0; i < 4; i++) yield return Tap(GamepadButton.DpadDown); yield return Tap(GamepadButton.South); yield return Until(() => State == GameState.Title && Where("01", -1f).z > 0f, 5f); Check("cross and A: abandoned", met); keep = false; Game.I.GodMode = false;
            yield return 0.8f; yield return Swipe(new Vector2(200f, 0f), 0.4f); yield return 0.2f; Check("the mouse moves: keys are named again", !Prompt.Pad);
        }
    }
}
