using UnityEngine;

namespace RacingStory.Circuit
{
    // Marks a surface collider (runoff grass, gravel trap...). Cars whose wheels touch it get
    // extra rolling drag from RaceParticipant, so leaving the road costs time.
    // Collider / GameObject names containing "Grass" or "Gravel" also make CarEffects throw dust.
    public class TrackSurface : MonoBehaviour
    {
        public enum SurfaceType { Asphalt, Grass, Gravel, Kerb, PitLane }

        public SurfaceType type = SurfaceType.Grass;
        [Tooltip("Fraction of speed removed per second per wheel on this surface (4 wheels = x4).")]
        public float dragPerWheel = 0.05f;
    }
}
