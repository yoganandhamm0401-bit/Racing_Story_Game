using UnityEngine;

namespace RacingStory.Circuit
{
    // A timing gate across the full track width (road + runoff), detected with a trigger box.
    //  StartFinish : lap start / lap complete / finish (also spans the pit lane)
    //  Checkpoint  : ordered gate (index 0..n-1); all must be passed in order for a valid lap
    //  Sector      : sector split (Sector_02, Sector_03); Sector_01 starts at the start/finish line
    // The gate's forward (+Z) is the racing direction; crossing backwards is ignored.
    [RequireComponent(typeof(BoxCollider))]
    public class RaceGate : MonoBehaviour
    {
        public enum GateType { StartFinish, Checkpoint, Sector }

        public GateType type = GateType.Checkpoint;
        [Tooltip("Checkpoint order (0-based) or sector number (2 or 3).")]
        public int index;
        [Tooltip("Sector gates: how many checkpoints must already be passed this lap.")]
        public int requiredCheckpoints;
        [Tooltip("Distance of the gate along the track spline from Node_00 (m).")]
        public float trackDistance;

        void Reset()
        {
            GetComponent<BoxCollider>().isTrigger = true;
        }

        void OnTriggerEnter(Collider other)
        {
            var rb = other.attachedRigidbody;
            if (rb == null) return;
            if (rb.TryGetComponent<RaceParticipant>(out var p)) p.OnGate(this);
        }

        void OnDrawGizmos()
        {
            var box = GetComponent<BoxCollider>();
            if (box == null) return;
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = type == GateType.StartFinish ? new Color(1f, 1f, 1f, 0.35f)
                         : type == GateType.Sector ? new Color(0.7f, 0.3f, 1f, 0.3f)
                         : new Color(0.2f, 0.9f, 0.3f, 0.25f);
            Gizmos.DrawCube(box.center, box.size);
            Gizmos.DrawLine(box.center, box.center + Vector3.forward * 6f);
        }
    }
}
