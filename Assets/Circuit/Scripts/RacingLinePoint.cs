using UnityEngine;

namespace RacingStory.Circuit
{
    // One racing-line point. Transform = position on the road, facing the travel direction.
    public class RacingLinePoint : MonoBehaviour
    {
        public enum Phase { Straight, Braking, TurnIn, Apex, Exit, Acceleration }

        public Phase phase = Phase.Straight;
        [Tooltip("Speed a quick driver carries here (km/h), from the line's curvature and braking/acceleration limits.")]
        public float targetSpeedKmh = 200f;
        [Tooltip("Offset from the track centreline (m, + = right).")]
        public float lateralOffset;
        [Tooltip("Distance along the track spline from Node_00 (m).")]
        public float trackDistance;
        public float curvature;
    }
}
