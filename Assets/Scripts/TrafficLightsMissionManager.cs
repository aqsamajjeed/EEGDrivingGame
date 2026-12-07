using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

// Level 3 rules: follow the route through N signalised intersections before time runs out.
// Red = time penalty (too many = fail), crash after running a red = fail, hitting a pedestrian = fail,
// not giving way to pedestrians / ambulances = time penalty, collisions = time penalty (too many = fail).
public class TrafficLightsMissionManager : MonoBehaviour
{
    public enum Phase { Welcome, Menu, Countdown, Playing, Finished }

    public static TrafficLightsMissionManager Instance { get; private set; }
    public static readonly string[] DifficultyNames = { "Easy", "Medium", "Hard", "Custom" };

    [Header("Session")]
    public string participantId = "P01";
    [Tooltip("0 Easy, 1 Medium, 2 Hard, 3 Custom")]
    public int difficultyIndex = 1;
    public SignalDifficultySettings customSettings = SignalDifficultySettings.Preset(3);
    /// <summary>Which mission is highlighted in the level select menu: 0 = Level 1 Highway, 1 = Level 2 Parcel, 2 = Level 3 Traffic Lights.</summary>
    public int selectedMission = 0;
    /// <summary>When true, the menu shows the difficulty detail for the selected level instead of the level list.</summary>
    public bool showLevelDetail = false;
    [Tooltip("0 = new random route each attempt; any other number = the same route (and hazard rolls) every attempt")]
    public int routeSeed = 0;

    public SignalDifficultySettings Settings { get; private set; } = SignalDifficultySettings.Preset(1);
    public string DifficultyLabel => Settings != null ? Settings.label : "";

    // ---------------------------------------------------------------- state shown on the HUD
    public Phase CurrentPhase { get; private set; } = Phase.Welcome;
    public float MissionTime { get; private set; }
    public float CountdownLeft { get; private set; }
    public int IntersectionsCrossed { get; private set; }
    public int RedViolations { get; private set; }
    public int AmberRuns { get; private set; }
    public int AmberStops { get; private set; }
    public int Collisions { get; private set; }
    public int NearMisses { get; private set; }
    public int PedYields { get; private set; }
    public int PedFailures { get; private set; }
    public int EvYields { get; private set; }
    public int EvFailures { get; private set; }
    public int WrongTurns { get; private set; }
    public int StopsAtRed { get; private set; }
    public int AmberTriggers { get; private set; }
    public float TimePenalty { get; private set; }
    public bool Success { get; private set; }
    public string OutcomeCode { get; private set; } = "";
    public List<string> OutcomeMessages { get; } = new List<string>();
    public float TimeLeft => Mathf.Max(0f, Settings.TimeLimit - MissionTime - TimePenalty);

    public TownCarController Player { get; private set; }
    public SignalCityGrid Grid { get; private set; }
    public TrafficLightManager Lights { get; private set; }
    public SignalTrafficSystem Traffic { get; private set; }
    public SignalTelemetryLogger Telemetry { get; private set; }

    // current approach = the stop line ahead of the player on the road they are driving
    public bool HasApproach { get; private set; }
    public Vector2Int ApproachNode { get; private set; }
    public int ApproachDir { get; private set; }
    public float DistToStopLine { get; private set; }
    public TrafficLight ApproachLight { get; private set; }

    // route: route[0] = start node (behind the player), route[1..] = intersections to cross, last = exit node
    readonly List<Vector2Int> route = new List<Vector2Int>();
    int targetIdx;
    public IList<Vector2Int> Route => route;
    public int TargetIndex => targetIdx;
    public bool HasTarget => route.Count > 1 && targetIdx >= 1 && targetIdx < route.Count - 1;
    public Vector2Int TargetNode => route[targetIdx];
    public int TargetApproachDir => HasTarget ? SignalCityGrid.DirFromStep(route[targetIdx] - route[targetIdx - 1]) : -1;
    public int TargetExitDir => HasTarget ? SignalCityGrid.DirFromStep(route[targetIdx + 1] - route[targetIdx]) : -1;
    public string NextTurn => HasTarget ? SignalCityGrid.TurnName(TargetApproachDir, TargetExitDir) : "";
    public float DistToTarget => HasTarget && Player != null ? SignalPhysics.FlatDistance(Player.transform.position, Grid.NodePos(TargetNode)) : 0f;

    // messages for the HUD
    public string FlashText { get; private set; } = "";
    public Color FlashColor { get; private set; } = Color.white;
    public float FlashUntil { get; private set; }
    public bool EmergencyWarning { get; private set; }
    public bool PedestrianWarning { get; private set; }

    static readonly Vector2 PlayerHalf = new Vector2(0.85f, 1.8f);
    static readonly Vector2 CarHalf = new Vector2(0.9f, 2.2f);
    static readonly Vector2 EvHalf = new Vector2(1.0f, 2.7f);

    CameraFollow cam;
    Transform guideArrow, finishGate;
    System.Random routeRng, hazardRng;
    int attempt, pedCounter, evCounter;
    Vector3 prevPos;
    float sampleTimer, lastRecover = -10f;
    Vector2Int lastRedNode = new Vector2Int(-99, -99);
    float lastRedTime = -100f;

    bool inBox;
    Vector2Int boxNode;
    int boxEntryDir;
    TrafficLightState boxEntryState;

    class Visit
    {
        public Vector2Int node; public int dir;
        public bool triggerRolled, runnerRolled;
        public float amberOnset = -1f, amberDist, amberSpeed;
        public bool amberBrakeLogged, amberDecisionLogged;
        public bool stopped; public float stopStart;
        public float greenOnset = -1f; public bool greenReactionLogged;
    }
    Visit visit;

    readonly Dictionary<int, bool> pedPlan = new Dictionary<int, bool>();
    readonly HashSet<int> pedSpawned = new HashSet<int>();
    readonly List<Pedestrian> peds = new List<Pedestrian>();
    readonly Dictionary<int, bool> evPlan = new Dictionary<int, bool>();
    readonly HashSet<int> evSpawned = new HashSet<int>();
    readonly List<EmergencyVehicle> evs = new List<EmergencyVehicle>();
    readonly List<float> amberRTs = new List<float>();
    readonly List<float> greenRTs = new List<float>();

