using System.Collections.Generic;
using UnityEngine;

public enum GamePhase { Welcome, Menu, Countdown, Playing, Finished }

/// <summary>
/// Runs the Highway Overtake mission: countdown, timer, objectives,
/// win/lose, and reports every gameplay event to the TelemetryLogger.
///
/// ADAPTIVE DIFFICULTY HOOK (for later, EEG work):
///     GameManager.Instance.ApplyDifficulty(newSettings, "eeg_high_load");
/// Traffic density/speed change for upcoming cars, and the time limit updates live.
/// </summary>
public class GameManager : MonoBehaviour
{
    public static GameManager Instance { get; private set; }

    [Header("Session")]
    public string participantId = "P01";
    public DifficultyLevel selectedLevel = DifficultyLevel.Medium;
    /// <summary>Which mission is highlighted in the level select menu: 0 = Level 1 Highway, 1 = Level 2 Parcel, 2 = Level 3 Traffic Lights.</summary>
    public int selectedMission = 0;
    /// <summary>When true, the menu shows the difficulty detail for the selected level instead of the level list.</summary>
    public bool showLevelDetail = false;
    [Tooltip("0 = different traffic every attempt. Any other number = the same traffic pattern every attempt (useful for experiments).")]
    public int trafficSeed = 0;
    public float countdownSeconds = 3f;
    [Tooltip("F1/F2/F3 switch difficulty to Easy/Medium/Hard live during a mission, to test the adaptive hook.")]
    public bool debugHotkeys = false;
    [Tooltip("How far (m) past a lane boundary the car must go before it counts as a lane change")]
    public float laneChangeHysteresis = 0.4f;

    public DifficultySettings Settings { get; private set; }
    public GamePhase Phase { get; private set; } = GamePhase.Welcome;
    public int Attempt { get; private set; }
    public float CountdownLeft { get; private set; }
    public float MissionTime { get; private set; }
    public int Overtakes { get; private set; }
    /// <summary>Overtakes made below the minimum overtake speed (they don't count toward the goal).</summary>
    public int OvertakesTooSlow { get; private set; }
    /// <summary>Short message shown on screen after each overtake.</summary>
    public string LastOvertakeMessage { get; private set; } = "";
    public bool LastOvertakeCounted { get; private set; }
    public float LastOvertakeTime { get; private set; } = -100f;
    public int Collisions { get; private set; }
    public int LaneChanges { get; private set; }
    /// <summary>How many times traffic cars changed lane during this mission.</summary>
    public int TrafficLaneChanges { get; private set; }
    public int BarrierContacts { get; private set; }
    public int DifficultyChanges { get; private set; }
    public int CurrentLane { get; private set; }
    public bool InTargetRange { get; private set; }
    public float TimeInTargetRange { get; private set; }
    public bool ReachedCheckpoint { get; private set; }
    public bool Success { get; private set; }
    public string OutcomeCode { get; private set; } = "";
    public List<string> OutcomeMessages { get; } = new List<string>();
    public float MissionCheckpointZ { get; private set; }
    public int ActiveSeed { get; private set; }
    public long MissionStartUnixMs { get; private set; }

    public PlayerCarController Player => player;
    public TelemetryLogger Telemetry => telemetry;
    public HighwayLevelBuilder Level => level;
    public int TrafficCount => spawner != null ? spawner.Count : 0;

    public float TimeRemaining => Mathf.Max(0f, Settings.timeLimit - MissionTime);
    public float SpeedCompliance => MissionTime > 0.01f ? TimeInTargetRange / MissionTime : 0f;
    public float DistanceTravelled => player != null ? player.RoadS - startPos.z : 0f;
    public float DistanceToCheckpoint => player != null ? Mathf.Max(0f, MissionCheckpointZ - player.RoadS) : 0f;
    public float Progress01 => Mathf.Clamp01(DistanceTravelled / Mathf.Max(1f, MissionCheckpointZ - startPos.z));
    public float AverageSpeedKmh => MissionTime > 0.01f ? DistanceTravelled / MissionTime * 3.6f : 0f;

    HighwayLevelBuilder level;
    PlayerCarController player;
    TrafficSpawner spawner;
    TelemetryLogger telemetry;
    Transform checkpoint;
    CameraFollow cameraFollow;
    Vector3 startPos;

