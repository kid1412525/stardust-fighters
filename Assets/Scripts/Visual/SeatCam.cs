using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Star
{
    /// <summary>
    /// The second camera, stacked on the main one, that draws whatever interior the player sits in (cockpit, bridge). Interiors live in a small
    /// space of their own at the world origin and share only rotations with the battle: millimetre detail stays steady however far out the
    /// fighting is, the rooms get crisp shadows of their own, and nothing in the world can poke through them.
    /// </summary>
    public static class SeatCam
    {
        public const int Layer = 20;
        public static Camera Cam;
        static Transform camT;
        static UniversalAdditionalCameraData baseData, overData;
        static object user;
        static float blast; static Vector3 blastDir = Vector3.up; static Color blastCol = Color.white;
        public static readonly int IdBlastDir = Shader.PropertyToID("_BlastDir"), IdBlastCol = Shader.PropertyToID("_BlastCol");

        public static bool Active => user != null;
        public static Vector4 BlastDir => new Vector4(blastDir.x, blastDir.y, blastDir.z, blast);
        public static Color BlastCol => blastCol;

        public static void Init()
        {
            Camera main = Gfx.Cam;
            main.cullingMask &= ~(1 << Layer);
            var go = new GameObject("Interior camera");
            Object.DontDestroyOnLoad(go);
            Cam = go.AddComponent<Camera>(); camT = go.transform;
            Cam.cullingMask = 1 << Layer; Cam.clearFlags = CameraClearFlags.Depth;
            Cam.nearClipPlane = 0.03f; Cam.farClipPlane = 12f; Cam.allowHDR = true;
            Cam.enabled = false;
            baseData = main.GetUniversalAdditionalCameraData(); overData = Cam.GetUniversalAdditionalCameraData();
            if (overData != null)
            {
                overData.renderType = CameraRenderType.Overlay;
                overData.renderShadows = true; overData.renderPostProcessing = false; overData.dithering = true;
                overData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing; overData.antialiasingQuality = AntialiasingQuality.High;
            }
            if (baseData != null && baseData.cameraStack != null) baseData.cameraStack.Add(Cam);
        }

        /// <summary>An interior takes the camera, or gives it back.</summary>
        public static void Use(object who, bool on)
        {
            if (on) { if (user == who) return; user = who; }
            else { if (user != who) return; user = null; }
            bool any = user != null;
            if (Cam.enabled == any) return;
            Cam.enabled = any; blast = 0f;
            // post-processing belongs to the last camera of the stack
            if (baseData != null) baseData.renderPostProcessing = !any;
            if (overData != null) overData.renderPostProcessing = any;
        }

        public static void Aim(Quaternion look, float fov)
        {
            camT.SetPositionAndRotation(Vector3.zero, look);
            Cam.fieldOfView = fov;
        }

        /// <summary>A flash outside (explosion, own guns) lights the room from that side.</summary>
        public static void Blast(Vector3 worldDir, Color c, float strength)
        {
            if (user == null || strength < blast) return;
            blast = Mathf.Min(strength, 5f); blastDir = worldDir.sqrMagnitude > 1e-4f ? worldDir.normalized : Vector3.up; blastCol = c;
        }

        public static void Tick(float dt) { blast = Mathf.Max(0f, blast - dt * (3f + blast * 9f)); }
    }
}
