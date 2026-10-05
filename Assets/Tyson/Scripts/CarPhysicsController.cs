using System;
using UnityEngine;

namespace RacingStory.Cars
{
    // WheelCollider-based car physics for Tyson WO-03 (and any 4-wheel car built the same way).
    // Drive force only ever reaches the ground through the WheelColliders' motor/brake torque
    // and tyre friction curves, so acceleration, braking, body roll, weight transfer, wheelspin
    // and drifting all come out of the physics. On top of that sit two arcade-friendly helpers
    // that keep it smooth on a phone: a yaw stability assist (no snap spins on sudden turns)
    // and a drift mode (handbrake, or hard brake + steer at speed) that loosens the rear and
    // gives extra counter-steer. Every tuning value is exposed in the inspector.
    [RequireComponent(typeof(Rigidbody))]
    public class CarPhysicsController : MonoBehaviour
    {
        public enum Drivetrain { RWD, FWD, AWD }

        [Serializable]
        public class Wheel
        {
            public string name;
            public WheelCollider collider;
            public bool front;
            public bool left;
            [NonSerialized] public float steerAngle;
            [NonSerialized] public WheelHit hit;
            [NonSerialized] public bool grounded;
        }

        [Header("Wheels (FL, FR, RL, RR)")]
        public Wheel[] wheels = new Wheel[4];
        public Transform centerOfMass;
        public Vector3 centerOfMassOffset = new Vector3(0f, -0.08f, 0f);

        [Header("Engine")]
        public float maxEngineTorque = 660f;              // Nm at the crank, peak of torqueCurve
        public AnimationCurve torqueCurve = new AnimationCurve(
            new Keyframe(0f, 0.6f), new Keyframe(0.3f, 0.9f), new Keyframe(0.6f, 1f),
            new Keyframe(0.86f, 0.95f), new Keyframe(1f, 0.8f));    // x = rpm / redline
        public float idleRpm = 900f;
        public float redlineRpm = 7800f;
        public float engineInertia = 0.15f;               // seconds for rpm to chase its target
        [Range(0.5f, 1f)] public float drivetrainEfficiency = 0.88f;
        public Drivetrain drivetrain = Drivetrain.RWD;

        [Header("Gearbox (automatic)")]
        public float[] gearRatios = { 3.15f, 2.18f, 1.64f, 1.30f, 1.06f, 0.87f };
        public float reverseRatio = 3.0f;
        public float finalDrive = 3.9f;
        public float shiftUpRpm = 7100f;                  // at full throttle
        public float shiftUpRpmLight = 3800f;             // at light throttle
        public float shiftDownRpm = 2600f;
        public float shiftTime = 0.14f;
        public float reverseTopSpeedKmh = 35f;

        [Header("Brakes")]
        public float maxBrakeTorque = 3800f;              // per wheel at full pedal
        [Range(0f, 1f)] public float frontBrakeBias = 0.64f;
        public float brakeResponse = 5f;                  // pedal build-up per second (progressive)
        public float handbrakeTorque = 4200f;
        public bool abs = true;
        public float absSlipLimit = 0.25f;                // forward slip where ABS starts releasing
        public float engineBrakeTorque = 110f;            // per driven wheel when off throttle

        [Header("Steering")]
        public float maxSteerAngle = 36f;                 // at standstill
        [Tooltip("Fraction of max lock allowed at a speed (x = km/h). Keeps full input at ~1.2g so phone buttons turn hard without spinning.")]
        public AnimationCurve steerLimitBySpeed = new AnimationCurve(
            new Keyframe(0f, 1f), new Keyframe(20f, 0.62f), new Keyframe(40f, 0.36f),
            new Keyframe(60f, 0.25f), new Keyframe(100f, 0.15f), new Keyframe(160f, 0.10f),
            new Keyframe(240f, 0.08f));
        public float steerSpeed = 220f;                   // deg/s at the wheels
        public float steerReturnSpeed = 280f;
        public float wheelbase = 2.65f;
        public float trackWidth = 1.69f;
        [Range(0f, 1f)] public float ackermann = 1f;      // 0 = parallel, 1 = full Ackermann

