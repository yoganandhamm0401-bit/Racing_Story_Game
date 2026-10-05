using UnityEngine;

namespace RacingStory.Cars
{
    // Player driving input. Keyboard / gamepad axes in the editor, on-screen buttons
    // (CarMobileControls) on phones; both can be active at once.
    // Digital inputs are ramped so taps and button presses feel smooth instead of snapping.
    [DefaultExecutionOrder(-100)]
    public class CarInput : MonoBehaviour
    {
        public static CarInput Instance { get; private set; }

        public float Steer { get; private set; }
        public float Throttle { get; private set; }
        public float Brake { get; private set; }
        public bool Handbrake { get; private set; }

        [Tooltip("How fast digital steering ramps to full lock (per second).")]
        public float steerRampSpeed = 5f;
        [Tooltip("How fast steering re-centres when released (per second).")]
        public float steerReturnSpeed = 7f;
        public float throttleRampSpeed = 4f;
        public float brakeRampSpeed = 6f;

        bool uiLeft, uiRight, uiGas, uiBrake, uiHandbrake;
        float steer, throttle, brake;

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            bool left = uiLeft || Input.GetKey(KeyCode.LeftArrow) || Input.GetKey(KeyCode.A);
            bool right = uiRight || Input.GetKey(KeyCode.RightArrow) || Input.GetKey(KeyCode.D);
            bool gas = uiGas || Input.GetKey(KeyCode.UpArrow) || Input.GetKey(KeyCode.W);
            bool brk = uiBrake || Input.GetKey(KeyCode.DownArrow) || Input.GetKey(KeyCode.S);
            Handbrake = uiHandbrake || Input.GetKey(KeyCode.Space);

            float target = (right ? 1f : 0f) - (left ? 1f : 0f);
            // gamepad stick (when no key/button is pressed)
            float analog = Input.GetAxisRaw("Horizontal");
            if (target == 0f && Mathf.Abs(analog) > 0.15f && !Input.GetKey(KeyCode.A) && !Input.GetKey(KeyCode.D)
                && !Input.GetKey(KeyCode.LeftArrow) && !Input.GetKey(KeyCode.RightArrow))
                target = analog;
            bool returning = Mathf.Abs(target) < Mathf.Abs(steer) || Mathf.Sign(target) != Mathf.Sign(steer);
            steer = Mathf.MoveTowards(steer, target, (returning ? steerReturnSpeed : steerRampSpeed) * dt);
            throttle = Mathf.MoveTowards(throttle, gas ? 1f : 0f, throttleRampSpeed * dt * (gas ? 1f : 2f));
            brake = Mathf.MoveTowards(brake, brk ? 1f : 0f, brakeRampSpeed * dt * (brk ? 1f : 2f));

            Steer = Mathf.Clamp(steer, -1f, 1f);
            Throttle = throttle;
            Brake = brake;
        }

        public void SetSteerLeft(bool held) => uiLeft = held;
        public void SetSteerRight(bool held) => uiRight = held;
        public void SetThrottle(bool held) => uiGas = held;
        public void SetBrake(bool held) => uiBrake = held;
        public void SetHandbrake(bool held) => uiHandbrake = held;

        /// Releases every on-screen button (e.g. when the app loses focus).
        public void ReleaseAll() { uiLeft = uiRight = uiGas = uiBrake = uiHandbrake = false; }

        void OnApplicationFocus(bool focus) { if (!focus) ReleaseAll(); }
    }
}