    static readonly CultureInfo C = CultureInfo.InvariantCulture;

    void Awake()
    {
        Instance = this;
        System.Threading.Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
    }

    void OnDestroy()
    {
        if (Lights != null) Lights.OnLightChanged -= HandleLightChanged;
        if (Traffic != null) Traffic.OnCarRunsRed -= HandleCarRunsRed;
        if (Instance == this) Instance = null;
    }

    public void Initialize(TownCarController player, SignalCityGrid grid, TrafficLightManager lights,
                           SignalTrafficSystem traffic, SignalTelemetryLogger telemetry, CameraFollow follow,
                           Transform guide, Transform gate, int startDifficulty)
    {
        Player = player; Grid = grid; Lights = lights; Traffic = traffic; Telemetry = telemetry;
        cam = follow; guideArrow = guide; finishGate = gate;
        if (Lights != null) Lights.OnLightChanged += HandleLightChanged;
        if (Traffic != null) Traffic.OnCarRunsRed += HandleCarRunsRed;
        if (Telemetry != null) Telemetry.Configure(SamplesHeader, SummaryHeader);
        SelectDifficulty(startDifficulty);
    }

    // ------------------------------------------------------------------ difficulty

    public void SelectDifficulty(int index)
    {
        difficultyIndex = Mathf.Clamp(index, 0, 3);
        var s = difficultyIndex == 3 ? customSettings.Clone() : SignalDifficultySettings.Preset(difficultyIndex);
        if (difficultyIndex == 3) s.label = "Custom";
        Settings = s;
        ApplyRuntimeSettings();
    }

    // Hook for the adaptive (EEG) system. Applies immediately, also mid-mission. The number of
    // intersections only changes at the next attempt.
    public void ApplyDifficulty(SignalDifficultySettings s, string reason)
    {
        if (s == null) return;
        var old = Settings;
        Settings = s.Clone();
        if (CurrentPhase == Phase.Playing || CurrentPhase == Phase.Countdown)
            Settings.intersections = old.intersections;
        ApplyRuntimeSettings();
        Log("difficulty_changed", Settings.label, "reason=" + reason + ";from=" + old.label + ";amber=" + F(Settings.amberDuration, 2));
    }

    void ApplyRuntimeSettings()
    {
        var s = Settings;
        if (Lights != null) Lights.SetDurations(s.greenDuration, s.amberDuration, s.allRedDuration);
        if (Traffic != null) Traffic.Configure(s.trafficCars, s.trafficSpeedKmh, s.sideTrafficAggression);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogStartDistance = s.lightVisibilityDistance * 0.35f;
        RenderSettings.fogEndDistance = s.lightVisibilityDistance * 1.3f;
    }

    // ------------------------------------------------------------------ mission flow

    public void StartMission()
    {
        if (Player == null) return;
        attempt++;
        if (routeSeed != 0)
        {
            routeRng = new System.Random(routeSeed);
            hazardRng = new System.Random(routeSeed * 31 + 7);
        }
        else
        {
            routeRng = new System.Random();
            hazardRng = new System.Random();
        }

        ClearHazards();
        IntersectionsCrossed = RedViolations = AmberRuns = AmberStops = Collisions = NearMisses = 0;
        PedYields = PedFailures = EvYields = EvFailures = WrongTurns = StopsAtRed = AmberTriggers = 0;
        TimePenalty = 0f; MissionTime = 0f; CountdownLeft = 3f;
        Success = false; OutcomeCode = ""; OutcomeMessages.Clear();
        lastRedTime = -100f; lastRedNode = new Vector2Int(-99, -99);
        amberRTs.Clear(); greenRTs.Clear();
        inBox = false; visit = null; FlashUntil = 0f;

        GenerateRoute();
        int d0 = SignalCityGrid.DirFromStep(route[1] - route[0]);
        Vector3 start = Grid.NodePos(route[0]) + SignalCityGrid.DirVec(d0) * (Grid.HalfRoad + 6f) + Grid.LaneOffsetVec(d0);
        start.y = 0.5f;
        if (Traffic != null) Traffic.ClearAround(start, 30f);
        Player.ResetCar(start, SignalCityGrid.YawOf(d0));
        Player.ControlsEnabled = false;
        if (cam != null) cam.Snap();
        prevPos = Player.transform.position;

        if (Telemetry != null) Telemetry.EnsureSession(participantId);
        CurrentPhase = Phase.Countdown;
        Log("mission_ready", "", "route=" + RouteString() + ";intersections=" + Settings.intersections +
            ";time_limit=" + F(Settings.TimeLimit, 1) + ";route_seed=" + routeSeed);
    }

    // Back to this level's difficulty screen (used after a run ends).
    public void BackToLevel()
    {
        GoToMenu();
        showLevelDetail = true;
    }

    public void GoToMenu()
    {
        CurrentPhase = Phase.Menu;
        showLevelDetail = false;
        selectedMission = 2;
        ClearHazards();
        route.Clear();
        if (Player != null && Grid != null)
        {
            var n = new Vector2Int(0, Grid.count / 2);
            Vector3 p = Grid.NodePos(n) + SignalCityGrid.DirVec(0) * (Grid.HalfRoad + 6f) + Grid.LaneOffsetVec(0);
            p.y = 0.5f;
            Player.ResetCar(p, SignalCityGrid.YawOf(0));
            Player.ControlsEnabled = false;
            if (cam != null) cam.Snap();
        }
        if (guideArrow != null) guideArrow.gameObject.SetActive(false);
        if (finishGate != null) finishGate.gameObject.SetActive(false);
    }

    public void AbortToMenu()
    {
        EndMission(false, "aborted", "Mission aborted.");
        GoToMenu();
    }

