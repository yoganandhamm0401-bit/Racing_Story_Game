using System.IO;
using UnityEditor;

namespace RacingStory.Cars.EditorTools
{
    // Runs "Racing Story > Tyson > Setup Everything" once, automatically, the first time the
    // editor compiles these scripts after the Tyson files are dropped into the project.
    // The marker file is deleted afterwards; use the menu to run it again.
    [InitializeOnLoad]
    static class TysonAutoSetup
    {
        const string Marker = "Assets/Tyson/Editor/RUN_SETUP_ONCE.txt";

        static TysonAutoSetup()
        {
            if (!File.Exists(Marker)) return;
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode)
                    return;   // tries again after the next domain reload
                AssetDatabase.DeleteAsset(Marker);
                TysonCarSetup.RunAll();
            };
        }
    }
}