        [Header("Grip")]
        public float forwardStiffness = 2.0f;
        public float sidewaysStiffnessFront = 2.2f;
        public float sidewaysStiffnessRear = 2.45f;
        [Tooltip("Sideways grip left once a tyre slides (fraction of peak). Front < rear = stable and understeer-biased.")]
        [Range(0.4f, 1f)] public float frontSlideGrip = 0.78f;
        [Range(0.4f, 1f)] public float rearSlideGrip = 0.92f;
        public bool tractionControl = true;
        public float tractionSlipLimit = 0.2f;

        [Header("Drift")]
        [Tooltip("Rear sideways grip multiplier at full drift.")]
        [Range(0.2f, 1f)] public float driftRearGrip = 0.42f;
        [Tooltip("Hard brake + this much steer above driftMinSpeed starts a brake drift.")]
        public float brakeDriftSteer = 0.6f;
        public float brakeDriftMinBrake = 0.5f;
        public float driftMinSpeedKmh = 45f;
        public float driftAttack = 6f;                    // how fast the rear lets go (1/s)
        public float driftRecovery = 1.8f;                // how fast grip comes back (1/s)
        [Tooltip("Extra steering lock during a drift, for counter-steer.")]
        public float driftSteerBoost = 2.2f;

        [Header("Stability assist")]
        [Range(0f, 1f)] public float stabilityAssist = 0.7f;
        public float assistGripG = 1.5f;                  // cornering grip the assist aims for
        public float assistStrength = 6f;

        [Header("Chassis")]
        public float antiRollFront = 9000f;               // N per unit of travel difference
        public float antiRollRear = 6500f;
        public float downforce = 3.5f;                    // N per (m/s)^2
        public float maxAngularVelocity = 7f;

        // ---- telemetry (read by visuals, camera, audio, effects, HUD)
        public float SpeedKmh { get; private set; }
        public float ForwardSpeed { get; private set; }   // m/s, signed
        public float LateralSpeed { get; private set; }   // m/s, signed (+ = sliding right)
        public float EngineRpm { get; private set; }
        public int Gear { get; private set; } = 1;        // -1 = R, 1..n
        public bool IsReversing => Gear == -1;
        public float ThrottleInput { get; private set; }
        public float BrakeInput { get; private set; }
        public float SteerInput { get; private set; }
        public float SteerAngle { get; private set; }     // front axle mean, degrees
        public bool Handbrake { get; private set; }
        public bool IsBraking => BrakeInput > 0.05f || Handbrake;
        public float DriftAmount { get; private set; }    // 0 = grip, 1 = full drift mode
        public float SlipAngleDeg { get; private set; }   // body slip angle
        public Vector3 LocalAcceleration { get; private set; }
        public float MaxSlip { get; private set; }
        public float TopSpeedKmh => 260f;
        public Rigidbody Body => rb;
        /// True for other players' cars in multiplayer: physics off, telemetry comes from the network.
        public bool IsRemote { get; private set; }

        /// Fired on impacts with the relative speed in m/s (camera shake, sounds...).
        public event Action<float> Impact;

        /// Any car becoming active (race manager, HUDs, AI registries).
        public static event Action<CarPhysicsController> Spawned;

        /// Generic speed limiter (km/h, 0 = off). Used by the pit lane; cuts drive torque and
        /// brakes gently when above the limit. Nothing else in the car knows about pits.
        public float SpeedLimitKmh { get; set; }

        /// Holds the car still on all four brakes (race countdown, pit stop, respawn) without
        /// ever switching to reverse the way a held brake pedal does at a standstill.
        public bool ParkingBrake { get; set; }

