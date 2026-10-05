using UnityEngine;

namespace RacingStory.Circuit.EditorTools
{
    // Starting layout of the esports circuit (~5.7 km, clockwise-ish flow). Only used to create
    // the Node_xx control points the first time; after that the scene's control points are the
    // source of truth (move them and rebuild).
    //
    //  N0..N3    main straight (1.2 km incl. N41-N42), start/finish at x = -250
    //  N4..N5    T1  heavy braking, right            (gravel outside)
    //  N6..N7    T2  fast left
    //  N8..N12   T3-T5 technical sequence
    //  N13..N16  T6-T7 high-speed sweepers (crest at 12 m)
    //  N16..N18  back straight (600 m, downhill)
    //  N19..N22  T8  hairpin, overtaking zone        (gravel outside)
    //  N23..N24  acceleration
    //  N25..N28  T9-T10 chicane / S                  (gravel outside)
    //  N29..N31  T11 fast section
    //  N32..N36  T12-T14 technical sector            (gravel outside)
    //  N37..N42  T15-T16 final corner onto the main straight (gravel outside)
    public static class CircuitLayoutPreset
    {
        // x, z, elevation y, width, runoff, gravelOutside
        public static readonly (float x, float z, float y, float w, float r, bool g)[] Main =
        {
            (-650, 0, 2f, 16, 12, false),      // N0  main straight
            (-300, 0, 2f, 16, 12, false),      // N1  start / finish
            (100, 0, 2f, 16, 12, false),       // N2
            (450, 0, 2f, 16, 12, false),       // N3  braking zone
            (560, -40, 2.5f, 15, 14, true),    // N4  T1
            (600, -140, 3.5f, 14, 12, true),   // N5
            (600, -260, 5f, 14, 10, false),    // N6
            (660, -360, 6.5f, 14, 12, false),  // N7  T2 fast
            (760, -400, 7.5f, 13, 10, false),  // N8
            (820, -470, 8.5f, 13, 10, false),  // N9  T3
            (780, -540, 9f, 13, 10, false),    // N10 T4
            (850, -600, 9.5f, 13, 10, false),  // N11
            (950, -610, 10f, 13, 12, false),   // N12 T5
            (1100, -560, 11f, 14, 12, false),  // N13
            (1220, -460, 12f, 14, 14, false),  // N14 T6 sweeper
            (1280, -320, 12f, 14, 14, false),  // N15 T7 sweeper
            (1250, -160, 11f, 14, 12, false),  // N16
            (1200, 100, 8f, 14, 10, false),    // N17 back straight
            (1150, 450, 4f, 15, 12, false),    // N18 braking for the hairpin
            (1120, 540, 3f, 15, 16, true),     // N19 T8 hairpin
            (1060, 560, 3f, 15, 16, true),     // N20
            (1010, 520, 3f, 15, 16, true),     // N21
            (1000, 440, 3.5f, 14, 12, false),  // N22
            (920, 360, 4.5f, 14, 10, false),   // N23 acceleration
            (750, 330, 6f, 14, 10, false),     // N24
            (620, 330, 6.5f, 13, 14, true),    // N25 T9 chicane in
            (560, 370, 6.5f, 13, 12, false),   // N26
            (500, 330, 6.5f, 13, 12, false),   // N27 T10 chicane out
            (440, 300, 7f, 13, 10, false),     // N28
            (300, 320, 8f, 14, 12, false),     // N29
            (150, 380, 9f, 14, 12, false),     // N30 T11 fast
            (0, 400, 9f, 14, 10, false),       // N31
            (-150, 380, 8f, 13, 10, false),    // N32
            (-230, 300, 7f, 13, 12, true),     // N33 T12
            (-200, 220, 6f, 13, 10, false),    // N34 T13
            (-300, 160, 5f, 13, 10, false),    // N35
            (-450, 200, 4f, 13, 12, false),    // N36 T14
            (-600, 260, 3.5f, 14, 10, false),  // N37
            (-760, 240, 3f, 14, 12, false),    // N38 T15
            (-880, 160, 2.5f, 14, 14, false),  // N39
            (-920, 60, 2f, 15, 14, true),      // N40 T16 final corner
            (-860, 5, 2f, 16, 12, false),      // N41
            (-760, 0, 2f, 16, 12, false),      // N42 onto the main straight
        };

        public const float StartFinishX = -250f;
    }
}
