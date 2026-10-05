using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace RacingStory.Circuit
{
    // Live position tower (top-left): one row per player, sorted by race position.
    // Rows glide to their new place when positions change (overtakes move up / down smoothly).
    public class LeaderboardUI : MonoBehaviour
    {
        public RaceManager race;
        public float rowHeight = 58f;
        public float width = 430f;
        public float slideSpeed = 9f;

        class Row
        {
            public RectTransform rt;
            public Image bg;
            public Text pos, name, info;
            public float y;
        }

        RectTransform panel;
        readonly Dictionary<RaceParticipant, Row> rows = new Dictionary<RaceParticipant, Row>();
        float nextText;
        static readonly Color Bg = new Color(0f, 0f, 0f, 0.5f), BgMe = new Color(1f, 0.75f, 0.2f, 0.45f);

        void Start()
        {
            if (race == null) race = RaceManager.Instance;
            var canvas = RaceUIKit.Canvas(transform, "LeaderboardCanvas", 44);
            panel = RaceUIKit.Rect(canvas.transform, "Leaderboard", new Vector2(0, 1), new Vector2(20, -20), new Vector2(width, rowHeight * RaceManager.MaxPlayers));
        }

        Row MakeRow(RaceParticipant p)
        {
            var r = new Row();
            r.rt = RaceUIKit.Rect(panel, "Row_" + p.displayName, new Vector2(0, 1), Vector2.zero, new Vector2(width, rowHeight - 4f));
            r.bg = RaceUIKit.Panel(r.rt, Bg);
            var chip = RaceUIKit.Rect(r.rt, "Colour", new Vector2(0, 0.5f), new Vector2(0, 0), new Vector2(10f, rowHeight - 4f));
            RaceUIKit.Panel(chip, RaceUIKit.PlayerColor(p.teamIndex));
            r.pos = RaceUIKit.Label(r.rt, "Pos", "", new Vector2(0, 0.5f), new Vector2(22, 0), new Vector2(50, rowHeight), 34, TextAnchor.MiddleLeft);
            r.name = RaceUIKit.Label(r.rt, "Name", "", new Vector2(0, 0.5f), new Vector2(76, 0), new Vector2(220, rowHeight), 30, TextAnchor.MiddleLeft);
            r.info = RaceUIKit.Label(r.rt, "Info", "", new Vector2(1, 0.5f), new Vector2(-14, 0), new Vector2(140, rowHeight), 26, TextAnchor.MiddleRight);
            r.y = -(p.Position - 1) * rowHeight;
            r.rt.anchoredPosition = new Vector2(0, r.y);
            return r;
        }

        void Update()
        {
            if (race == null || panel == null) return;
            var list = race.Participants;
            bool refreshText = Time.unscaledTime >= nextText;
            if (refreshText) nextText = Time.unscaledTime + 0.15f;
            RaceParticipant leader = list.Count > 0 ? list[0] : null;

            for (int i = 0; i < list.Count; i++)
            {
                var p = list[i];
                if (p == null) continue;
                if (!rows.TryGetValue(p, out var r)) { r = MakeRow(p); rows[p] = r; }
                float target = -i * rowHeight;
                r.y = Mathf.Lerp(r.y, target, 1f - Mathf.Exp(-slideSpeed * Time.unscaledDeltaTime));
                r.rt.anchoredPosition = new Vector2(p.IsLocal ? 14f : 0f, r.y);
                if (!refreshText) continue;
                r.bg.color = p.IsLocal ? BgMe : Bg;
                r.pos.text = (i + 1).ToString();
                r.name.text = p.displayName;
                r.info.text = Info(p, leader);
            }

            // remove rows of players that left
            List<RaceParticipant> gone = null;
            foreach (var kv in rows) if (kv.Key == null) (gone ??= new List<RaceParticipant>()).Add(kv.Key);
            if (gone != null) foreach (var g in gone) { if (rows[g].rt != null) Destroy(rows[g].rt.gameObject); rows.Remove(g); }
        }

        string Info(RaceParticipant p, RaceParticipant leader)
        {
            if (p.Finished) return "<color=#7CFF7C>" + RaceManager.FormatTime(p.TotalRaceTime).Substring(1) + "</color>";
            if (p.DidNotFinish) return "<color=#FF7766>DNF</color>";
            if (race.State == RaceManager.RaceState.Waiting) return "";
            int lap = Mathf.Clamp(p.LapsCompleted + 1, 1, race.totalLaps);
            if (leader == null || leader == p || race.track == null) return $"L{lap}/{race.totalLaps}";
            float gap = (leader.Progress - p.Progress);
            if (gap > race.track.length) return $"+{Mathf.FloorToInt(gap / race.track.length)} LAP";
            return $"+{gap:0}m";
        }
    }
}