    void Update()
    {
        if (Player == null) return;
        switch (CurrentPhase)
        {
            case Phase.Welcome:
                if (WelcomeScreen.OpenLevelOnLoad) { WelcomeScreen.OpenLevelOnLoad = false; BackToLevel(); break; }
                if (InputHelper.Pressed(GameKey.Enter)) GoToMenu();
                break;
            case Phase.Menu:
                if (InputHelper.Pressed(GameKey.Enter) && showLevelDetail && selectedMission == 2) StartMission();
                break;
            case Phase.Countdown:
                CountdownLeft -= Mathf.Min(Time.deltaTime, 0.1f);
                if (InputHelper.Pressed(GameKey.Escape)) { AbortToMenu(); break; }
                if (CountdownLeft <= 0f)
                {
                    CurrentPhase = Phase.Playing;
                    Player.ControlsEnabled = true;
                    prevPos = Player.transform.position;
                    Log("mission_start", "", "intersections=" + Settings.intersections + ";" + "amber=" + F(Settings.amberDuration, 2));
                }
                break;
            case Phase.Playing:
                if (InputHelper.Pressed(GameKey.Escape)) { AbortToMenu(); break; }
                UpdatePlaying(Mathf.Min(Time.deltaTime, 0.1f));
                break;
            case Phase.Finished:
                if (InputHelper.Pressed(GameKey.R)) StartMission();
                else if (InputHelper.Pressed(GameKey.M) || InputHelper.Pressed(GameKey.Escape)) BackToLevel();
                else if (InputHelper.Pressed(GameKey.O) && Telemetry != null) Telemetry.OpenDataFolder();
                break;
        }
        UpdateGuides();
    }

    void UpdatePlaying(float dt)
    {
        MissionTime += dt;
        Vector3 p = Player.transform.position;
        Vector3 fwd = FlatForward();
        float speed = Player.SpeedKmh;
        float sp = Mathf.Abs(speed);
        float throttle = InputHelper.Throttle();

        // keep the car on the roads (buildings / outside the city)
        if (!Grid.OnRoad(p, 0.3f))
        {
            if (MissionTime - lastRecover > 0.25f)
            {
                lastRecover = MissionTime;
                Vector3 np; float yaw;
                Grid.NearestRoadPose(p, fwd, out np, out yaw);
                Impact("kerb");
                Player.ResetCar(np, yaw);
                Log("building_contact", "", "speed=" + F(sp, 1));
                Flash("Stay on the road", new Color(1f, 0.7f, 0.3f));
                prevPos = Player.transform.position;
            }
            return;
        }

        CheckStopLines(prevPos, p);
        if (CurrentPhase != Phase.Playing) return;
        UpdateBox(p, fwd);
        if (CurrentPhase != Phase.Playing) return;
        UpdateApproach(p, fwd);
        UpdateVisit(sp, throttle);
        UpdatePedestrians(p, fwd, sp);
        if (CurrentPhase != Phase.Playing) return;
        UpdateEmergency(p, fwd, sp);
        if (CurrentPhase != Phase.Playing) return;
        UpdateCarContacts(p, fwd);
        if (CurrentPhase != Phase.Playing) return;

        if (TimeLeft <= 0f)
        {
            EndMission(false, "time_up", "Time ran out before you crossed all intersections.");
            return;
        }

        sampleTimer += dt;
        if (sampleTimer >= 0.1f)
        {
            sampleTimer -= 0.1f;
            if (sampleTimer > 0.1f) sampleTimer = 0f;
            WriteSample(sp, throttle, p, fwd);
        }
        prevPos = p;
    }

    Vector3 FlatForward()
    {
        Vector3 f = Player.transform.forward; f.y = 0f;
        return f.sqrMagnitude < 1e-4f ? Vector3.forward : f.normalized;
    }

    // ------------------------------------------------------------------ route

    void GenerateRoute()
    {
        int k = Mathf.Clamp(Settings.intersections, 1, Grid.count * Grid.count - 2);
        for (int tries = 0; tries < 50; tries++)
        {
            var from = new Vector2Int(routeRng.Next(Grid.count), routeRng.Next(Grid.count));
            var options = new List<Vector2Int>();
            for (int d = 0; d < 4; d++)
            {
                var n = from + SignalCityGrid.Steps[d];
                if (Grid.InGrid(n)) options.Add(n);
            }
            var first = options[routeRng.Next(options.Count)];
            var walk = BuildWalk(from, first, k + 2, true);
            if (walk != null)
            {
                route.Clear(); route.AddRange(walk); targetIdx = 1;
                return;
            }
        }
        // fallback (tiny grids): allow revisiting intersections
        var f0 = new Vector2Int(0, 0);
        route.Clear(); route.AddRange(BuildWalk(f0, f0 + SignalCityGrid.Steps[0], k + 2, false)); targetIdx = 1;
    }

    // Random path through neighbouring intersections; prefers some turns. selfAvoid = no node twice.
    List<Vector2Int> BuildWalk(Vector2Int from, Vector2Int first, int length, bool selfAvoid)
    {
        for (int attemptNo = 0; attemptNo < 300; attemptNo++)
        {
            var path = new List<Vector2Int> { from, first };
            bool ok = true;
            while (path.Count < length)
            {
                var last = path[path.Count - 1];
                var prev = path[path.Count - 2];
                int inDir = SignalCityGrid.DirFromStep(last - prev);
                var cand = new List<Vector2Int>();
                var weights = new List<float>();
                float total = 0f;
                for (int d = 0; d < 4; d++)
                {
                    var n = last + SignalCityGrid.Steps[d];
                    if (!Grid.InGrid(n) || n == prev) continue;
                    if (selfAvoid && path.Contains(n)) continue;
                    float w = d == inDir ? 1f : 1.3f;
                    cand.Add(n); weights.Add(w); total += w;
                }
                if (cand.Count == 0) { ok = false; break; }
                float r = (float)routeRng.NextDouble() * total;
                int pick = cand.Count - 1;
                for (int i = 0; i < cand.Count; i++) { r -= weights[i]; if (r <= 0f) { pick = i; break; } }
                path.Add(cand[pick]);
            }
            if (ok) return path;
            if (!selfAvoid) break;
        }
        return selfAvoid ? null : new List<Vector2Int> { from, first };
    }

    void Reroute(Vector2Int from, Vector2Int next)
    {
        int remaining = Mathf.Max(1, Settings.intersections - IntersectionsCrossed);
        var walk = BuildWalk(from, next, remaining + 2, true) ?? BuildWalk(from, next, remaining + 2, false);
        route.Clear(); route.AddRange(walk);
        targetIdx = 1;
        if (route.Count < 3) { route.Add(route[route.Count - 1]); }
        Log("route_updated", "", "route=" + RouteString());
    }