        [Header("Input")]
        public bool useExternalInput;
        [Range(-1f, 1f)] public float externalSteer;
        [Range(0f, 1f)] public float externalThrottle;
        [Range(0f, 1f)] public float externalBrake;
        public bool externalHandbrake;

        Rigidbody rb;
        float steerTarget;
        float brakePedal;
        float shiftTimer;
        Vector3 lastVelocity;

        void Awake() => Initialize();

        void Start() => Spawned?.Invoke(this);

        // Disabling a car GameObject resets its Rigidbody / WheelCollider runtime setup
        // (centre of mass, sub-stepping); re-apply it so a re-enabled car drives normally.
        void OnEnable()
        {
            if (rb == null) return;          // first enable: Awake already did it
            rb.maxAngularVelocity = maxAngularVelocity;
            ApplyCenterOfMass();
            foreach (var w in wheels)
                if (w.collider != null && w.collider.enabled) w.collider.ConfigureVehicleSubsteps(5f, 12, 15);
            ApplyFriction();
        }

        // Public so editor tests can drive the car with PhysicsScene.Simulate outside play mode.
        public void Initialize()
        {
            rb = GetComponent<Rigidbody>();
            rb.maxAngularVelocity = maxAngularVelocity;
            ApplyCenterOfMass();
            foreach (var w in wheels)
                if (w.collider != null) w.collider.ConfigureVehicleSubsteps(5f, 12, 15);
            ApplyFriction();
            EngineRpm = idleRpm;
        }

        public void ApplyCenterOfMass()
        {
            if (rb == null) rb = GetComponent<Rigidbody>();
            if (centerOfMass != null)
                rb.centerOfMass = transform.InverseTransformPoint(centerOfMass.position) + centerOfMassOffset;
        }

        // Teleports the car and clears all motion. Used for spawn / respawn / test harnesses.
        public void ResetMotion(Vector3 position, float yawDegrees)
        {
            rb.velocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.position = position;
            rb.rotation = Quaternion.Euler(0f, yawDegrees, 0f);
            transform.SetPositionAndRotation(position, rb.rotation);
            foreach (var w in wheels)
            {
                w.collider.motorTorque = 0f;
                w.collider.brakeTorque = 0f;
            }
            Gear = 1;
            EngineRpm = idleRpm;
            DriftAmount = 0f;
        }

        void FixedUpdate()
        {
            if (!IsRemote) Step(Time.fixedDeltaTime);
        }

        // Multiplayer: a remote car is a kinematic body moved by the network sync; the wheel
        // colliders are switched off and the telemetry below drives wheels, lights, smoke, sound.
        public void SetRemote(bool remote)
        {
            if (rb == null) rb = GetComponent<Rigidbody>();
            IsRemote = remote;
            rb.isKinematic = remote;
            rb.interpolation = remote ? RigidbodyInterpolation.None : RigidbodyInterpolation.Interpolate;
            foreach (var w in wheels)
                if (w.collider != null) w.collider.enabled = !remote;
        }

        public void ApplyRemoteTelemetry(Vector3 velocity, float steerAngle, float throttle, float brake,
            bool handbrake, int gear, float rpm, float drift, float slipAngle, float maxSlip)
        {
            Vector3 local = transform.InverseTransformDirection(velocity);
            ForwardSpeed = local.z;
            LateralSpeed = local.x;
            SpeedKmh = velocity.magnitude * 3.6f;
            SteerAngle = steerAngle;
            ThrottleInput = throttle;
            BrakeInput = brake;
            Handbrake = handbrake;
            Gear = gear;
            EngineRpm = rpm;
            DriftAmount = drift;
            SlipAngleDeg = slipAngle;
            MaxSlip = maxSlip;
        }

