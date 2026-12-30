using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

namespace Cosmos.ProjectSetup
{
    /// <summary>Keeps URP, the boot scene and the app icon in place, in the editor and on Unity Build Automation.</summary>
    [InitializeOnLoad]
    sealed class CosmosProjectSetup : IPreprocessBuildWithReport
    {
        const string Root = "Packages/com.cosmos.projectsetup/";
        const string PipelinePath = Root + "Rendering/CosmosURP.asset";
        const string ScenePath = Root + "Scenes/CosmosBoot.unity";
        const string IconPath = "Assets/Cosmos/Art/Icon/AppIcon_1024.png";

        static CosmosProjectSetup() { EditorApplication.delayCall += Apply; }

        public int callbackOrder { get { return -100; } }

        public void OnPreprocessBuild(BuildReport report) { Apply(); }

        static void Apply()
        {
            if (GraphicsSettings.defaultRenderPipeline == null)
            {
                RenderPipelineAsset pipeline = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(PipelinePath);
                if (pipeline != null) GraphicsSettings.defaultRenderPipeline = pipeline;
                else Debug.LogError("Cosmos: URP asset missing at " + PipelinePath);
            }
            if (EditorBuildSettings.scenes.Length == 0)
                EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            Texture2D icon = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath);
            if (icon != null) PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
        }
    }
}
