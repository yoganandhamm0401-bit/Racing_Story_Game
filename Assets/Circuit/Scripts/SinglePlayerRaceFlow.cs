using UnityEngine;

namespace RacingStory.Circuit
{
    // Single-player game flow: the race starts automatically (RaceManager.autoStart) and the
    // results screen's PLAY AGAIN puts the car back on the grid for a new countdown.
    public class SinglePlayerRaceFlow : MonoBehaviour
    {
        public RaceManager race;
        public RaceResultsUI results;

        void Start()
        {
            if (race == null) race = RaceManager.Instance;
            if (results == null) results = FindObjectOfType<RaceResultsUI>();
            if (results != null)
            {
                results.onPlayAgain = PlayAgain;
                results.onBack = null;                 // no lobby in single player
            }
        }

        public void PlayAgain()
        {
            if (race == null) return;
            results?.Hide();
            race.BeginRaceAt(Time.timeAsDouble + race.countdownSeconds);
        }
    }
}
