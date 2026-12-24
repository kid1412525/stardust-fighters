// What the screen calls the controls: keys and mouse buttons, or the buttons of a gamepad — whichever was touched last.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Star
{
    public static class Prompt
    {
        public static bool Pad { get; private set; }
        static readonly bool Forced = Array.IndexOf(Environment.GetCommandLineArgs(), "-pad") >= 0;      // (for test pictures)

        // key caps ("@L" / "@R": the mouse buttons)
        static readonly Dictionary<string, string> Keys = new Dictionary<string, string>
        {
            { "1", "←" }, { "2", "↑" }, { "3", "→" }, { "F", "Y" }, { "Shift", "LB" }, { "T", "LB" }, { "G", "RB" }, { "E", "SEL" }, { "Q", "LS押込" }, { "Enter", "A" }, { "Esc", "B" }, { "@L", "RT" }, { "@R", "LT" },
        };
        // words inside a sentence: as written, on a gamepad (longer ones first)
        static readonly string[] Words =
        {
            "1 戦闘機隊　2 迎撃機隊　3 雷撃機隊", "十字キー ← 戦闘機隊　↑ 迎撃機隊　→ 雷撃機隊",
            "Shift ブースト　S 急旋回　V 操縦席視点", "LB ブースト　左スティック下 急旋回　右スティック押込 操縦席視点",
            "W/S 速力　A/D 旋回", "左スティック 速力・旋回", "E を押したままマウスで", "SELECT を押したまま右スティックで",
            "マウスで選ぶ", "右スティックで選ぶ", "Space 斉射", "A 斉射", "F 旗艦に着艦", "Y 旗艦に着艦",
            "マウスで照準", "右スティックで照準", "マウスで機首", "右スティックで機首",
            "左クリック長押し", "RT 長押し", "右クリック長押し", "LT 長押し", "右クリックを短く", "LT を短く", "右クリックで", "LT で", "左クリックで", "RT で", "T で照準を自分で", "LB で照準を自分で", "G で自動戦闘", "RB で自動戦闘", "左クリック 機銃", "RT 機銃", "右クリック ミサイル", "LT ミサイル",
            "もう一度 Q で", "もう一度で", "Q で三式弾", "左スティック押込で三式弾", "Space で", "A で", "Space の", "A の", "A / D で", "左スティックで",
            "R で敵艦を順に", "B で敵艦を順に", "F で", "Y で", "2 で迎撃機隊", "十字キー ↑ で迎撃機隊", "3 の雷撃機隊", "十字キー → の雷撃機隊", "Enter / クリックで決定", "A で決定",
        };

        public static string Key(string k) { string v; return Pad && Keys.TryGetValue(k, out v) ? v : k; }

        static readonly Dictionary<string, string> made = new Dictionary<string, string>();
        public static string Text(string s)
        {
            if (!Pad || s == null) return s;
            string t;
            if (made.TryGetValue(s, out t)) return t;
            t = s;
            for (int i = 0; i < Words.Length; i += 2) t = t.Replace(Words[i], Words[i + 1]);
            if (made.Count > 200) made.Clear();
            made[s] = t;
            return t;
        }

        struct Shown { public Label l; public string raw; }
        static readonly List<Shown> shown = new List<Shown>();
        /// <summary>A label that names a key or contains such words: kept right for as long as it is on a panel.</summary>
        public static Label Keep(Label l, string raw)
        {
            shown.RemoveAll(x => x.l.panel == null);
            shown.Add(new Shown { l = l, raw = raw });
            l.text = Text(Key(raw));
            return l;
        }

        /// <summary>Whether the pad was in use a frame ago (Inputs: to notice that it has gone).</summary>
        public static bool WasPad;
        /// <summary>Once a frame. True when the names have changed.</summary>
        public static bool Tick()
        {
            bool was = Pad;
            if (Forced) Pad = true;
            else
            {
                Keyboard kb = Keyboard.current; Mouse ms = Mouse.current; Gamepad gp = Gamepad.current;
                if (gp == null || (kb != null && kb.anyKey.wasPressedThisFrame) ||
                    (ms != null && (ms.leftButton.wasPressedThisFrame || ms.rightButton.wasPressedThisFrame || ms.delta.ReadValue().sqrMagnitude > 36f))) Pad = false;
                else if (gp.leftStick.ReadValue().sqrMagnitude > 0.2f || gp.rightStick.ReadValue().sqrMagnitude > 0.2f || gp.leftTrigger.ReadValue() > 0.4f || gp.rightTrigger.ReadValue() > 0.4f ||
                         gp.buttonSouth.wasPressedThisFrame || gp.buttonEast.wasPressedThisFrame || gp.buttonWest.wasPressedThisFrame || gp.buttonNorth.wasPressedThisFrame ||
                         gp.leftShoulder.wasPressedThisFrame || gp.rightShoulder.wasPressedThisFrame || gp.startButton.wasPressedThisFrame || gp.selectButton.wasPressedThisFrame ||
                         gp.dpad.up.wasPressedThisFrame || gp.dpad.down.wasPressedThisFrame || gp.dpad.left.wasPressedThisFrame || gp.dpad.right.wasPressedThisFrame) Pad = true;
            }
            if (Pad == was) return false;
            for (int i = 0; i < shown.Count; i++) shown[i].l.text = Text(Key(shown[i].raw));
            return true;
        }
    }
}