    string RouteString()
    {
        var parts = new string[route.Count];
        for (int i = 0; i < route.Count; i++) parts[i] = SignalCityGrid.NodeName(route[i]);
        return string.Join(">", parts);
    }

    void UpdateBox(Vector3 p, Vector3 fwd)
    {
        if (!inBox)
        {
            var n = Grid.NearestNode(p);
            if (Grid.InBox(n, p, 0.2f))
            {
                inBox = true;
                boxNode = n;
                boxEntryDir = SignalCityGrid.DirFromVector(fwd);
                var l = Lights.Get(n, boxEntryDir);
                boxEntryState = l != null ? l.State : TrafficLightState.Green;
            }
            return;
        }
        if (Grid.InBox(boxNode, p, 1.0f)) return;

        inBox = false;
        int exitDir = SignalCityGrid.DirFromVector(p - Grid.NodePos(boxNode));
        var next = boxNode + SignalCityGrid.Steps[exitDir];
        if (!Grid.InGrid(next)) return; // dead-end road at the city edge, they have to come back
        if (route.Count < 3) return;

        string turn = SignalCityGrid.TurnName(boxEntryDir, exitDir);
        bool atTarget = HasTarget && boxNode == TargetNode;
        if (atTarget && next == route[targetIdx + 1])
        {
            IntersectionsCrossed++;
            Log("intersection_crossed", SignalCityGrid.NodeName(boxNode),
                "index=" + IntersectionsCrossed + ";turn=" + turn + ";entry_light=" + boxEntryState + ";speed=" + F(Mathf.Abs(Player.SpeedKmh), 1));
            if (IntersectionsCrossed >= Settings.intersections)
            {
                EndMission(true, "success", "All " + Settings.intersections + " intersections crossed in time.");
                return;
            }
            targetIdx++;
            Flash("Intersection " + IntersectionsCrossed + " / " + Settings.intersections, new Color(0.45f, 1f, 0.55f));
        }
        else
        {
            WrongTurns++;
            string expected = atTarget ? SignalCityGrid.TurnName(boxEntryDir, TargetExitDir) : "-";
            Log(atTarget ? "wrong_turn" : "off_route", SignalCityGrid.NodeName(boxNode), "expected=" + expected + ";taken=" + turn);
            Flash("Wrong way - route updated", new Color(1f, 0.7f, 0.3f));
            Reroute(boxNode, next);
        }
    }

    // ------------------------------------------------------------------ signals

    void CheckStopLines(Vector3 from, Vector3 to)
    {
        var n = Grid.NearestNode(to);
        for (int d = 0; d < 4; d++)
        {
            float a0 = Grid.AlongStopLine(n, d, from), a1 = Grid.AlongStopLine(n, d, to);
            if (a0 < 0f && a1 >= 0f && a1 < 6f && Mathf.Abs(Grid.LateralToRoad(n, d, to)) <= Grid.HalfRoad + 0.5f)
            {
                OnStopLineCrossed(n, d);
                if (CurrentPhase != Phase.Playing) return;
            }
        }
    }

    void OnStopLineCrossed(Vector2Int n, int d)
    {
        var light = Lights.Get(n, d);
        if (light == null) return;
        float sp = Mathf.Abs(Player.SpeedKmh);
        bool visitMatch = visit != null && visit.node == n && visit.dir == d;

        if (visitMatch && visit.amberOnset >= 0f && !visit.amberDecisionLogged && light.State != TrafficLightState.Green)
        {
            visit.amberDecisionLogged = true;
            Log("amber_decision", light.Key, "decision=go;dist_at_onset=" + F(visit.amberDist, 1) + ";speed_at_onset=" + F(visit.amberSpeed, 1) +
                ";light_now=" + light.State);
        }

        if (light.State == TrafficLightState.Amber)
        {
            AmberRuns++;
            Log("ran_amber", light.Key, "time_since_amber=" + F(light.StateElapsed, 3) + ";amber_left=" +
                F(Mathf.Max(0f, Settings.amberDuration - light.StateElapsed), 3) + ";speed=" + F(sp, 1));
        }
        else if (light.State == TrafficLightState.Red)
        {
            RedViolations++;
            TimePenalty += Settings.redPenaltySeconds;
            lastRedNode = n; lastRedTime = MissionTime;
            int cross = Traffic != null ? Traffic.CountCrossTrafficNear(n, d, 45f) : 0;
            Log("ran_red", light.Key, "time_since_red=" + F(light.StateElapsed, 3) + ";speed=" + F(sp, 1) + ";penalty=" +
                F(Settings.redPenaltySeconds, 1) + ";violations=" + RedViolations + ";cross_traffic=" + cross);
            if (cross > 0) Log("ran_red_with_traffic", light.Key, "cross_traffic=" + cross);
            Flash("RED LIGHT!  +" + F(Settings.redPenaltySeconds, 0) + " s", new Color(1f, 0.3f, 0.3f));
            if (RedViolations > Settings.maxRedViolations)
                EndMission(false, "too_many_reds", "Too many red lights (" + RedViolations + ", allowed " + Settings.maxRedViolations + ").");
        }
    }

    void UpdateApproach(Vector3 p, Vector3 fwd)
    {
        HasApproach = false;
        int d = SignalCityGrid.DirFromVector(fwd);
        bool ew = SignalCityGrid.IsEW(d);
        float s = (d == 0 || d == 2) ? 1f : -1f;
        int line = -1;
        float lateral = ew ? p.z : p.x;
        for (int j = 0; j < Grid.count; j++)
            if (Mathf.Abs(lateral - Grid.coords[j]) <= Grid.HalfRoad + 0.5f) { line = j; break; }
        if (line < 0) { visit = null; return; }

        float axis = ew ? p.x : p.z;
        float best = float.MaxValue; int bk = -1;
        for (int k = 0; k < Grid.count; k++)
        {
            float dist = s * (Grid.coords[k] - axis) - Grid.stopLineOffset;
            if (dist > 0f && dist < best) { best = dist; bk = k; }
        }
        if (bk < 0 || best > 220f) { visit = null; return; }

        var node = ew ? new Vector2Int(bk, line) : new Vector2Int(line, bk);
        HasApproach = true;
        ApproachNode = node;
        ApproachDir = d;
        DistToStopLine = best;
        ApproachLight = Lights.Get(node, d);
        if (visit == null || visit.node != node || visit.dir != d) visit = new Visit { node = node, dir = d };
    }

