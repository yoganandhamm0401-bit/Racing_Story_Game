using System.IO;
using UnityEditor;
using UnityEngine;

namespace RacingStory.Cars.EditorTools
{
    // Landscape-only, like other mobile racing games: the screen auto-rotates between the two
    // landscape directions (phone turned either way) but never goes portrait.
    // Runs once while Assets/Tyson/Editor/RUN_LANDSCAPE_SETUP.txt exists, or from the menu.
    [InitializeOnLoad]
    static class LandscapeSetup
    {
        const string Marker = "Assets/Tyson/Editor/RUN_LANDSCAPE_SETUP.txt";

        static LandscapeSetup()
        {
            if (!File.Exists(Marker)) return;
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode)
                    return;
                AssetDatabase.DeleteAsset(Marker);
                Apply();
            };
        }

        [MenuItem("Racing Story/Set Landscape Orientation")]
        public static void Apply()
        {
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.useAnimatedAutorotation = true;
            // write ProjectSettings.asset now (SaveAssets alone leaves player settings in memory)
            var ps = Unsupported.GetSerializedAssetInterfaceSingleton("PlayerSettings");
            if (ps != null) EditorUtility.SetDirty(ps);
            AssetDatabase.SaveAssets();
            EditorApplication.ExecuteMenuItem("File/Save Project");
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/tyson_landscape_report.txt",
                "orientation=" + PlayerSettings.defaultInterfaceOrientation +
                " portrait=" + PlayerSettings.allowedAutorotateToPortrait +
                " landscapeL=" + PlayerSettings.allowedAutorotateToLandscapeLeft +
                " landscapeR=" + PlayerSettings.allowedAutorotateToLandscapeRight);
            Debug.Log("LandscapeSetup: game is now landscape-only (auto-rotates between left and right).");
        }
    }
}