        public void Step(float dt)
        {
            ReadInput(dt);

            Vector3 localVel = transform.InverseTransformDirection(rb.velocity);
            ForwardSpeed = localVel.z;
            LateralSpeed = localVel.x;
            SpeedKmh = rb.velocity.magnitude * 3.6f;
            SlipAngleDeg = rb.velocity.sqrMagnitude > 4f
                ? Mathf.Atan2(localVel.x, Mathf.Abs(localVel.z)) * Mathf.Rad2Deg : 0f;
            LocalAcceleration = transform.InverseTransformDirection((rb.velocity - lastVelocity) / dt);
            lastVelocity = rb.velocity;

            foreach (var w in wheels)
                w.grounded = w.collider.GetGroundHit(out w.hit);

            UpdateDrift(dt);
            UpdateGearbox(dt);
            UpdateSteering(dt);
            UpdateDriveAndBrakes();
            ApplyFriction();
            ApplyStabilityAssist();
            ApplyAntiRoll(0, 1, antiRollFront);
            ApplyAntiRoll(2, 3, antiRollRear);
            rb.AddForce(-transform.up * downforce * localVel.z * localVel.z);
        }

        void ReadInput(float dt)
        {
            float steer, throttle, brake;
            bool handbrake;
            if (useExternalInput)
            {
                steer = externalSteer; throttle = externalThrottle; brake = externalBrake;
                handbrake = externalHandbrake;
            }
            else
            {
                var input = CarInput.Instance;
                steer = input != null ? input.Steer : Input.GetAxis("Horizontal");
                throttle = input != null ? input.Throttle : Mathf.Clamp01(Input.GetAxis("Vertical"));
                brake = input != null ? input.Brake : Mathf.Clamp01(-Input.GetAxis("Vertical"));
                handbrake = input != null ? input.Handbrake : Input.GetKey(KeyCode.Space);
            }

            if (ParkingBrake)
            {
                SteerInput = steer;
                ThrottleInput = 0f;
                Handbrake = false;
                if (Gear == -1) Gear = 1;
                brakePedal = 1f;
                BrakeInput = 1f;
                return;
            }

            // Holding brake while (nearly) stopped selects reverse, and the brake pedal then
            // becomes the reverse throttle.
            if (Gear == -1)
            {
                if (throttle > 0.05f && ForwardSpeed > -0.5f) { Gear = 1; }
                else { float t = brake; brake = throttle; throttle = t; }
            }
            else if (brake > 0.05f && throttle < 0.05f && ForwardSpeed < 0.5f && SpeedKmh < 2f)
            {
                Gear = -1;
                float t = brake; brake = throttle; throttle = t;
            }

            SteerInput = steer;
            ThrottleInput = throttle;
            Handbrake = handbrake;
            brakePedal = Mathf.MoveTowards(brakePedal, brake, brakeResponse * dt);
            BrakeInput = brakePedal;
        }

        // Drift mode: handbrake, or a hard brake with a big steering input at speed ("Scandinavian
        // flick" style). The rear grip blends down quickly and comes back smoothly afterwards.
        void UpdateDrift(float dt)
        {
            float want = 0f;
            if (!IsReversing && SpeedKmh > 15f)
            {
                if (Handbrake) want = 1f;
                else if (SpeedKmh > driftMinSpeedKmh && BrakeInput > brakeDriftMinBrake &&
                         Mathf.Abs(SteerInput) > brakeDriftSteer) want = 0.85f;
                // keep a drift alive while the car is still sliding and the driver is on the power
                else if (DriftAmount > 0.2f && Mathf.Abs(SlipAngleDeg) > 12f && ThrottleInput > 0.3f)
                    want = Mathf.Max(0.5f, DriftAmount * 0.98f);
            }
            float rate = want > DriftAmount ? driftAttack : driftRecovery;
            DriftAmount = Mathf.MoveTowards(DriftAmount, want, rate * dt);
        }