    void UpdateVisit(float sp, float throttle)
    {
        if (!HasApproach || visit == null || ApproachLight == null) return;
        var light = ApproachLight;
        float ms = sp / 3.6f;

        // dilemma zone: the green may end just as the player reaches the point of no easy return
        if (!visit.triggerRolled && light.State == TrafficLightState.Green && light.StateElapsed > 2f && sp > 15f)
        {
            float ttl = DistToStopLine / Mathf.Max(ms, 0.1f);
            float a = Settings.amberDuration;
            if (ttl <= a * 1.5f && ttl >= a * 0.8f)
            {
                visit.triggerRolled = true;
                if (hazardRng.NextDouble() < Settings.amberTriggerChance && Lights.ForceAmber(visit.node, SignalCityGrid.IsEW(visit.dir)))
                {
                    AmberTriggers++;
                    Log("amber_triggered", light.Key, "dist_to_stopline=" + F(DistToStopLine, 1) + ";time_to_line=" + F(ttl, 2) + ";speed=" + F(sp, 1));
                }
            }
            else if (ttl < a * 0.8f) visit.triggerRolled = true;
        }

        // first brake after amber onset = amber reaction time
        if (visit.amberOnset >= 0f && !visit.amberBrakeLogged && throttle < -0.1f)
        {
            visit.amberBrakeLogged = true;
            float rt = MissionTime - visit.amberOnset;
            amberRTs.Add(rt);
            Log("amber_brake_reaction", light.Key, "reaction_time=" + F(rt, 3) + ";dist_at_onset=" + F(visit.amberDist, 1) +
                ";speed_at_onset=" + F(visit.amberSpeed, 1) + ";dist_now=" + F(DistToStopLine, 1));
        }

        // stopped at the light
        if (!visit.stopped && sp < 3f && DistToStopLine < 30f)
        {
            visit.stopped = true;
            visit.stopStart = MissionTime;
            if (light.State != TrafficLightState.Green)
            {
                StopsAtRed++;
                Log("stopped_at_red", light.Key, "state=" + light.State + ";dist_to_stopline=" + F(DistToStopLine, 1));
                if (visit.amberOnset >= 0f && !visit.amberDecisionLogged)
                {
                    visit.amberDecisionLogged = true;
                    AmberStops++;
                    Log("amber_decision", light.Key, "decision=stop;dist_at_onset=" + F(visit.amberDist, 1) + ";speed_at_onset=" + F(visit.amberSpeed, 1));
                }
            }
        }

        // reaction to green after waiting
        if (visit.stopped && visit.greenOnset >= 0f && !visit.greenReactionLogged && throttle > 0.1f)
        {
            visit.greenReactionLogged = true;
            float rt = MissionTime - visit.greenOnset;
            greenRTs.Add(rt);
            Log("green_reaction", light.Key, "reaction_time=" + F(rt, 3) + ";wait_s=" + F(MissionTime - visit.stopStart, 2));
        }
    }

    void HandleLightChanged(TrafficLight light, TrafficLightState prev)
    {
        if (CurrentPhase != Phase.Playing || Player == null) return;
        float sp = Mathf.Abs(Player.SpeedKmh);

        if (HasApproach && visit != null && light == ApproachLight)
        {
            float ms = sp / 3.6f;
            string ttl = ms > 0.5f ? F(DistToStopLine / ms, 2) : "-1";
            Log("light_change", light.Key, "from=" + prev + ";to=" + light.State + ";dist_to_stopline=" + F(DistToStopLine, 1) +
                ";time_to_line=" + ttl);
            if (light.State == TrafficLightState.Amber && visit.amberOnset < 0f)
            {
                visit.amberOnset = MissionTime; visit.amberDist = DistToStopLine; visit.amberSpeed = sp;
            }
            if (light.State == TrafficLightState.Green && visit.stopped) visit.greenOnset = MissionTime;
        }

        // targeted side-traffic hazard: as the crossing road goes red, a car may run it into your fresh green
        if (HasApproach && visit != null && light.node == ApproachNode && light.IsEW != SignalCityGrid.IsEW(ApproachDir) &&
            light.State == TrafficLightState.Red && prev == TrafficLightState.Amber && light.dir % 2 == 0 &&
            DistToStopLine < 45f && !visit.runnerRolled)
        {
            visit.runnerRolled = true;
            if (hazardRng.NextDouble() < Settings.sideTrafficAggression && Traffic != null)
            {
                int crossDir = hazardRng.NextDouble() < 0.5 ? light.dir : SignalCityGrid.Opposite(light.dir);
                float v = 13f;
                float eta = Settings.allRedDuration + 0.8f;
                var car = Traffic.SpawnRunner(light.node, crossDir, Mathf.Clamp(v * eta + 2f, 22f, 45f), v);
                if (car != null)
                    Log("traffic_runs_red", "car_" + car.id, "node=" + SignalCityGrid.NodeName(light.node) + ";from=" +
                        SignalCityGrid.DirNames[SignalCityGrid.Opposite(crossDir)] + ";targeted=1;eta_s=" + F(eta, 1));
            }
        }
    }

    void HandleCarRunsRed(SignalTrafficCar car, Vector2Int node, float dist)
    {
        if (CurrentPhase != Phase.Playing || Player == null) return;
        if (SignalPhysics.FlatDistance(Player.transform.position, Grid.NodePos(node)) > 80f) return;
        Log("traffic_runs_red", "car_" + car.id, "node=" + SignalCityGrid.NodeName(node) + ";targeted=0;dist_to_stopline=" + F(dist, 1));
    }

    // ------------------------------------------------------------------ pedestrians

    static int NodeKey(Vector2Int n) => n.x * 100 + n.y;
    static int SegKey(Vector2Int a, Vector2Int b)
    {
        int ia = NodeKey(a), ib = NodeKey(b);
        return Mathf.Min(ia, ib) * 10000 + Mathf.Max(ia, ib);
    }

