#if PHOTON_UNITY_NETWORKING
using System.IO;
using System.Linq;
using Photon.Pun;
using RacingStory.Cars;
using RacingStory.Multiplayer;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RacingStory.Cars.EditorTools
{
    // Builds the multiplayer pieces once Photon PUN 2 is in the project:
    //   Assets/Tyson/Resources/Tyson_WO03_Net.prefab  - variant of the car + PhotonView + CarNetworkSync
    //   Assets/Tyson/Scenes/TysonMultiplayer.unity     - test track, 6-slot grid, lobby/room manager
    // Runs once automatically while Assets/Tyson/Editor/RUN_MULTIPLAYER_SETUP.txt exists.
    [InitializeOnLoad]
    public static class TysonMultiplayerSetup
    {
        const string Marker = "Assets/Tyson/Editor/RUN_MULTIPLAYER_SETUP.txt";
        const string NetPrefabPath = "Assets/Tyson/Resources/Tyson_WO03_Net.prefab";
        public const string MpScenePath = "Assets/Tyson/Scenes/TysonMultiplayer.unity";

        static TysonMultiplayerSetup()
        {
            if (!File.Exists(Marker)) return;
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode)
                    return;
                AssetDatabase.DeleteAsset(Marker);
                BuildAll();
            };
        }

        [MenuItem("Racing Story/Multiplayer/Build Network Car + Multiplayer Scene")]
        public static void BuildAll()
        {
            if (!BuildNetPrefab()) return;
            BuildScene();
            ReportAppId();
        }

        static bool BuildNetPrefab()
        {
            var basePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(TysonCarSetup.PrefabPath);
            if (basePrefab == null) { Debug.LogError("TysonMultiplayerSetup: build the car prefab first (Racing Story > Tyson > Setup Everything)."); return false; }
            if (!AssetDatabase.IsValidFolder("Assets/Tyson/Resources")) AssetDatabase.CreateFolder("Assets/Tyson", "Resources");

            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(basePrefab, scene);
                go.name = "Tyson_WO03_Net";
                var view = go.GetComponent<PhotonView>();
                if (view == null) view = go.AddComponent<PhotonView>();
                var sync = go.GetComponent<CarNetworkSync>();
                if (sync == null) sync = go.AddComponent<CarNetworkSync>();
                view.Synchronization = ViewSynchronization.UnreliableOnChange;
                view.OwnershipTransfer = OwnershipOption.Fixed;
                view.ObservedComponents = new System.Collections.Generic.List<Component> { sync };
                PrefabUtility.SaveAsPrefabAsset(go, NetPrefabPath);   // saved as a variant of the car
                Debug.Log("TYSON_NET_PREFAB_BUILT: " + NetPrefabPath);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
            return true;
        }

        static void BuildScene()
        {
            if (!File.Exists(TysonCarSetup.ScenePath)) { Debug.LogError("TysonMultiplayerSetup: TysonTest scene missing."); return; }
            var active = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (active.isDirty && active.path == MpScenePath)
            {
                Debug.LogWarning("TysonMultiplayerSetup: save TysonMultiplayer first, then run the menu again.");
                return;
            }
            // start from a copy of the test track
            if (active.path == MpScenePath)
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetDatabase.DeleteAsset(MpScenePath);
            AssetDatabase.CopyAsset(TysonCarSetup.ScenePath, MpScenePath);

            active = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            // never throw away unsaved work: open alongside it instead (or stop if that's impossible)
            bool single = !active.isDirty;
            if (!single && string.IsNullOrEmpty(active.path))
            {
                Debug.LogWarning("TysonMultiplayerSetup: save or discard the open untitled scene, then run Racing Story > Multiplayer > Build Network Car + Multiplayer Scene.");
                return;
            }
            var scene = EditorSceneManager.OpenScene(MpScenePath, single ? OpenSceneMode.Single : OpenSceneMode.Additive);

            // the network spawns the cars: remove the placed test car and the dev HUD
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.GetComponent<CarPhysicsController>() != null || root.GetComponent<CarDebugHUD>() != null)
                    Object.DestroyImmediate(root);
            }

            var rig = Object.FindObjectsOfType<CarCameraRig>().FirstOrDefault(r => r.gameObject.scene == scene);
            var mobile = Object.FindObjectsOfType<CarMobileControls>().FirstOrDefault(m => m.gameObject.scene == scene);
            if (rig != null) { rig.car = null; rig.fppPoint = null; rig.tppPoint = null; rig.tppLookAt = null; }
            if (mobile != null) { mobile.car = null; mobile.lights = null; mobile.cameraRig = rig; }

            // 6-slot starting grid: 2 columns x 3 rows, staggered
            var grid = new GameObject("SpawnGrid");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(grid, scene);
            var points = new Transform[6];
            for (int i = 0; i < 6; i++)
            {
                var sp = new GameObject("Spawn_" + (i + 1)).transform;
                sp.SetParent(grid.transform, false);
                float x = (i % 2 == 0 ? -2.6f : 2.6f);
                float z = -(i / 2) * 9f - (i % 2) * 3f;
                sp.position = new Vector3(x, 0.05f, z);
                sp.rotation = Quaternion.identity;
                points[i] = sp;
            }

            var mgrGo = new GameObject("MultiplayerManager");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(mgrGo, scene);
            var mgr = mgrGo.AddComponent<MultiplayerManager>();
            mgr.spawnPoints = points;
            mgr.cameraRig = rig;
            mgr.mobileControls = mobile;

            if (rig != null)
            {
                rig.transform.position = new Vector3(0f, 6f, -22f);
                rig.transform.LookAt(new Vector3(0f, 0.5f, -5f));
            }

            EditorSceneManager.SaveScene(scene);
            var list = EditorBuildSettings.scenes.Where(s => s.path != MpScenePath).ToList();
            list.Insert(0, new EditorBuildSettingsScene(MpScenePath, true));
            EditorBuildSettings.scenes = list.ToArray();
            if (!single) EditorSceneManager.CloseScene(scene, true);
            Debug.Log("TYSON_MP_SCENE_BUILT: " + MpScenePath);
        }

        static void ReportAppId()
        {
            var settings = PhotonNetwork.PhotonServerSettings;
            bool hasId = settings != null && !string.IsNullOrEmpty(settings.AppSettings.AppIdRealtime);
            string report = "MULTIPLAYER SETUP\nnetPrefab: " + File.Exists(NetPrefabPath) + "\nscene: " + File.Exists(MpScenePath) +
                            "\nappId: " + (hasId ? "set" : "MISSING");
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/tyson_multiplayer_report.txt", report);
            if (!hasId)
                Debug.LogWarning("TysonMultiplayerSetup: Photon App ID is empty. Window > Photon Unity Networking > Highlight Server Settings and paste your App ID (PUN Realtime) from dashboard.photonengine.com.");
        }
    }
}
#endif
