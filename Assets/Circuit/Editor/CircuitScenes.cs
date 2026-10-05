using System.IO;
using System.Linq;
using RacingStory.Cars;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RacingStory.Circuit.EditorTools
{
    // Creates the two circuit scenes (existing scenes are not touched):
    //   Assets/Circuit/Scenes/EsportsCircuit.unity     - single player 3-lap race from Grid_01
    //   Assets/Circuit/Scenes/EsportsCircuit_MP.unity  - 6-player Photon room on the circuit
    // Runs once automatically while Assets/Circuit/Editor/RUN_CIRCUIT_SETUP.txt exists.
    [InitializeOnLoad]
    public static class CircuitScenes
    {
        public const string ScenePath = "Assets/Circuit/Scenes/EsportsCircuit.unity";
        public const string MpScenePath = "Assets/Circuit/Scenes/EsportsCircuit_MP.unity";
        const string CarPrefab = "Assets/Tyson/Prefabs/Tyson_WO03.prefab";
        const string Marker = "Assets/Circuit/Editor/RUN_CIRCUIT_SETUP.txt";

        static CircuitScenes()
        {
            if (!File.Exists(Marker)) return;
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
                AssetDatabase.DeleteAsset(Marker);
                CreateScenes();
            };
        }

        [MenuItem("Racing Story/Circuit/Create Esports Circuit Scenes")]
        public static void CreateScenes()
        {
            var active = SceneManager.GetActiveScene();
            if (active.isDirty && !Application.isBatchMode)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            }
            if (!AssetDatabase.IsValidFolder("Assets/Circuit/Scenes")) AssetDatabase.CreateFolder("Assets/Circuit", "Scenes");

            BuildScene(ScenePath, multiplayer: false);
#if PHOTON_UNITY_NETWORKING
            BuildScene(MpScenePath, multiplayer: true);
#endif
            var list = EditorBuildSettings.scenes.ToList();
            foreach (var p in new[] { ScenePath, MpScenePath })
                if (File.Exists(p) && list.All(s => s.path != p)) list.Add(new EditorBuildSettingsScene(p, true));
            EditorBuildSettings.scenes = list.ToArray();
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Debug.Log("CIRCUIT_SCENES_BUILT");
        }

        static void BuildScene(string path, bool multiplayer)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.62f, 0.75f);
            RenderSettings.ambientEquatorColor = new Color(0.45f, 0.46f, 0.45f);
            RenderSettings.ambientGroundColor = new Color(0.2f, 0.22f, 0.18f);
            var sun = new GameObject("Directional Light").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.15f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(48f, -30f, 0f);
            QualitySettings.shadowDistance = Mathf.Max(QualitySettings.shadowDistance, 120f);

            var root = new GameObject(CircuitBuilder.RootName);
            CircuitBuilder.Build(root);
            var race = root.GetComponentInChildren<RaceManager>();

            new GameObject("CarInput").AddComponent<CarInput>();

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.farClipPlane = 2500f;
            camGo.AddComponent<AudioListener>();
            var rig = camGo.AddComponent<CarCameraRig>();

            var mobile = new GameObject("CarMobileControls").AddComponent<CarMobileControls>();
            mobile.cameraRig = rig;
            var hud = new GameObject("RaceHUD").AddComponent<RaceHUD>();
            hud.race = race;
            new GameObject("MiniMap").AddComponent<MiniMapUI>().race = race;           // round map, top right
            new GameObject("Leaderboard").AddComponent<LeaderboardUI>().race = race;   // live standings, top left
            new GameObject("RaceResults").AddComponent<RaceResultsUI>().race = race;   // classification table

            if (!multiplayer)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CarPrefab);
                var g = race.grid[0];
                var car = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                car.transform.SetPositionAndRotation(g.position, g.rotation);
                var physics = car.GetComponent<CarPhysicsController>();
                rig.car = physics;
                rig.fppPoint = FindDeep(car.transform, "FPP_Camera_Point");
                rig.tppPoint = FindDeep(car.transform, "TPP_Camera_Point");
                rig.tppLookAt = FindDeep(car.transform, "TPP_LookAt_Point");
                camGo.transform.SetPositionAndRotation(g.position - g.forward * 6f + Vector3.up * 2f, g.rotation);
                mobile.car = physics;
                mobile.lights = car.GetComponent<CarLights>();
                var dbg = new GameObject("CarDebugHUD").AddComponent<CarDebugHUD>();
                dbg.car = physics; dbg.cameraRig = rig; dbg.lights = mobile.lights;
                dbg.showTelemetry = false;

                var test = new GameObject("CircuitTestRunner").AddComponent<CircuitAutoTest>();
                test.carPrefab = prefab;
                test.sceneCar = physics;
                new GameObject("RaceFlow").AddComponent<SinglePlayerRaceFlow>().race = race;
            }
#if PHOTON_UNITY_NETWORKING
            else
            {
                var mgr = new GameObject("MultiplayerManager").AddComponent<RacingStory.Multiplayer.MultiplayerManager>();
                mgr.spawnPoints = race.grid;          // player slot N spawns on Grid_0N = Team N
                mgr.cameraRig = rig;
                mgr.mobileControls = mobile;
                mgr.maxPlayers = RaceManager.MaxPlayers;
                race.autoStart = false;               // the host starts the race from the room card
                var g = race.grid[0];
                camGo.transform.SetPositionAndRotation(g.position - g.forward * 25f + Vector3.up * 8f, g.rotation * Quaternion.Euler(12f, 0f, 0f));
            }
#endif
            EditorSceneManager.SaveScene(scene, path);
        }

        static Transform FindDeep(Transform p, string n)
        {
            if (p.name == n) return p;
            foreach (Transform c in p) { var r = FindDeep(c, n); if (r != null) return r; }
            return null;
        }
    }
}
