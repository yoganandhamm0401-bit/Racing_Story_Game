using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RacingStory.Cars
{
    // On-screen driving controls + speedometer, built in code (no prefabs/sprites needed).
    // Multi-touch safe (uGUI): hold GAS while steering, tap DRIFT mid-corner, etc.
    //   left thumb : [ ◄ ] [ ► ]
    //   right thumb: [ BRAKE ] [ GAS ]  with [ DRIFT ] above
    //   top right  : [ CAM ] [ LIGHTS ]
    public class CarMobileControls : MonoBehaviour
    {
        public CarPhysicsController car;
        public CarCameraRig cameraRig;
        public CarLights lights;
        [Tooltip("Show the buttons in the editor / on desktop too (they always show on phones).")]
        public bool showOnDesktop = true;
        public Color buttonColor = new Color(0f, 0f, 0f, 0.35f);
        public Color pressedColor = new Color(1f, 0.78f, 0.25f, 0.55f);

        Text speedText, gearText, camText;
        Font font;

        void Start()
        {
            if (!showOnDesktop && !Application.isMobilePlatform) return;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (FindObjectOfType<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem");
                es.AddComponent<EventSystem>();
                es.AddComponent<StandaloneInputModule>();
            }
            BuildUI();
        }

        void BuildUI()
        {
            var canvasGo = new GameObject("CarControlsCanvas");
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f;
            canvasGo.AddComponent<GraphicRaycaster>();
            var root = canvasGo.GetComponent<RectTransform>();

            var input = CarInput.Instance;
            // left thumb: steering
            Hold(root, "Left", "◄", new Vector2(0, 0), new Vector2(70, 60), new Vector2(230, 230), b => input?.SetSteerLeft(b));
            Hold(root, "Right", "►", new Vector2(0, 0), new Vector2(330, 60), new Vector2(230, 230), b => input?.SetSteerRight(b));
            // right thumb: pedals + drift
            Hold(root, "Gas", "GAS", new Vector2(1, 0), new Vector2(-70, 60), new Vector2(230, 300), b => input?.SetThrottle(b));
            Hold(root, "Brake", "BRAKE", new Vector2(1, 0), new Vector2(-330, 60), new Vector2(230, 200), b => input?.SetBrake(b));
            Hold(root, "Drift", "DRIFT", new Vector2(1, 0), new Vector2(-330, 290), new Vector2(230, 140), b => input?.SetHandbrake(b));
            // top right: camera + lights
            // right column under the round minimap (top-right)
            var cam = Tap(root, "Cam", "CAM", new Vector2(1, 1), new Vector2(-40, -380), new Vector2(200, 90), () => cameraRig?.NextMode());
            camText = cam.GetComponentInChildren<Text>();
            Tap(root, "Lights", "LIGHTS", new Vector2(1, 1), new Vector2(-40, -490), new Vector2(200, 90), () => lights?.ToggleHeadlights());

            // speedometer (bottom centre)
            speedText = Label(root, "Speed", new Vector2(0.5f, 0), new Vector2(0, 110), new Vector2(400, 150), 110, TextAnchor.MiddleCenter);
            gearText = Label(root, "Gear", new Vector2(0.5f, 0), new Vector2(0, 40), new Vector2(400, 70), 44, TextAnchor.MiddleCenter);
        }

        RectTransform MakeRect(RectTransform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = anchor;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        Text Label(RectTransform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, int fontSize, TextAnchor align)
        {
            var rt = MakeRect(parent, name, anchor, pos, size);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = font;
            t.fontSize = fontSize;
            t.fontStyle = FontStyle.Bold;
            t.alignment = align;
            t.color = Color.white;
            t.raycastTarget = false;
            var sh = rt.gameObject.AddComponent<Shadow>();
            sh.effectDistance = new Vector2(3, -3);
            return t;
        }

        Image Box(RectTransform parent, string name, string text, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var rt = MakeRect(parent, name, anchor, pos, size);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = buttonColor;
            var outline = rt.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(1f, 1f, 1f, 0.5f);
            outline.effectDistance = new Vector2(3, 3);
            var label = Label(rt, "Label", new Vector2(0.5f, 0.5f), Vector2.zero, size, text.Length > 2 ? 46 : 90, TextAnchor.MiddleCenter);
            label.text = text;
            return img;
        }

        void Hold(RectTransform parent, string name, string text, Vector2 anchor, Vector2 pos, Vector2 size, System.Action<bool> set)
        {
            var img = Box(parent, name, text, anchor, pos, size);
            var h = img.gameObject.AddComponent<HoldButton>();
            h.onChange = b => { set(b); img.color = b ? pressedColor : buttonColor; };
        }

        Image Tap(RectTransform parent, string name, string text, Vector2 anchor, Vector2 pos, Vector2 size, System.Action onTap)
        {
            var img = Box(parent, name, text, anchor, pos, size);
            var btn = img.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(() => onTap());
            return img;
        }

        void Update()
        {
            if (car == null || speedText == null) return;
            speedText.text = Mathf.RoundToInt(car.SpeedKmh).ToString();
            gearText.text = (car.Gear == -1 ? "R" : car.Gear.ToString()) + "   km/h" +
                            (car.DriftAmount > 0.4f ? "   DRIFT!" : "");
            if (camText != null && cameraRig != null) camText.text = cameraRig.CurrentMode.ToString().ToUpperInvariant();
        }
    }
}
