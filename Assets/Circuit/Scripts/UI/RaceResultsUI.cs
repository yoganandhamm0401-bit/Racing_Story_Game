using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace RacingStory.Circuit
{
    // End-of-race classification table. Appears when you finish (and stays live while the
    // others finish), or when the race ends. Buttons are wired by the scene's game flow:
    //   PLAY AGAIN -> onPlayAgain  (single player: restart; multiplayer: host restarts the room)
    //   BACK       -> onBack       (multiplayer: leave the room back to the lobby)
    public class RaceResultsUI : MonoBehaviour
    {
        public RaceManager race;
        public Action onPlayAgain;
        public Action onBack;
        public Func<bool> canPlayAgain = () => true;     // multiplayer: only the host
        public string playAgainBlockedText = "WAITING FOR HOST";

        GameObject root;
        Text title, subtitle, playAgainLabel;
        Text[,] cells;
        Image[] rowBg;
        Button playAgain, back;
        float nextRefresh;
        bool visible;

        static readonly string[] Headers = { "POS", "PLAYER", "TIME", "BEST LAP", "GAP" };
        static readonly float[] ColX = { -560f, -430f, 40f, 300f, 520f };
        static readonly float[] ColW = { 100f, 440f, 240f, 240f, 200f };

        void Start()
        {
            if (race == null) race = RaceManager.Instance;
            var canvas = RaceUIKit.Canvas(transform, "ResultsCanvas", 90);
            var full = RaceUIKit.Stretch(canvas.transform, "Results");
            var dim = full.gameObject.AddComponent<Image>();
            dim.color = new Color(0f, 0f, 0f, 0.7f);
            root = full.gameObject;

            var card = RaceUIKit.Rect(full, "Card", new Vector2(0.5f, 0.5f), new Vector2(0, 20), new Vector2(1320, 820));
            RaceUIKit.Panel(card, new Color(0.08f, 0.08f, 0.1f, 0.95f));
            var bar = RaceUIKit.Rect(card, "Accent", new Vector2(0.5f, 1), Vector2.zero, new Vector2(1320, 8));
            RaceUIKit.Panel(bar, new Color(1f, 0.78f, 0.25f));
            title = RaceUIKit.Label(card, "Title", "RACE RESULTS", new Vector2(0.5f, 1), new Vector2(0, -30), new Vector2(1200, 90), 70, TextAnchor.UpperCenter, new Color(1f, 0.8f, 0.3f));
            subtitle = RaceUIKit.Label(card, "Subtitle", "", new Vector2(0.5f, 1), new Vector2(0, -115), new Vector2(1200, 50), 32, TextAnchor.UpperCenter, new Color(1f, 1f, 1f, 0.7f));

            int rows = RaceManager.MaxPlayers;
            cells = new Text[rows + 1, Headers.Length];
            rowBg = new Image[rows];
            for (int c = 0; c < Headers.Length; c++)
                cells[0, c] = RaceUIKit.Label(card, "H" + c, Headers[c], new Vector2(0.5f, 1), new Vector2(ColX[c] + ColW[c] * 0.5f, -190), new Vector2(ColW[c], 50), 28,
                                              c == 1 ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter, new Color(1f, 1f, 1f, 0.55f), false);
            for (int r = 0; r < rows; r++)
            {
                float y = -250 - r * 72;
                var bg = RaceUIKit.Rect(card, "Row" + r, new Vector2(0.5f, 1), new Vector2(0, y), new Vector2(1240, 64));
                rowBg[r] = RaceUIKit.Panel(bg, new Color(1f, 1f, 1f, 0.05f));
                for (int c = 0; c < Headers.Length; c++)
                    cells[r + 1, c] = RaceUIKit.Label(card, $"C{r}_{c}", "", new Vector2(0.5f, 1), new Vector2(ColX[c] + ColW[c] * 0.5f, y), new Vector2(ColW[c], 64),
                                                      c == 1 ? 36 : 34, c == 1 ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter);
            }

            playAgain = RaceUIKit.Button(card, "PlayAgain", "PLAY AGAIN", new Vector2(0.5f, 0), new Vector2(230, 40), new Vector2(420, 110),
                                         new Color(0.95f, 0.62f, 0.1f, 0.95f), () => onPlayAgain?.Invoke(), 44);
            playAgainLabel = playAgain.GetComponentInChildren<Text>();
            back = RaceUIKit.Button(card, "Back", "BACK", new Vector2(0.5f, 0), new Vector2(-230, 40), new Vector2(420, 110),
                                    new Color(0.25f, 0.25f, 0.3f, 0.95f), () => onBack?.Invoke(), 44);
            root.SetActive(false);
        }

        public bool IsVisible => visible;
        public void Hide() { visible = false; if (root != null) root.SetActive(false); }

        void Update()
        {
            if (race == null || root == null) return;
            var me = race.LocalParticipant;
            bool show = race.State == RaceManager.RaceState.Finished ||
                        (race.State == RaceManager.RaceState.Racing && me != null && me.Finished);
            if (show != visible) { visible = show; root.SetActive(show); }
            if (!visible || Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + 0.25f;

            bool over = race.State == RaceManager.RaceState.Finished;
            var list = race.Participants.Where(p => p != null).ToList();
            var winner = list.FirstOrDefault(p => p.Finished);
            title.text = over ? "RACE RESULTS" : (me != null && me.FinishPosition > 0 ? $"YOU FINISHED P{me.FinishPosition}" : "FINISHED");
            subtitle.text = over ? $"{race.totalLaps} LAPS  ·  {list.Count} DRIVERS"
                                 : $"Waiting for other drivers...  race closes in {race.DnfRemaining:0}s";
            float bestLap = list.Where(p => p.BestLapTime > 0f).Select(p => p.BestLapTime).DefaultIfEmpty(0f).Min();

            for (int r = 0; r < RaceManager.MaxPlayers; r++)
            {
                bool has = r < list.Count;
                var p = has ? list[r] : null;
                rowBg[r].color = !has ? new Color(0, 0, 0, 0) : p.IsLocal ? new Color(1f, 0.75f, 0.2f, 0.25f) : new Color(1f, 1f, 1f, 0.05f);
                string pos = !has ? "" : p.Finished ? p.FinishPosition.ToString() : p.DidNotFinish ? "DNF" : "-";
                string colour = has ? ColorUtility.ToHtmlStringRGB(RaceUIKit.PlayerColor(p.teamIndex)) : "FFFFFF";
                cells[r + 1, 0].text = pos;
                cells[r + 1, 1].text = has ? $"<color=#{colour}>■</color>  {p.displayName}" : "";
                cells[r + 1, 2].text = !has ? "" : p.Finished ? RaceManager.FormatTime(p.TotalRaceTime) : p.DidNotFinish ? "DNF" : $"LAP {Mathf.Min(p.LapsCompleted + 1, race.totalLaps)}";
                bool fastest = has && p.BestLapTime > 0f && Mathf.Approximately(p.BestLapTime, bestLap);
                cells[r + 1, 3].text = !has ? "" : (fastest ? "<color=#C77DFF>" : "") + RaceManager.FormatTime(p.BestLapTime) + (fastest ? "</color>" : "");
                cells[r + 1, 4].text = !has || !p.Finished ? "" : p == winner ? "WINNER" : $"+{p.TotalRaceTime - winner.TotalRaceTime:0.000}";
            }

            bool can = canPlayAgain();
            playAgain.interactable = over && can;
            playAgainLabel.text = !over ? "RACE RUNNING" : can ? "PLAY AGAIN" : playAgainBlockedText;
            back.gameObject.SetActive(onBack != null);
        }
    }
}
