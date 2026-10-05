using UnityEngine;

namespace RacingStory.Cars
{
    // Five camera angles for the player car, cycled with C or the CAM button:
    //   Chase, FarChase  - smoothed chase cams that swing towards the travel direction in drifts
    //   Hood             - on the bonnet, just ahead of the windscreen
    //   Cockpit          - driver's eye (FPP_Camera_Point) with head inertia
    //   Bumper           - low, on the front splitter
    // Speed effects on every angle: field of view widens with speed and a clamped shake grows
    // towards top speed; drifts and impacts add extra shake (trauma model). Switching angle
    // blends over a short time instead of cutting.
    [RequireComponent(typeof(Camera))]
    public class CarCameraRig : MonoBehaviour
    {
        public enum Mode { Chase, FarChase, Hood, Cockpit, Bumper }

        public CarPhysicsController car;
        public Transform fppPoint;
        public Transform tppPoint;      // kept for compatibility; chase offsets below are used
        public Transform tppLookAt;
        public Mode mode = Mode.Chase;
        public KeyCode nextKey = KeyCode.C;
        public float switchBlendTime = 0.35f;

        [Header("Chase cameras (car-local offsets)")]
        public Vector3 chaseOffset = new Vector3(0f, 1.75f, -5.4f);
        public Vector3 chaseLook = new Vector3(0f, 0.95f, 1.6f);
        public Vector3 farOffset = new Vector3(0f, 2.9f, -8.8f);
        public Vector3 farLook = new Vector3(0f, 1.0f, 2.2f);
        public float followSmoothTime = 0.07f;
        public float yawSmoothing = 6f;
        [Range(0f, 1f)] public float driftFollow = 0.45f;     // how much the chase cam follows the slide
        public float speedPullback = 0.012f;                  // extra metres back per km/h
        public LayerMask obstructionMask = ~0;

        [Header("Mounted cameras (car-local)")]
        public Vector3 hoodOffset = new Vector3(0f, 1.02f, 0.95f);
        public Vector3 bumperOffset = new Vector3(0f, 0.46f, 2.42f);
        public float mountedPitch = 3f;

        [Header("Field of view")]
        public float chaseFov = 58f;
        public float mountedFov = 64f;
        public float fovBoostAtTop = 16f;                     // extra degrees near top speed
        public float fovSmoothing = 4f;

        [Header("Shake")]
        public float speedShakeAtTop = 0.35f;                 // degrees of shake near top speed
        public float shakeFrequency = 22f;
        public float driftShake = 0.25f;
        public float impactShakePerMs = 0.06f;                // trauma per m/s of impact speed
        public float traumaDecay = 1.6f;
        public float maxShakeDegrees = 2.5f;

        [Header("Cockpit")]
        public float headInertia = 0.006f;
        public float maxHeadOffset = 0.035f;
        public float headSmoothing = 7f;

        Camera cam;
        Vector3 followVel;
        float smoothedYaw;
        Vector3 headOffset;
        float trauma;
        float blendT = 1f;
        Vector3 blendFromPos;
        Quaternion blendFromRot;
        bool subscribed;

        public Mode CurrentMode => mode;

        void Awake()
        {
            cam = GetComponent<Camera>();
        }

        void OnEnable() => Subscribe();
        void OnDisable()
        {
            if (car != null && subscribed) car.Impact -= OnImpact;
            subscribed = false;
        }

        void Subscribe()
        {
            if (car != null && !subscribed) { car.Impact += OnImpact; subscribed = true; }
        }

        void Start()
        {
            Subscribe();
            if (car != null) smoothedYaw = car.transform.eulerAngles.y;
            Snap();
        }

        void OnImpact(float speed) => AddShake(speed * impactShakePerMs);

        /// Points the rig at another car (multiplayer spawn / respawn).
        public void SetTarget(CarPhysicsController target, Transform fpp)
        {
            if (car != null && subscribed) car.Impact -= OnImpact;
            subscribed = false;
            car = target;
            fppPoint = fpp;
            if (car == null) return;
            Subscribe();
            smoothedYaw = car.transform.eulerAngles.y;
            Snap();
        }

        /// Adds camera trauma (0..1). Shake strength is trauma squared.
        public void AddShake(float amount) => trauma = Mathf.Clamp01(trauma + amount);

        public void SetMode(Mode m)
        {
            if (m == mode) return;
            blendFromPos = transform.position;
            blendFromRot = transform.rotation;
            blendT = 0f;
            mode = m;
            headOffset = Vector3.zero;
        }

        public void NextMode() => SetMode((Mode)(((int)mode + 1) % 5));
        public void ToggleMode() => NextMode();

        void Snap()
        {
            if (car == null) return;
            ComputePose(0f, out var p, out var r);
            transform.SetPositionAndRotation(p, r);
            followVel = Vector3.zero;
        }

        void Update()
        {
            if (Input.GetKeyDown(nextKey)) NextMode();
        }

