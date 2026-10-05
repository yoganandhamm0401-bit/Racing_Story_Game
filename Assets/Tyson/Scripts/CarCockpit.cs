using UnityEngine;

namespace RacingStory.Cars
{
    // Cockpit animation driven by CarPhysicsController telemetry:
    //  * steering wheel turns with the real front-wheel angle x steering ratio
    //  * speedometer / tachometer needles
    //  * throttle + brake pedals, gear selector (pushed forward in reverse)
    // Rotation axes are measured from the rest pose (see axis tips below), never hard-coded.
    public class CarCockpit : MonoBehaviour
    {
        public CarPhysicsController car;

        [Header("Steering wheel")]
        public Transform steeringWheel;
        [Tooltip("Point on the column axis on the driver's side of the wheel (defines the spin axis).")]
        public Transform steeringAxisTip;
        public float steeringRatio = 13.5f;            // wheel degrees per road-wheel degree

        [Header("Gauges")]
        public Transform speedoNeedle;
        public Transform rpmNeedle;
        public float speedoMaxKmh = 320f;
        public float rpmMax = 9000f;
        public float needleSweep = 270f;
        public float needleSmoothing = 12f;

        [Header("Pedals / selector")]
        public Transform throttlePedal;
        public Transform brakePedal;
        public float pedalTravel = 18f;
        public Transform gearSelector;
        public float selectorTravel = 12f;

        Quaternion wheelRest, speedoRest, rpmRest, throttleRest, brakeRest, selectorRest;
        Vector3 wheelAxis, needleAxisSpeedo, needleAxisRpm, pedalAxisT, pedalAxisB, selectorAxis;
        float speedoShown, rpmShown;

        void Awake()
        {
            var root = car.transform;
            if (steeringWheel != null)
            {
                wheelRest = steeringWheel.localRotation;
                Vector3 axisWorld = steeringAxisTip != null
                    ? (steeringAxisTip.position - steeringWheel.position).normalized
                    : -root.forward;
                wheelAxis = steeringWheel.InverseTransformDirection(axisWorld);
            }
            // dials face the driver (car backwards)
            if (speedoNeedle != null) { speedoRest = speedoNeedle.localRotation; needleAxisSpeedo = speedoNeedle.InverseTransformDirection(-root.forward); }
            if (rpmNeedle != null) { rpmRest = rpmNeedle.localRotation; needleAxisRpm = rpmNeedle.InverseTransformDirection(-root.forward); }
            if (throttlePedal != null) { throttleRest = throttlePedal.localRotation; pedalAxisT = throttlePedal.InverseTransformDirection(root.right); }
            if (brakePedal != null) { brakeRest = brakePedal.localRotation; pedalAxisB = brakePedal.InverseTransformDirection(root.right); }
            if (gearSelector != null) { selectorRest = gearSelector.localRotation; selectorAxis = gearSelector.InverseTransformDirection(root.right); }
        }

        void LateUpdate()
        {
            if (car == null) return;
            float dt = Time.deltaTime;

            if (steeringWheel != null)
            {
                // Unity is left-handed: a positive AngleAxis turn is clockwise when the axis
                // points at the viewer. The axis points at the driver, so steering right
                // (positive) turns the wheel clockwise as the driver sees it.
                float angle = car.SteerAngle * steeringRatio;
                steeringWheel.localRotation = wheelRest * Quaternion.AngleAxis(angle, wheelAxis);
            }

            speedoShown = Mathf.Lerp(speedoShown, Mathf.Abs(car.ForwardSpeed) * 3.6f, 1f - Mathf.Exp(-needleSmoothing * dt));
            rpmShown = Mathf.Lerp(rpmShown, car.EngineRpm, 1f - Mathf.Exp(-needleSmoothing * dt));
            // needles sweep clockwise as the driver sees them (axis points at the driver)
            if (speedoNeedle != null)
                speedoNeedle.localRotation = speedoRest * Quaternion.AngleAxis(needleSweep * Mathf.Clamp01(speedoShown / speedoMaxKmh), needleAxisSpeedo);
            if (rpmNeedle != null)
                rpmNeedle.localRotation = rpmRest * Quaternion.AngleAxis(needleSweep * Mathf.Clamp01(rpmShown / rpmMax), needleAxisRpm);

            if (throttlePedal != null)
                throttlePedal.localRotation = throttleRest * Quaternion.AngleAxis(-pedalTravel * car.ThrottleInput, pedalAxisT);   // pad swings forward
            if (brakePedal != null)
                brakePedal.localRotation = brakeRest * Quaternion.AngleAxis(-pedalTravel * Mathf.Max(car.BrakeInput, car.Handbrake ? 0.3f : 0f), pedalAxisB);
            if (gearSelector != null)
                gearSelector.localRotation = selectorRest * Quaternion.AngleAxis(car.IsReversing ? -selectorTravel : 0f, selectorAxis);
        }
    }
}
