using UnityEngine;

namespace RacingStory.Cars
{
    // Tyson's cartoon windshield eyes: the irises look into corners (steering), glance down
    // under hard braking and drift with sideways slide; the upper lids blink through the
    // "Blink" blend shape authored in Blender.
    // The eye decals are single-sided and face outwards, so they are invisible from the
    // first-person camera inside the car - no layer juggling needed.
    public class TysonFace : MonoBehaviour
    {
        public CarPhysicsController car;
        public Transform leftIris;
        public Transform rightIris;
        public SkinnedMeshRenderer[] lids;

        [Header("Look")]
        public float maxSideLook = 0.045f;      // metres across the glass
        public float maxDownLook = 0.03f;
        public float lookSmoothing = 6f;

        [Header("Blink")]
        public Vector2 blinkInterval = new Vector2(2.2f, 5.5f);
        public float blinkDuration = 0.16f;
        [Range(0f, 1f)] public float doubleBlinkChance = 0.2f;

        Vector3 leftRest, rightRest;
        Vector2 look;
        float nextBlink, blinkT = -1f;
        bool pendingDouble;
        int blinkIndex = -1;

        void Awake()
        {
            if (leftIris != null) leftRest = leftIris.localPosition;
            if (rightIris != null) rightRest = rightIris.localPosition;
            if (lids != null && lids.Length > 0 && lids[0] != null && lids[0].sharedMesh != null)
                blinkIndex = lids[0].sharedMesh.GetBlendShapeIndex("Blink");
            ScheduleBlink();
        }

        void ScheduleBlink() => nextBlink = Time.time + Random.Range(blinkInterval.x, blinkInterval.y);

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            Vector2 target = Vector2.zero;
            if (car != null)
            {
                float slide = Mathf.Clamp(car.Body.transform.InverseTransformDirection(car.Body.velocity).x * 0.08f, -0.6f, 0.6f);
                target.x = Mathf.Clamp(car.SteerInput + slide, -1f, 1f);
                target.y = -Mathf.Clamp01(-car.LocalAcceleration.z / 9f);       // braking -> look down
            }
            look = Vector2.Lerp(look, target, 1f - Mathf.Exp(-lookSmoothing * dt));
            Move(leftIris, leftRest);
            Move(rightIris, rightRest);
            UpdateBlink(dt);
        }

        void Move(Transform iris, Vector3 rest)
        {
            if (iris == null || iris.parent == null) return;
            var root = car != null ? car.transform : transform;
            Vector3 offsetWorld = root.right * (look.x * maxSideLook) + root.up * (look.y * maxDownLook);
            iris.localPosition = rest + iris.parent.InverseTransformVector(offsetWorld);
        }

        void UpdateBlink(float dt)
        {
            if (blinkIndex < 0) return;
            if (blinkT < 0f && Time.time >= nextBlink) blinkT = 0f;
            float w = 0f;
            if (blinkT >= 0f)
            {
                blinkT += dt;
                float p = blinkT / blinkDuration;
                w = p < 0.5f ? p * 2f : Mathf.Max(0f, 2f - p * 2f);
                if (p >= 1f)
                {
                    blinkT = -1f;
                    if (!pendingDouble && Random.value < doubleBlinkChance)
                    {
                        pendingDouble = true;
                        nextBlink = Time.time + 0.12f;
                    }
                    else
                    {
                        pendingDouble = false;
                        ScheduleBlink();
                    }
                }
            }
            foreach (var lid in lids)
                if (lid != null) lid.SetBlendShapeWeight(blinkIndex, w * 100f);
        }

        // Call from gameplay (crash, near miss...) for an instant blink.
        public void Blink() { blinkT = 0f; }
    }
}
