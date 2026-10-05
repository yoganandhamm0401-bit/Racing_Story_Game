using System.Collections.Generic;
using System.Linq;
using RacingStory.Cars;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace RacingStory.Cars.EditorTools
{
    // Turns SourceArt/Tyson's exported Tyson_WO03.fbx into a playable prefab:
    //   1. FBX import settings + URP Lit materials (remapped by Blender material name)
    //   2. Prefab: Rigidbody, convex body collider, 4 WheelColliders, LODGroup and every
    //      Car* component wired to the model's named nodes
    //   3. (separate menu) an isolated TysonTest scene with a camera rig and test track
    // Like AICarPrefabSetup, construction happens in a throwaway ADDITIVE scratch scene so
    // whatever scene is open is never modified.
    public static class TysonCarSetup
    {
        const string Root = "Assets/Tyson";
        const string ModelPath = Root + "/Model/Tyson_WO03.fbx";
        const string MaterialDir = Root + "/Materials";
        public const string PrefabPath = Root + "/Prefabs/Tyson_WO03.prefab";
        public const string ScenePath = Root + "/Scenes/TysonTest.unity";

        // Kept in sync with SourceArt/Tyson/scripts/tyson_materials.py
        // name: base rgb, metallic, roughness, emission rgb (null = none), emission strength, alpha
        struct Spec
        {
            public Color baseColor; public float metal, rough; public Color? emission; public float strength; public float alpha;
            public Spec(float r, float g, float b, float m, float ro, Color? e = null, float s = 0, float a = 1)
            { baseColor = new Color(r, g, b); metal = m; rough = ro; emission = e; strength = s; alpha = a; }
        }

        static readonly Dictionary<string, Spec> Specs = new Dictionary<string, Spec>
        {
            { "M_Paint_White", new Spec(0.86f, 0.85f, 0.82f, 0f, 0.18f) },
            { "M_Paint_Black", new Spec(0.010f, 0.010f, 0.012f, 0f, 0.14f) },
            { "M_Gold_Accent", new Spec(0.80f, 0.56f, 0.28f, 1f, 0.30f) },
            { "M_Carbon_Matte", new Spec(0.025f, 0.025f, 0.028f, 0f, 0.55f) },
            { "M_Glass", new Spec(0.04f, 0.05f, 0.06f, 0f, 0.03f, null, 0, 0.35f) },
            { "M_Glass_Light", new Spec(0.85f, 0.85f, 0.88f, 0f, 0.02f, null, 0, 0.25f) },
            { "M_Tyre", new Spec(0.030f, 0.030f, 0.030f, 0f, 0.85f) },
            { "M_Rim_Black", new Spec(0.020f, 0.020f, 0.022f, 0.6f, 0.30f) },
            { "M_Brake_Disc", new Spec(0.35f, 0.35f, 0.36f, 1f, 0.42f) },
            { "M_Caliper_Gold", new Spec(0.72f, 0.50f, 0.20f, 0.8f, 0.35f) },
            { "M_Chrome", new Spec(0.80f, 0.80f, 0.82f, 1f, 0.08f) },
            { "M_Light_DRL", new Spec(0.90f, 0.95f, 1.00f, 0f, 0.10f, new Color(0.85f, 0.92f, 1f), 4) },
            { "M_Light_Head", new Spec(0.60f, 0.62f, 0.65f, 0.9f, 0.10f) },
            { "M_Light_Tail", new Spec(0.35f, 0.01f, 0.01f, 0f, 0.15f, new Color(1f, 0.04f, 0.02f), 1.5f) },
            { "M_Light_Brake", new Spec(0.30f, 0.01f, 0.01f, 0f, 0.15f, Color.black, 0) },
            { "M_Light_Reverse", new Spec(0.75f, 0.75f, 0.78f, 0f, 0.10f, Color.black, 0) },
            { "M_Light_Indicator", new Spec(0.60f, 0.30f, 0.02f, 0f, 0.15f, Color.black, 0) },
            { "M_Eye_White", new Spec(0.92f, 0.92f, 0.90f, 0f, 0.30f) },
            { "M_Eye_Iris", new Spec(0.36f, 0.19f, 0.07f, 0f, 0.25f) },
            { "M_Eye_Pupil", new Spec(0.005f, 0.004f, 0.003f, 0f, 0.10f) },
            { "M_Mouth", new Spec(0.45f, 0.04f, 0.05f, 0f, 0.40f) },
            { "M_Decal_Black", new Spec(0.012f, 0.012f, 0.014f, 0f, 0.30f) },
            { "M_Int_Leather", new Spec(0.020f, 0.020f, 0.022f, 0f, 0.55f) },
            { "M_Int_Alcantara", new Spec(0.045f, 0.045f, 0.048f, 0f, 0.90f) },
            { "M_Int_Plastic", new Spec(0.030f, 0.030f, 0.032f, 0f, 0.65f) },
            { "M_Int_Stitch_Gold", new Spec(0.75f, 0.52f, 0.22f, 0.3f, 0.50f) },
            { "M_Gauge_Face", new Spec(0.01f, 0.01f, 0.012f, 0f, 0.30f, new Color(0.05f, 0.06f, 0.08f), 1) },
            { "M_Gauge_Needle", new Spec(1f, 0.25f, 0.05f, 0f, 0.30f, new Color(1f, 0.25f, 0.05f), 3) },
            { "M_Gauge_Marks", new Spec(0.9f, 0.9f, 0.9f, 0f, 0.30f, new Color(0.9f, 0.9f, 0.95f), 1.5f) },
            { "M_Underbody", new Spec(0.02f, 0.02f, 0.02f, 0f, 0.80f) },
            { "M_Exhaust", new Spec(0.25f, 0.22f, 0.20f, 1f, 0.35f) },
            { "M_Suspension", new Spec(0.25f, 0.25f, 0.27f, 0.9f, 0.40f) },
            { "M_Spring_Gold", new Spec(0.70f, 0.48f, 0.18f, 0.7f, 0.40f) },
        };

        static readonly string[] Corners = { "FL", "FR", "RL", "RR" };
        static readonly string[] CornerNodes = { "Front_Left_Wheel", "Front_Right_Wheel", "Rear_Left_Wheel", "Rear_Right_Wheel" };

        [MenuItem("Racing Story/Tyson/1. Import Model + Build Prefab")]
        public static void BuildAll()
        {
            if (!ConfigureImport()) return;
            BuildPrefab();
        }

        [MenuItem("Racing Story/Tyson/2. Build Test Scene")]
        public static void BuildTestSceneMenu() => BuildTestScene();

        [MenuItem("Racing Story/Tyson/3. Run Drive Test")]
        public static void DriveTestMenu() => Debug.Log(DriveTest());


        const string ReportPath = "Logs/tyson_setup_report.txt";   // Temp/ is wiped on exit

        // Unity -batchmode -quit -projectPath <proj> -executeMethod RacingStory.Cars.EditorTools.TysonCarSetup.BatchSetup
        public static void BatchSetup() => RunAll();

        // Import + prefab + test scene + drive test; report goes to the console and Logs/.
        [MenuItem("Racing Story/Tyson/Setup Everything")]
        public static void RunAll()
        {
            var report = new System.Text.StringBuilder();
            try
            {
                AssetDatabase.Refresh();
                if (!ConfigureImport()) { report.AppendLine("FAIL import"); return; }
                BuildPrefab();
                report.AppendLine("prefab: " + (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null));
                BuildTestScene();
                report.AppendLine("scene: " + System.IO.File.Exists(ScenePath));
                report.AppendLine(DriveTest());
            }
            catch (System.Exception e)
            {
                report.AppendLine("EXCEPTION " + e);
            }
            finally
            {
                System.IO.Directory.CreateDirectory("Logs");
                System.IO.File.WriteAllText(ReportPath, report.ToString());
                Debug.Log("TYSON_BATCH_REPORT\n" + report);
            }
        }

        // Drives the prefab on a flat plane with scripted inputs in an isolated preview scene (its own physics), so the
        // physics can be verified without entering play mode (works in batch mode too).
        static string DriveTest()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null) return "drive test: no prefab";
            var sb = new System.Text.StringBuilder("DRIVE TEST\n");
            var scene = EditorSceneManager.NewPreviewScene();      // own physics, never touches open scenes
            var phys = scene.GetPhysicsScene();
            try
            {
                var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
                ground.transform.localScale = new Vector3(200f, 1f, 200f);
                SceneManager_Move(ground, scene);
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                go.transform.position = new Vector3(0f, 0.25f, 0f);
                var car = go.GetComponent<CarPhysicsController>();
                car.useExternalInput = true;
                car.Initialize();
                const float dt = 0.02f;
                var t = go.transform;

                float minSpeed = 0f;
                void Run(float seconds, float throttle, float brake, float steer)
                {
                    car.externalThrottle = throttle; car.externalBrake = brake; car.externalSteer = steer;
                    minSpeed = float.MaxValue;
                    for (float s = 0; s < seconds; s += dt)
                    {
                        car.Step(dt); phys.Simulate(dt);
                        minSpeed = Mathf.Min(minSpeed, car.SpeedKmh);
                    }
                }
                string State() => $"pos=({t.position.x:0.0},{t.position.y:0.00},{t.position.z:0.0}) " +
                                  $"yaw={t.eulerAngles.y:0.0} up={t.up.y:0.000} speed={car.SpeedKmh:0.0}km/h " +
                                  $"fwd={car.ForwardSpeed:0.0}m/s gear={car.Gear} rpm={car.EngineRpm:0}";

                Run(2f, 0, 0, 0);
                float restY = t.position.y;
                sb.AppendLine("settled:   " + State());
                bool settled = t.up.y > 0.99f && Mathf.Abs(car.ForwardSpeed) < 0.3f;
                // the visible body and the physics hull must lie flat along the car (catches
                // FBX axis mistakes the wheel-only physics can't see)
                var bodyB = FindDeep(t, "Body_Shell").GetComponent<Renderer>().bounds;
                var hullB = FindDeep(t, "Collider_Body").GetComponent<Collider>().bounds;
                bool bodyFlat = bodyB.size.z > bodyB.size.y * 2.5f && bodyB.min.y > 0.03f && bodyB.max.y < 1.6f;
                bool hullFlat = hullB.size.z > hullB.size.y * 2.5f && hullB.min.y > 0.03f;
                sb.AppendLine($"body bounds: min={bodyB.min:F2} max={bodyB.max:F2}  hull: min={hullB.min:F2} max={hullB.max:F2}");

                float t100 = -1f, elapsed = 0f, speed4 = 0f;
                car.externalThrottle = 1f; car.externalBrake = 0f; car.externalSteer = 0f;
                for (; elapsed < 10f; elapsed += dt)
                {
                    car.Step(dt); phys.Simulate(dt);
                    if (t100 < 0f && car.SpeedKmh >= 100f) t100 = elapsed;
                    if (Mathf.Abs(elapsed - 4f) < dt * 0.5f) speed4 = car.SpeedKmh;
                }
                sb.AppendLine($"0-10s gas: {State()}  0-100 km/h in {t100:0.0}s, {speed4:0} km/h at 4s");
                bool forward = car.ForwardSpeed > 10f && t.position.z > 20f;
                bool shifted = car.Gear >= 3;

                float yaw0 = t.eulerAngles.y;
                Run(1.5f, 0f, 1f, 0f);                 // slow to a sensible cornering speed
                yaw0 = t.eulerAngles.y;
                car.externalThrottle = 0.3f; car.externalBrake = 0f; car.externalSteer = 1f;
                for (int k = 0; k < 150; k++)
                {
                    car.Step(dt); phys.Simulate(dt);
                    if (k % 30 == 0)
                    {
                        var line = new System.Text.StringBuilder($"  t={k * dt:0.00} v={car.SpeedKmh:0} fwd={car.ForwardSpeed:0.0} steer={car.SteerAngle:0.0} yawRate={go.GetComponent<Rigidbody>().angularVelocity.y * Mathf.Rad2Deg:0} |");
                        line.Append($" slip={car.SlipAngleDeg:0} drift={car.DriftAmount:0.00} gear={car.Gear}");
                        sb.AppendLine(line.ToString());
                    }
                }
                float yawDelta = Mathf.DeltaAngle(yaw0, t.eulerAngles.y);
                sb.AppendLine($"steer R:   {State()} yawDelta={yawDelta:0.0}");
                bool turnsRight = yawDelta > 10f;
                // full lock must not spin the car: most of the speed stays along its nose
                bool noSpin = car.ForwardSpeed > 0f && car.ForwardSpeed * 3.6f > car.SpeedKmh * 0.8f;
                bool upright = t.up.y > 0.9f;

                Run(6f, 0, 1, 0);
                sb.AppendLine($"brake:     {State()} minSpeed={minSpeed:0.0}");
                bool stopped = minSpeed < 1f;

                Run(4f, 0, 1, 0);
                sb.AppendLine("reverse:   " + State());
                bool reverses = car.Gear == -1 && car.ForwardSpeed < -1f;

                // brake-drift: ~90 km/h, hard brake + full steer flicks the rear out, then
                // throttle + opposite lock holds the slide; the car must stay upright and
                // come out of it driving forwards
                car.ResetMotion(new Vector3(0f, 0.05f, -300f), 0f);
                Run(1f, 0, 0, 0);
                car.externalThrottle = 1f;
                for (float e = 0f; e < 12f && car.SpeedKmh < 90f; e += dt) { car.Step(dt); phys.Simulate(dt); }
                float driftStart = car.SpeedKmh;
                float maxSlipDeg = 0f, maxDrift = 0f;
                void Track(float seconds, float th, float br, float st)
                {
                    car.externalThrottle = th; car.externalBrake = br; car.externalSteer = st;
                    for (float e = 0f; e < seconds; e += dt)
                    {
                        car.Step(dt); phys.Simulate(dt);
                        maxSlipDeg = Mathf.Max(maxSlipDeg, Mathf.Abs(car.SlipAngleDeg));
                        maxDrift = Mathf.Max(maxDrift, car.DriftAmount);
                    }
                }
                Track(0.6f, 0f, 1f, 1f);       // brake + steer: flick
                Track(1.6f, 0.7f, 0f, -0.4f);  // power + counter-steer: hold the slide
                Track(2.5f, 0.4f, 0f, 0f);     // straighten up
                bool drifted = maxSlipDeg > 12f && maxDrift > 0.5f;
                bool recovered = t.up.y > 0.9f && car.ForwardSpeed > 5f && Mathf.Abs(car.SlipAngleDeg) < 10f;
                sb.AppendLine($"drift:     from {driftStart:0} km/h  maxSlip={maxSlipDeg:0}deg maxDrift={maxDrift:0.00} -> {State()} slipNow={car.SlipAngleDeg:0}");
                bool quick = t100 > 0f && t100 < 7f;

                sb.AppendLine($"CHECKS bodyFlat={bodyFlat} hullFlat={hullFlat} settled={settled} restHeightY={restY:0.00} zeroTo100={t100:0.0}s quick={quick} drifted={drifted} recovered={recovered} " +
                              $"forward={forward} autoShift={shifted} turnsRight={turnsRight} noSpin={noSpin} upright={upright} " +
                              $"brakesToStop={stopped} reverse={reverses}");
                sb.AppendLine("RESULT " + (quick && drifted && recovered && bodyFlat && hullFlat && settled && forward && shifted && turnsRight && noSpin && upright && stopped && reverses ? "PASS" : "FAIL"));
            }
            catch (System.Exception e)
            {
                sb.AppendLine("EXCEPTION " + e);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
            return sb.ToString();
        }

        // ------------------------------------------------------------------ import
        static bool ConfigureImport()
        {
            var importer = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
            if (importer == null)
            {
                Debug.LogError("TysonCarSetup: model not found at " + ModelPath +
                               " - export it from Blender (SourceArt/Tyson/scripts, tyson_rig.export_fbx).");
                return false;
            }
            EnsureFolder(MaterialDir);
            var mats = Specs.ToDictionary(kv => kv.Key, kv => GetOrCreateMaterial(kv.Key, kv.Value));

            importer.globalScale = 1f;
            importer.useFileScale = true;
            // Blender exports without Apply Transform; Unity keeps the axis fix on the root
            // node. (Baking it here rotates every mesh 270 deg on X - body stands on end.)
            importer.bakeAxisConversion = false;
            importer.importBlendShapes = true;
            importer.importVisibility = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importNormals = ModelImporterNormals.Import;
            importer.importTangents = ModelImporterTangents.CalculateMikk;
            importer.meshCompression = ModelImporterMeshCompression.Low;
            importer.isReadable = false;
            importer.optimizeMeshPolygons = true;
            importer.optimizeMeshVertices = true;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            foreach (var kv in mats)
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
            importer.SaveAndReimport();
            return true;
        }

        static bool UsingSrp => GraphicsSettings.currentRenderPipeline != null;

        // URP Lit when a render pipeline asset is active, otherwise the Built-in Standard shader.
        static Material GetOrCreateMaterial(string name, Spec s)
        {
            string path = MaterialDir + "/" + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            var shader = Shader.Find(UsingSrp ? "Universal Render Pipeline/Lit" : "Standard");
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            var col = new Color(s.baseColor.r, s.baseColor.g, s.baseColor.b, s.alpha);
            mat.SetColor(UsingSrp ? "_BaseColor" : "_Color", col);
            mat.SetFloat("_Metallic", s.metal);
            mat.SetFloat(UsingSrp ? "_Smoothness" : "_Glossiness", 1f - s.rough);
            if (s.emission.HasValue)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", s.emission.Value * s.strength);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            else
            {
                mat.DisableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", Color.black);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            }
            bool transparent = s.alpha < 1f;
            if (UsingSrp)
            {
                mat.SetFloat("_Surface", transparent ? 1f : 0f);
                mat.SetFloat("_Blend", 0f);
                mat.SetFloat("_Cull", (float)(transparent ? CullMode.Off : CullMode.Back));
                if (transparent) mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); else mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
            }
            else
            {
                mat.SetFloat("_Mode", transparent ? 3f : 0f);                   // Standard: Transparent / Opaque
                if (transparent) mat.EnableKeyword("_ALPHAPREMULTIPLY_ON"); else mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                mat.DisableKeyword("_ALPHATEST_ON");
                mat.DisableKeyword("_ALPHABLEND_ON");
            }
            mat.SetFloat("_SrcBlend", (float)(transparent ? (UsingSrp ? BlendMode.SrcAlpha : BlendMode.One) : BlendMode.One));
            mat.SetFloat("_DstBlend", (float)(transparent ? BlendMode.OneMinusSrcAlpha : BlendMode.Zero));
            mat.SetFloat("_ZWrite", transparent ? 0f : 1f);
            mat.renderQueue = transparent ? (int)RenderQueue.Transparent : -1;
            mat.SetOverrideTag("RenderType", transparent ? "Transparent" : "Opaque");
            mat.enableInstancing = !UsingSrp;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ------------------------------------------------------------------ prefab
        static void BuildPrefab()
        {
            var scratch = EditorSceneManager.NewPreviewScene();
            try
            {
                scratchScene = scratch;
                var car = BuildCar();
                if (car == null) return;
                EnsureFolder(Root + "/Prefabs");
                PrefabUtility.SaveAsPrefabAsset(car, PrefabPath);
                AssetDatabase.SaveAssets();
                Debug.Log("TYSON_PREFAB_BUILT: " + PrefabPath);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scratch);
            }
        }

        static UnityEngine.SceneManagement.Scene scratchScene;

        static GameObject BuildCar()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (model == null) { Debug.LogError("TysonCarSetup: missing " + ModelPath); return null; }

            var root = new GameObject("Tyson_WO03_Car");
            SceneManager_Move(root, scratchScene);
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
            visual.name = "Model";
            visual.transform.localPosition = Vector3.zero;

            var missing = new List<string>();
            Transform Need(string n)
            {
                var t = FindDeep(visual.transform, n);
                if (t == null) missing.Add(n);
                return t;
            }

            var pivots = CornerNodes.Select(Need).ToArray();
            var com = Need("COM_Point");
            var fpp = Need("FPP_Camera_Point");
            var tpp = Need("TPP_Camera_Point");
            var tppLook = Need("TPP_LookAt_Point");
            var bodyCollider = Need("Collider_Body");
            if (missing.Count > 0)
            {
                Debug.LogError("TysonCarSetup: nodes missing in FBX: " + string.Join(", ", missing));
                Object.DestroyImmediate(root);
                return null;
            }
            // The FBX importer's axis conversion leaves Blender's -Y-facing car looking down
            // Unity's -Z. Turn the model so the car faces +Z (WheelCollider forward); every
            // runtime script measures its axes from this rest pose, so nothing else changes.
            if (root.transform.InverseTransformPoint(pivots[0].position).z < root.transform.InverseTransformPoint(pivots[2].position).z)
                visual.transform.localRotation = Quaternion.Euler(0f, 180f, 0f) * visual.transform.localRotation;
            if (root.transform.InverseTransformPoint(pivots[0].position).z <= root.transform.InverseTransformPoint(pivots[2].position).z)
                Debug.LogError("TysonCarSetup: front wheels are not ahead of the rear wheels - check the FBX forward axis.");
            if (root.transform.InverseTransformPoint(pivots[0].position).x >= 0f)
                Debug.LogError("TysonCarSetup: Front_Left_Wheel is not on the car's left (-X) - check the FBX axis export.");

            // ---- rigidbody + collider
            var rb = root.AddComponent<Rigidbody>();
            rb.mass = 1450f;
            rb.drag = 0.02f;
            rb.angularDrag = 0.08f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            var hullFilter = bodyCollider.GetComponent<MeshFilter>();
            var mc = bodyCollider.gameObject.AddComponent<MeshCollider>();
            mc.sharedMesh = hullFilter.sharedMesh;
            mc.convex = true;
            var hullRenderer = bodyCollider.GetComponent<MeshRenderer>();
            if (hullRenderer != null) hullRenderer.enabled = false;   // physics proxy only

            // ---- wheel colliders
            var wcRoot = new GameObject("Wheel_Colliders").transform;
            wcRoot.SetParent(root.transform, false);
            var physics = root.AddComponent<CarPhysicsController>();
            var visuals = root.AddComponent<CarWheelVisuals>();
            visuals.car = physics;
            physics.centerOfMass = com;
            physics.wheels = new CarPhysicsController.Wheel[4];
            visuals.wheels = new CarWheelVisuals.WheelVisual[4];
            for (int i = 0; i < 4; i++)
            {
                bool front = i < 2;
                var wc = CreateWheelCollider(wcRoot, "WheelCollider_" + Corners[i],
                    root.transform.InverseTransformPoint(pivots[i].position), front);
                physics.wheels[i] = new CarPhysicsController.Wheel
                {
                    name = Corners[i], collider = wc, front = front, left = Corners[i][1] == 'L'
                };
                visuals.wheels[i] = new CarWheelVisuals.WheelVisual
                {
                    collider = wc,
                    pivot = pivots[i],
                    rotor = FindDeep(visual.transform, Corners[i] + "_Wheel_Rotor"),
                    lowerArm = FindDeep(visual.transform, Corners[i] + "_Lower_Arm"),
                    coilover = FindDeep(visual.transform, Corners[i] + "_Coilover"),
                    coiloverTarget = FindDeep(visual.transform, Corners[i] + "_Coilover_Target"),
                };
            }
            Vector3 fl = root.transform.InverseTransformPoint(pivots[0].position);
            Vector3 fr = root.transform.InverseTransformPoint(pivots[1].position);
            Vector3 rl = root.transform.InverseTransformPoint(pivots[2].position);
            physics.wheelbase = fl.z - rl.z;
            physics.trackWidth = Mathf.Abs(fl.x - fr.x);

            // ---- cockpit
            var cockpit = root.AddComponent<CarCockpit>();
            cockpit.car = physics;
            cockpit.steeringWheel = FindDeep(visual.transform, "Steering_Wheel");
            cockpit.steeringAxisTip = FindDeep(visual.transform, "Steering_Axis_Tip");
            cockpit.speedoNeedle = FindDeep(visual.transform, "Gauge_Speedo_Needle");
            cockpit.rpmNeedle = FindDeep(visual.transform, "Gauge_RPM_Needle");
            cockpit.throttlePedal = FindDeep(visual.transform, "Pedal_Throttle");
            cockpit.brakePedal = FindDeep(visual.transform, "Pedal_Brake");
            cockpit.gearSelector = FindDeep(visual.transform, "Gear_Selector");

            // ---- lights
            var lights = root.AddComponent<CarLights>();
            lights.car = physics;
            lights.brakeMaterial = LoadMat("M_Light_Brake");
            lights.reverseMaterial = LoadMat("M_Light_Reverse");
            lights.indicatorMaterial = LoadMat("M_Light_Indicator");
            lights.tailMaterial = LoadMat("M_Light_Tail");
            lights.drlMaterial = LoadMat("M_Light_DRL");
            var beams = new List<Light>();
            foreach (var n in new[] { "Headlight_Beam_L", "Headlight_Beam_R" })
            {
                var t = FindDeep(visual.transform, n);
                if (t == null) continue;
                var go = new GameObject(n + "_Spot");
                go.transform.SetParent(t, false);
                go.transform.rotation = root.transform.rotation * Quaternion.Euler(4f, 0f, 0f);
                var l = go.AddComponent<Light>();
                l.type = LightType.Spot;
                l.range = 45f;
                l.spotAngle = 60f;
                l.innerSpotAngle = 30f;
                l.color = new Color(1f, 0.97f, 0.92f);
                l.shadows = LightShadows.None;
                l.enabled = false;
                beams.Add(l);
            }
            lights.headlightBeams = beams.ToArray();

            // ---- face
            var face = root.AddComponent<TysonFace>();
            face.car = physics;
            face.leftIris = FindDeep(visual.transform, "Eye_L_Iris");
            face.rightIris = FindDeep(visual.transform, "Eye_R_Iris");
            face.lids = new[] { "Eye_L_Lid", "Eye_R_Lid" }
                .Select(n => FindDeep(visual.transform, n))
                .Where(t => t != null)
                .Select(t => t.GetComponent<SkinnedMeshRenderer>())
                .Where(r => r != null).ToArray();

            // ---- audio
            var fx = root.AddComponent<CarEffects>();
            fx.car = physics;
            CreateEffectMaterials(out fx.smokeMaterial, out fx.dustMaterial, out fx.skidMaterial);

            var audio = root.AddComponent<CarEngineAudio>();
            audio.car = physics;
            audio.engineMount = FindDeep(visual.transform, "Engine_Sound_Point");

            // ---- LODs
            SetupLods(visual);

            // shadows: small interior parts never cast
            foreach (var r in visual.GetComponentsInChildren<Renderer>(true))
            {
                if (IsInterior(r.transform)) r.shadowCastingMode = ShadowCastingMode.Off;
                r.lightProbeUsage = LightProbeUsage.BlendProbes;
                r.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
            }
            return root;
        }

        static Material LoadMat(string n) => AssetDatabase.LoadAssetAtPath<Material>(MaterialDir + "/" + n + ".mat");

        static bool IsInterior(Transform t)
        {
            for (var p = t; p != null; p = p.parent)
                if (p.name == "Interior" || p.name == "Steering_System") return true;
            return false;
        }

        static WheelCollider CreateWheelCollider(Transform parent, string name, Vector3 hubLocal, bool front)
        {
            const float suspensionDistance = 0.15f, target = 0.5f;
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            // the wheel rests at targetPosition along its travel, so lift the collider so the
            // resting wheel lines up with the modelled hub
            go.transform.localPosition = hubLocal + Vector3.up * suspensionDistance * (1f - target);
            var wc = go.AddComponent<WheelCollider>();
            wc.radius = 0.345f;
            wc.mass = 22f;
            wc.wheelDampingRate = 0.4f;
            wc.suspensionDistance = suspensionDistance;
            wc.forceAppPointDistance = 0.12f;
            var spring = wc.suspensionSpring;
            spring.spring = front ? 38000f : 36000f;
            spring.damper = front ? 4200f : 4000f;
            spring.targetPosition = target;
            wc.suspensionSpring = spring;
            return wc;
        }

        // Soft round particle + skid strip textures generated as PNG assets, and particle
        // materials for whichever pipeline is active (vertex colour drives fade/intensity).
        static void CreateEffectMaterials(out Material smoke, out Material dust, out Material skid)
        {
            string dir = Root + "/Effects";
            EnsureFolder(dir);
            var soft = MakeTexture(dir + "/T_SoftParticle.png", 64, (x, y) =>
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(0.5f, 0.5f)) * 2f;
                float n = Mathf.PerlinNoise(x * 6f, y * 6f) * 0.35f + 0.65f;
                return Mathf.Clamp01(1f - d) * Mathf.Clamp01(1f - d) * n;
            });
            var strip = MakeTexture(dir + "/T_Skid.png", 32, (x, y) =>
            {
                float edge = Mathf.Clamp01(Mathf.Min(x, 1f - x) * 6f);
                return edge * (0.75f + Mathf.PerlinNoise(x * 9f, y * 3f) * 0.25f);
            });
            smoke = ParticleMaterial(dir + "/M_TireSmoke.mat", soft, new Color(0.9f, 0.9f, 0.9f, 0.6f));
            dust = ParticleMaterial(dir + "/M_Dust.mat", soft, new Color(0.62f, 0.5f, 0.36f, 0.7f));
            skid = ParticleMaterial(dir + "/M_SkidMarks.mat", strip, new Color(0.08f, 0.08f, 0.08f, 0.85f));
        }

        static Texture2D MakeTexture(string path, int size, System.Func<float, float, float> alpha)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha((x + 0.5f) / size, (y + 0.5f) / size)));
            tex.Apply();
            System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.alphaIsTransparency = true;
            ti.mipmapEnabled = true;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Material ParticleMaterial(string path, Texture2D tex, Color tint)
        {
            var shader = UsingSrp ? Shader.Find("Universal Render Pipeline/Particles/Unlit")
                                  : Shader.Find("Legacy Shaders/Particles/Alpha Blended");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, path); }
            mat.shader = shader;
            if (UsingSrp)
            {
                mat.SetTexture("_BaseMap", tex);
                mat.SetColor("_BaseColor", tint);
                mat.SetFloat("_Surface", 1f);
                mat.SetFloat("_Blend", 0f);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = (int)RenderQueue.Transparent;
            }
            else
            {
                mat.SetTexture("_MainTex", tex);
                mat.SetColor("_TintColor", tint * 0.5f + new Color(0, 0, 0, tint.a * 0.5f));
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static void SetupLods(GameObject visual)
        {
            var all = visual.GetComponentsInChildren<Renderer>(true);
            bool IsLod(Renderer r, int n) => r.name.StartsWith("LOD" + n + "_") || r.name.EndsWith("_Wheel_Mesh" + n);
            var lod1 = all.Where(r => IsLod(r, 1)).ToList();
            var lod2 = all.Where(r => IsLod(r, 2)).ToList();
            var lod0 = all.Except(lod1).Except(lod2).ToList();
            // calipers + suspension are cheap and still visible at LOD1 distance
            lod1.AddRange(lod0.Where(r => r.name.Contains("Brake_Caliper")));
            var group = visual.GetComponent<LODGroup>();
            if (group == null) group = visual.AddComponent<LODGroup>();   // Unity objects: no ??
            group.SetLODs(new[]
            {
                new LOD(0.30f, lod0.ToArray()),
                new LOD(0.09f, lod1.ToArray()),
                new LOD(0.012f, lod2.ToArray()),
            });
            group.RecalculateBounds();
        }

        // ------------------------------------------------------------------ test scene
        static void BuildTestScene()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null) { Debug.LogError("TysonCarSetup: build the prefab first (" + PrefabPath + ")"); return; }

            // Fresh untitled scene -> build TysonTest in its place and leave it open.
            // A saved scene stays open and TysonTest is built additively, then closed.
            var active = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            // also rebuild in place when TysonTest itself is the open scene
            bool replace = (string.IsNullOrEmpty(active.path) || active.path == ScenePath)
                           && UnityEngine.SceneManagement.SceneManager.sceneCount == 1;
            if (replace && active.isDirty && active.path == ScenePath && !Application.isBatchMode)
            {
                // keep the user's unsaved edits as a backup copy, then rebuild
                string backup = ScenePath.Replace(".unity", "_backup.unity");
                EditorSceneManager.SaveScene(active, backup, true);
                Debug.Log("TysonCarSetup: your edited TysonTest was saved as " + backup + " before rebuilding.");
            }
            else if (replace && active.isDirty && !Application.isBatchMode)
            {
                Debug.LogWarning("TysonCarSetup: the open scene has unsaved changes - save it, then run Racing Story > Tyson > 2. Build Test Scene.");
                return;
            }
            EnsureFolder(System.IO.Path.GetDirectoryName(ScenePath).Replace('\\', '/'));
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, replace ? NewSceneMode.Single : NewSceneMode.Additive);
            try
            {
                RenderSettings.ambientMode = AmbientMode.Trilight;
                RenderSettings.ambientSkyColor = new Color(0.55f, 0.6f, 0.7f);
                RenderSettings.ambientEquatorColor = new Color(0.4f, 0.4f, 0.42f);
                RenderSettings.ambientGroundColor = new Color(0.2f, 0.2f, 0.2f);
                var sun = new GameObject("Directional Light").AddComponent<Light>();
                sun.type = LightType.Directional;
                sun.intensity = 1.2f;
                sun.shadows = LightShadows.Soft;
                sun.transform.rotation = Quaternion.Euler(45f, -35f, 0f);
                SceneManager_Move(sun.gameObject, scene);

                EnsureFolder(MaterialDir);
                var groundMat = GetOrCreateMaterial("M_TestGround", new Spec(0.32f, 0.33f, 0.35f, 0f, 0.8f));

                var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
                ground.name = "Ground";
                ground.transform.localScale = new Vector3(60f, 1f, 60f);
                ground.GetComponent<Renderer>().sharedMaterial = groundMat;
                SceneManager_Move(ground, scene);

                // slalom cones, a ramp and a wall for collision tests
                for (int i = 0; i < 10; i++)
                {
                    var cone = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    cone.name = "Cone_" + i;
                    cone.transform.position = new Vector3((i % 2 == 0 ? -3f : 3f), 0.4f, 40f + i * 18f);
                    cone.transform.localScale = new Vector3(0.5f, 0.4f, 0.5f);
                    SceneManager_Move(cone, scene);
                }
                var ramp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                ramp.name = "Ramp";
                ramp.transform.position = new Vector3(25f, 0.6f, 60f);
                ramp.transform.rotation = Quaternion.Euler(-10f, 0f, 0f);
                ramp.transform.localScale = new Vector3(6f, 0.4f, 10f);
                SceneManager_Move(ramp, scene);
                var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wall.name = "Wall";
                wall.transform.position = new Vector3(-30f, 1f, 80f);
                wall.transform.localScale = new Vector3(1f, 2f, 30f);
                SceneManager_Move(wall, scene);

                // loose-surface patch: anything whose physic material / name says "Dirt"
                // throws dust instead of tyre smoke
                var dirtPm = AssetDatabase.LoadAssetAtPath<PhysicMaterial>(MaterialDir + "/Dirt.physicMaterial");
                if (dirtPm == null)
                {
                    dirtPm = new PhysicMaterial("Dirt") { dynamicFriction = 0.6f, staticFriction = 0.7f };
                    AssetDatabase.CreateAsset(dirtPm, MaterialDir + "/Dirt.physicMaterial");
                }
                var dirtMat = GetOrCreateMaterial("M_TestDirt", new Spec(0.42f, 0.32f, 0.22f, 0f, 0.95f));
                var dirt = GameObject.CreatePrimitive(PrimitiveType.Cube);
                dirt.name = "Dirt_Patch";
                dirt.transform.position = new Vector3(45f, -0.48f, 60f);
                dirt.transform.localScale = new Vector3(50f, 1f, 90f);
                dirt.GetComponent<Renderer>().sharedMaterial = dirtMat;
                dirt.GetComponent<Collider>().sharedMaterial = dirtPm;
                SceneManager_Move(dirt, scene);

                var input = new GameObject("CarInput").AddComponent<CarInput>();
                SceneManager_Move(input.gameObject, scene);

                var car = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                car.transform.position = new Vector3(0f, 0.05f, 0f);   // settles onto its wheels on Play

                var camGo = new GameObject("Main Camera");
                camGo.tag = "MainCamera";
                camGo.AddComponent<Camera>();
                camGo.AddComponent<AudioListener>();
                var rig = camGo.AddComponent<CarCameraRig>();
                rig.car = car.GetComponent<CarPhysicsController>();
                rig.fppPoint = FindDeep(car.transform, "FPP_Camera_Point");
                rig.tppPoint = FindDeep(car.transform, "TPP_Camera_Point");
                rig.tppLookAt = FindDeep(car.transform, "TPP_LookAt_Point");
                SceneManager_Move(camGo, scene);

                var hud = new GameObject("CarDebugHUD").AddComponent<CarDebugHUD>();
                hud.car = rig.car;
                hud.cameraRig = rig;
                hud.lights = car.GetComponent<CarLights>();
                SceneManager_Move(hud.gameObject, scene);

                var mobile = new GameObject("CarMobileControls").AddComponent<CarMobileControls>();
                mobile.car = rig.car;
                mobile.cameraRig = rig;
                mobile.lights = car.GetComponent<CarLights>();
                SceneManager_Move(mobile.gameObject, scene);

                EditorSceneManager.SaveScene(scene, ScenePath);
                var scenes = EditorBuildSettings.scenes.Where(b => b.path != ScenePath).ToList();
                scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
                EditorBuildSettings.scenes = scenes.ToArray();
                Debug.Log("TYSON_TEST_SCENE_BUILT: " + ScenePath);
            }
            finally
            {
                if (!replace) EditorSceneManager.CloseScene(scene, true);
            }
        }

        static void SceneManager_Move(GameObject go, UnityEngine.SceneManagement.Scene scene)
        {
            if (go.scene != scene) UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, scene);
        }

        // ------------------------------------------------------------------ utils
        static Transform FindDeep(Transform parent, string name)
        {
            if (parent.name == name) return parent;
            foreach (Transform c in parent)
            {
                var r = FindDeep(c, name);
                if (r != null) return r;
            }
            return null;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }
    }
}