        void LateUpdate()
        {
            if (car == null) return;
            float dt = Time.deltaTime;
            ComputePose(dt, out var pos, out var rot);

            // blend between angles when switching
            if (blendT < 1f)
            {
                blendT = Mathf.Min(1f, blendT + dt / Mathf.Max(0.01f, switchBlendTime));
                float e = blendT * blendT * (3f - 2f * blendT);
                pos = Vector3.Lerp(blendFromPos, pos, e);
                rot = Quaternion.Slerp(blendFromRot, rot, e);
            }

            // shake: speed + drift + impacts, clamped so phones get a readable picture
            float speed01 = Mathf.Clamp01(car.SpeedKmh / car.TopSpeedKmh);
            trauma = Mathf.Max(0f, trauma - traumaDecay * dt);
            float shake = speedShakeAtTop * speed01 * speed01
                          + driftShake * car.DriftAmount * Mathf.Clamp01(car.SpeedKmh / 60f)
                          + maxShakeDegrees * trauma * trauma;
            shake = Mathf.Min(shake, maxShakeDegrees);
            if (mode == Mode.FarChase) shake *= 0.6f;
            float t = Time.time * shakeFrequency;
            var shakeRot = Quaternion.Euler(
                (Mathf.PerlinNoise(t, 0.1f) - 0.5f) * 2f * shake,
                (Mathf.PerlinNoise(0.3f, t) - 0.5f) * 2f * shake * 0.6f,
                (Mathf.PerlinNoise(t, 0.7f) - 0.5f) * 2f * shake * 0.5f);

            transform.SetPositionAndRotation(pos, rot * shakeRot);

            float baseFov = mode == Mode.Chase || mode == Mode.FarChase ? chaseFov : mountedFov;
            float targetFov = baseFov + fovBoostAtTop * Mathf.Pow(speed01, 1.3f);
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, targetFov, 1f - Mathf.Exp(-fovSmoothing * dt));
            cam.nearClipPlane = mode == Mode.Cockpit ? 0.05f : (mode == Mode.Hood || mode == Mode.Bumper ? 0.1f : 0.25f);
        }

        void ComputePose(float dt, out Vector3 pos, out Quaternion rot)
        {
            Transform root = car.transform;
            switch (mode)
            {
                case Mode.Cockpit:
                {
                    Vector3 a = car.LocalAcceleration;
                    Vector3 target = Vector3.ClampMagnitude(new Vector3(-a.x, -Mathf.Abs(a.y) * 0.3f, -a.z) * headInertia, maxHeadOffset);
                    headOffset = dt > 0f ? Vector3.Lerp(headOffset, target, 1f - Mathf.Exp(-headSmoothing * dt)) : target;
                    Vector3 eye = fppPoint != null ? fppPoint.position : root.TransformPoint(new Vector3(-0.37f, 1.07f, -0.42f));
                    pos = eye + root.TransformVector(headOffset);
                    rot = root.rotation * Quaternion.Euler(mountedPitch + Mathf.Clamp(-a.z * 0.2f, -2f, 2f), 0f, Mathf.Clamp(a.x * 0.12f, -2f, 2f));
                    return;
                }
                case Mode.Hood:
                    pos = root.TransformPoint(hoodOffset);
                    rot = root.rotation * Quaternion.Euler(mountedPitch, 0f, 0f);
                    return;
                case Mode.Bumper:
                    pos = root.TransformPoint(bumperOffset);
                    rot = root.rotation * Quaternion.Euler(mountedPitch * 0.5f, 0f, 0f);
                    return;
            }

            // chase cameras: follow heading (yaw only, so body roll doesn't rock the view),
            // swinging part of the way towards the velocity direction while sliding
            bool far = mode == Mode.FarChase;
            Vector3 offset = far ? farOffset : chaseOffset;
            Vector3 lookLocal = far ? farLook : chaseLook;
            float carYaw = root.eulerAngles.y;
            float targetYaw = carYaw;
            Vector3 v = car.Body != null ? car.Body.velocity : Vector3.zero;
            v.y = 0f;
            if (v.sqrMagnitude > 9f && car.ForwardSpeed > 0f)
            {
                float velYaw = Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;
                float slide = Mathf.Clamp01(Mathf.Abs(car.SlipAngleDeg) / 35f);
                targetYaw = Mathf.LerpAngle(carYaw, velYaw, driftFollow * slide);
            }
            smoothedYaw = dt > 0f ? Mathf.LerpAngle(smoothedYaw, targetYaw, 1f - Mathf.Exp(-yawSmoothing * dt)) : targetYaw;
            Quaternion yaw = Quaternion.Euler(0f, smoothedYaw, 0f);

            offset.z -= Mathf.Max(0f, car.SpeedKmh) * speedPullback;
            Vector3 desired = root.position + yaw * offset;
            Vector3 look = root.position + yaw * lookLocal;

            if (Physics.Linecast(look, desired, out var hit, obstructionMask, QueryTriggerInteraction.Ignore)
                && !hit.transform.IsChildOf(root))
                desired = hit.point + (look - desired).normalized * 0.3f;

            pos = dt > 0f ? Vector3.SmoothDamp(transform.position, desired, ref followVel, followSmoothTime) : desired;
            rot = Quaternion.LookRotation(look - pos, Vector3.up);
        }
    }
}
