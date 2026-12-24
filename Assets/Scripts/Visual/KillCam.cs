using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Star
{
    /// <summary>
    /// The telescope picture: while the player commands his ship and another one goes down kilometres away, a second camera looks at her from near by.
    /// The interface shows its picture in a frame beside the view (UiHud.cs). It draws at thirty pictures a second and only while there is something to see.
    /// </summary>
    public sealed class KillCam
    {
        public static KillCam I;
        /// <summary>The ship it is on, or null.</summary>
        public Ship Subject { get; private set; }
        /// <summary>Metres from the camera to her.</summary>
        public float Distance { get; private set; }
        public RenderTexture Picture { get; private set; }
        /// <summary>0 closed … 1 open.</summary>
        public float Open { get; private set; }
        /// <summary>Seconds since she broke in two (negative before).</summary>
        public float Broken => Subject != null ? Subject.deadT - 2.4f : -1f;
        public string Name = ""; public Team Side;

        const int W = 768, H = 432;
        const float Fov = 33f;
        readonly Camera cam; readonly Transform tr;
        float t, next, gone, seed, back, every = 0.032f;
        Vector3 dir, at; bool closing;

        public KillCam()
        {
            I = this;
            var g = new GameObject("Telescope camera"); Object.DontDestroyOnLoad(g);
            tr = g.transform; cam = g.AddComponent<Camera>();
            cam.CopyFrom(Gfx.Cam);
            cam.enabled = false; cam.cullingMask &= ~(1 << SeatCam.Layer);
            cam.fieldOfView = Fov; cam.aspect = W / (float)H; cam.allowHDR = true; cam.allowMSAA = true; cam.nearClipPlane = 4f;
            var d = cam.GetUniversalAdditionalCameraData();
            if (d != null) { d.renderPostProcessing = true; d.antialiasing = AntialiasingMode.None; d.renderShadows = true; d.requiresDepthTexture = true; d.requiresColorTexture = false; d.dithering = true; }
        }

        /// <summary>The point lies in the picture (roughly): what happens there is drawn with full detail although the player's own eye is far away.</summary>
        public bool Sees(Vector3 p) { return Subject != null && !closing && (p - Subject.pos).sqrMagnitude < 9f * Subject.radius * Subject.radius; }

        /// <summary>A capital ship has been lost. In the captain's seat it is shown; a pilot is close enough to see for himself.</summary>
        public void Show(Ship s)
        {
            if (s == null || s == G.W.flagship || G.W.mode != PlayerMode.Command || G.Game == null || G.Game.State != GameState.Playing || Gfx.Watching) return;
            if (Game.I != null && Game.I.B.Over) return;                              // (the ship that decides the battle has the whole screen)
            if (Subject != null && Subject.deadT < 5.5f && Subject.team != s.team && s.team == Team.Blue) return;       // two at once: the enemy's loss is worth more
            // the second picture costs a frame's share: lighter where the first one is
            int ms = Gfx.QualityLevel >= 2 ? 4 : Gfx.QualityLevel == 1 ? 2 : 1;
            cam.GetUniversalAdditionalCameraData().renderShadows = Gfx.QualityLevel >= 1; every = Gfx.QualityLevel >= 2 ? 0.032f : 0.049f;
            if (Picture != null && Picture.antiAliasing != ms) { Picture.Release(); Picture.antiAliasing = ms; }
            if (Picture == null) Picture = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "Telescope", antiAliasing = ms };
            Subject = s; Name = s.name ?? ""; Side = s.team;
            t = 0f; gone = 0f; next = 0f; closing = false; Open = 0f; back = 0f; seed = s.id * 7.3f;
            // from where the player stands, but never end-on, and with no other ship in the way
            dir = Gfx.Vantage(s, Mathf.Max(s.radius, 100f) * 3.4f, (Gfx.CamT.position - s.pos).normalized, 0.9f, 0f);
            Place(0f);
        }

        void Place(float dt)
        {
            float R = Mathf.Max(Subject.radius, 100f);
            // it settles on her, creeps closer, and is drawn back when the last fire comes
            back = Mathf.MoveTowards(back, Subject.deadT > 5.3f || gone > 0f ? 1f : 0f, dt * 0.7f);
            float dist = R * (Mathf.Lerp(4.1f, 3.35f, M.Ease(t / 5f)) + 1.3f * M.Ease(back));
            Vector3 d = Quaternion.AngleAxis(t * 1.6f, Vector3.up) * dir;
            at = Subject.pos + d * dist; Distance = dist;
            // the hand on the training gear is never quite still, and each great blast reaches the glass
            float hit = Mathf.Exp(-Mathf.Abs(Subject.deadT - 2.75f) * 2.6f) * 0.9f + (Subject.deadT > 5.4f ? Mathf.Exp(-(Subject.deadT - 5.4f) * 2.2f) : 0f) + Mathf.Exp(-t * 3f) * 0.6f, k = t * 0.9f + seed, q = Time.unscaledTime * 21f;
            var sway = new Vector3(Mathf.PerlinNoise(k, 0.2f) - 0.5f, Mathf.PerlinNoise(3.7f, k) - 0.5f, 0f) * 0.9f + new Vector3(Mathf.PerlinNoise(q, 5.1f) - 0.5f, Mathf.PerlinNoise(8.3f, q) - 0.5f, 0f) * (1.5f * hit * Gfx.ShakeScale);
            tr.SetPositionAndRotation(at, Quaternion.LookRotation(Subject.pos + Vector3.up * (R * 0.03f) - at, Vector3.up) * Quaternion.Euler(sway));
        }

        public void Tick(float udt)
        {
            if (Subject == null) return;
            bool playing = G.Game != null && G.Game.State == GameState.Playing;
            if (G.Game != null && G.Game.State == GameState.Paused) return;
            t += udt;
            if (!G.W.ships.Contains(Subject)) gone += udt;
            if (!playing || G.W.mode != PlayerMode.Command || Gfx.Film || gone > 2.3f || t > 16f) closing = true;
            Open = Mathf.MoveTowards(Open, closing ? 0f : 1f, udt / (closing ? 0.22f : 0.34f));
            if (closing && Open <= 0f) { Subject = null; return; }
            Place(udt);
            next -= udt;
            if (next > 0f) return;
            next = Mathf.Max(next + every, 0f);
            Gfx.Scenery(at);
            cam.targetTexture = Picture;
            cam.Render();
            Gfx.Scenery(Gfx.CamT.position);
        }
    }
}
