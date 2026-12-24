using System.Collections.Generic;
using UnityEngine;

namespace Star
{
    /// <summary>
    /// The outline of one ship, for the interface to lay over the picture: whatever smoke, fire and shield glow is in front of her, the gunner sees
    /// where she lies. Her hull and main gun houses are filled in white in a small picture that covers just her place on the screen; a second pass
    /// makes a line of the shape (Silhouette.shader).
    /// </summary>
    public sealed class Silhouette
    {
        public RenderTexture Picture { get; private set; }

        // four sizes, so that the picture is never much finer or coarser than the pixels it ends up on
        readonly RenderTexture[] shape = new RenderTexture[4], line = new RenderTexture[4];
        readonly List<Mesh> mesh = new List<Mesh>(32); readonly List<Matrix4x4> at = new List<Matrix4x4>(32);
        Material m;
        static readonly int idClip = Shader.PropertyToID("_ToClip"), idShape = Shader.PropertyToID("_Shape"), idUnit = Shader.PropertyToID("_Unit");

        /// <summary>box: her place on the interface's panel (W × H units, y down). thick, seam: of the bright line and of the dark one outside it, in units. False: nothing to show.</summary>
        public bool Draw(Ship s, Rect box, float W, float H, float thick, float seam)
        {
            if (Views.I == null || Mats.ShSilhouette == null || box.width < 4f || box.height < 4f || !Views.I.Shape(s, mesh, at)) return false;
            if (m == null) m = new Material(Mats.ShSilhouette) { hideFlags = HideFlags.HideAndDontSave };
            float px = Mathf.Max(box.width, box.height * 2f) * Screen.height / Mathf.Max(1f, H);
            int k = px > 1100f ? 3 : px > 560f ? 2 : px > 280f ? 1 : 0, w = 256 << k;
            if (shape[k] == null)
            {
                shape[k] = new RenderTexture(w, w / 2, 0, RenderTextureFormat.R8, RenderTextureReadWrite.Linear) { name = "Shape", antiAliasing = 4, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
                line[k] = new RenderTexture(w, w / 2, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default) { name = "Outline", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            }

            // the camera's own projection, cut down to the box
            Camera cam = Gfx.Cam;
            float sw = box.width / W, sh = box.height / H, cx = box.center.x / W, cy = 1f - box.center.y / H;
            Matrix4x4 crop = Matrix4x4.identity;
            crop.m00 = 1f / sw; crop.m03 = (1f - 2f * cx) / sw;
            crop.m11 = 1f / sh; crop.m13 = (1f - 2f * cy) / sh;
            Matrix4x4 clip = GL.GetGPUProjectionMatrix(crop * cam.projectionMatrix, true) * cam.worldToCameraMatrix;

            RenderTexture prev = RenderTexture.active;
            Graphics.SetRenderTarget(shape[k]);
            GL.Clear(false, true, Color.clear);
            for (int i = 0; i < mesh.Count; i++)
            {
                m.SetMatrix(idClip, clip * at[i]);
                if (m.SetPass(0)) Graphics.DrawMeshNow(mesh[i], Matrix4x4.identity);
            }
            Graphics.SetRenderTarget(line[k]);
            m.SetTexture(idShape, shape[k]);
            m.SetVector(idUnit, new Vector4(1f / box.width, 1f / box.height, thick, seam));
            if (m.SetPass(1))
            {
                GL.Begin(GL.TRIANGLES);
                GL.Vertex3(0f, 0f, 0f); GL.Vertex3(1f, 0f, 0f); GL.Vertex3(1f, 1f, 0f);
                GL.Vertex3(0f, 0f, 0f); GL.Vertex3(1f, 1f, 0f); GL.Vertex3(0f, 1f, 0f);
                GL.End();
            }
            RenderTexture.active = prev;
            Picture = line[k];
            return true;
        }
    }
}
