using UnityEngine;

namespace RacingStory.Circuit
{
    // Baked centreline of a closed (main circuit) or open (pit lane) track.
    // Built in the editor from the Node_xx control points (TrackControlPoint) by CircuitBuilder,
    // then stored here so gameplay (lap progress, respawn, AI) never re-evaluates the spline.
    // Samples are evenly spaced along the arc length.
    public class TrackSpline : MonoBehaviour
    {
        public bool closed = true;
        public float sampleSpacing = 2f;
        [HideInInspector] public Vector3[] positions;   // centreline (world)
        [HideInInspector] public Vector3[] tangents;    // forward
        [HideInInspector] public Vector3[] rights;      // banked right vector
        [HideInInspector] public float[] widths;        // road width at the sample
        [HideInInspector] public float[] curvature;     // signed 1/m (+ = right turn)
        [HideInInspector] public float length;

        public int Count => positions != null ? positions.Length : 0;

        public float DistanceAt(int i) => i * sampleSpacing;

        public int Wrap(int i)
        {
            int n = Count;
            if (!closed) return Mathf.Clamp(i, 0, n - 1);
            i %= n;
            return i < 0 ? i + n : i;
        }

        /// Signed difference b - a along the loop, in metres (-L/2..L/2 on a closed track).
        public float DeltaDistance(float a, float b)
        {
            float d = b - a;
            if (!closed) return d;
            if (d > length * 0.5f) d -= length;
            if (d < -length * 0.5f) d += length;
            return d;
        }

        /// Nearest sample to a world position. Pass a hint (last known index) to search locally.
        public int NearestIndex(Vector3 world, int hint = -1, int window = 60)
        {
            int n = Count;
            if (n == 0) return 0;
            int best = 0;
            float bestD = float.MaxValue;
            if (hint >= 0)
            {
                for (int k = -window; k <= window; k++)
                {
                    int i = Wrap(hint + k);
                    float d = (positions[i] - world).sqrMagnitude;
                    if (d < bestD) { bestD = d; best = i; }
                }
                // fell outside the window (teleport / respawn): full search
                if (bestD < 900f) return best;
            }
            for (int i = 0; i < n; i++)
            {
                float d = (positions[i] - world).sqrMagnitude;
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        /// Signed lateral offset of a world point from the centreline (+ = right of travel).
        public float LateralOffset(Vector3 world, int index)
        {
            return Vector3.Dot(world - positions[index], rights[index]);
        }

        public Vector3 PointAt(int index, float lateral = 0f) => positions[index] + rights[index] * lateral;

        public Quaternion RotationAt(int index) => Quaternion.LookRotation(tangents[index], Vector3.Cross(tangents[index], rights[index]));

        void OnDrawGizmosSelected()
        {
            if (Count < 2) return;
            Gizmos.color = closed ? Color.yellow : Color.cyan;
            for (int i = 0; i < Count - 1; i += 4)
                Gizmos.DrawLine(positions[i], positions[Mathf.Min(i + 4, Count - 1)]);
        }
    }
}
