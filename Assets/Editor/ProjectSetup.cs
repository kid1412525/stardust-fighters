// Project setup and build entry points, runnable from the menu (Stardust/…) or headless:
//   Unity -batchmode -quit -projectPath . -executeMethod Star.EditorTools.ProjectSetup.Run
//   Unity -batchmode -quit -projectPath . -executeMethod Star.EditorTools.Build.Mac
//   Unity -batchmode -quit -projectPath . -executeMethod Star.EditorTools.Build.Windows   (needs the Windows build support module)
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Star.EditorTools
{
    public static class ProjectSetup
    {
        public const string ScenePath = "Assets/Scenes/Main.unity";

        [MenuItem("Stardust/Setup Project")]
        public static void Run()
        {
            // The game builds itself from code (Star.Boot), so the only scene is an empty one.
            if (!File.Exists(ScenePath))
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                Directory.CreateDirectory("Assets/Scenes");
                EditorSceneManager.SaveScene(scene, ScenePath);
            }
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };

            PlayerSettings.companyName = "FableWorks";
            PlayerSettings.productName = "Stardust Fighters";
            PlayerSettings.bundleVersion = "1.1.0";
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.defaultIsNativeResolution = true;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;
            // Windows: Direct3D 11 first (tested, and its shader list is the one that is prepared), 12 only where 11 is missing
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] { UnityEngine.Rendering.GraphicsDeviceType.Direct3D11 });
            PlayerSettings.enableFrameTimingStats = true;        // GPU milliseconds for the automated runs
            PlayerSettings.SplashScreen.showUnityLogo = true;
            PlayerSettings.SplashScreen.backgroundColor = new Color(0.01f, 0.02f, 0.05f);

            // the application's icon, one picture for all sizes (Tools/ui/icon.py)
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Editor/Icon.png");
            if (icon != null)
            {
                var icons = new Texture2D[PlayerSettings.GetIconSizes(NamedBuildTarget.Standalone, IconKind.Application).Length];
                for (int i = 0; i < icons.Length; i++) icons[i] = icon;
                PlayerSettings.SetIcons(NamedBuildTarget.Standalone, icons, IconKind.Application);
            }

            // Render pipeline asset used by the desktop quality level: ships are hundreds of metres long, so shadows reach kilometres.
            var rp = AssetDatabase.LoadAssetAtPath<Object>("Assets/Settings/PC_RPAsset.asset");
            if (rp != null)
            {
                var so = new SerializedObject(rp);
                Set(so, "m_SupportsHDR", true);
                Set(so, "m_MSAA", 1);
                Set(so, "m_MainLightShadowsSupported", true);
                Set(so, "m_MainLightShadowmapResolution", 4096);
                Set(so, "m_AdditionalLightsRenderingMode", 1);
                Set(so, "m_AdditionalLightsPerObjectLimit", 8);
                Set(so, "m_AdditionalLightShadowsSupported", false);
                Set(so, "m_SoftShadowsSupported", true);
                Set(so, "m_ShadowDistance", 4200f);
                Set(so, "m_ShadowCascadeCount", 4);
                var c4 = so.FindProperty("m_Cascade4Split");
                if (c4 != null) c4.vector3Value = new Vector3(0.045f, 0.13f, 0.38f);
                Set(so, "m_CascadeBorder", 0.1f);
                Set(so, "m_ShadowDepthBias", 0.5f);
                Set(so, "m_ShadowNormalBias", 0.7f);
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(rp);
            }
            // UI panel settings as an asset (the editor attaches text data to assets, not to panels created at runtime)
            const string panelPath = "Assets/Resources/UI/Panel.asset";
            var ps = AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.PanelSettings>(panelPath);
            if (ps == null) { ps = ScriptableObject.CreateInstance<UnityEngine.UIElements.PanelSettings>(); AssetDatabase.CreateAsset(ps, panelPath); }
            ps.themeStyleSheet = AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.ThemeStyleSheet>("Assets/Resources/UI/Theme.tss");
            EditorUtility.SetDirty(ps);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[Stardust] project setup done");
        }

        static void Set(SerializedObject so, string name, bool v) { var p = so.FindProperty(name); if (p != null) p.boolValue = v; }
        static void Set(SerializedObject so, string name, int v) { var p = so.FindProperty(name); if (p != null) p.intValue = v; }
        static void Set(SerializedObject so, string name, float v) { var p = so.FindProperty(name); if (p != null) p.floatValue = v; }

        [MenuItem("Stardust/Play From Start")]
        public static void Play()
        {
            Run();
            EditorSceneManager.OpenScene(ScenePath);
            EditorApplication.isPlaying = true;
        }
    }

    public static class Build
    {
        [MenuItem("Stardust/Build macOS App")]
        public static void Mac() { MacApp("Builds/StardustFighters.app", BuildOptions.None); }

        /// <summary>For -trace runs only (Warm.cs): Unity writes down graphics states in development builds alone.</summary>
        [MenuItem("Stardust/Build macOS App for tracing")]
        public static void MacTrace() { MacApp("Builds/Trace/StardustFighters.app", BuildOptions.Development); }

        static void MacApp(string path, BuildOptions options)
        {
            ProjectSetup.Run();
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { ProjectSetup.ScenePath },
                locationPathName = path,
                target = BuildTarget.StandaloneOSX,
                options = options,
            };
            BuildReport report = BuildPipeline.BuildPlayer(opts);
            BuildSummary s = report.summary;
            Debug.Log("[Stardust] build " + s.result + " — " + (s.totalSize / (1024 * 1024)) + " MB, " + s.totalErrors + " errors, " + s.totalWarnings + " warnings → " + s.outputPath);
            if (s.result != BuildResult.Succeeded && Application.isBatchMode) EditorApplication.Exit(1);
        }

        [MenuItem("Stardust/Build Windows")]
        public static void Windows()
        {
            ProjectSetup.Run();
            Directory.CreateDirectory("Builds/Windows");
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { ProjectSetup.ScenePath },
                locationPathName = "Builds/Windows/StardustFighters.exe",
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
            };
            BuildReport report = BuildPipeline.BuildPlayer(opts);
            BuildSummary s = report.summary;
            Debug.Log("[Stardust] build " + s.result + " — " + (s.totalSize / (1024 * 1024)) + " MB, " + s.totalErrors + " errors, " + s.totalWarnings + " warnings → " + s.outputPath);
            if (s.result != BuildResult.Succeeded && Application.isBatchMode) EditorApplication.Exit(1);
        }
    }

    /// <summary>Import rules: music stays compressed in memory, effects decompress on load; sky and planet maps keep their size.</summary>
    public sealed class ImportRules : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (assetPath.EndsWith("/Editor/Icon.png"))
            {
                var ii = (TextureImporter)assetImporter;
                ii.textureType = TextureImporterType.Default; ii.sRGBTexture = true; ii.mipmapEnabled = false; ii.npotScale = TextureImporterNPOTScale.None; ii.maxTextureSize = 1024;
                ii.textureCompression = TextureImporterCompression.Uncompressed; ii.alphaIsTransparency = true; ii.wrapMode = TextureWrapMode.Clamp;
                return;
            }
            if (assetPath.Contains("/Resources/Vfx/"))
            {
                // flipbooks of light and cover: numbers, not colours
                var vi = (TextureImporter)assetImporter;
                vi.textureType = TextureImporterType.Default; vi.sRGBTexture = false; vi.mipmapEnabled = true; vi.npotScale = TextureImporterNPOTScale.None; vi.maxTextureSize = 2048;
                vi.textureCompression = TextureImporterCompression.CompressedHQ; vi.anisoLevel = 1; vi.filterMode = FilterMode.Trilinear; vi.wrapMode = TextureWrapMode.Clamp;
                vi.alphaIsTransparency = false; vi.alphaSource = TextureImporterAlphaSource.FromInput;
                return;
            }
            if (assetPath.Contains("/Resources/Damage/"))
            {
                // breaches and burnt paint (Tools/damage): numbers, not colours
                var bi = (TextureImporter)assetImporter; bool tile = assetPath.EndsWith("Scorch.png");
                bi.textureType = TextureImporterType.Default; bi.sRGBTexture = false; bi.mipmapEnabled = true; bi.npotScale = TextureImporterNPOTScale.None; bi.maxTextureSize = 2048;
                bi.textureCompression = TextureImporterCompression.CompressedHQ; bi.anisoLevel = 4; bi.filterMode = FilterMode.Trilinear; bi.wrapMode = tile ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
                bi.alphaIsTransparency = false; bi.alphaSource = TextureImporterAlphaSource.FromInput;
                return;
            }
            if (assetPath.Contains("/Resources/UI/"))
            {
                // pictures of the menus: as drawn, no squeezing to a power of two
                var ui = (TextureImporter)assetImporter;
                ui.textureType = TextureImporterType.Default; ui.sRGBTexture = true; ui.mipmapEnabled = false; ui.npotScale = TextureImporterNPOTScale.None; ui.maxTextureSize = 2048;
                ui.textureCompression = TextureImporterCompression.Uncompressed; ui.alphaIsTransparency = true; ui.wrapMode = TextureWrapMode.Clamp; ui.filterMode = FilterMode.Bilinear;
                return;
            }
            if (assetPath.Contains("/Resources/Space/Rock"))
            {
                // the asteroids' ground: normals with a tone, and heights in sixteen bits
                bool relief = assetPath.EndsWith("_h.png");
                var ri = (TextureImporter)assetImporter;
                ri.textureType = TextureImporterType.Default; ri.sRGBTexture = false; ri.mipmapEnabled = true; ri.npotScale = TextureImporterNPOTScale.None; ri.maxTextureSize = 2048;
                ri.wrapModeU = TextureWrapMode.Repeat; ri.wrapModeV = TextureWrapMode.Clamp; ri.filterMode = FilterMode.Trilinear; ri.anisoLevel = relief ? 1 : 4;
                ri.alphaIsTransparency = false; ri.alphaSource = relief ? TextureImporterAlphaSource.None : TextureImporterAlphaSource.FromInput;
                ri.textureCompression = relief ? TextureImporterCompression.Uncompressed : TextureImporterCompression.CompressedHQ;
                if (relief)
                {
                    var ps = ri.GetPlatformTextureSettings("Standalone");
                    ps.overridden = true; ps.maxTextureSize = 2048; ps.format = TextureImporterFormat.R16;
                    ri.SetPlatformTextureSettings(ps);
                }
                return;
            }
            if (assetPath.EndsWith("/Resources/Space/Detail.png"))
            {
                // scanned wear: three numbers, laid over every ship and room as tiles in both directions
                var di = (TextureImporter)assetImporter;
                di.textureType = TextureImporterType.Default; di.sRGBTexture = false; di.mipmapEnabled = true; di.npotScale = TextureImporterNPOTScale.None; di.maxTextureSize = 2048;
                di.textureCompression = TextureImporterCompression.CompressedHQ; di.anisoLevel = 6; di.filterMode = FilterMode.Trilinear; di.wrapMode = TextureWrapMode.Repeat;
                di.alphaIsTransparency = false; di.alphaSource = TextureImporterAlphaSource.None;
                return;
            }
            if (!assetPath.Contains("/Resources/Space/") && !assetPath.Contains("/Resources/Livery/")) return;
            var imp = (TextureImporter)assetImporter;
            imp.textureType = TextureImporterType.Default; imp.sRGBTexture = true; imp.mipmapEnabled = true; imp.npotScale = TextureImporterNPOTScale.None;
            imp.maxTextureSize = 4096; imp.textureCompression = TextureImporterCompression.CompressedHQ; imp.anisoLevel = 4; imp.filterMode = FilterMode.Trilinear;
            imp.wrapModeU = assetPath.Contains("Ring") || assetPath.Contains("/Livery/") ? TextureWrapMode.Clamp : TextureWrapMode.Repeat; imp.wrapModeV = TextureWrapMode.Clamp;
            imp.alphaIsTransparency = false; imp.alphaSource = TextureImporterAlphaSource.FromInput;
            if (assetPath.Contains("/Livery/")) imp.mipMapsPreserveCoverage = false;
        }

        void OnPreprocessAudio()
        {
            var imp = (AudioImporter)assetImporter;
            bool music = assetPath.Contains("/Audio/Music/");
            var st = imp.defaultSampleSettings;
            st.loadType = music ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
            st.compressionFormat = music ? AudioCompressionFormat.Vorbis : AudioCompressionFormat.ADPCM;
            st.quality = 0.72f;
            st.preloadAudioData = true;
            imp.defaultSampleSettings = st;
            imp.forceToMono = false;
            imp.loadInBackground = music;
        }
    }
}