    void UpdatePedestrians(Vector3 p, Vector3 fwd, float sp)
    {
        PedestrianWarning = false;
        if (HasApproach)
        {
            var to = ApproachNode;
            var from = to - SignalCityGrid.Steps[ApproachDir];
            if (Grid.InGrid(from))
            {
                int key = SegKey(from, to);
                Vector3 zebra = (Grid.NodePos(from) + Grid.NodePos(to)) * 0.5f;
                Vector3 f = SignalCityGrid.DirVec(ApproachDir);
                float ahead = Vector3.Dot(zebra - p, f);
                if (!pedPlan.ContainsKey(key) && ahead > 25f)
                    pedPlan[key] = hazardRng.NextDouble() < Settings.pedestrianFrequency;
                bool planned;
                if (pedPlan.TryGetValue(key, out planned) && planned && !pedSpawned.Contains(key) && ahead > 16f && ahead < 48f)
                {
                    pedSpawned.Add(key);
                    SpawnPedestrian(zebra, f);
                }
            }
        }

        for (int i = peds.Count - 1; i >= 0; i--)
        {
            var ped = peds[i];
            if (ped == null) { peds.RemoveAt(i); continue; }
            Vector3 pp = ped.transform.position;
            float lat = Vector3.Dot(p - ped.zebraPoint, SignalCityGrid.RightOf(ped.roadDir));
            bool sameRoad = Mathf.Abs(lat) < Grid.HalfRoad + 1.5f;
            float along = Vector3.Dot(ped.zebraPoint - p, fwd);

            if (ped.IsCrossing && SignalPhysics.OverlapCircle(p, fwd, PlayerHalf, pp, 0.4f))
            {
                Impact("pedestrian");
                Log("collision", "pedestrian_" + ped.id, "type=pedestrian;speed=" + F(sp, 1));
                EndMission(false, "hit_pedestrian", "You hit a pedestrian on the zebra crossing.");
                return;
            }

            if (ped.OnRoad && sameRoad)
            {
                if (along > 0f && along < 60f) PedestrianWarning = true;
                if (!ped.yieldLogged && along > 0f && along < 25f && sp < 5f)
                {
                    ped.yieldLogged = true;
                    PedYields++;
                    Log("pedestrian_yield", "pedestrian_" + ped.id, "dist_to_crossing=" + F(along, 1));
                }
                float pedLat = Vector3.Dot(pp - ped.zebraPoint, SignalCityGrid.RightOf(ped.roadDir));
                if (ped.prevAlong > 0f && along <= 0f && !ped.passLogged && Mathf.Abs(pedLat - lat) < 4f)
                {
                    ped.passLogged = true;
                    float dist = SignalPhysics.FlatDistance(p, pp);
                    PedFailures++;
                    TimePenalty += Settings.collisionPenaltySeconds;
                    Log("failed_to_yield_pedestrian", "pedestrian_" + ped.id, "dist=" + F(dist, 2) + ";speed=" + F(sp, 1) +
                        ";penalty=" + F(Settings.collisionPenaltySeconds, 1));
                    if (dist < 4f)
                    {
                        NearMisses++;
                        Log("near_miss", "pedestrian_" + ped.id, "type=pedestrian;dist=" + F(dist, 2));
                    }
                    Flash("Give way to pedestrians!  +" + F(Settings.collisionPenaltySeconds, 0) + " s", new Color(1f, 0.55f, 0.3f));
                }
            }
            ped.prevAlong = sameRoad ? along : -1f;

            if (ped.CurrentState == Pedestrian.State.Finished && SignalPhysics.FlatDistance(p, pp) > 50f)
            {
                if (Traffic != null) Traffic.Pedestrians.Remove(ped);
                Destroy(ped.gameObject);
                peds.RemoveAt(i);
            }
        }
    }

    void SpawnPedestrian(Vector3 zebra, Vector3 roadDir)
    {
        float side = hazardRng.NextDouble() < 0.5 ? 1f : -1f;
        Vector3 r = SignalCityGrid.RightOf(roadDir);
        Vector3 start = zebra + r * side * (Grid.HalfRoad + 1.6f);
        Vector3 end = zebra - r * side * (Grid.HalfRoad + 1.6f);
        start.y = end.y = 0.05f;
        var ped = Pedestrian.Create(++pedCounter, hazardRng);
        ped.zebraPoint = zebra;
        ped.roadDir = roadDir;
        ped.roadHalfWidth = Grid.HalfRoad;
        ped.Begin(start, end, 1.25f + (float)hazardRng.NextDouble() * 0.35f, (float)hazardRng.NextDouble() * 0.7f);
        peds.Add(ped);
        if (Traffic != null) Traffic.Pedestrians.Add(ped);
        Log("pedestrian_spawned", "pedestrian_" + ped.id, "dist_to_crossing=" + F(Vector3.Dot(zebra - Player.transform.position, roadDir), 1));
    }

    // ------------------------------------------------------------------ emergency vehicles