    void Awake()
    {
        Instance = this;
        Settings = DifficultySettings.Preset(selectedLevel);
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    public void Initialize(HighwayLevelBuilder lvl, PlayerCarController p, TrafficSpawner s,
                           TelemetryLogger t, Transform cp, CameraFollow cam, Vector3 start)
    {
        level = lvl; player = p; spawner = s; telemetry = t; checkpoint = cp; cameraFollow = cam; startPos = start;
        Settings = PreviewSettings();
        MissionCheckpointZ = startPos.z + Settings.checkpointDistance;
    }

    /// <summary>The settings that START would use with the current menu selection.</summary>
    public DifficultySettings PreviewSettings()
    {
        return DifficultySettings.Preset(selectedLevel);
    }

    void Update()
    {
        if (player == null) return;
        switch (Phase)
        {
            case GamePhase.Welcome:
                if (WelcomeScreen.OpenLevelOnLoad) { WelcomeScreen.OpenLevelOnLoad = false; BackToLevel(); break; }
                if (InputHelper.Pressed(GameKey.Enter)) GoToMenu();
                break;

            case GamePhase.Menu:
                if (InputHelper.Pressed(GameKey.Enter) && showLevelDetail && selectedMission == 0) StartMission();
                else if (InputHelper.Pressed(GameKey.Escape)) showLevelDetail = false;
                break;

            case GamePhase.Countdown:
                if (InputHelper.Pressed(GameKey.Escape)) { AbortToMenu(); break; }
                CountdownLeft -= Time.deltaTime;
                if (CountdownLeft <= 0f) BeginPlaying();
                break;

            case GamePhase.Playing:
                if (InputHelper.Pressed(GameKey.Escape)) { AbortToMenu(); break; }
                if (debugHotkeys) HandleDebugHotkeys();
                UpdatePlaying(Time.deltaTime);
                break;

            case GamePhase.Finished:
                if (WelcomeScreen.TlxOpen) break; // keys belong to the NASA-TLX form
                if (InputHelper.Pressed(GameKey.R)) StartMission();
                else if (InputHelper.Pressed(GameKey.M) || InputHelper.Pressed(GameKey.Escape)) BackToLevel();
                else if (InputHelper.Pressed(GameKey.O)) OpenDataFolder();
                break;
        }
    }

    // ---------------------------------------------------------------- flow

    public void StartMission()
    {
        if (!string.IsNullOrEmpty(Participant.Id)) participantId = Participant.Id; // typed in another level's menu
        Settings = PreviewSettings();
        float maxDist = level.RoadEndZ - startPos.z - 350f;
        if (Settings.checkpointDistance > maxDist) Settings.checkpointDistance = maxDist;

        if (telemetry.EnsureSession(participantId)) Attempt = 0;
        Attempt++;

        Overtakes = Collisions = LaneChanges = BarrierContacts = DifficultyChanges = 0;
        OvertakesTooSlow = 0; TrafficLaneChanges = 0;
        LastOvertakeMessage = ""; LastOvertakeTime = -100f;
        MissionTime = 0f; TimeInTargetRange = 0f; InTargetRange = false;
        ReachedCheckpoint = false; Success = false; OutcomeCode = ""; OutcomeMessages.Clear();
        MissionStartUnixMs = 0;

        player.ResetCar(startPos);
        player.ControlsEnabled = false;
        player.AutoBrake = false;
        CurrentLane = level.LaneAtX(startPos.x);
        if (cameraFollow != null) cameraFollow.Snap();

        MissionCheckpointZ = startPos.z + Settings.checkpointDistance;
        level.PlaceOnRoad(checkpoint, MissionCheckpointZ);

        ActiveSeed = trafficSeed != 0 ? trafficSeed : (System.Environment.TickCount & 0x7fffffff);
        spawner.Spawning = false;
        spawner.Clear();
        spawner.SetSeed(ActiveSeed);
        spawner.Prepopulate(startPos.z + 45f, startPos.z + 300f);

        CountdownLeft = countdownSeconds;
        Phase = GamePhase.Countdown;

        Log("mission_ready", Settings.label, "seed=" + ActiveSeed);
        Log("difficulty_set", Settings.label, Settings.ToKeyValue());
    }

    void BeginPlaying()
    {
        Phase = GamePhase.Playing;
        player.ControlsEnabled = true;
        spawner.Spawning = true;
        MissionStartUnixMs = telemetry.NowUnixMs;
        Log("mission_start", Settings.label, "");
    }

    void UpdatePlaying(float dt)
    {
        MissionTime += dt;

        float kmh = player.SpeedKmh;
        bool inRange = kmh >= Settings.minOvertakeSpeed;
        if (inRange) TimeInTargetRange += dt;
        if (inRange != InTargetRange)
        {
            InTargetRange = inRange;
            Log(inRange ? "above_min_speed" : "below_min_speed", TelemetryLogger.Fmt(kmh, 1), "");
        }

        UpdateLane();

        if (player.RoadS >= MissionCheckpointZ)
            FinishAtCheckpoint();
        else if (MissionTime >= Settings.timeLimit)
        {
            MissionTime = Settings.timeLimit;
            EndMission(false, "time_up", new List<string> { "Time ran out before reaching the checkpoint." });
        }
    }

    void UpdateLane()
    {
        float x = player.RoadD;
        float center = level.LaneCenterX(CurrentLane);
        if (Mathf.Abs(x - center) > level.laneWidth * 0.5f + laneChangeHysteresis)
        {
            int newLane = level.LaneAtX(x);
            if (newLane != CurrentLane)
            {
                LaneChanges++;
                Log("lane_change", newLane.ToString(), "from=" + CurrentLane + ";to=" + newLane);
                CurrentLane = newLane;
            }
        }
    }

    void FinishAtCheckpoint()
    {
        ReachedCheckpoint = true;
        Log("checkpoint_reached", TelemetryLogger.Fmt(MissionTime, 3), "");

        var codes = new List<string>();
        var msgs = new List<string>();
        if (Overtakes < Settings.requiredOvertakes)
        {
            codes.Add("not_enough_overtakes");
            msgs.Add($"Not enough counted overtakes: {Overtakes} / {Settings.requiredOvertakes}.");
            if (OvertakesTooSlow > 0)
                msgs.Add($"{OvertakesTooSlow} overtakes didn't count because you were below {Settings.minOvertakeSpeed:0} km/h.");
        }

        if (codes.Count == 0)
            EndMission(true, "success", new List<string> { "Checkpoint reached with all objectives met!" });
        else
            EndMission(false, string.Join("+", codes), msgs);
    }

    void EndMission(bool success, string code, List<string> messages)
    {
        if (Phase != GamePhase.Playing && Phase != GamePhase.Countdown) return;
        Phase = GamePhase.Finished;
        Success = success;
        OutcomeCode = code;
        OutcomeMessages.Clear();
        OutcomeMessages.AddRange(messages);

        player.ControlsEnabled = false;
        player.AutoBrake = true;
        spawner.Spawning = false;

        Log("mission_end", success ? "success" : (code == "aborted" ? "aborted" : "fail"), "outcome=" + code);
        telemetry.WriteSummary(this);
    }

    public void AbortToMenu()
    {
        EndMission(false, "aborted", new List<string> { "Mission aborted." });
        GoToMenu();
    }

    // Back to this level's difficulty screen (used after a run ends).
    public void BackToLevel()
    {
        GoToMenu();
        showLevelDetail = true;
    }

    public void GoToMenu()
    {
        Phase = GamePhase.Menu;
        showLevelDetail = false;
        selectedMission = 0;
        spawner.Spawning = false;
        spawner.Clear();
        player.ControlsEnabled = false;
        player.AutoBrake = false;
        player.ResetCar(startPos);
        if (cameraFollow != null) cameraFollow.Snap();
    }

    public void OpenDataFolder()
    {
        if (telemetry != null && telemetry.HasSession)
            Application.OpenURL("file:///" + telemetry.SessionFolder.Replace('\\', '/'));
    }

    // ------------------------------------------------- events from the world

    public void ReportOvertake(TrafficCar car)
    {
        if (Phase != GamePhase.Playing || car == null) return;
        string details = CarDetails(car);
        if (car.HitByPlayer)
        {
            Log("pass_after_collision", "", details); // ramming through a car doesn't count
            return;
        }
        float kmh = player.SpeedKmh;
        LastOvertakeTime = Time.time;
        if (kmh < Settings.minOvertakeSpeed)
        {
            OvertakesTooSlow++;
            LastOvertakeCounted = false;
            LastOvertakeMessage = $"TOO SLOW - need {Settings.minOvertakeSpeed:0}+ km/h";
            Log("overtake_too_slow", OvertakesTooSlow.ToString(), details);
            return;
        }
        Overtakes++;
        LastOvertakeCounted = true;
        LastOvertakeMessage = "+1 OVERTAKE";
        Log("overtake", Overtakes.ToString(), details);
        if (Overtakes == Settings.requiredOvertakes) Log("overtake_target_met", Overtakes.ToString(), "");
    }

    public void ReportCollision(TrafficCar car)
    {
        if (Phase != GamePhase.Playing || car == null || player.IsRecovering) return;
        car.HitByPlayer = true;
        Collisions++;
        Log("collision", Collisions.ToString(), CarDetails(car));
        player.ApplyCollisionPenalty(car.SpeedMs);

        if (Collisions > Settings.maxCollisions)
            EndMission(false, "too_many_collisions",
                new List<string> { $"Too many collisions ({Collisions}, max allowed {Settings.maxCollisions})." });
    }

    public void ReportTrafficLaneChange(TrafficCar car, int fromLane, int toLane)
    {
        if (Phase != GamePhase.Playing || car == null) return;
        TrafficLaneChanges++;
        float gap = car.Z - player.RoadS;
        Log("traffic_lane_change", car.Id.ToString(),
            "from=" + fromLane + ";to=" + toLane + ";player_lane=" + CurrentLane +
            ";gap_to_player_m=" + TelemetryLogger.Fmt(gap, 1) +
            ";into_player_lane=" + (toLane == CurrentLane ? 1 : 0));
    }

    public void ReportBarrierContact()
    {
        if (Phase != GamePhase.Playing) return;
        BarrierContacts++;
        Log("barrier_contact", BarrierContacts.ToString(), "");
    }

    // ------------------------------------------------ adaptive difficulty hook

    /// <summary>
    /// Change difficulty at any time (call this from your future EEG / adaptive system).
    /// The checkpoint position is kept fixed during a running mission.
    /// </summary>
    public void ApplyDifficulty(DifficultySettings newSettings, string reason = "external")
    {
        if (newSettings == null) return;
        var s = newSettings.Clone();
        bool running = Phase == GamePhase.Playing || Phase == GamePhase.Countdown;
        if (running) s.checkpointDistance = Settings.checkpointDistance;
        Settings = s;
        DifficultyChanges++;
        Log("difficulty_changed", s.label, "reason=" + reason + ";" + s.ToKeyValue());

        if (Phase == GamePhase.Playing && Collisions > Settings.maxCollisions)
            EndMission(false, "too_many_collisions",
                new List<string> { $"Too many collisions ({Collisions}, max allowed {Settings.maxCollisions})." });
    }

    void HandleDebugHotkeys()
    {
        if (InputHelper.Pressed(GameKey.F1)) ApplyDifficulty(DifficultySettings.Preset(DifficultyLevel.Easy), "debug_hotkey");
        if (InputHelper.Pressed(GameKey.F2)) ApplyDifficulty(DifficultySettings.Preset(DifficultyLevel.Medium), "debug_hotkey");
        if (InputHelper.Pressed(GameKey.F3)) ApplyDifficulty(DifficultySettings.Preset(DifficultyLevel.Hard), "debug_hotkey");
    }

    // ---------------------------------------------------------------- helpers

    string CarDetails(TrafficCar car)
    {
        float rel = player.SpeedKmh - car.SpeedMs * 3.6f;
        return "car_id=" + car.Id + ";car_lane=" + car.Lane + ";player_lane=" + CurrentLane +
               ";car_type=" + (car.IsTruck ? "truck" : "car") +
               ";car_kmh=" + TelemetryLogger.Fmt(car.SpeedMs * 3.6f, 1) +
               ";rel_speed_kmh=" + TelemetryLogger.Fmt(rel, 1);
    }

    void Log(string evt, string value, string details)
    {
        if (telemetry != null) telemetry.LogEvent(evt, value, details);
    }
}
