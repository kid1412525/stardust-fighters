using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Star
{
    /// <summary>
    /// The view from the pilot's seat: Models/B_Cockpit, built round the pilot's eye, drawn by the interior camera (SeatCam).
    /// </summary>
    public sealed class Cockpit
    {
        public static Cockpit I;
        const int Layer = SeatCam.Layer;
        /// <summary>Pilot's eye in the fighter's space (same numbers as Tools/blender/cockpit.py).</summary>
        public static readonly Vector3 Eye = new Vector3(0f, 1.50f, 0.30f);
        /// <summary>Set by the camera rig: the pilot's view is up (the ordinary model of the player's fighter is hidden).</summary>
        /// <summary>The reflector sight is lit and in the pilot's view.</summary>
        public bool SightShows => On && sight != null;
        public bool On { get; private set; }

        // the board, and the scope on its raised centre panel (cockpit.py: TILT, SR, SC, RAISE)
        const float Tilt = 16f, ScopeR = 0.082f, ScopeV = -0.012f, ScopeN = 0.0262f, ScopeRange = 2600f;
        static readonly Vector3 Board = new Vector3(0f, -0.318f, 0.715f);
        static readonly Vector3 BUp = new Vector3(0f, Mathf.Cos(Tilt * Mathf.Deg2Rad), Mathf.Sin(Tilt * Mathf.Deg2Rad)),
                                BOut = new Vector3(0f, Mathf.Sin(Tilt * Mathf.Deg2Rad), -Mathf.Cos(Tilt * Mathf.Deg2Rad));

        readonly ModelInst inst; readonly Transform root;
        readonly List<Material> lit = new List<Material>();
        readonly Material dotRed, dotBlue, dotAmber, alarm;
        readonly Transform[] dots = new Transform[34]; readonly MeshRenderer[] dotR = new MeshRenderer[34];
        readonly Transform lampL, lampR; readonly MeshRenderer lampLR, lampRR;
        readonly Transform nSpeed, nBoost, nHeat, nHull, nShield, stick, lever;
        float aSpeed, aBoost, aHeat, aHull, aShield, stickX, stickY, lev;
        Vector3 sway, swayV; Quaternion lastRot = Quaternion.identity;
        // the rear-view mirror (cockpit.py: MIR, 15 × 3.8 cm)
        const float MirW = 0.150f, MirH = 0.038f;
        static readonly Vector3 MirAt = new Vector3(0f, 0.222f, 0.520f), MirUp = new Vector3(0f, 0.93f, -0.30f).normalized;
        static readonly int idNoDepth = Shader.PropertyToID("_StarNoDepth");
        Camera mirCam; RenderTexture mirRT; float mirT;
        // the glass of the reflector sight (cockpit.py: SG); its ring of light is the shader's
        static readonly Vector3[] SightGlass = { new Vector3(-0.0425f, -0.0502f, 0.7000f), new Vector3(0.0425f, -0.0502f, 0.7000f), new Vector3(0.0425f, 0.0442f, 0.6402f), new Vector3(-0.0425f, 0.0442f, 0.6402f) };
        Material sight; float lockK;

        public Cockpit()
        {
            I = this;
            // olive paint, black enamel, bare metal, leather; the fighter's own nose and wings outside
            Material tub = Lit(0.40f, 0.04f, 0.16f, 20f, 0f, 0.5f), metal = Lit(0.40f, 0f, 0.15f, 34f, 0.02f, 0.05f), bright = Lit(0.40f, 0f, 1.0f, 62f, 0.82f, 0.35f),
                     leather = Lit(0.40f, 0f, 0.30f, 22f, 0f, 0.25f), skin, nose = Lit(1.2f, 0f, 0.62f, 52f, 0f, 0.4f);
            nose.SetFloat("_Room", 0f); nose.SetFloat("_Rim", 0.10f);
            skin = new Material(Mats.CraftPaint("B_Fighter", 0, Eye)); skin.SetFloat("_Local", 0f); skin.SetFloat("_Rim", 0.10f); lit.Add(skin);
            var glow = Mats.NewGlow(Color.white, 1.15f);
            var glass = Mats.NewGlow(new Color(0.62f, 0.80f, 1f), 1f, 3);
            inst = ModelLib.Spawn("B_Cockpit", null, new MatSet(tub, metal, glow, glass));
            root = inst.root;
            Object.DontDestroyOnLoad(inst.go);
            for (int i = 0; i < inst.renderers.Count; i++)
            {
                MeshRenderer r = inst.renderers[i];
                r.gameObject.layer = Layer;
                if (r.name == "Skin") r.sharedMaterial = skin; else if (r.name == "SkinDark") r.sharedMaterial = nose; else if (r.name == "Bright") r.sharedMaterial = bright; else if (r.name == "Leather") r.sharedMaterial = leather;
                if (inst.tags[i] == 3 || r.name == "Bright") r.shadowCastingMode = ShadowCastingMode.Off;
            }
            nSpeed = inst.Part("N_Speed"); nBoost = inst.Part("N_Boost"); nHeat = inst.Part("N_Heat"); nHull = inst.Part("N_Hull"); nShield = inst.Part("N_Shield");
            stick = inst.Part("Stick"); lever = inst.Part("Lever");

            dotRed = Dot(new Color(1f, 0.25f, 0.14f), 1.9f); dotBlue = Dot(new Color(0.30f, 0.75f, 1f), 1.4f); dotAmber = Dot(new Color(1f, 0.75f, 0.25f), 2.2f);
            alarm = Dot(new Color(1f, 0.12f, 0.06f), 3.2f);
            for (int i = 0; i < dots.Length; i++) dots[i] = MakeQuad("Contact", dotRed, out dotR[i]);
            lampL = MakeQuad("Alarm", alarm, out lampLR); lampR = MakeQuad("Alarm", alarm, out lampRR);
            Place(lampL, -0.076f, ScopeV + 0.100f, 0.0268f, 0.053f, 0.0140f, 0f); Place(lampR, 0.076f, ScopeV + 0.100f, 0.0268f, 0.053f, 0.0140f, 0f);
            MakeMirror();
            MakeSight();
            inst.go.SetActive(false);
        }

        void MakeSight()
        {
            var m = new Mesh { name = "SightGlass" };
            m.vertices = SightGlass; m.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) }; m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            m.RecalculateBounds();
            var g = new GameObject("Sight") { layer = Layer };
            g.transform.SetParent(root, false);
            g.AddComponent<MeshFilter>().sharedMesh = m;
            var r = g.AddComponent<MeshRenderer>();
            sight = new Material(Mats.ShSight);
            r.sharedMaterial = sight; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
        }

        void MakeMirror()
        {
            mirRT = new RenderTexture(640, 160, 24, RenderTextureFormat.DefaultHDR) { name = "Mirror", antiAliasing = 2 };
            var g = new GameObject("Mirror camera"); Object.DontDestroyOnLoad(g);
            mirCam = g.AddComponent<Camera>();
            mirCam.CopyFrom(Gfx.Cam);
            mirCam.enabled = false; mirCam.targetTexture = mirRT; mirCam.cullingMask &= ~(1 << Layer);
            mirCam.aspect = MirW / MirH; mirCam.fieldOfView = 16.5f; mirCam.allowHDR = true; mirCam.nearClipPlane = 2.5f;
            var d = mirCam.GetUniversalAdditionalCameraData();
            if (d != null)
            {
                d.renderShadows = false; d.renderPostProcessing = false; d.antialiasing = AntialiasingMode.None;
                d.requiresDepthTexture = false; d.requiresColorTexture = false;
            }
            var q = new Mesh { name = "MirrorQuad" };
            q.vertices = new[] { new Vector3(-0.5f, -0.5f, 0), new Vector3(0.5f, -0.5f, 0), new Vector3(0.5f, 0.5f, 0), new Vector3(-0.5f, 0.5f, 0) };
            q.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
            q.uv = new[] { new Vector2(1, 0), new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1) };                 // left stays left, as in any mirror
            q.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            q.RecalculateBounds();
            var o = new GameObject("Mirror") { layer = Layer };
            o.transform.SetParent(root, false);
            o.AddComponent<MeshFilter>().sharedMesh = q;
            var r = o.AddComponent<MeshRenderer>();
            var m = new Material(Mats.ShMirror) { mainTexture = mirRT }; m.SetFloat("_Aspect", MirW / MirH);
            r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            Vector3 n = Vector3.Cross(MirUp, Vector3.right).normalized; if (n.z > 0f) n = -n;                            // out of the glass, toward the pilot
            o.transform.localPosition = MirAt + n * 0.0034f;
            o.transform.localRotation = Quaternion.LookRotation(-n, MirUp);
            o.transform.localScale = new Vector3(MirW, MirH, 1f);
        }

        Material Lit(float panel, float amt, float gloss, float shine, float bare, float wear)
        {
            var m = Mats.NewHull(0, panel, amt, gloss, shine);
            m.SetFloat("_Local", 0f); m.SetFloat("_Wear", wear); m.SetFloat("_Bump", 0.3f); m.SetFloat("_Wood", 0f); m.SetFloat("_Metal", bare); m.SetFloat("_Room", 2f); m.SetFloat("_Rim", 0.08f);
            Mats.SetDetail(m, 0.62f, bare > 0.5f ? 0f : wear * 0.56f, 0.40f, bare);
            lit.Add(m);
            return m;
        }
        static Material Dot(Color c, float intensity) { var m = Mats.NewGlow(c, intensity); m.SetFloat("_Cull", 0f); return m; }

        Transform MakeQuad(string name, Material m, out MeshRenderer r)
        {
            var g = new GameObject(name); g.layer = Layer;
            g.transform.SetParent(root, false);
            g.AddComponent<MeshFilter>().sharedMesh = WhiteQuad();
            r = g.AddComponent<MeshRenderer>();
            r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.enabled = false;
            return g.transform;
        }
        static Mesh white;
        static Mesh WhiteQuad()
        {
            if (white != null) return white;
            white = new Mesh { name = "WhiteQuad" };
            white.vertices = new[] { new Vector3(-0.5f, -0.5f, 0), new Vector3(0.5f, -0.5f, 0), new Vector3(0.5f, 0.5f, 0), new Vector3(-0.5f, 0.5f, 0) };
            white.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
            white.colors32 = new[] { (Color32)Color.white, (Color32)Color.white, (Color32)Color.white, (Color32)Color.white };
            white.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            white.RecalculateBounds();
            return white;
        }

        /// <summary>Puts a quad on the instrument board: u right, v up, n out of it (metres), size w × h, turned clockwise by deg.</summary>
        static void Place(Transform t, float u, float v, float n, float w, float h, float deg)
        {
            t.localPosition = Board + new Vector3(u, 0f, 0f) + BUp * v + BOut * n;
            t.localRotation = Quaternion.LookRotation(-BOut, BUp) * Quaternion.Euler(0f, 0f, -deg);
            t.localScale = new Vector3(w, h, 1f);
        }

        /// <summary>Is this world direction hidden from the pilot by the board, the guns or the walls of the tub?</summary>
        public bool Hides(Ship s, Vector3 worldDir)
        {
            Vector3 d = Quaternion.Inverse(s.rot) * worldDir;
            float yaw = Mathf.Abs(Mathf.Atan2(d.x, d.z)) * Mathf.Rad2Deg, pitch = Mathf.Atan2(d.y, Mathf.Sqrt(d.x * d.x + d.z * d.z)) * Mathf.Rad2Deg;
            return pitch < (yaw < 12f ? -5.5f : yaw < 24f ? -9.5f : yaw < 50f ? -14f : -25f);
        }

        static void Turn(Transform n, ref float shown, float want01, float dt)
        {
            shown = M.Damp(shown, Mathf.Clamp01(want01), 9f, dt);
            if (n != null) n.localRotation = Quaternion.AngleAxis(-135f + 270f * shown, BOut);
        }

        /// <summary>Called by the camera rig every frame. on = the pilot's view is up; look = the camera's rotation.</summary>
        public void Tick(bool on, Ship s, Quaternion look, float fov, float dt)
        {
            if (on != On)
            {
                On = on;
                inst.go.SetActive(on);
                SeatCam.Use(this, on);
                if (!on) Shader.SetGlobalFloat(idLampN, 0f);
                if (on && s != null) { lastRot = s.rot; sway = swayV = Vector3.zero; }
            }
            if (!on || s == null) return;
            SeatCam.Aim(look, fov);

            // the pilot is thrown about a little by turns and boosts
            Quaternion dq = Quaternion.Inverse(lastRot) * s.rot;
            lastRot = s.rot;
            Vector3 w = new Vector3(Signed(dq.eulerAngles.x), Signed(dq.eulerAngles.y), Signed(dq.eulerAngles.z)) / Mathf.Max(dt, 1e-3f);
            Vector3 want = new Vector3(Mathf.Clamp(-w.y * 0.00016f, -0.02f, 0.02f), Mathf.Clamp(-w.x * 0.00016f, -0.016f, 0.016f), s.boosting ? 0.035f : 0f);
            swayV += (want - sway) * (90f * dt); swayV *= Mathf.Exp(-13f * dt); sway += swayV * dt;
            float buzz = (s.boosting ? 0.0011f : 0.00035f) + Mathf.Clamp01(1f - G.W.hullNear / 40f) * 0.0009f;
            Vector3 jit = new Vector3(Mathf.PerlinNoise(Time.time * 37f, 0.2f) - 0.5f, Mathf.PerlinNoise(0.7f, Time.time * 41f) - 0.5f, 0f) * buzz;
            root.SetPositionAndRotation(s.rot * (sway + jit), s.rot);

            // what is behind, some twenty times a second; less often when the machine is busy
            mirT -= dt;
            if (mirT <= 0f)
            {
                mirT = dt > 0.024f ? 0.13f : 0.045f;
                mirCam.transform.SetPositionAndRotation(s.ToWorld(new Vector3(0f, 2.3f, -2f)), s.rot * Quaternion.Euler(-2.5f, 180f, 0f));
                mirCam.cullingMask = Gfx.Cam.cullingMask; mirCam.farClipPlane = Gfx.Cam.farClipPlane; mirCam.clearFlags = Gfx.Cam.clearFlags; mirCam.backgroundColor = Gfx.Cam.backgroundColor;
                Shader.SetGlobalFloat(idNoDepth, 1f);
                mirCam.Render();
                Shader.SetGlobalFloat(idNoDepth, 0f);
            }

            Backdrop bdp = Gfx.Cur;
            Shader.SetGlobalColor("_StarRoomAmb", (bdp != null ? bdp.ambSky * 0.7f : Color.gray * 0.1f) + new Color(0.035f, 0.038f, 0.040f));
            // instruments
            CraftStatus cs = G.Craft != null ? G.Craft.PlayerStatus : null;
            Turn(nSpeed, ref aSpeed, s.vel.magnitude / 260f, dt);
            Turn(nHull, ref aHull, s.maxHull > 0f ? s.hull / s.maxHull : 0f, dt);
            Turn(nShield, ref aShield, s.maxShield > 0f ? s.shield / s.maxShield : 0f, dt);
            if (cs != null) { Turn(nBoost, ref aBoost, cs.boost01, dt); Turn(nHeat, ref aHeat, cs.gunHeat01, dt); }
            Vector3 l = Quaternion.Inverse(s.rot) * G.W.aimDir;
            stickX = M.Damp(stickX, Mathf.Clamp(l.x * 2.2f, -1f, 1f), 10f, dt); stickY = M.Damp(stickY, Mathf.Clamp(l.y * 2.2f, -1f, 1f), 10f, dt);
            if (stick != null) stick.localRotation = Quaternion.Euler(-stickY * 9f, 0f, -stickX * 11f);
            lev = M.Damp(lev, s.boosting ? 1f : s.throttle01 * 0.8f, 8f, dt);
            if (lever != null) lever.localRotation = Quaternion.Euler(Mathf.Lerp(-28f, 26f, lev), 0f, 0f);

            lockK = M.Damp(lockK, cs != null && cs.lockTarget != null ? Mathf.Clamp01(cs.lock01) : 0f, 12f, dt);
            sight.SetFloat("_Lock", lockK);
            sight.SetColor("_Color", Ui.SightColour);

            // live contacts on the scope: up = the way the nose points
            Vector3 f = s.Forward; f.y = 0f;
            if (f.sqrMagnitude < 0.02f) { f = s.Up; f.y = 0f; }
            f.Normalize();
            Vector3 r = new Vector3(f.z, 0f, -f.x);
            int n = 0;
            List<Ship> ships = G.W.ships;
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < ships.Count && n < dots.Length; i++)
                {
                    Ship o = ships[i];
                    if (o == s || !o.alive || o.capital != (pass == 0) || o.spawn01 < 0.5f) continue;
                    Vector3 rel = o.pos - s.pos;
                    Vector2 q = new Vector2(Vector3.Dot(rel, r), Vector3.Dot(rel, f)) / ScopeRange;
                    float m = q.magnitude;
                    if (m > 0.93f) { if (!o.capital) continue; q *= 0.93f / m; }
                    q *= ScopeR;
                    bool tgt = cs != null && cs.lockTarget == o;
                    if (o.capital)
                    {
                        Vector3 h = o.Forward;
                        Place(dots[n], q.x, ScopeV + q.y, ScopeN, 0.0030f, 0.011f, Mathf.Atan2(Vector3.Dot(h, r), Vector3.Dot(h, f)) * Mathf.Rad2Deg);
                    }
                    else Place(dots[n], q.x, ScopeV + q.y, ScopeN + 0.0002f, tgt ? 0.0052f : 0.0036f, tgt ? 0.0052f : 0.0036f, 45f);
                    dotR[n].sharedMaterial = tgt ? dotAmber : o.team == Team.Red ? dotRed : dotBlue;
                    dotR[n].enabled = true;
                    n++;
                }
            for (int i = n; i < dots.Length; i++) if (dotR[i].enabled) dotR[i].enabled = false;

            // alarms: hull failing (left), missile closing in (right)
            bool blink = Mathf.Repeat(Time.unscaledTime, 0.36f) < 0.2f;
            lampLR.enabled = s.maxHull > 0f && s.hull / s.maxHull < 0.4f && blink;
            lampRR.enabled = cs != null && cs.missileWarning && blink;

            // instrument light: two amber floods under the coaming, the scope's own green; the warning lights throw red
            int ln = 0;
            LampAt(ref ln, new Vector3(-0.34f, -0.30f, 0.40f), 0.90f, new Color(1f, 0.92f, 0.80f) * 0.70f);
            LampAt(ref ln, new Vector3(0.34f, -0.30f, 0.40f), 0.90f, new Color(1f, 0.92f, 0.80f) * 0.70f);
            LampAt(ref ln, new Vector3(0f, -0.30f, 0.60f), 0.55f, new Color(0.25f, 1f, 0.80f) * 0.45f);
            if (lampLR.enabled || lampRR.enabled) LampAt(ref ln, new Vector3(0f, -0.20f, 0.56f), 0.9f, new Color(1f, 0.12f, 0.06f) * 1.6f);
            Shader.SetGlobalVectorArray(idLampPos, lampPos); Shader.SetGlobalVectorArray(idLampCol, lampCol); Shader.SetGlobalFloat(idLampN, ln);
            for (int i = 0; i < lit.Count; i++) { lit[i].SetVector(SeatCam.IdBlastDir, SeatCam.BlastDir); lit[i].SetColor(SeatCam.IdBlastCol, SeatCam.BlastCol); }
        }

        static readonly int idLampPos = Shader.PropertyToID("_StarLampPos"), idLampCol = Shader.PropertyToID("_StarLampCol"), idLampN = Shader.PropertyToID("_StarLampN");
        readonly Vector4[] lampPos = new Vector4[8], lampCol = new Vector4[8];
        void LampAt(ref int n, Vector3 at, float reach, Color c)
        {
            Vector3 w = root.TransformPoint(at);
            lampPos[n] = new Vector4(w.x, w.y, w.z, reach); lampCol[n] = new Vector4(c.r, c.g, c.b, 1f); n++;
        }

        static float Signed(float deg) { return deg > 180f ? deg - 360f : deg; }
    }
}
