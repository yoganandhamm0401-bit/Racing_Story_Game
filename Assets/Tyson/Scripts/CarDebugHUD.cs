using UnityEngine;

namespace RacingStory.Cars
{
    // Small developer telemetry overlay (IMGUI). Driving buttons and the speedometer live in
    // CarMobileControls; switch this off for release builds.
    public class CarDebugHUD : MonoBehaviour
    {
        public CarPhysicsController car;
        public CarCameraRig cameraRig;
        public CarLights lights;
        public bool showTelemetry = true;
        public bool showKeyboardHelp = true;

        GUIStyle style;

        void OnGUI()
        {
            if (car == null || !showTelemetry) return;
            if (style == null)
                style = new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(13, Screen.height / 50) };
            string gear = car.Gear == -1 ? "R" : car.Gear.ToString();
            GUI.Label(new Rect(16, 12, 900, 30),
                $"{car.SpeedKmh:0} km/h  gear {gear}  {car.EngineRpm:0} rpm  steer {car.SteerAngle:0.0}°  " +
                $"slip {car.SlipAngleDeg:0}°  drift {car.DriftAmount:0.00}", style);
            if (showKeyboardHelp && !Application.isMobilePlatform)
                GUI.Label(new Rect(16, 12 + style.fontSize * 1.5f, 1400, 30),
                    "WASD/Arrows drive · S at stop = reverse · Space/DRIFT = handbrake · brake+steer at speed = drift · C camera · H lights", style);
        }
    }
}
