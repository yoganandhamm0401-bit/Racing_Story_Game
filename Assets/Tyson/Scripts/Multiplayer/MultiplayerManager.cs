#if PHOTON_UNITY_NETWORKING
using System.Collections.Generic;
using System.Linq;
using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;
using RacingStory.Cars;
using RacingStory.Circuit;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RacingStory.Multiplayer
{
    // Photon PUN 2 match flow for up to 6 players:
    //   1. LOBBY        type your name, CREATE ROOM (host, 5-letter code) or enter a code + JOIN
    //   2. WAITING ROOM everyone spawns on their grid slot and can warm up; the host presses START RACE
    //   3. RACE         synchronized countdown (room property "rs" = start time on PhotonNetwork.Time,
    //                   "rid" = race number), 3 laps; the room is closed to new joiners meanwhile
    //   4. RESULTS      classification table; host: PLAY AGAIN (new race, same room),
    //                   everyone: BACK (leave to the lobby, create / join another match)
    // The UI is built in code (uGUI): the scene only needs this component, the grid, camera rig,
    // mobile controls and the circuit's RaceManager / RaceResultsUI.
    public class MultiplayerManager : MonoBehaviourPunCallbacks
    {
        public const string SlotKey = "slot";
        const string RaceStartKey = "rs", RaceIdKey = "rid";
        public static MultiplayerManager Instance { get; private set; }
        public static bool ShowOwnNameTag = false;

        [Header("Setup")]
        public string carPrefabName = "Tyson_WO03_Net";     // must live in a Resources folder
        public Transform[] spawnPoints = new Transform[6];
        public CarCameraRig cameraRig;
        public CarMobileControls mobileControls;
        [Range(2, 6)] public byte maxPlayers = 6;
        public string gameVersion = "tyson-1";
        [Tooltip("Photon region every player uses, so room codes always match (in = India, asia, eu, us, ...). Empty = best ping (players may end up in different regions).")]
        public string fixedRegion = "in";

        const string NameKey = "tyson_player_name";
        const string CodeChars = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

        readonly List<CarNetworkSync> cars = new List<CarNetworkSync>();
        CarPhysicsController localCar;
        int localSlot;
        Transform localSpawn;
        string pendingCode;
        int createAttempts;

        RaceManager race;
        RaceResultsUI results;

        // UI
        GameObject lobbyPanel, roomPanel, raceChip;
        Button startButton;
        Text startHint, chipText;
        InputField nameField, codeField;
        Button createButton, joinButton;
        Text statusText, roomCodeText, playersText;
        Font font;

        void Awake()
        {
            Instance = this;
            PhotonNetwork.AutomaticallySyncScene = false;
            PhotonNetwork.SendRate = 30;
            PhotonNetwork.SerializationRate = 20;
        }

        void Start()
        {
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            EnsureEventSystem();
            BuildUI();
            ShowLobby();
            ReadTestArgs();
            HookRace();
            Connect();
        }

        void HookRace()
        {
            race = RaceManager.Instance != null ? RaceManager.Instance : FindObjectOfType<RaceManager>();
            if (race != null)
            {
                race.autoStart = false;
                race.networkClock = () => PhotonNetwork.Time;            // same clock for every player
                if (testLaps > 0) race.totalLaps = testLaps;
                race.RaceFinished += () =>
                {
                    if (PhotonNetwork.IsMasterClient && PhotonNetwork.InRoom) PhotonNetwork.CurrentRoom.IsOpen = true;
                    if (testMode != null) LogResults();
                };
                race.RaceStarted += () => { if (testMode != null) StartTestDriver(); };
            }
            results = FindObjectOfType<RaceResultsUI>();
            if (results != null)
            {
                results.onPlayAgain = StartRace;
                results.onBack = LeaveRoom;
                results.canPlayAgain = () => PhotonNetwork.IsMasterClient;
            }
        }

        // ------------------------------------------------------------------ race control
        /// Host: start a new race for everyone in the room (5 s countdown on the shared clock).
        public void StartRace()
        {
            if (!PhotonNetwork.IsMasterClient || !PhotonNetwork.InRoom || race == null) return;
            var room = PhotonNetwork.CurrentRoom;
            int rid = room.CustomProperties.TryGetValue(RaceIdKey, out var r) ? (int)r + 1 : 1;
            room.IsOpen = false;                                           // no joining mid-race
            room.SetCustomProperties(new Hashtable { { RaceStartKey, PhotonNetwork.Time + 5.0 }, { RaceIdKey, rid } });
        }

        public override void OnRoomPropertiesUpdate(Hashtable changed) => ApplyRaceProperties(changed);

        void ApplyRaceProperties(Hashtable props)
        {
            if (race == null || props == null || !props.ContainsKey(RaceIdKey) || !props.ContainsKey(RaceStartKey)) return;
            int rid = (int)props[RaceIdKey];
            double start = (double)props[RaceStartKey];
            if (rid == race.RaceId) return;
            if (start + race.totalLaps * 600.0 < PhotonNetwork.Time) return;   // an old race (long over)
            race.BeginRaceAt(start, rid);
            if (results != null) results.Hide();
            TestLog($"race {rid} starts in {start - PhotonNetwork.Time:0.0}s");
        }

        // ------------------------------------------------------------------ self-test mode
        // Command line only (never active in normal play):
        //   -tysonHost [-tysonCodeFile path]   create a room, write its code to the file
        //   -tysonJoin CODE                    join that room
        //   -tysonLog path                     log players / car positions every second
        string testMode, testJoinCode, testCodeFile, testLog;
        float testNextLog, testJoinedAt;
        int testExpect = 2, testLaps;
        bool testStarted;

        void ReadTestArgs()
        {
            var a = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length; i++)
            {
                string next = i + 1 < a.Length ? a[i + 1] : null;
                switch (a[i])
                {
                    case "-tysonHost": testMode = "host"; break;
                    case "-tysonJoin": testMode = "join"; testJoinCode = next; break;
                    case "-tysonCodeFile": testCodeFile = next; break;
                    case "-tysonLog": testLog = next; break;
                    case "-tysonExpect": int.TryParse(next, out testExpect); break;
                    case "-raceLaps": int.TryParse(next, out testLaps); break;
                }
            }
            if (testMode != null) TestLog("test mode " + testMode + " " + testJoinCode);
        }

        void TestLog(string line)
        {
            if (string.IsNullOrEmpty(testLog)) return;
            System.IO.File.AppendAllText(testLog, System.DateTime.Now.ToString("HH:mm:ss.f ") + line + System.Environment.NewLine);
        }

        void Update()
        {
            UpdateRoomUI();
            if (testMode == null || !PhotonNetwork.InRoom || race == null) return;
            // host starts the race once everyone expected has joined (or after 40 s)
            bool everyone = cars.Count(c => c != null) >= testExpect && Time.time - testJoinedAt > 3f;
            if (testMode == "host" && !testStarted && (everyone || Time.time - testJoinedAt > 40f))
            {
                testStarted = true;
                TestLog($"host starting race with {PhotonNetwork.CurrentRoom.PlayerCount} players");
                StartRace();
            }
            if (Time.time < testNextLog) return;
            testNextLog = Time.time + 5f;
            var order = race.Participants.Where(p => p != null).Select(p => $"P{p.Position} {p.displayName} L{p.LapsCompleted}{(p.Finished ? " FIN " + RaceManager.FormatTime(p.TotalRaceTime) : "")}");
            TestLog($"state={race.State} players={PhotonNetwork.CurrentRoom.PlayerCount} | {string.Join(" | ", order)} || me slot {localSlot} {(localCar != null ? localCar.SpeedKmh.ToString("0") + " km/h at " + localCar.transform.position.ToString("F0") : "-")}");
        }

        void StartTestDriver()
        {
            var line = FindObjectOfType<RacingLine>();
            if (localCar == null || line == null) return;
            RacingLineAutopilot.FromRacingLine(localCar, line, testMode == "host" ? 0.86f : 0.8f);
            TestLog("autopilot driving");
        }

        void LogResults()
        {
            TestLog("RESULTS " + string.Join(" | ", race.Participants.Where(p => p != null).Select(p =>
                $"{(p.Finished ? "P" + p.FinishPosition : "DNF")} {p.displayName} {RaceManager.FormatTime(p.TotalRaceTime)} best {RaceManager.FormatTime(p.BestLapTime)}")));
            if (!Application.isEditor) Invoke(nameof(QuitTest), 4f);
        }

        void QuitTest() => Application.Quit();

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        // ------------------------------------------------------------------ connection
        void Connect()
        {
            if (string.IsNullOrEmpty(PhotonNetwork.PhotonServerSettings.AppSettings.AppIdRealtime))
            {
                SetStatus("Photon App ID missing.\nWindow > Photon Unity Networking > Highlight Server Settings, paste your App ID.", true);
                return;
            }
            if (PhotonNetwork.IsConnected) { OnConnectedToMaster(); return; }
            if (!string.IsNullOrEmpty(fixedRegion))
                PhotonNetwork.PhotonServerSettings.AppSettings.FixedRegion = fixedRegion;
            PhotonNetwork.GameVersion = gameVersion;
            SetStatus("Connecting to Photon...", false);
            SetButtons(false);
            PhotonNetwork.ConnectUsingSettings();
        }

        public override void OnConnectedToMaster()
        {
            SetStatus($"Connected ({PhotonNetwork.CloudRegion}). Create a room or join with a code.", false);
            SetButtons(true);
            if (testMode != null)
            {
                TestLog("connected region=" + PhotonNetwork.CloudRegion);
                nameField.text = testMode == "host" ? "HostTyson" : "Guest" + Random.Range(10, 99);
                if (testMode == "host") CreateRoom();
                else { codeField.text = testJoinCode; JoinRoom(); }
            }
        }

        public override void OnDisconnected(DisconnectCause cause)
        {
            ClearLocalCar();
            ShowLobby();
            SetStatus($"Disconnected: {cause}. Reconnecting...", true);
            SetButtons(false);
            if (cause != DisconnectCause.ApplicationQuit)
                Invoke(nameof(Connect), 2f);
        }

        // ------------------------------------------------------------------ rooms
        void ApplyName()
        {
            string n = nameField.text.Trim();
            if (string.IsNullOrEmpty(n)) n = "Player" + Random.Range(100, 999);
            if (n.Length > 16) n = n.Substring(0, 16);
            nameField.text = n;
            PhotonNetwork.NickName = n;
            PlayerPrefs.SetString(NameKey, n);
        }

        void CreateRoom()
        {
            ApplyName();
            createAttempts = 0;
            TryCreate();
        }

        void TryCreate()
        {
            pendingCode = NewCode();
            var options = new RoomOptions { MaxPlayers = maxPlayers, IsVisible = false, IsOpen = true, CleanupCacheOnLeave = true };
            SetStatus($"Creating room {pendingCode}...", false);
            SetButtons(false);
            PhotonNetwork.CreateRoom(pendingCode, options);
        }

        void JoinRoom()
        {
            ApplyName();
            string code = codeField.text.Trim().ToUpperInvariant();
            if (code.Length < 4) { SetStatus("Enter the room code from the host.", true); return; }
            SetStatus($"Joining {code}...", false);
            SetButtons(false);
            PhotonNetwork.JoinRoom(code);
        }

        public override void OnCreateRoomFailed(short returnCode, string message)
        {
            // code already taken: just roll a new one
            if (returnCode == ErrorCode.GameIdAlreadyExists && ++createAttempts < 5) { TryCreate(); return; }
            SetStatus("Could not create room: " + message, true);
            SetButtons(true);
        }

        public override void OnJoinRoomFailed(short returnCode, string message)
        {
            TestLog("join failed " + returnCode + " " + message);
            string why = returnCode == ErrorCode.GameFull ? "Room is full (6 players)."
                       : returnCode == ErrorCode.GameDoesNotExist ? "No room with that code. Check the code and region."
                       : returnCode == ErrorCode.GameClosed ? "Room is closed."
                       : message;
            SetStatus(why, true);
            SetButtons(true);
        }

        public override void OnJoinedRoom()
        {
            int slot = localSlot = PickFreeSlot();
            PhotonNetwork.LocalPlayer.SetCustomProperties(new Hashtable { { SlotKey, slot } });
            localSpawn = spawnPoints.Length > 0 && spawnPoints[slot % spawnPoints.Length] != null
                ? spawnPoints[slot % spawnPoints.Length] : transform;
            PhotonNetwork.Instantiate(carPrefabName, localSpawn.position, localSpawn.rotation);
            if (testMode != null)
            {
                TestLog($"joined room {PhotonNetwork.CurrentRoom.Name} slot={slot}");
                if (testMode == "host" && !string.IsNullOrEmpty(testCodeFile))
                    System.IO.File.WriteAllText(testCodeFile, PhotonNetwork.CurrentRoom.Name);
            }
            testJoinedAt = Time.time;
            if (race != null && race.State != RaceManager.RaceState.Waiting) race.ResetToWaiting();
            ShowRoom();
            RefreshPlayers();
        }

        int PickFreeSlot()
        {
            var used = new HashSet<int>();
            foreach (var p in PhotonNetwork.PlayerListOthers)
                if (p.CustomProperties.TryGetValue(SlotKey, out var s)) used.Add((int)s);
            for (int i = 0; i < maxPlayers; i++)
                if (!used.Contains(i)) return i;
            return (PhotonNetwork.LocalPlayer.ActorNumber - 1) % maxPlayers;
        }

        public override void OnPlayerEnteredRoom(Player p) => RefreshPlayers();
        public override void OnPlayerLeftRoom(Player p) => RefreshPlayers();
        public override void OnMasterClientSwitched(Player p) => RefreshPlayers();
        public override void OnPlayerPropertiesUpdate(Player p, Hashtable changed)
        {
            // two players who join at the same moment can pick the same free grid slot:
            // the one who joined later moves to another slot
            if (changed.TryGetValue(SlotKey, out var s) && !p.IsLocal && (int)s == localSlot &&
                p.ActorNumber < PhotonNetwork.LocalPlayer.ActorNumber)
                ReassignSlot();
            foreach (var c in cars) if (c != null && c.photonView.Owner == p) c.ApplySlot();
            RefreshPlayers();
        }

        void ReassignSlot()
        {
            localSlot = PickFreeSlot();
            PhotonNetwork.LocalPlayer.SetCustomProperties(new Hashtable { { SlotKey, localSlot } });
            if (spawnPoints.Length > 0 && spawnPoints[localSlot % spawnPoints.Length] != null)
                localSpawn = spawnPoints[localSlot % spawnPoints.Length];
            if (localCar != null && (race == null || race.State == RaceManager.RaceState.Waiting || race.State == RaceManager.RaceState.Finished))
                localCar.ResetMotion(localSpawn.position, localSpawn.eulerAngles.y);
            TestLog($"slot taken, moved to slot={localSlot}");
        }

        void LeaveRoom()
        {
            if (PhotonNetwork.InRoom) PhotonNetwork.LeaveRoom();
        }

        public override void OnLeftRoom()
        {
            if (race != null) race.ResetToWaiting();
            if (results != null) results.Hide();
            ClearLocalCar();
            ShowLobby();
            SetStatus("Left the room.", false);
        }

        // ------------------------------------------------------------------ cars
        public void OnCarSpawned(CarNetworkSync sync)
        {
            if (!cars.Contains(sync)) cars.Add(sync);
            if (!sync.photonView.IsMine) return;
            localCar = sync.Car;
            var fpp = FindDeep(sync.transform, "FPP_Camera_Point");
            if (cameraRig != null) cameraRig.SetTarget(localCar, fpp);
            if (mobileControls != null)
            {
                mobileControls.car = localCar;
                mobileControls.lights = sync.GetComponent<CarLights>();
            }
        }

        public void OnCarRemoved(CarNetworkSync sync) => cars.Remove(sync);

        void ClearLocalCar()
        {
            localCar = null;
            if (mobileControls != null) { mobileControls.car = null; mobileControls.lights = null; }
            if (cameraRig != null) cameraRig.SetTarget(null, null);
        }


        // ------------------------------------------------------------------ UI
        void ShowLobby()
        {
            if (lobbyPanel != null) lobbyPanel.SetActive(true);
            if (roomPanel != null) roomPanel.SetActive(false);
            if (raceChip != null) raceChip.SetActive(false);
        }

        void ShowRoom()
        {
            lobbyPanel.SetActive(false);
        }

        void RefreshPlayers()
        {
            if (!PhotonNetwork.InRoom || playersText == null) return;
            var room = PhotonNetwork.CurrentRoom;
            roomCodeText.text = $"ROOM  {room.Name}   {room.PlayerCount}/{room.MaxPlayers}";
            var lines = PhotonNetwork.PlayerList.OrderBy(p => p.ActorNumber).Select(p =>
            {
                int slot = p.CustomProperties.TryGetValue(SlotKey, out var s) ? (int)s : 0;
                string hex = ColorUtility.ToHtmlStringRGB(PlayerNameTag.ColorFor(slot));
                string host = p.IsMasterClient ? "  ★ host" : "";
                string me = p.IsLocal ? "  (you)" : "";
                return $"<color=#{hex}>▼</color> {p.NickName}{host}{me}";
            });
            playersText.text = string.Join("\n", lines);
        }

        void SetStatus(string msg, bool error)
        {
            if (statusText == null) return;
            statusText.text = msg;
            statusText.color = error ? new Color(1f, 0.55f, 0.5f) : Color.white;
        }

        void SetButtons(bool on)
        {
            if (createButton != null) createButton.interactable = on;
            if (joinButton != null) joinButton.interactable = on;
        }

        static string NewCode()
        {
            var c = new char[5];
            for (int i = 0; i < c.Length; i++) c[i] = CodeChars[Random.Range(0, CodeChars.Length)];
            return new string(c);
        }

        static void EnsureEventSystem()
        {
            if (FindObjectOfType<EventSystem>() != null) return;
            var es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
            es.AddComponent<StandaloneInputModule>();
        }

        void BuildUI()
        {
            var canvasGo = new GameObject("MultiplayerCanvas");
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f;
            canvasGo.AddComponent<GraphicRaycaster>();
            var root = (RectTransform)canvasGo.transform;

            // ---- lobby (full screen)
            lobbyPanel = Panel(root, "Lobby", Vector2.zero, Vector2.one, new Color(0.03f, 0.03f, 0.05f, 0.88f)).gameObject;
            var lp = (RectTransform)lobbyPanel.transform;
            Label(lp, "Title", "TYSON  WO-03   MULTIPLAYER", new Vector2(0.5f, 1f), new Vector2(0, -90), new Vector2(1600, 120), 78, new Color(1f, 0.8f, 0.3f));
            Label(lp, "NameLbl", "YOUR NAME", new Vector2(0.5f, 0.5f), new Vector2(0, 250), new Vector2(900, 60), 40, Color.white);
            nameField = Field(lp, "Name", "Enter your name", new Vector2(0.5f, 0.5f), new Vector2(0, 170), new Vector2(900, 110));
            nameField.characterLimit = 16;
            nameField.text = PlayerPrefs.GetString(NameKey, "");
            createButton = Btn(lp, "Create", "CREATE ROOM  (host)", new Vector2(0.5f, 0.5f), new Vector2(0, 30), new Vector2(900, 120), new Color(0.95f, 0.65f, 0.1f, 0.95f), CreateRoom);
            Label(lp, "Or", "— or join a friend —", new Vector2(0.5f, 0.5f), new Vector2(0, -80), new Vector2(900, 60), 36, new Color(1, 1, 1, 0.7f));
            codeField = Field(lp, "Code", "ROOM CODE", new Vector2(0.5f, 0.5f), new Vector2(-150, -180), new Vector2(600, 110));
            codeField.characterLimit = 6;
            codeField.characterValidation = InputField.CharacterValidation.Alphanumeric;
            joinButton = Btn(lp, "Join", "JOIN", new Vector2(0.5f, 0.5f), new Vector2(330, -180), new Vector2(280, 110), new Color(0.2f, 0.6f, 1f, 0.95f), JoinRoom);
            statusText = Label(lp, "Status", "", new Vector2(0.5f, 0f), new Vector2(0, 120), new Vector2(1700, 160), 38, Color.white);
            Label(lp, "Hint", "Max 6 players · share the code with friends · all players use the same region", new Vector2(0.5f, 0f), new Vector2(0, 40), new Vector2(1700, 60), 28, new Color(1, 1, 1, 0.5f));

            // ---- waiting room (centre card): code, players, START RACE (host)
            roomPanel = Panel(root, "WaitingRoom", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Color(0.05f, 0.05f, 0.08f, 0.9f)).gameObject;
            var rp = (RectTransform)roomPanel.transform;
            rp.pivot = new Vector2(0.5f, 0.5f);
            rp.anchoredPosition = new Vector2(0, 40);
            rp.sizeDelta = new Vector2(980, 700);
            Label(rp, "Title", "WAITING ROOM", new Vector2(0.5f, 1), new Vector2(0, -20), new Vector2(900, 70), 52, new Color(1f, 0.8f, 0.3f));
            roomCodeText = Label(rp, "Code", "", new Vector2(0.5f, 1), new Vector2(0, -95), new Vector2(900, 70), 46, Color.white);
            playersText = Label(rp, "Players", "", new Vector2(0.5f, 1), new Vector2(0, -175), new Vector2(760, 330), 36, Color.white, TextAnchor.UpperLeft);
            playersText.supportRichText = true;
            startButton = Btn(rp, "Start", "START RACE  (3 LAPS)", new Vector2(0.5f, 0), new Vector2(0, 150), new Vector2(760, 120), new Color(0.2f, 0.75f, 0.3f, 0.95f), StartRace);
            startHint = Label(rp, "StartHint", "", new Vector2(0.5f, 0), new Vector2(0, 150), new Vector2(900, 120), 40, new Color(1, 1, 1, 0.75f));
            Btn(rp, "Copy", "COPY CODE", new Vector2(0.5f, 0), new Vector2(-200, 30), new Vector2(340, 90), new Color(1, 1, 1, 0.2f),
                () => { if (PhotonNetwork.InRoom) GUIUtility.systemCopyBuffer = PhotonNetwork.CurrentRoom.Name; });
            Btn(rp, "Leave", "LEAVE", new Vector2(0.5f, 0), new Vector2(200, 30), new Vector2(340, 90), new Color(0.9f, 0.25f, 0.2f, 0.85f), LeaveRoom);

            // ---- during the race: small room chip under the leaderboard
            raceChip = Panel(root, "RaceChip", new Vector2(0, 1), new Vector2(0, 1), new Color(0f, 0f, 0f, 0.45f)).gameObject;
            var cp = (RectTransform)raceChip.transform;
            cp.pivot = new Vector2(0, 1);
            cp.anchoredPosition = new Vector2(20, -380);
            cp.sizeDelta = new Vector2(430, 70);
            chipText = Label(cp, "Code", "", new Vector2(0, 0.5f), new Vector2(16, 0), new Vector2(260, 60), 28, new Color(1f, 0.8f, 0.3f), TextAnchor.MiddleLeft);
            Btn(cp, "Leave", "LEAVE", new Vector2(1, 0.5f), new Vector2(-8, 0), new Vector2(130, 56), new Color(0.9f, 0.25f, 0.2f, 0.8f), LeaveRoom);
            raceChip.SetActive(false);
        }

        void UpdateRoomUI()
        {
            if (roomPanel == null) return;
            bool inRoom = PhotonNetwork.InRoom;
            var state = race != null ? race.State : RaceManager.RaceState.Waiting;
            roomPanel.SetActive(inRoom && state == RaceManager.RaceState.Waiting);
            raceChip.SetActive(inRoom && (state == RaceManager.RaceState.Countdown || state == RaceManager.RaceState.Racing));
            if (!inRoom) return;
            bool host = PhotonNetwork.IsMasterClient;
            startButton.gameObject.SetActive(host);
            startHint.gameObject.SetActive(!host);
            startHint.text = "Waiting for the host to start the race...";
            chipText.text = $"ROOM {PhotonNetwork.CurrentRoom.Name}  {PhotonNetwork.CurrentRoom.PlayerCount}/{PhotonNetwork.CurrentRoom.MaxPlayers}";
        }

        // ---- tiny uGUI helpers
        RectTransform Rect(RectTransform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = anchor;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        RectTransform Panel(RectTransform parent, string name, Vector2 min, Vector2 max, Color c)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = min; rt.anchorMax = max;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            go.AddComponent<Image>().color = c;
            return rt;
        }

        Text Label(RectTransform parent, string name, string text, Vector2 anchor, Vector2 pos, Vector2 size, int fontSize, Color color,
                   TextAnchor align = TextAnchor.MiddleCenter)
        {
            var rt = Rect(parent, name, anchor, pos, size);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = font; t.fontSize = fontSize; t.color = color; t.alignment = align; t.text = text;
            t.fontStyle = FontStyle.Bold;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        Button Btn(RectTransform parent, string name, string text, Vector2 anchor, Vector2 pos, Vector2 size, Color color, System.Action onClick)
        {
            var rt = Rect(parent, name, anchor, pos, size);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            var b = rt.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            b.onClick.AddListener(() => onClick());
            var t = Label(rt, "Text", text, new Vector2(0.5f, 0.5f), Vector2.zero, size, size.y > 100 ? 46 : 30, Color.white);
            t.alignment = TextAnchor.MiddleCenter;
            return b;
        }

        InputField Field(RectTransform parent, string name, string placeholder, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var rt = Rect(parent, name, anchor, pos, size);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = new Color(1f, 1f, 1f, 0.12f);
            var f = rt.gameObject.AddComponent<InputField>();
            var textRt = Rect(rt, "Text", new Vector2(0.5f, 0.5f), Vector2.zero, size - new Vector2(40, 10));
            var text = textRt.gameObject.AddComponent<Text>();
            text.font = font; text.fontSize = 52; text.color = Color.white; text.alignment = TextAnchor.MiddleCenter;
            text.supportRichText = false;
            var phRt = Rect(rt, "Placeholder", new Vector2(0.5f, 0.5f), Vector2.zero, size - new Vector2(40, 10));
            var ph = phRt.gameObject.AddComponent<Text>();
            ph.font = font; ph.fontSize = 44; ph.color = new Color(1, 1, 1, 0.35f); ph.alignment = TextAnchor.MiddleCenter;
            ph.fontStyle = FontStyle.Italic; ph.text = placeholder;
            f.textComponent = text;
            f.placeholder = ph;
            f.targetGraphic = img;
            return f;
        }

        static Transform FindDeep(Transform p, string n)
        {
            if (p.name == n) return p;
            foreach (Transform c in p) { var r = FindDeep(c, n); if (r != null) return r; }
            return null;
        }
    }
}
#endif
