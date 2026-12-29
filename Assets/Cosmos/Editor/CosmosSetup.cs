using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
#if UNITY_2021_2_OR_NEWER
using UnityEditor.Build;
#endif

namespace Cosmos.EditorTools
{
    /// <summary>One-click project setup: product name, app icon, linear colour space and a start scene in Build Settings.</summary>
    public static class CosmosSetup
    {
        const string IconPath = "Assets/Cosmos/Art/Icon/AppIcon_1024.png";
        const string ScenePath = "Assets/Cosmos/CosmosSandbox.unity";

        [MenuItem("Cosmos/Setup Project")]
        public static void Setup()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            PlayerSettings.productName = "Cosmos Sandbox";
            PlayerSettings.colorSpace = ColorSpace.Linear;

            Texture2D icon = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath);
            if (icon != null)
            {
#if UNITY_2021_2_OR_NEWER
                PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
#else
                PlayerSettings.SetIconsForTargetGroup(BuildTargetGroup.Unknown, new[] { icon });
#endif
            }
            else Debug.LogWarning("Cosmos: icon not found at " + IconPath);

            if (!System.IO.File.Exists(ScenePath))
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                EditorSceneManager.SaveScene(scene, ScenePath);
            }
            else EditorSceneManager.OpenScene(ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            Debug.Log("Cosmos Sandbox is set up. Press Play. (The game boots itself; the scene can stay empty.)");
        }
    }
}
