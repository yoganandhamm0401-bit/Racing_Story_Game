using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace RacingStory.Cars.EditorTools
{
    // Imports Photon PUN 2 FREE from the local Asset Store cache (downloaded earlier through
    // the Package Manager), so no web download is needed. Runs once automatically while
    // Assets/Tyson/Editor/RUN_PHOTON_IMPORT.txt exists, or from the menu.
    [InitializeOnLoad]
    static class PhotonInstaller
    {
        const string Marker = "Assets/Tyson/Editor/RUN_PHOTON_IMPORT.txt";

        static string CachedPackage => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Unity", "Asset Store-5.x", "Photon Engine", "ScriptingNetwork", "PUN 2 - FREE.unitypackage");

        static bool PunInstalled => Directory.Exists("Assets/Photon/PhotonUnityNetworking");

        static PhotonInstaller()
        {
            if (!File.Exists(Marker)) return;
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode)
                    return;
                AssetDatabase.DeleteAsset(Marker);
                if (!PunInstalled) Import();
            };
        }

        [MenuItem("Racing Story/Multiplayer/Import Photon PUN 2 (from Asset Store cache)")]
        public static void Import()
        {
            if (PunInstalled) { Debug.Log("PhotonInstaller: PUN 2 is already in the project."); return; }
            if (!File.Exists(CachedPackage))
            {
                Debug.LogError("PhotonInstaller: PUN 2 FREE not found in the Asset Store cache. Open Window > Package Manager > My Assets, download 'PUN 2 - FREE', then run this again.\nExpected: " + CachedPackage);
                return;
            }
            Debug.Log("PhotonInstaller: importing " + CachedPackage);
            AssetDatabase.ImportPackage(CachedPackage, false);
        }
    }
}