        void UpdateGearbox(float dt)
        {
            float wheelRpm = DrivenWheelRpm();
            if (Gear == -1)
            {
                EngineRpm = Mathf.Lerp(EngineRpm, Mathf.Clamp(Mathf.Abs(wheelRpm) * reverseRatio * finalDrive,
                    idleRpm, redlineRpm), dt / engineInertia);
                return;
            }
            if (Gear < 1) Gear = 1;
            shiftTimer -= dt;

            float ratio = gearRatios[Gear - 1] * finalDrive;
            float coupledRpm = Mathf.Abs(wheelRpm) * ratio;
            // launch / wheelspin: below the coupled speed the clutch slips, rpm follows the pedal
            float clutchRpm = Mathf.Lerp(idleRpm, redlineRpm * (DriftAmount > 0.3f ? 0.8f : 0.55f), ThrottleInput);
            float target = Mathf.Max(coupledRpm, Gear == 1 || DriftAmount > 0.3f ? clutchRpm : idleRpm);
            target = Mathf.Clamp(target, idleRpm, redlineRpm * 1.02f);
            EngineRpm = Mathf.Lerp(EngineRpm, target, Mathf.Clamp01(dt / engineInertia));

            if (shiftTimer > 0f) return;
            // shift points follow the pedal like a real automatic; no kickdown into a gear that
            // would land near the upshift point; hold the gear while drifting
            float upRpm = Mathf.Lerp(shiftUpRpmLight, shiftUpRpm, ThrottleInput);
            float roadRpm = Mathf.Abs(RoadWheelRpm());
            float roadEngineRpm = roadRpm * ratio;
            if (DriftAmount > 0.3f) return;
            if (Mathf.Max(EngineRpm, roadEngineRpm) > upRpm && Gear < gearRatios.Length && ThrottleInput > 0.05f)
            {
                Gear++;
                shiftTimer = shiftTime;
            }
            else if (Gear > 1)
            {
                float lowerRpm = roadRpm * gearRatios[Gear - 2] * finalDrive;
                if (roadEngineRpm < shiftDownRpm && lowerRpm < upRpm * 0.85f)
                {
                    Gear--;
                    shiftTimer = shiftTime;
                }
            }
        }

        // Wheel rpm implied by road speed - gear choice ignores locked or spinning wheels.
        float RoadWheelRpm()
        {
            float r = wheels.Length > 0 && wheels[0].collider != null ? wheels[0].collider.radius : 0.34f;
            return ForwardSpeed / (2f * Mathf.PI * r) * 60f;
        }

        float DrivenWheelRpm()
        {
            float sum = 0f; int n = 0;
            foreach (var w in wheels)
            {
                if (!IsDriven(w)) continue;
                sum += w.collider.rpm; n++;
            }
            return n > 0 ? sum / n : 0f;
        }

        bool IsDriven(Wheel w)
        {
            switch (drivetrain)
            {
                case Drivetrain.FWD: return w.front;
                case Drivetrain.RWD: return !w.front;
                default: return true;
            }
        }

        void UpdateSteering(float dt)
        {
            float limitFrac = steerLimitBySpeed.Evaluate(SpeedKmh);
            // drifting: open up the lock so the driver can counter-steer into the slide
            limitFrac = Mathf.Min(1f, limitFrac * Mathf.Lerp(1f, driftSteerBoost, DriftAmount));
            float limit = maxSteerAngle * limitFrac;
            float wanted = SteerInput * limit;
            float rate = Mathf.Abs(wanted) < Mathf.Abs(steerTarget) ? steerReturnSpeed : steerSpeed;
            steerTarget = Mathf.MoveTowards(steerTarget, wanted, rate * dt);
            SteerAngle = steerTarget;

            // Ackermann: inner wheel turns tighter than the outer one around a common centre.
            float inner = steerTarget, outer = steerTarget;
            if (Mathf.Abs(steerTarget) > 0.01f)
            {
                float radius = wheelbase / Mathf.Tan(Mathf.Abs(steerTarget) * Mathf.Deg2Rad);
                float a = Mathf.Atan(wheelbase / (radius - trackWidth * 0.5f)) * Mathf.Rad2Deg;
                float b = Mathf.Atan(wheelbase / (radius + trackWidth * 0.5f)) * Mathf.Rad2Deg;
                inner = Mathf.Sign(steerTarget) * Mathf.Lerp(Mathf.Abs(steerTarget), a, ackermann);
                outer = Mathf.Sign(steerTarget) * Mathf.Lerp(Mathf.Abs(steerTarget), b, ackermann);
            }
            foreach (var w in wheels)
            {
                if (!w.front) { w.steerAngle = 0f; continue; }
                bool isInner = (steerTarget > 0f) != w.left;   // turning right: right wheel is inner
                w.steerAngle = isInner ? inner : outer;
                w.collider.steerAngle = w.steerAngle;
            }
        }