    void UpdateEmergency(Vector3 p, Vector3 fwd, float sp)
    {
        if (HasApproach && HasTarget && ApproachNode == TargetNode && IntersectionsCrossed > 0)
        {
            int key = NodeKey(ApproachNode);
            if (!evPlan.ContainsKey(key) && DistToStopLine > 60f)
                evPlan[key] = hazardRng.NextDouble() < Settings.emergencyChance;
            bool planned;
            if (evPlan.TryGetValue(key, out planned) && planned && !evSpawned.Contains(key) && DistToStopLine < 55f && DistToStopLine > 12f)
            {
                evSpawned.Add(key);
                SpawnEmergency(ApproachNode, sp);
            }
        }

        EmergencyWarning = false;
        for (int i = evs.Count - 1; i >= 0; i--)
        {
            var ev = evs[i];
            if (ev == null) { evs.RemoveAt(i); continue; }
            if (!ev.IsActive)
            {
                if (Traffic != null) Traffic.Emergency.Remove(ev);
                Destroy(ev.gameObject);
                evs.RemoveAt(i);
                continue;
            }
            Vector3 ep = ev.transform.position;
            float dist = SignalPhysics.FlatDistance(p, ep);
            if (dist < 120f) EmergencyWarning = true;

            if (SignalPhysics.Overlap(p, fwd, PlayerHalf, ep, ev.Forward, EvHalf))
            {
                Impact("emergency_vehicle");
                Log("collision", "ambulance_" + ev.id, "type=emergency_vehicle;speed=" + F(sp, 1));
                EndMission(false, "hit_emergency_vehicle", "You crashed into an emergency vehicle.");
                return;
            }
            if (!ev.nearMissLogged && dist < 4.5f)
            {
                ev.nearMissLogged = true;
                NearMisses++;
                Log("near_miss", "ambulance_" + ev.id, "type=emergency_vehicle;dist=" + F(dist, 2));
            }

            if (ev.Approaching(45f))
            {
                if (!ev.violationLogged && Grid.InBox(ev.node, p, 0f))
                {
                    ev.violationLogged = true;
                    EvFailures++;
                    TimePenalty += Settings.emergencyPenaltySeconds;
                    Log("failed_to_yield_emergency", "ambulance_" + ev.id, "ev_dist=" + F(dist, 1) + ";penalty=" + F(Settings.emergencyPenaltySeconds, 1));
                    Flash("Give way to the ambulance!  +" + F(Settings.emergencyPenaltySeconds, 0) + " s", new Color(1f, 0.4f, 0.4f));
                }
                else if (!ev.yieldLogged && !ev.violationLogged && sp < 5f)
                {
                    for (int d = 0; d < 4; d++)
                    {
                        float a = Grid.AlongStopLine(ev.node, d, p);
                        if (a > -25f && a < 2f && Mathf.Abs(Grid.LateralToRoad(ev.node, d, p)) <= Grid.HalfRoad + 0.5f)
                        {
                            ev.yieldLogged = true;
                            EvYields++;
                            Log("emergency_yield", "ambulance_" + ev.id, "ev_dist=" + F(dist, 1));
                            break;
                        }
                    }
                }
            }
        }
    }

    void SpawnEmergency(Vector2Int node, float sp)
    {
        bool playerEW = SignalCityGrid.IsEW(ApproachDir);
        int crossDir = playerEW ? (hazardRng.NextDouble() < 0.5 ? 2 : 3) : (hazardRng.NextDouble() < 0.5 ? 0 : 1);
        float ms = Mathf.Max(sp / 3.6f, 6f);
        float evSpeed = 15f;
        float eta = (DistToStopLine + Grid.stopLineOffset) / ms;
        float d0 = Mathf.Clamp(evSpeed * eta, 30f, 85f);
        Vector3 np = Grid.NodePos(node);
        Vector3 dv = SignalCityGrid.DirVec(crossDir);
        var ev = EmergencyVehicle.Create(++evCounter);
        ev.Begin(node, np, crossDir, np - dv * d0, np + dv * (Grid.spacing * 1.5f), evSpeed);
        evs.Add(ev);
        if (Traffic != null) Traffic.Emergency.Add(ev);
        Log("emergency_vehicle", "ambulance_" + ev.id, "node=" + SignalCityGrid.NodeName(node) + ";from=" +
            SignalCityGrid.DirNames[SignalCityGrid.Opposite(crossDir)] + ";eta_s=" + F(d0 / evSpeed, 1) + ";player_dist=" + F(DistToStopLine, 1));
    }

    // ------------------------------------------------------------------ traffic contacts

    void UpdateCarContacts(Vector3 p, Vector3 fwd)
    {
        if (Traffic == null) return;
        float now = Time.time;
        Vector3 pv = fwd * Player.SpeedMs;
        foreach (var c in Traffic.Cars)
        {
            if (!c.active) continue;
            if (SignalPhysics.FlatDistance(p, c.Position) > 8f) continue;

            if (SignalPhysics.Overlap(p, fwd, PlayerHalf, c.Position, c.Forward, CarHalf))
            {
                if (now < c.collideCooldownUntil) continue;
                c.collideCooldownUntil = now + 2f;
                c.holdUntil = now + 2.5f;
                bool afterRed = MissionTime - lastRedTime < 6f && Grid.NearestNode(p) == lastRedNode;
                string fault = afterRed ? "player_ran_red" : (c.IsRunner ? "traffic_ran_red" : "contact");
                Impact("traffic_car");
                Log("collision", "car_" + c.id, "type=car;fault=" + fault + ";speed=" + F(Mathf.Abs(Player.SpeedKmh), 1));
                if (afterRed)
                {
                    EndMission(false, "crash_on_red", "You ran a red light and crashed into crossing traffic.");
                    return;
                }
                Collisions++;
                TimePenalty += Settings.collisionPenaltySeconds;
                Flash("Collision!  +" + F(Settings.collisionPenaltySeconds, 0) + " s", new Color(1f, 0.35f, 0.35f));
                if (Collisions > Settings.maxCollisions)
                {
                    EndMission(false, "too_many_collisions", "Too many collisions (" + Collisions + ", allowed " + Settings.maxCollisions + ").");
                    return;
                }
            }
            else if (now > c.nearMissUntil && SignalPhysics.FlatDistance(p, c.Position) < 3.6f &&
                     (pv - c.Forward * c.speed).magnitude > 3f)
            {
                c.nearMissUntil = now + 5f;
                NearMisses++;
                Log("near_miss", "car_" + c.id, "type=car;dist=" + F(SignalPhysics.FlatDistance(p, c.Position), 2) +
                    ";runner=" + (c.IsRunner ? 1 : 0));
            }
        }
    }

    // ------------------------------------------------------------------ end / helpers

    void EndMission(bool success, string code, string message)
    {
        if (CurrentPhase != Phase.Playing && CurrentPhase != Phase.Countdown) return;
        CurrentPhase = Phase.Finished;
        Success = success;
        OutcomeCode = code;
        OutcomeMessages.Clear();
        OutcomeMessages.Add(message);
        if (Player != null) Player.ControlsEnabled = false;
        Log("mission_end", success ? "success" : "fail", "outcome=" + code + ";time=" + F(MissionTime, 2) +
            ";penalty=" + F(TimePenalty, 1) + ";intersections=" + IntersectionsCrossed);
        WriteSummary();
    }

