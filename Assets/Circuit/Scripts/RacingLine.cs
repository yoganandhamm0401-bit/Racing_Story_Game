using UnityEngine;

namespace RacingStory.Circuit
{
    // Closed, ordered racing line (AI/RacingLine/Point_001...). Points are dense in corners
    // and sparse on straights; each carries a target speed and what the driver is doing there
    // (braking, turn-in, apex, exit, acceleration). Foundation for future AI and ghost lines.
    public class RacingLine : MonoBehaviour
    {
        public RacingLinePoint[] points;

        public int Count => points != null ? points.Length : 0;

        public RacingLinePoint this[int i] => points[((i % Count) + Count) % Count];

        public int NearestIndex(Vector3 world, int hint = -1, int window = 12)
        {
            int best = 0;
            float bestD = float.MaxValue;
            int start = hint >= 0 ? hint - window : 0;
            int end = hint >= 0 ? hint + window : Count - 1;
            for (int k = start; k <= end; k++)
            {
                int i = ((k % Count) + Count) % Count;
                float d = (points[i].transform.position - world).sqrMagnitude;
                if (d < bestD) { bestD = d; best = i; }
            }
            if (hint >= 0 && bestD > 2500f) return NearestIndex(world);
            return best;
        }

        void OnDrawGizmos()
        {
            if (points == null || points.Length < 2) return;
            for (int i = 0; i < points.Length; i++)
            {
                var a = points[i];
                var b = points[(i + 1) % points.Length];
                if (a == null || b == null) continue;
                Gizmos.color = Color.Lerp(Color.red, Color.green, Mathf.InverseLerp(60f, 240f, a.targetSpeedKmh));
                Gizmos.DrawLine(a.transform.position + Vector3.up * 0.3f, b.transform.position + Vector3.up * 0.3f);
            }
        }
    }
}
