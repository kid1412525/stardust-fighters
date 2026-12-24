using System.Collections.Generic;
using System.IO;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.Rendering;

namespace Star
{
    /// <summary>
    /// A graphics driver builds every combination of shader and state the first time it is drawn; after an installation the first battle stuttered for
    /// it. Test runs wrote the combinations down (-trace file), one list for each quality level, and here they are built a few at a time on
    /// the worker threads while the title comes up. A list only counts for the graphics interface it was written with. For the others (Windows:
    /// Direct3D 11, which knows no such combinations) the shader variants alone are listed as text, and made ready one or two a frame.
    /// </summary>
    public static class Warm
    {
        const int Batch = 10;
        static GraphicsStateCollection set; static JobHandle job;
        static ShaderVariantCollection plain; static int plainAll;
        /// <summary>Test: combinations met so far in a traced run (-1: not traced).</summary>
        public static int Known { get { return tracing ? set.totalGraphicsStateCount : -1; } }
        static readonly string useList = Arg("-usewarm");           // (test: a list from somewhere else)
        static string Arg(string name) { string[] a = System.Environment.GetCommandLineArgs(); int i = System.Array.IndexOf(a, name); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }
        static bool going, tracing; static int level = -1, last, stuck; static string traceTo; static float began;
        static readonly bool asText = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-plainwarm") >= 0;      // (to try the text list where the other kind exists)

        static string List(int quality) { return useList ?? Path.Combine(Application.streamingAssetsPath, "pipelines_" + SystemInfo.graphicsDeviceType.ToString().ToLowerInvariant() + "_" + quality + ".graphicsstate"); }

        /// <summary>Test: write down what this run draws; several runs into the same file add up.</summary>
        public static void Init()
        {
            string[] a = System.Environment.GetCommandLineArgs(); int i = System.Array.IndexOf(a, "-trace");
            if (i < 0 || i + 1 >= a.Length) return;
            traceTo = a[i + 1];
            set = new GraphicsStateCollection();
            if (File.Exists(traceTo)) set.LoadFromFile(traceTo);
            tracing = set.BeginTrace();
            Debug.Log("[Warm] trace " + tracing + ", " + set.totalGraphicsStateCount + " known");
        }

        public static void For(int quality)
        {
            if (tracing || quality == level) return;
            level = quality;
            try
            {
                Stop();
                string p = List(quality);
                if (asText || !File.Exists(p)) { Plain(Path.Combine(Application.streamingAssetsPath, "variants_" + quality + ".txt")); return; }
                var s = new GraphicsStateCollection();
                if (!s.LoadFromFile(p) || s.graphicsDeviceType != SystemInfo.graphicsDeviceType || s.runtimePlatform != Application.platform || s.totalGraphicsStateCount == 0) { Plain(Path.Combine(Application.streamingAssetsPath, "variants_" + quality + ".txt")); return; }
                set = s; going = true; last = -1; stuck = 0; began = Time.realtimeSinceStartup;
            }
            catch (System.Exception e) { going = false; Debug.LogWarning("[Warm] " + e.Message); }
        }

        /// <summary>One line for each variant: shader, kind of pass, keywords.</summary>
        static void Plain(string path)
        {
            plain = null;
            if (!File.Exists(path)) return;
            var c = new ShaderVariantCollection(); int unknown = 0;
            foreach (string line in File.ReadAllLines(path))
            {
                string[] f = line.Split('\t'); int pass;
                if (f.Length < 3 || !int.TryParse(f[1], out pass)) continue;
                Shader sh = Shader.Find(f[0]);
                if (sh == null) { unknown++; continue; }
                try { c.Add(new ShaderVariantCollection.ShaderVariant(sh, (PassType)pass, f[2].Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries))); }
                catch (System.ArgumentException) { unknown++; }
            }
            if (c.variantCount == 0) return;
            plain = c; plainAll = c.variantCount; began = Time.realtimeSinceStartup;
            if (unknown > 0) Debug.Log("[Warm] " + unknown + " variants of the list are not in this build");
        }
        /// <summary>What has been traced, written so that every graphics interface can use it.</summary>
        static int WritePlain(string path)
        {
            var all = new List<GraphicsStateCollection.ShaderVariant>(); set.GetVariants(all);
            var lines = new SortedSet<string>(System.StringComparer.Ordinal); var mode = new ShaderTagId("LightMode");
            foreach (var v in all)
            {
                if (v.shader == null) continue;
                string tag = v.shader.FindPassTagValue((int)v.passId.SubshaderIndex, (int)v.passId.PassIndex, mode).name;
                PassType[] kinds = string.IsNullOrEmpty(tag) ? new[] { PassType.Normal, PassType.ScriptableRenderPipeline, PassType.ScriptableRenderPipelineDefaultUnlit }      // (full-screen passes carry no mark; which kind they count as is not told)
                    : new[] { tag == "SRPDefaultUnlit" ? PassType.ScriptableRenderPipelineDefaultUnlit : tag == "ShadowCaster" ? PassType.ShadowCaster : tag == "MotionVectors" ? PassType.MotionVectors : PassType.ScriptableRenderPipeline };
                var keys = new List<string>(); if (v.keywords != null) foreach (var k in v.keywords) keys.Add(k.name);
                keys.Sort(System.StringComparer.Ordinal);
                foreach (PassType kind in kinds) lines.Add(v.shader.name + "\t" + (int)kind + "\t" + string.Join(" ", keys));
            }
            File.WriteAllLines(path, lines);
            return lines.Count;
        }

        public static void Tick()
        {
            if (plain != null && plain.WarmUpProgressively(2))
            {
                Debug.Log("[Warm] " + plainAll + " shader variants in " + (Time.realtimeSinceStartup - began).ToString("F1") + " s");
                plain = null;
            }
            if (!going || !job.IsCompleted) return;
            job.Complete();
            int done = set.completedWarmupCount;
            stuck = done == last ? stuck + 1 : 0; last = done;
            if (set.isWarmedUp || done >= set.totalGraphicsStateCount || stuck > 20)
            {
                going = false;
                Debug.Log("[Warm] " + done + " of " + set.totalGraphicsStateCount + " states in " + (Time.realtimeSinceStartup - began).ToString("F1") + " s");
                return;
            }
            job = set.WarmUpProgressively(Batch);
        }

        static void Stop() { if (going) { job.Complete(); going = false; } plain = null; }

        public static void Quit()
        {
            Stop();
            if (!tracing) return;
            tracing = false;
            set.EndTrace();
            bool ok = set.SaveToFile(traceTo);
            Debug.Log("[Warm] traced " + set.variantCount + " variants, " + set.totalGraphicsStateCount + " states → " + traceTo + (ok ? "" : " FAILED") + ", " + WritePlain(traceTo + ".txt") + " lines of text");
        }
    }
}
