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
        bool rtWasDown, ltWasDown;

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
                Vector2 sc = mouse.scroll != null ? mouse.scroll.ReadValue() : Vector2.zero;
                s.zoom += Mathf.Clamp(sc.y * 0.01f, -1.5f, 1.5f);
            }

            Gamepad pad = Gamepad.current;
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
                s.altFire |= (lt && !ltWasDown) || Pressed(pad.rightShoulder);
                rtWasDown = rt; ltWasDown = lt;
                s.boost |= Down(pad.leftShoulder);
                s.dodge |= Pressed(pad.buttonSouth);
                s.switchMode |= Pressed(pad.buttonNorth);
                s.targetNext |= Pressed(pad.buttonEast);
                if (Pressed(pad.buttonWest)) s.launchSquad = s.launchSquad != 0 ? s.launchSquad : 1;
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
