using UnityEngine;

namespace RacingStory.Circuit
{
    // One editable control point of the circuit (or pit-lane) spline.
    // Move it in the Scene view (position = centre of the road, Y = elevation), adjust the
    // width / runoff / gravel options, then run  Racing Story > Circuit > Rebuild Track.
    public class TrackControlPoint : MonoBehaviour
    {
        [Tooltip("Road width at this point (metres). Interpolated between points.")]
        public float width = 14f;
        [Tooltip("Grass runoff width on each side (metres).")]
        public float runoff = 10f;
        [Tooltip("Gravel trap on the outside of the corner around this point (heavy braking zones).")]
        public bool gravelOutside;
        [Tooltip("Extra banking in degrees (+ lowers the right edge). Automatic banking is added from curvature.")]
        public float extraBank;

        void OnDrawGizmos()
        {
            Gizmos.color = gravelOutside ? new Color(0.9f, 0.75f, 0.4f) : new Color(1f, 0.5f, 0f);
            Gizmos.DrawSphere(transform.position, 2.5f);
        }
    }
}
