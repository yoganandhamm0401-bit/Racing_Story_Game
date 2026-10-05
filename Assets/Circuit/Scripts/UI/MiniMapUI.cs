using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace RacingStory.Circuit
{
    // Round minimap (top-right): the whole circuit drawn into a texture once, every car as a
    // coloured dot (player colour), your car larger with a white ring. North-up, no camera.
    public class MiniMapUI : MonoBehaviour
    {
        public RaceManager race;
        public float size = 330f;
        public Vector2 margin = new Vector2(24f, 24f);
        public int textureSize = 512;

        RectTransform mapRect;
        readonly Dictionary<RaceParticipant, RectTransform> dots = new Dictionary<RaceParticipant, RectTransform>();
        Vector2 worldMin, worldSize;
        float scale;

        void Start()
        {
            if (race == null) race = RaceManager.Instance;
            var canvas = RaceUIKit.Canvas(transform, "MiniMapCanvas", 45);
            var frame = RaceUIKit.Rect(canvas.transform, "MiniMap", new Vector2(1, 1), -margin, new Vector2(size, size));
            RaceUIKit.Panel(frame, new Color(0f, 0f, 0f, 0.55f), RaceUIKit.Circle);
            var ring = RaceUIKit.Rect(frame, "Rim", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size, size));
            RaceUIKit.Panel(ring, new Color(1f, 1f, 1f, 0.75f), RaceUIKit.Ring);

            mapRect = RaceUIKit.Rect(frame, "Track", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size * 0.86f, size * 0.86f));
            var raw = mapRect.gameObject.AddComponent<RawImage>();
            raw.raycastTarget = false;
            raw.texture = BuildTrackTexture();
        }

        // fit the circuit into a circle (the track's bounding box diagonal = circle diameter)
        Texture2D BuildTrackTexture()
        {
            var t = race.track;
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = -min;
            foreach (var p in t.positions) { min = Vector2.Min(min, new Vector2(p.x, p.z)); max = Vector2.Max(max, new Vector2(p.x, p.z)); }
            Vector2 centre = (min + max) * 0.5f;
            float diag = (max - min).magnitude * 1.04f;
            worldMin = centre - Vector2.one * diag * 0.5f;
            worldSize = Vector2.one * diag;
            scale = textureSize / diag;

            var tex = new Texture2D(textureSize, textureSize, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[textureSize * textureSize];
            float halfW = Mathf.Max(2.5f, 14f * scale);
            void Disc(Vector2 c, float r, Color32 col)
            {
                int x0 = Mathf.Max(0, (int)(c.x - r - 1)), x1 = Mathf.Min(textureSize - 1, (int)(c.x + r + 1));
                int y0 = Mathf.Max(0, (int)(c.y - r - 1)), y1 = Mathf.Min(textureSize - 1, (int)(c.y + r + 1));
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float d = Vector2.Distance(new Vector2(x, y), c);
                        if (d > r) continue;
                        float a = Mathf.Clamp01(r - d) * col.a / 255f;
                        var o = px[y * textureSize + x];
                        byte A = (byte)Mathf.Max(o.a, a * 255);
                        px[y * textureSize + x] = new Color32(col.r, col.g, col.b, A);
                    }
            }
            for (int i = 0; i < t.Count; i += 2) Disc(ToTex(t.positions[i]), halfW + 1.5f, new Color32(20, 20, 20, 255));
            for (int i = 0; i < t.Count; i += 2) Disc(ToTex(t.positions[i]), halfW, new Color32(225, 225, 225, 255));
            // start / finish
            if (race.startFinish != null)
            {
                Vector2 sf = ToTex(race.startFinish.transform.position);
                Disc(sf, halfW * 1.8f, new Color32(255, 70, 60, 255));
            }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }

        Vector2 ToTex(Vector3 world) => (new Vector2(world.x, world.z) - worldMin) * scale;

        Vector2 ToMap(Vector3 world)
        {
            Vector2 n = (new Vector2(world.x, world.z) - worldMin) / worldSize;     // 0..1
            return (n - new Vector2(0.5f, 0.5f)) * mapRect.sizeDelta;
        }

        void LateUpdate()
        {
            if (race == null || mapRect == null) return;
            foreach (var p in race.Participants)
            {
                if (p == null || p.Car == null) continue;
                if (!dots.TryGetValue(p, out var dot) || dot == null)
                {
                    dot = MakeDot(p);
                    dots[p] = dot;
                }
                dot.anchoredPosition = ToMap(p.Car.transform.position);
            }
            // drop dots of cars that left
            List<RaceParticipant> gone = null;
            foreach (var kv in dots) if (kv.Key == null) (gone ??= new List<RaceParticipant>()).Add(kv.Key);
            if (gone != null) foreach (var g in gone) { if (dots[g] != null) Destroy(dots[g].gameObject); dots.Remove(g); }
        }

        RectTransform MakeDot(RaceParticipant p)
        {
            bool me = p.IsLocal;
            float s = me ? 26f : 19f;
            var dot = RaceUIKit.Rect(mapRect, "Dot_" + p.displayName, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(s, s));
            if (me) RaceUIKit.Panel(RaceUIKit.Rect(dot, "Ring", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(s + 10f, s + 10f)), Color.white, RaceUIKit.Circle);
            RaceUIKit.Panel(RaceUIKit.Rect(dot, "Fill", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(s, s)), RaceUIKit.PlayerColor(p.teamIndex), RaceUIKit.Circle);
            if (me) dot.SetAsLastSibling();
            return dot;
        }
    }
}
