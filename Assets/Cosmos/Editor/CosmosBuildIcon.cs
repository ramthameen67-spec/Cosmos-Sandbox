using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Cosmos.EditorTools
{
    // Apply the icon on the build machine, even if Setup Project was never run.
    public sealed class CosmosBuildIcon : IPreprocessBuildWithReport
    {
        public int callbackOrder => -1000;
        public void OnPreprocessBuild(BuildReport report)
        {
            if (report.summary.platform != BuildTarget.Android) return;
            const string path = "Assets/Cosmos/Art/Icon/AppIcon_1024.png";
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (icon == null) throw new BuildFailedException("Cosmos icon missing: " + path);
            PlayerSettings.SetIcons(NamedBuildTarget.Android, new[] { icon }, IconKind.Application);
            Debug.Log("Cosmos Sandbox: Android application icon assigned from " + path);
        }
    }
}
