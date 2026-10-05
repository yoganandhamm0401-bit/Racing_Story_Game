using System;
using UnityEngine;

namespace RacingStory.Cars
{
    // Drives the visible wheels and suspension from the WheelColliders every frame:
    //  * pivot  (steering knuckle, carries the brake caliper) -> WheelCollider pose position +
    //    the collider's real steer angle about the car's up axis
    //  * rotor  (tyre/rim/disc, all LODs) -> spins by the collider's real rpm about the axle
    //  * lower arm / coilover -> re-aimed at the wheel so compression and rebound are visible
    // All axes are captured from the model's rest pose, so it works with whatever axis
    // conversion the FBX importer applied.
    public class CarWheelVisuals : MonoBehaviour
    {
        [Serializable]
        public class WheelVisual
        {
            public WheelCollider collider;
            public Transform pivot;
            public Transform rotor;
            public Transform lowerArm;
            public Transform coilover;
            public Transform coiloverTarget;

            [NonSerialized] public Quaternion pivotRestLocal;    // relative to the car root
            [NonSerialized] public Quaternion rotorRestLocal;    // relative to the pivot
            [NonSerialized] public Vector3 axleInRotor;          // spin axis in rotor space
            [NonSerialized] public Vector3 hubRestLocal;         // wheel centre, car space
            [NonSerialized] public float spin;
            [NonSerialized] public Quaternion armRestLocal;
            [NonSerialized] public Vector3 armToHubRest;         // car space
            [NonSerialized] public Quaternion coilRestLocal;
            [NonSerialized] public Vector3 coilToTargetRest;     // car space
            [NonSerialized] public Vector3 coilRestScale;
        }

        public CarPhysicsController car;
        public WheelVisual[] wheels = new WheelVisual[4];

        Transform root;

        void Awake()
        {
            root = car != null ? car.transform : transform;
            Quaternion inv = Quaternion.Inverse(root.rotation);
            foreach (var w in wheels)
            {
                if (w.pivot == null) continue;
                w.pivotRestLocal = inv * w.pivot.rotation;
                w.hubRestLocal = root.InverseTransformPoint(w.pivot.position);
                if (w.rotor != null)
                {
                    w.rotorRestLocal = Quaternion.Inverse(w.pivot.rotation) * w.rotor.rotation;
                    w.axleInRotor = w.rotor.InverseTransformDirection(root.right).normalized;
                }
                if (w.lowerArm != null)
                {
                    w.armRestLocal = inv * w.lowerArm.rotation;
                    w.armToHubRest = root.InverseTransformDirection(w.pivot.position - w.lowerArm.position);
                }
                if (w.coilover != null && w.coiloverTarget != null)
                {
                    w.coilRestLocal = inv * w.coilover.rotation;
                    w.coilToTargetRest = root.InverseTransformDirection(w.coiloverTarget.position - w.coilover.position);
                    w.coilRestScale = w.coilover.localScale;
                }
            }
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            bool remote = car != null && car.IsRemote;
            foreach (var w in wheels)
            {
                if (w.collider == null || w.pivot == null) continue;
                Vector3 pos;
                float steer, rpm;
                if (remote)
                {
                    // network car: no wheel physics - rest ride height, synced steer and speed
                    pos = root.TransformPoint(w.hubRestLocal);
                    steer = w.hubRestLocal.z > 0f ? car.SteerAngle : 0f;
                    rpm = car.ForwardSpeed / (2f * Mathf.PI * w.collider.radius) * 60f;
                }
                else
                {
                    w.collider.GetWorldPose(out pos, out _);
                    steer = w.collider.steerAngle;
                    rpm = w.collider.rpm;
                }

                // steering knuckle: position from the suspension, yaw from the real steer angle
                w.pivot.SetPositionAndRotation(pos,
                    root.rotation * Quaternion.AngleAxis(steer, Vector3.up) * w.pivotRestLocal);

                if (w.rotor != null)
                {
                    w.spin = Mathf.Repeat(w.spin + rpm * 6f * dt, 360f);   // rpm -> deg/s
                    w.rotor.rotation = w.pivot.rotation * w.rotorRestLocal *
                                       Quaternion.AngleAxis(w.spin, w.axleInRotor);
                }

                if (w.lowerArm != null)
                {
                    // swing the wishbone about its inboard pivot to follow the hub
                    Vector3 now = root.InverseTransformDirection(pos - w.lowerArm.position);
                    Quaternion swing = Quaternion.FromToRotation(
                        Vector3.ProjectOnPlane(w.armToHubRest, Vector3.forward),
                        Vector3.ProjectOnPlane(now, Vector3.forward));
                    w.lowerArm.rotation = root.rotation * swing * w.armRestLocal;
                }

                if (w.coilover != null && w.coiloverTarget != null)
                {
                    Vector3 now = root.InverseTransformDirection(w.coiloverTarget.position - w.coilover.position);
                    Quaternion aim = Quaternion.FromToRotation(w.coilToTargetRest, now);
                    w.coilover.rotation = root.rotation * aim * w.coilRestLocal;
                    float stretch = now.magnitude / Mathf.Max(w.coilToTargetRest.magnitude, 1e-4f);
                    // scale along the coilover's own length axis (the one pointing at the target)
                    Vector3 axisLocal = w.coilover.InverseTransformDirection(w.coiloverTarget.position - w.coilover.position).normalized;
                    Vector3 s = w.coilRestScale;
                    w.coilover.localScale = new Vector3(
                        s.x * Mathf.Lerp(1f, stretch, Mathf.Abs(axisLocal.x)),
                        s.y * Mathf.Lerp(1f, stretch, Mathf.Abs(axisLocal.y)),
                        s.z * Mathf.Lerp(1f, stretch, Mathf.Abs(axisLocal.z)));
                }
            }
        }
    }
}
