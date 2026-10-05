using UnityEngine;
using UnityEngine.UI;

namespace RacingStory.Multiplayer
{
    // Floating player label above a car:   NAME
    //                                         ▼
    // World-space canvas that always faces the camera and grows with distance so it stays
    // readable, fading out when very far away. No Photon dependency (works offline too).
    public class PlayerNameTag : MonoBehaviour
    {
        public float height = 2.15f;              // metres above the car's root (roof is ~1.22)
        public float baseScale = 0.006f;
        public float minDistanceScale = 1f;
        public float maxDistanceScale = 5f;
        public float fadeStart = 140f;
        public float fadeEnd = 220f;

        Transform anchor;
        RectTransform canvasRt;
        CanvasGroup group;
        Text nameText, arrowText;

        public static PlayerNameTag Create(Transform car, string playerName, Color color)
        {
            var go = new GameObject("PlayerNameTag");
            var tag = go.AddComponent<PlayerNameTag>();
            tag.Build(car, playerName, color);
            return tag;
        }

        void Build(Transform car, string playerName, Color color)
        {
            anchor = car;
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 10;
            group = gameObject.AddComponent<CanvasGroup>();
            group.interactable = false;
            group.blocksRaycasts = false;
            canvasRt = GetComponent<RectTransform>();
            canvasRt.sizeDelta = new Vector2(600, 220);
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            nameText = MakeText("Name", font, 72, new Vector2(0, 40), new Vector2(600, 110));
            arrowText = MakeText("Arrow", font, 80, new Vector2(0, -55), new Vector2(200, 100));
            arrowText.text = "▼";
            SetName(playerName, color);
        }

        Text MakeText(string name, Font font, int size, Vector2 pos, Vector2 box)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(canvasRt, false);
            rt.anchoredPosition = pos;
            rt.sizeDelta = box;
            var t = go.AddComponent<Text>();
            t.font = font;
            t.fontSize = size;
            t.fontStyle = FontStyle.Bold;
            t.alignment = TextAnchor.MiddleCenter;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.raycastTarget = false;
            var outline = go.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
            outline.effectDistance = new Vector2(4, -4);
            return t;
        }

        public void SetName(string playerName, Color color)
        {
            if (nameText == null) return;
            nameText.text = string.IsNullOrEmpty(playerName) ? "Player" : playerName;
            nameText.color = Color.white;
            arrowText.color = color;
            var o = nameText.GetComponent<Outline>();
            o.effectColor = Color.Lerp(Color.black, color, 0.35f);
        }

        void LateUpdate()
        {
            if (anchor == null) { Destroy(gameObject); return; }
            var cam = Camera.main;
            transform.position = anchor.position + Vector3.up * height;
            if (cam == null) return;
            Vector3 toCam = transform.position - cam.transform.position;
            float dist = toCam.magnitude;
            transform.rotation = Quaternion.LookRotation(toCam, cam.transform.up);
            float k = Mathf.Clamp(dist / 12f, minDistanceScale, maxDistanceScale);
            transform.localScale = Vector3.one * baseScale * k;
            group.alpha = 1f - Mathf.InverseLerp(fadeStart, fadeEnd, dist);
        }

        // Distinct, readable colours for up to 6 players (slot / actor based).
        public static Color ColorFor(int index)
        {
            Color[] palette =
            {
                new Color(1f, 0.78f, 0.2f),  // gold
                new Color(0.25f, 0.75f, 1f), // sky
                new Color(1f, 0.35f, 0.35f), // red
                new Color(0.4f, 1f, 0.45f),  // green
                new Color(0.85f, 0.5f, 1f),  // violet
                new Color(1f, 0.6f, 0.2f),   // orange
            };
            return palette[Mathf.Abs(index) % palette.Length];
        }
    }
}