        void UpdateDriveAndBrakes()
        {
            int driven = 0;
            foreach (var w in wheels) if (IsDriven(w)) driven++;

            float ratio = Gear == -1 ? -reverseRatio : gearRatios[Mathf.Max(Gear, 1) - 1];
            float engineTorque = maxEngineTorque * torqueCurve.Evaluate(EngineRpm / redlineRpm) * ThrottleInput;
            if (EngineRpm >= redlineRpm) engineTorque = 0f;                        // limiter
            if (shiftTimer > 0f) engineTorque *= 0.2f;                             // torque cut
            if (Gear == -1 && SpeedKmh > reverseTopSpeedKmh) engineTorque = 0f;
            if (SpeedKmh > TopSpeedKmh) engineTorque = 0f;
            float limiterBrake = 0f;
            if (SpeedLimitKmh > 0f && SpeedKmh > SpeedLimitKmh - 1f)
            {
                engineTorque = 0f;
                limiterBrake = Mathf.Clamp01((SpeedKmh - SpeedLimitKmh) / 10f) * maxBrakeTorque * 0.5f;
            }
            float wheelTorque = engineTorque * ratio * finalDrive * drivetrainEfficiency / Mathf.Max(driven, 1);

            MaxSlip = 0f;
            foreach (var w in wheels)
            {
                float motor = 0f;
                if (IsDriven(w))
                {
                    motor = wheelTorque;
                    // traction control backs off in a drift so the rear can be steered with power
                    float limit = tractionSlipLimit + DriftAmount * 0.6f;
                    if (tractionControl && w.grounded && Mathf.Abs(w.hit.forwardSlip) > limit)
                        motor *= Mathf.Clamp01(1f - (Mathf.Abs(w.hit.forwardSlip) - limit) * 5f);
                }
                w.collider.motorTorque = motor;

                float bias = w.front ? frontBrakeBias : 1f - frontBrakeBias;
                float brake = BrakeInput * maxBrakeTorque * bias * 2f + limiterBrake * bias;
                if (ThrottleInput < 0.05f && IsDriven(w)) brake += engineBrakeTorque;
                // ABS: back the pressure off while the tyre is locking
                if (abs && w.grounded && w.hit.forwardSlip < -absSlipLimit && SpeedKmh > 5f)
                    brake *= Mathf.Clamp01(1f - (-w.hit.forwardSlip - absSlipLimit) * 4f);
                if (Handbrake && !w.front) brake = Mathf.Max(brake, handbrakeTorque);
                w.collider.brakeTorque = brake;

                if (w.grounded)
                    MaxSlip = Mathf.Max(MaxSlip, Mathf.Abs(w.hit.sidewaysSlip), Mathf.Abs(w.hit.forwardSlip));
            }
        }

