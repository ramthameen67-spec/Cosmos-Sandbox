using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

[InitializeOnLoad]
public class SetIcon : IPreprocessBuildWithReport
{
    const string IconPath = "Assets/Cosmos/icon.png";

    static SetIcon() { EditorApplication.delayCall += Apply; }

    public int callbackOrder => 0;
    public void OnPreprocessBuild(BuildReport report) { Apply(); }

    static void Apply()
    {
        var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath);
        if (icon == null) { Debug.LogWarning("Icon not found at " + IconPath); return; }
        PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
        AssetDatabase.SaveAssets();
    }
}
