using UnityEngine;

namespace RacingStory.Circuit
{
    // Safe place to put a car back on track: on the road, facing the racing direction,
    // after a corner, with clear road ahead. Position = car root (ground level).
    public class RespawnPoint : MonoBehaviour
    {
        [Tooltip("Distance along the track spline from Node_00 (m).")]
        public float trackDistance;

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.2f, 0.8f, 1f, 0.8f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(new Vector3(0, 0.7f, 0), new Vector3(2f, 1.4f, 4.5f));
            Gizmos.DrawLine(Vector3.up * 0.7f, new Vector3(0, 0.7f, 4f));
        }
    }
}