        // Friction is re-applied every step so grip changes (drift in/out) blend smoothly.
        void ApplyFriction()
        {
            foreach (var w in wheels)
            {
                if (w.collider == null) continue;
                var fwd = w.collider.forwardFriction;
                fwd.extremumSlip = 0.4f; fwd.extremumValue = 1f;
                fwd.asymptoteSlip = 0.8f; fwd.asymptoteValue = 0.65f;
                fwd.stiffness = forwardStiffness;
                w.collider.forwardFriction = fwd;

                var side = w.collider.sidewaysFriction;
                side.extremumSlip = 0.22f; side.extremumValue = 1f;
                // past the limit the front loses more grip than the rear: the car pushes wide
                // instead of spinning, unless drift mode deliberately loosens the rear
                side.asymptoteSlip = w.front ? 0.5f : 0.8f;
                side.asymptoteValue = w.front ? frontSlideGrip : Mathf.Lerp(rearSlideGrip, 0.75f, DriftAmount);
                side.stiffness = w.front ? sidewaysStiffnessFront
                    : sidewaysStiffnessRear * Mathf.Lerp(1f, driftRearGrip, DriftAmount);
                w.collider.sidewaysFriction = side;
            }
        }

        // Yaw assist: compares the actual rotation rate with what the steering asks for (capped
        // at what the tyres can deliver) and nudges the body back. Fades out in drift mode so
        // slides are still possible, but stays strong enough to stop snap spins.
        void ApplyStabilityAssist()
        {
            if (stabilityAssist <= 0f || SpeedKmh < 10f) return;
            bool anyGrounded = false;
            foreach (var w in wheels) anyGrounded |= w.grounded;
            if (!anyGrounded) return;

            float v = Mathf.Max(Mathf.Abs(ForwardSpeed), 1f);
            float wanted = ForwardSpeed / wheelbase * Mathf.Tan(SteerAngle * Mathf.Deg2Rad);
            float cap = assistGripG * 9.81f / v;
            wanted = Mathf.Clamp(wanted, -cap, cap);
            float actual = Vector3.Dot(rb.angularVelocity, transform.up);
            float error = actual - wanted;
            float strength = assistStrength * stabilityAssist * Mathf.Lerp(1f, 0.25f, DriftAmount);
            rb.AddTorque(transform.up * (-error * strength), ForceMode.Acceleration);

            // limit how far the car can rotate away from its path outside drift mode
            float maxSlip = Mathf.Lerp(18f, 55f, DriftAmount);
            if (Mathf.Abs(SlipAngleDeg) > maxSlip)
            {
                float over = (Mathf.Abs(SlipAngleDeg) - maxSlip) * Mathf.Sign(SlipAngleDeg);
                rb.AddTorque(transform.up * (over * 0.12f * stabilityAssist), ForceMode.Acceleration);
            }
        }

        void ApplyAntiRoll(int left, int right, float stiffness)
        {
            if (wheels.Length < 4) return;
            var wl = wheels[left].collider;
            var wr = wheels[right].collider;
            float travelL = 1f, travelR = 1f;
            bool gl = wl.GetGroundHit(out var hl);
            bool gr = wr.GetGroundHit(out var hr);
            if (gl) travelL = (-wl.transform.InverseTransformPoint(hl.point).y - wl.radius) / wl.suspensionDistance;
            if (gr) travelR = (-wr.transform.InverseTransformPoint(hr.point).y - wr.radius) / wr.suspensionDistance;
            float force = (travelL - travelR) * stiffness;
            if (gl) rb.AddForceAtPosition(wl.transform.up * -force, wl.transform.position);
            if (gr) rb.AddForceAtPosition(wr.transform.up * force, wr.transform.position);
        }

        void OnCollisionEnter(Collision c)
        {
            float speed = c.relativeVelocity.magnitude;
            if (speed > 1.5f) Impact?.Invoke(speed);
        }

        void OnDrawGizmosSelected()
        {
            var body = GetComponent<Rigidbody>();
            if (body == null) return;
            Gizmos.color = Color.yellow;
            Gizmos.DrawSphere(transform.TransformPoint(body.centerOfMass), 0.08f);
        }
    }
}
