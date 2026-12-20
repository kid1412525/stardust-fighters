// Project setup and build entry points, runnable from the menu (Stardust/…) or headless:
//   Unity -batchmode -quit -projectPath . -executeMethod Star.EditorTools.ProjectSetup.Run
//   Unity -batchmode -quit -projectPath . -executeMethod Star.EditorTools.Build.Mac
//   Unity -batchmode -quit -projectPath . -executeMethod Star.EditorTools.Build.Windows   (needs the Windows build support module)
using System.IO;
using UnityEditor;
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
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.defaultIsNativeResolution = true;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;
            PlayerSettings.SplashScreen.showUnityLogo = true;
            PlayerSettings.SplashScreen.backgroundColor = new Color(0.01f, 0.02f, 0.05f);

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
        public static void Mac()
        {
            ProjectSetup.Run();
            Directory.CreateDirectory("Builds");
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { ProjectSetup.ScenePath },
                locationPathName = "Builds/StardustFighters.app",
                target = BuildTarget.StandaloneOSX,
                options = BuildOptions.None,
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

    /// <summary>Import rules: music stays compressed in memory, effects decompress on load.</summary>
    public sealed class ImportRules : AssetPostprocessor
    {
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
