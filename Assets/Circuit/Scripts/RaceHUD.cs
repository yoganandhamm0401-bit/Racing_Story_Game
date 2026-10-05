using UnityEngine;
using UnityEngine.UI;

namespace RacingStory.Circuit
{
    // Top-centre race bar for the local player: lap, race/lap time, position, sector splits,
    // countdown, messages, WRONG WAY, and a RESPAWN button under the minimap.
    // Text refreshes 10x per second (no per-frame string building).
    public class RaceHUD : MonoBehaviour
    {
        public RaceManager race;
        public bool showRespawnButton = true;

        Text lapText, posText, timeText, sectorText, centreText, messageText;
        GameObject bar;
        float nextRefresh;
        static readonly Color Purple = new Color(0.75f, 0.45f, 1f);

        void Start()
        {
            if (race == null) race = RaceManager.Instance;
            var canvas = RaceUIKit.Canvas(transform, "RaceHUDCanvas", 40);
            var panel = RaceUIKit.Rect(canvas.transform, "TopBar", new Vector2(0.5f, 1f), new Vector2(0, -12), new Vector2(900, 140));
            RaceUIKit.Panel(panel, new Color(0f, 0f, 0f, 0.45f));
            bar = panel.gameObject;
            lapText = RaceUIKit.Label(panel, "Lap", "", new Vector2(0, 1), new Vector2(24, -12), new Vector2(260, 70), 48, TextAnchor.UpperLeft);
            posText = RaceUIKit.Label(panel, "Pos", "", new Vector2(1, 1), new Vector2(-24, -12), new Vector2(260, 70), 48, TextAnchor.UpperRight);
            timeText = RaceUIKit.Label(panel, "Time", "", new Vector2(0.5f, 1), new Vector2(0, -8), new Vector2(420, 76), 54, TextAnchor.UpperCenter);
            sectorText = RaceUIKit.Label(panel, "Sectors", "", new Vector2(0.5f, 0), new Vector2(0, 10), new Vector2(860, 50), 30, TextAnchor.LowerCenter);

            centreText = RaceUIKit.Label(canvas.transform, "Centre", "", new Vector2(0.5f, 0.5f), new Vector2(0, 120), new Vector2(1200, 220), 150, TextAnchor.MiddleCenter);
            messageText = RaceUIKit.Label(canvas.transform, "Message", "", new Vector2(0.5f, 1f), new Vector2(0, -170), new Vector2(1400, 70), 44, TextAnchor.MiddleCenter);

            if (showRespawnButton)
                RaceUIKit.Button(canvas.transform, "Respawn", "RESPAWN", new Vector2(1, 1), new Vector2(-40, -600), new Vector2(200, 90),
                                 new Color(0f, 0f, 0f, 0.35f), () => { var p = race != null ? race.LocalParticipant : null; if (p != null) p.Respawn(); }, 30);
        }

        void Update()
        {
            if (race == null || Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + 0.1f;
            var p = race.LocalParticipant;
            var state = race.State;

            bar.SetActive(p != null && state != RaceManager.RaceState.Waiting);
            if (state == RaceManager.RaceState.Countdown)
                centreText.text = race.CountdownRemaining > 0.05f ? Mathf.CeilToInt(race.CountdownRemaining).ToString() : "GO!";
            else if (state == RaceManager.RaceState.Racing && race.Clock - race.RaceStartClock < 1.2f)
                centreText.text = "<color=#7CFF7C>GO!</color>";
            else
                centreText.text = p != null && p.WrongWay && state == RaceManager.RaceState.Racing ? "<color=#FF5544>WRONG WAY</color>" : "";
            if (p == null) return;

            int lap = Mathf.Clamp(p.LapsCompleted + 1, 1, race.totalLaps);
            lapText.text = $"LAP {lap}/{race.totalLaps}";
            posText.text = $"P{p.Position}/{race.Participants.Count}";
            timeText.text = RaceManager.FormatTime(p.Finished ? p.TotalRaceTime : p.RaceTime);
            timeText.color = p.LapValid ? Color.white : new Color(1f, 0.4f, 0.35f);
            sectorText.text = $"{Sector(p, 0)}   {Sector(p, 1)}   {Sector(p, 2)}      LAP {RaceManager.FormatTime(p.CurrentLapTime)}   BEST {RaceManager.FormatTime(p.BestLapTime)}" +
                              (p.LapValid ? "" : "   <color=#ff6655>INVALID</color>");
            messageText.text = Time.time - p.LastMessageTime < 3f ? p.LastMessage : "";
        }

        static string Sector(RaceParticipant p, int i)
        {
            float t = i < p.CurrentSector ? p.SectorTimes[i] : 0f;
            if (t <= 0f) return $"S{i + 1} --.---";
            bool best = Mathf.Approximately(t, p.BestSectorTimes[i]);
            return $"<color=#{(best ? ColorUtility.ToHtmlStringRGB(Purple) : "FFFFFF")}>S{i + 1} {t:0.000}</color>";
        }
    }
}
