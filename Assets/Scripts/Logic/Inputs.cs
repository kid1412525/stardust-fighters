// Device polling (Input System package, no action assets, no PlayerInput). Keyboard + mouse, gamepad optional.
// Override (test bot) replaces everything. Game sets Inputs.Dt (unscaled frame time) before Tick for stick rates.
using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Star
{
    public sealed class Inputs : IInputs
    {
        InputState state;
        public InputState State => state;
        public Func<InputState> Override { get; set; }

        /// <summary>Unscaled frame time, set by Game every frame (stick look rate).</summary>
        public static float Dt = 1f / 60f;

        const float MouseDegPerCount = 0.1f;
        const float StickDead = 0.18f;
        const float StickLookDegPerSec = 150f;
        const float TriggerPress = 0.35f;
        bool rtWasDown, ltWasDown, hadPad;

        public void Tick()
        {
            Func<InputState> ov = Override;
            if (ov != null) { state = ov(); return; }

            InputState s = default;
            Settings set = G.Save != null ? G.Save.Settings : null;
            float sens = set != null ? Mathf.Clamp(set.sensitivity, 0.2f, 3f) : 1f;
            float inv = set != null && set.invertY ? -1f : 1f;

            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                if (Down(kb.wKey) || Down(kb.upArrowKey)) s.throttle += 1f;
                if (Down(kb.sKey) || Down(kb.downArrowKey)) s.throttle -= 1f;
                if (Down(kb.dKey) || Down(kb.rightArrowKey)) s.strafe += 1f;
                if (Down(kb.aKey) || Down(kb.leftArrowKey)) s.strafe -= 1f;
                s.boost |= Down(kb.leftShiftKey) || Down(kb.rightShiftKey);
                s.dodge |= Pressed(kb.spaceKey);
                s.switchMode |= Pressed(kb.fKey);
                s.targetNext |= Pressed(kb.rKey);
                s.pause |= Pressed(kb.escapeKey);
                s.viewToggle |= Pressed(kb[Key.V]);
                s.shellToggle |= Pressed(kb[Key.Q]);
                s.orderHeld |= Down(kb[Key.E]);
                s.aimToggle |= Pressed(kb[Key.T]);
                s.fightToggle |= Pressed(kb[Key.G]);
                if (Down(kb[Key.E])) for (int i = 0; i < 8; i++) if (Pressed(kb[Key.Digit1 + i])) s.digit = i + 1;
                if (Pressed(kb[Key.Digit1])) s.launchSquad = 1;
                else if (Pressed(kb[Key.Digit2])) s.launchSquad = 2;
                else if (Pressed(kb[Key.Digit3])) s.launchSquad = 3;
            }

            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                Vector2 d = mouse.delta != null ? mouse.delta.ReadValue() : Vector2.zero;
                s.look += new Vector2(d.x, d.y * inv) * (MouseDegPerCount * sens);
                s.fire |= Down(mouse.leftButton);
                s.altFire |= Pressed(mouse.rightButton);
                s.altHeld |= Down(mouse.rightButton);
                // one wheel notch = 1, whether the platform reports 1 or 120 for it
                Vector2 sc = mouse.scroll != null ? mouse.scroll.ReadValue() : Vector2.zero;
                float notch = Mathf.Abs(sc.y) > 15f ? sc.y / 120f : sc.y;
                s.zoom += Mathf.Clamp(notch, -2f, 2f);
            }

            Gamepad pad = Gamepad.current;
            if (pad == null && hadPad && Prompt.WasPad) Game.I?.PadLost();
            hadPad = pad != null;
            Prompt.WasPad = Prompt.Pad;
            if (pad != null)
            {
                Vector2 ls = Dead(pad.leftStick != null ? pad.leftStick.ReadValue() : Vector2.zero);
                Vector2 rs = Dead(pad.rightStick != null ? pad.rightStick.ReadValue() : Vector2.zero);
                s.throttle += ls.y;
                s.strafe += ls.x;
                float dt = Mathf.Clamp(Dt, 0f, 0.1f);
                s.look += new Vector2(rs.x, rs.y * inv) * (StickLookDegPerSec * sens * dt);
                bool rt = pad.rightTrigger != null && pad.rightTrigger.ReadValue() > TriggerPress;
                bool lt = pad.leftTrigger != null && pad.leftTrigger.ReadValue() > TriggerPress;
                s.fire |= rt;
                bool deck = G.W.mode == PlayerMode.Command;           // the shoulder buttons: on the bridge the two ways of fighting, in flight burner and missile
                s.altFire |= (lt && !ltWasDown) || (!deck && Pressed(pad.rightShoulder));
                s.aimToggle |= deck && Pressed(pad.leftShoulder);
                s.fightToggle |= deck && Pressed(pad.rightShoulder);
                s.altHeld |= lt;
                s.viewToggle |= Pressed(pad.rightStickButton);
                s.shellToggle |= Pressed(pad.leftStickButton);
                s.orderHeld |= Down(pad.selectButton);
                rtWasDown = rt; ltWasDown = lt;
                s.boost |= Down(pad.leftShoulder);
                s.dodge |= Pressed(pad.buttonSouth);
                s.switchMode |= Pressed(pad.buttonNorth);
                s.targetNext |= Pressed(pad.buttonEast);
                // the cross: squadrons left, up, right, down the distance of the outside view; with the telescope up it turns the magnification instead
                if (lt)
                {
                    if (Pressed(pad.dpad.up)) s.zoom += 1f;
                    if (Pressed(pad.dpad.down)) s.zoom -= 1f;
                }
                else s.zoomStep |= Pressed(pad.dpad.down);
                if (!lt && s.launchSquad == 0) s.launchSquad = Pressed(pad.buttonWest) || Pressed(pad.dpad.left) ? 1 : Pressed(pad.dpad.up) ? 2 : Pressed(pad.dpad.right) ? 3 : 0;
                s.pause |= Pressed(pad.startButton);
            }

            s.throttle = Mathf.Clamp(s.throttle, -1f, 1f);
            s.strafe = Mathf.Clamp(s.strafe, -1f, 1f);

            bool playing = G.Game != null && G.Game.State == GameState.Playing && !(G.Ui != null && G.Ui.Blocking);
            if (!playing)
            {
                bool p = s.pause;
                s = default;
                s.pause = p;
            }
            state = s;
        }

        static Vector2 Dead(Vector2 v)
        {
            float m = v.magnitude;
            if (m < StickDead) return Vector2.zero;
            return v / m * Mathf.Clamp01((m - StickDead) / (1f - StickDead));
        }

        static bool Down(UnityEngine.InputSystem.Controls.ButtonControl b) { return b != null && b.isPressed; }
        static bool Pressed(UnityEngine.InputSystem.Controls.ButtonControl b) { return b != null && b.wasPressedThisFrame; }
    }
}