    void ClearHazards()
    {
        foreach (var p in peds) if (p != null) Destroy(p.gameObject);
        foreach (var e in evs) if (e != null) Destroy(e.gameObject);
        peds.Clear(); evs.Clear();
        pedPlan.Clear(); pedSpawned.Clear(); evPlan.Clear(); evSpawned.Clear();
        if (Traffic != null) { Traffic.Pedestrians.Clear(); Traffic.Emergency.Clear(); }
        PedestrianWarning = EmergencyWarning = false;
    }

    // The car controller comes from Level 2; guard it so a Level 2-only dependency can never stop this level
    void Impact(string reason)
    {
        try { Player.ReportImpact(Player.SpeedMs, reason); }
        catch (System.Exception e) { Debug.LogWarning("[Level3] ReportImpact failed: " + e.Message); }
    }

    void Flash(string text, Color color)
    {
        FlashText = text;
        FlashColor = color;
        FlashUntil = Time.time + 2.2f;
    }

    void UpdateGuides()
    {
        bool show = (CurrentPhase == Phase.Playing || CurrentPhase == Phase.Countdown) && HasTarget;
        if (guideArrow != null)
        {
            guideArrow.gameObject.SetActive(show);
            if (show)
            {
                int inDir = TargetApproachDir, outDir = TargetExitDir;
                Vector3 inV = SignalCityGrid.DirVec(inDir);
                Vector3 point = outDir == inDir ? Vector3.up :
                                outDir == SignalCityGrid.Opposite(inDir) ? Vector3.down : SignalCityGrid.DirVec(outDir);
                guideArrow.position = Grid.NodePos(TargetNode) - inV * 2f + Vector3.up * (6.5f + Mathf.Sin(Time.time * 2.5f) * 0.25f);
                guideArrow.rotation = Quaternion.LookRotation(point, -inV);
            }
        }
        if (finishGate != null)
        {
            bool last = show && targetIdx == route.Count - 2;
            finishGate.gameObject.SetActive(last);
            if (last)
            {
                int outDir = TargetExitDir;
                finishGate.position = Grid.NodePos(TargetNode) + SignalCityGrid.DirVec(outDir) * (Grid.HalfRoad + 4f);
                finishGate.rotation = Quaternion.Euler(0f, SignalCityGrid.YawOf(outDir), 0f);
            }
        }
    }

    static string F(float v, int decimals)
    {
        return v.ToString(decimals <= 0 ? "0" : "0." + new string('0', decimals), C);
    }

    void Log(string evt, string target, string details)
    {
        if (Telemetry == null || !Telemetry.HasSession) return;
        Vector3 p = Player != null ? Player.transform.position : Vector3.zero;
        float sp = Player != null ? Player.SpeedKmh : 0f;
        Telemetry.WriteEvent(attempt, MissionTime, DifficultyLabel, evt, target, details, sp, p.x, p.z);
    }

    const string SamplesHeader =
        "attempt,mission_time_s,difficulty,speed_kmh,throttle_input,braking,pos_x,pos_z,heading_deg,target_node,next_turn," +
        "approach_node,approach_dir,dist_to_stopline_m,light_state,light_elapsed_s,in_intersection,intersections_crossed," +
        "red_violations,amber_runs,collisions,time_penalty_s,time_left_s,pedestrian_warning,emergency_warning," +
        SignalDifficultySettings.CsvHeader;

    void WriteSample(float sp, float throttle, Vector3 p, Vector3 fwd)
    {
        if (Telemetry == null || !Telemetry.HasSession) return;
        string light = HasApproach && ApproachLight != null ? ApproachLight.State.ToString() : "";
        string elapsed = HasApproach && ApproachLight != null ? F(ApproachLight.StateElapsed, 2) : "";
        string row = string.Join(",", new[]
        {
            attempt.ToString(C), F(MissionTime, 3), DifficultyLabel, F(Player.SpeedKmh, 2), F(throttle, 2), throttle < -0.1f ? "1" : "0",
            F(p.x, 2), F(p.z, 2), F(Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg, 1),
            HasTarget ? SignalCityGrid.NodeName(TargetNode) : "", NextTurn,
            HasApproach ? SignalCityGrid.NodeName(ApproachNode) : "", HasApproach ? SignalCityGrid.DirNames[ApproachDir] : "",
            HasApproach ? F(DistToStopLine, 2) : "", light, elapsed, inBox ? "1" : "0", IntersectionsCrossed.ToString(C),
            RedViolations.ToString(C), AmberRuns.ToString(C), Collisions.ToString(C), F(TimePenalty, 1), F(TimeLeft, 2),
            PedestrianWarning ? "1" : "0", EmergencyWarning ? "1" : "0", Settings.ToCsv()
        });
        Telemetry.WriteSample(row);
    }

    const string SummaryHeader =
        "attempt,participant,outcome,reason,mission_time_s,time_limit_s,time_penalty_s,intersections_crossed,intersections_required," +
        "red_violations,amber_runs,amber_stops,amber_triggers,stops_at_red,collisions,near_misses,pedestrian_yields," +
        "pedestrian_failures,emergency_yields,emergency_failures,wrong_turns,mean_amber_brake_rt_s,mean_green_rt_s,route_seed,route," +
        SignalDifficultySettings.CsvHeader;

    void WriteSummary()
    {
        if (Telemetry == null || !Telemetry.HasSession) return;
        string row = string.Join(",", new[]
        {
            attempt.ToString(C), SignalTelemetryLogger.Sanitize(participantId), Success ? "success" : "fail", OutcomeCode,
            F(MissionTime, 2), F(Settings.TimeLimit, 1), F(TimePenalty, 1), IntersectionsCrossed.ToString(C), Settings.intersections.ToString(C),
            RedViolations.ToString(C), AmberRuns.ToString(C), AmberStops.ToString(C), AmberTriggers.ToString(C), StopsAtRed.ToString(C),
            Collisions.ToString(C), NearMisses.ToString(C), PedYields.ToString(C), PedFailures.ToString(C), EvYields.ToString(C),
            EvFailures.ToString(C), WrongTurns.ToString(C), Mean(amberRTs), Mean(greenRTs), routeSeed.ToString(C), RouteString(),
            Settings.ToCsv()
        });
        Telemetry.WriteSummary(row);
    }

    static string Mean(List<float> xs)
    {
        if (xs.Count == 0) return "";
        float s = 0f; foreach (var x in xs) s += x;
        return F(s / xs.Count, 3);
    }
}
