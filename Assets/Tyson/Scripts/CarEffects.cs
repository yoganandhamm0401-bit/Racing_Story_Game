using UnityEngine;

namespace RacingStory.Cars
{
    // Tyre smoke, dirt spray and skid marks driven by each WheelCollider's real slip.
    //  * tarmac: white-grey smoke + black skid marks when a tyre slides or spins
    //  * loose ground (collider/physic material/tag containing Dirt, Sand, Grass, Gravel,
    //    Mud, or any Terrain): brown dust that also kicks up at speed, plus darker ruts
    // Particle systems are created in code (no prefabs needed); only the two materials are
    // assets so they ship in builds.
    public class CarEffects : MonoBehaviour
    {
        public CarPhysicsController car;
        public Material smokeMaterial;
        public Material dustMaterial;
        public Material skidMaterial;

        [Header("Thresholds")]
        public float slipStart = 0.32f;          // combined slip where smoke starts
        public float slipFull = 1.0f;            // slip for maximum smoke
        public float skidStart = 0.28f;
        [Header("Amounts (mobile friendly)")]
        public float maxSmokeRate = 55f;         // particles / s / wheel
        public float maxDustRate = 70f;
        public int maxParticlesPerWheel = 120;

        static readonly string[] LooseWords = { "dirt", "sand", "grass", "gravel", "mud", "offroad" };
        static SkidMarks sharedSkids;

        ParticleSystem[] smoke, dust;
        int[] lastSkid;

        void Start()
        {
            if (car == null) car = GetComponent<CarPhysicsController>();
            int n = car.wheels.Length;
            smoke = new ParticleSystem[n];
            dust = new ParticleSystem[n];
            lastSkid = new int[n];
            for (int i = 0; i < n; i++)
            {
                var wc = car.wheels[i].collider;
                smoke[i] = MakeSystem("Smoke_" + car.wheels[i].name, wc.transform, smokeMaterial,
                    new Color(0.92f, 0.92f, 0.92f, 0.55f), 2.2f, 1.6f, 0.4f, -0.02f);
                dust[i] = MakeSystem("Dust_" + car.wheels[i].name, wc.transform, dustMaterial,
                    new Color(0.55f, 0.43f, 0.3f, 0.6f), 1.6f, 1.3f, 2.5f, 0.15f);
                lastSkid[i] = -1;
            }
            if (sharedSkids == null && skidMaterial != null)
            {
                var go = new GameObject("SkidMarks");
                go.AddComponent<MeshFilter>();
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = skidMaterial;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                sharedSkids = go.AddComponent<SkidMarks>();
            }
        }

        ParticleSystem MakeSystem(string name, Transform parent, Material mat, Color color,
                                  float lifetime, float size, float speed, float gravity)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 1f;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.6f, lifetime);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.3f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.5f, size);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = color;
            main.gravityModifier = gravity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = maxParticlesPerWheel;
            main.playOnAwake = false;

            var emission = ps.emission;
            emission.rateOverTime = 0f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.15f;

            var vol = ps.velocityOverLifetime;
            vol.enabled = true;
            vol.space = ParticleSystemSimulationSpace.World;
            vol.y = new ParticleSystem.MinMaxCurve(0.3f, 0.9f);
            vol.x = new ParticleSystem.MinMaxCurve(0f, 0f);
            vol.z = new ParticleSystem.MinMaxCurve(0f, 0f);

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 2.6f));

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0f, 1f) });
            col.color = g;

            var limit = ps.limitVelocityOverLifetime;
            limit.enabled = true;
            limit.dampen = 0.15f;
            limit.limit = 1.5f;

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.sortMode = ParticleSystemSortMode.Distance;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.maxParticleSize = 1.5f;
            ps.Play();
            return ps;
        }

        static bool IsLoose(Collider c)
        {
            if (c == null) return false;
            if (c is TerrainCollider) return true;
            string s = (c.sharedMaterial != null ? c.sharedMaterial.name : "") + " " + c.tag + " " + c.name;
            s = s.ToLowerInvariant();
            foreach (var w in LooseWords)
                if (s.Contains(w)) return true;
            return false;
        }

        void Update()
        {
            if (car == null || smoke == null) return;
            for (int i = 0; i < car.wheels.Length; i++)
            {
                float smokeRate = 0f, dustRate = 0f;
                if (TryContact(i, out var point, out var normal, out float slip, out var ground))
                {
                    float s01 = Mathf.InverseLerp(slipStart, slipFull, slip);
                    bool loose = IsLoose(ground);
                    Vector3 contact = point + normal * 0.1f;
                    smoke[i].transform.position = contact;
                    dust[i].transform.position = contact;
                    if (loose)
                    {
                        // dirt kicks up from rolling speed too, more when sliding
                        float roll = Mathf.InverseLerp(15f, 90f, car.SpeedKmh);
                        dustRate = maxDustRate * Mathf.Clamp01(roll * 0.45f + s01);
                    }
                    else
                    {
                        smokeRate = maxSmokeRate * s01 * s01;
                    }

                    if (sharedSkids != null && slip > skidStart)
                        lastSkid[i] = sharedSkids.AddSkid(point, normal,
                            Mathf.InverseLerp(skidStart, slipFull, slip) * (loose ? 0.6f : 0.85f), lastSkid[i]);
                    else
                        lastSkid[i] = -1;
                }
                else lastSkid[i] = -1;

                var em = smoke[i].emission; em.rateOverTime = smokeRate;
                var ed = dust[i].emission; ed.rateOverTime = dustRate;
            }
        }

        // Local cars read the WheelCollider contact; network (remote) cars have their wheel
        // colliders off, so they ray-cast the ground and use the synced slip / drift amount.
        bool TryContact(int i, out Vector3 point, out Vector3 normal, out float slip, out Collider ground)
        {
            var w = car.wheels[i];
            var wc = w.collider;
            if (!car.IsRemote)
            {
                bool ok = wc.GetGroundHit(out var hit);
                point = hit.point; normal = hit.normal; ground = hit.collider;
                slip = ok ? Mathf.Sqrt(hit.sidewaysSlip * hit.sidewaysSlip * 1.6f + hit.forwardSlip * hit.forwardSlip) : 0f;
                return ok;
            }
            Vector3 up = car.transform.up;
            float reach = wc.suspensionDistance + wc.radius + 0.4f;
            if (Physics.Raycast(wc.transform.position, -up, out var rh, reach, ~0, QueryTriggerInteraction.Ignore)
                && !rh.transform.IsChildOf(car.transform))
            {
                point = rh.point; normal = rh.normal; ground = rh.collider;
                float driftSlip = w.front ? car.DriftAmount * 0.4f : car.DriftAmount * 1.1f;
                slip = Mathf.Max(car.MaxSlip * (w.front ? 0.7f : 1f), driftSlip);
                return true;
            }
            point = normal = Vector3.zero; slip = 0f; ground = null;
            return false;
        }

        void OnDestroy()
        {
            if (smoke == null) return;
            foreach (var p in smoke) if (p != null) Destroy(p.gameObject);
            foreach (var p in dust) if (p != null) Destroy(p.gameObject);
        }
    }
}
