using UnityEngine;

namespace RacingStory.Circuit
{
    // Marks the finish. It is the same physical line as StartFinish, whose RaceGate does the
    // detection; this object exists so the finish gantry / podium art can attach to it later.
    public class FinishMarker : MonoBehaviour
    {
        public RaceGate startFinish;
    }
}
