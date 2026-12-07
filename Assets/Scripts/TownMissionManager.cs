using System;
using System.Collections.Generic;
using UnityEngine;

public class TownMissionManager : MonoBehaviour
{
    public enum TownPhase { Welcome, Menu, Countdown, Playing, Finished }

    public static TownMissionManager Instance { get; private set; }

    [Header("Session")]
    public string participantId = "P01";
    public int difficulty = 1;
    /// <summary>Which mission is highlighted in the level select menu: 0 = Level 1 Highway, 1 = Level 2 Parcel, 2 = Level 3 Traffic Lights.</summary>
    public int selectedMission = 0;
    /// <summary>When true, the menu shows the difficulty detail for the selected level instead of the level list.</summary>
    public bool showLevelDetail = false;

    [Header("Mission")]
    public int parcelsToDeliver = 3;
    public float timeLimit = 150f;
    public float addressListSeconds = 8f;
    public bool showAllAddresses;
    public bool navigationArrow;
    public float parcelFragility = 1f;
    public float maxDamage = 100f;
    public float parcelDropThreshold = 30f;
    public float orderChangeInterval = 35f;
    public int trafficCount = 2;
    [Tooltip("0 = new random delivery addresses every run; any other value repeats the same route")]
    public int seed = 0;
    public int RouteSeed { get; private set; }
    public float deliveryRadius = 4f;
    public float deliverySpeedLimitKmh = 8f;

    [Header("Route planning")]
    public float minDeliveryDistance = 150f;
    public float firstDeliveryMinDistance = 150f;
    public float firstDeliveryMaxDistance = 250f;
    public bool useDynamicTimeLimit = true;
    public float routeSetupSeconds = 25f;
    public float secondsPerParcel = 12f;
    public float effectiveRouteSpeedMs = 10f;
    public float timeLimitMultiplier = 1.25f;

    public TownPhase Phase { get; private set; }
    public float MissionTime { get; private set; }
    public float CountdownLeft { get; private set; }
    public int Delivered { get; private set; }
    public int StarsEarned { get; private set; }
    public float DamageValue { get; private set; }
    public float DamagePercent => Mathf.Clamp01(DamageValue / Mathf.Max(1f, maxDamage)) * 100f;
    public bool Success { get; private set; }
    public string OutcomeCode { get; private set; } = "";
    public List<string> OutcomeMessages { get; } = new List<string>();
    public float ListVisibleUntil { get; private set; }
    public string ToastMessage { get; private set; } = "";
    public float ToastTime { get; private set; } = -100f;
    public enum ParcelState { Pending, Delivered, Dropped }
    public IReadOnlyList<TownAddress> Route => route;
    public int RouteIndex => routeIndex;
    public List<ParcelState> ParcelStates { get; } = new List<ParcelState>();

    public TownCarController Player { get; set; }
    public TownTelemetryLogger Telemetry { get; set; }
    public Transform Arrow { get; set; }
    public List<Transform> TargetMarkers { get; set; } = new List<Transform>();
    public TownMinimapCamera Minimap { get; set; }
    public List<TownAddress> Addresses { get; set; } = new List<TownAddress>();
    public List<TownTrafficCar> Traffic { get; set; } = new List<TownTrafficCar>();
    public List<Vector4> RoadLines { get; set; } = new List<Vector4>();
    public List<TownMapLabel> MapLabels { get; set; } = new List<TownMapLabel>();
    public Vector4 ParkBounds { get; set; }
    public float[] RoadCoordinates { get; set; } = Array.Empty<float>();
    public float RoadWidth { get; set; } = 9f;
    public Vector3 StartPosition { get; set; }
    public float StartHeading { get; set; }

    readonly List<TownAddress> route = new List<TownAddress>();
    System.Random rng;
    int routeIndex;
    float nextOrderChange, damageLogCooldown, wrongLogCooldown, deviationLogCooldown, collisionLogCooldown;
    float offRoadTime, dwellTime, lastDeliveryTime;

    void Awake()
    {
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    public void Initialize(TownCarController player, TownTelemetryLogger telemetry, Transform arrow,
        List<TownAddress> addresses, List<Vector4> roadLines, Vector3 start, float heading)
    {
        Player = player;
        Telemetry = telemetry;
        Arrow = arrow;
        Addresses = addresses;
        RoadLines = roadLines;
        StartPosition = start;
        StartHeading = heading;
    }

    public void ApplyDifficulty(int level)
    {
        difficulty = Mathf.Clamp(level, 0, 2);
        if (difficulty == 0)
        {
            parcelsToDeliver = 2;
            timeLimit = 180f;
            addressListSeconds = 12f;
            showAllAddresses = true;
            navigationArrow = true;
            parcelFragility = 0.6f;
            orderChangeInterval = 0f;
            trafficCount = 0;
        }
        else if (difficulty == 1)
        {
            parcelsToDeliver = 3;
            timeLimit = 150f;
            addressListSeconds = 8f;
            showAllAddresses = false;
            navigationArrow = false;
            parcelFragility = 1f;
            orderChangeInterval = 40f;
            trafficCount = 2;
        }
        else
        {
            parcelsToDeliver = 5;
            timeLimit = 150f;
            addressListSeconds = 5f;
            showAllAddresses = false;
            navigationArrow = false;
            parcelFragility = 1.5f;
            orderChangeInterval = 25f;
            trafficCount = 5;
        }
        UpdateTrafficVisibility();
    }

    void UpdateTrafficVisibility()
    {
        for (int i = 0; i < Traffic.Count; i++)
            if (Traffic[i] != null) Traffic[i].gameObject.SetActive(i < trafficCount);
    }

    public void StartMission()
    {
        RouteSeed = seed != 0 ? seed : System.Environment.TickCount;
        rng = new System.Random(RouteSeed);
        BuildRoute();

        ParcelStates.Clear();
        for (int i = 0; i < route.Count; i++)
            ParcelStates.Add(ParcelState.Pending);

        routeIndex = 0;
        Delivered = 0;
        StarsEarned = 0;
        MissionTime = 0f;
        DamageValue = 0f;
        CountdownLeft = 3f;
        offRoadTime = 0f;
        dwellTime = 0f;
        lastDeliveryTime = 0f;
        nextOrderChange = orderChangeInterval > 0f ? orderChangeInterval : float.MaxValue;
        damageLogCooldown = 0f;
        wrongLogCooldown = 0f;
        deviationLogCooldown = 0f;
        collisionLogCooldown = 0f;
        UpdateTrafficVisibility();
        OutcomeMessages.Clear();
        OutcomeCode = "";
        Success = false;
        ToastTime = -100f;

        Telemetry?.EnsureSession(participantId);
        Player.ResetCar(StartPosition, StartHeading);
        Player.ControlsEnabled = false;
        ListVisibleUntil = Time.time + 3f + addressListSeconds;
        Phase = TownPhase.Countdown;

        if (route.Count > 0)
            Telemetry?.LogEvent("parcel_pickup", route[0].Full, "parcel=1;of=" + route.Count);
    }

    void Update()
    {
        if (Player == null) return;
        switch (Phase)
        {
            case TownPhase.Welcome:
                if (WelcomeScreen.OpenLevelOnLoad) { WelcomeScreen.OpenLevelOnLoad = false; BackToLevel(); break; }
                if (InputHelper.Pressed(GameKey.Enter)) GoToMenu();
                break;
            case TownPhase.Menu:
                if (InputHelper.Pressed(GameKey.Enter) && showLevelDetail && selectedMission == 1) StartMission();
                break;
            case TownPhase.Countdown:
                CountdownLeft -= Time.deltaTime;
                if (CountdownLeft <= 0f)
                {
                    Phase = TownPhase.Playing;
                    Player.ControlsEnabled = true;
                    Telemetry?.LogEvent("mission_start", "", "parcels=" + route.Count + ";route_seed=" + RouteSeed);
                }
                break;
            case TownPhase.Playing:
                UpdatePlaying(Time.deltaTime);
                break;
            case TownPhase.Finished:
                if (InputHelper.Pressed(GameKey.R)) StartMission();
                else if (InputHelper.Pressed(GameKey.M) || InputHelper.Pressed(GameKey.Escape)) BackToLevel();
                else if (InputHelper.Pressed(GameKey.O)) Telemetry?.OpenDataFolder();
                break;
        }
        UpdateArrow();
        UpdateTargetMarkers();
    }

    void UpdatePlaying(float dt)
    {
        MissionTime += dt;
        damageLogCooldown -= dt;
        wrongLogCooldown -= dt;
        deviationLogCooldown -= dt;
        collisionLogCooldown -= dt;

        string damageSource;
        float pendingDamage = Player.ConsumePendingDamage(out damageSource);
        if (pendingDamage > 0f)
        {
            DamageValue = Mathf.Min(maxDamage, DamageValue + pendingDamage * parcelFragility);
            if (damageLogCooldown <= 0f)
            {
                Telemetry?.LogEvent("parcel_damage", damageSource,
                    "damage=" + TownTelemetryLogger.Fmt(DamageValue, 1) +
                    ";amount=" + TownTelemetryLogger.Fmt(pendingDamage, 1) +
                    ";event=" + damageSource);
                damageLogCooldown = 1f;
            }
            if (DamageValue >= parcelDropThreshold)
            {
                TownAddress dropped = route[routeIndex];
                if (routeIndex >= 0 && routeIndex < ParcelStates.Count)
                    ParcelStates[routeIndex] = ParcelState.Dropped;
                Telemetry?.LogEvent("parcel_dropped", dropped.Full,
                    "damage=" + TownTelemetryLogger.Fmt(DamageValue, 1) + ";reason=damage_threshold");
                ShowToast("PARCEL DROPPED - DAMAGE > 30%", false);
                DamageValue = 0f;
                dwellTime = 0f;
                routeIndex++;
                if (routeIndex >= route.Count)
                {
                    float ratio = route.Count > 0 ? (float)StarsEarned / route.Count : 0f;
                    bool success = ratio >= 0.65f;
                    EndMission(success, success ? "success" : "failed_stars",
                        new List<string> { $"Earned {StarsEarned} / {route.Count} stars ({Mathf.RoundToInt(ratio * 100f)}%). Goal: 65%." });
                }
                else
                {
                    Telemetry?.LogEvent("parcel_pickup", route[routeIndex].Full,
                        "parcel=" + (Delivered + 1) + ";of=" + route.Count);
                }
                return;
            }
        }

        if (!Player.OnRoad)
        {
            offRoadTime += dt;
            if (offRoadTime > 2f && deviationLogCooldown <= 0f)
            {
                Telemetry?.LogEvent("route_deviation", "off_road",
                    "seconds=" + TownTelemetryLogger.Fmt(offRoadTime, 1));
                deviationLogCooldown = 6f;
                offRoadTime = 0f;
            }
        }
        else offRoadTime = 0f;

        if (collisionLogCooldown <= 0f)
        {
            foreach (var car in Traffic)
            {
                if (car == null || !car.gameObject.activeSelf) continue;
                float dx = car.transform.position.x - Player.Position.x;
                float dz = car.transform.position.z - Player.Position.z;
                if (dx * dx + dz * dz > 7.3f) continue;
                Player.ReportImpact(Mathf.Abs(Player.SpeedMs), "traffic_collision");
                Telemetry?.LogEvent("parcel_damage", "traffic_collision",
                    "damage=" + TownTelemetryLogger.Fmt(DamageValue, 1) +
                    ";speed=" + TownTelemetryLogger.Fmt(Mathf.Abs(Player.SpeedMs), 1));
                collisionLogCooldown = 3f;
                damageLogCooldown = 1f;
                ShowToast("CRASH - PARCEL DAMAGED", false);
                break;
            }
        }

        if (route.Count == 0) return;
        TownAddress near = null;
        float best = deliveryRadius;
        for (int i = routeIndex; i < route.Count; i++)
        {
            var a = route[i];
            float dx = a.Point.x - Player.Position.x;
            float dz = a.Point.z - Player.Position.z;
            float dist = Mathf.Sqrt(dx * dx + dz * dz);
            if (dist < best) { best = dist; near = a; }
        }

        if (near != null && Mathf.Abs(Player.SpeedKmh) <= deliverySpeedLimitKmh)
        {
            if (near == route[routeIndex])
            {
                dwellTime += dt;
                if (dwellTime >= 0.6f) Deliver();
            }
            else
            {
                dwellTime = 0f;
                if (wrongLogCooldown <= 0f)
                {
                    Telemetry?.LogEvent("wrong_address", near.Label, "target=" + route[routeIndex].Full);
                    wrongLogCooldown = 4f;
                    ShowToast("WRONG ADDRESS", false);
                }
            }
        }
        else dwellTime = 0f;

        if (orderChangeInterval > 0f && MissionTime >= nextOrderChange && Delivered < route.Count)
        {
            int to = FindOtherAddress();
            if (to >= 0)
            {
                TownAddress old = route[routeIndex];
                route[routeIndex] = route[to];
                route[to] = old;
                Telemetry?.LogEvent("order_changed", route[routeIndex].Full, "was=" + old.Full);
                ShowToast("ORDER CHANGED: " + route[routeIndex].Label, true);
            }
            nextOrderChange += orderChangeInterval;
        }

        if (MissionTime >= timeLimit)
        {
            MissionTime = timeLimit;
            float ratio = route.Count > 0 ? (float)StarsEarned / route.Count : 0f;
            bool success = ratio >= 0.65f;
            EndMission(success, success ? "success" : "failed_stars",
                new List<string> { $"Time up! Earned {StarsEarned} / {route.Count} stars ({Mathf.RoundToInt(ratio * 100f)}%). Goal: 65%." });
        }
    }

    int FindOtherAddress()
    {
        if (routeIndex + 1 >= route.Count) return -1;
        return routeIndex + 1 + rng.Next(route.Count - routeIndex - 1);
    }

    void Deliver()
    {
        TownAddress a = route[routeIndex];
        float spent = MissionTime - lastDeliveryTime;
        lastDeliveryTime = MissionTime;
        StarsEarned++;
        Delivered++;
        if (routeIndex >= 0 && routeIndex < ParcelStates.Count)
            ParcelStates[routeIndex] = ParcelState.Delivered;
        dwellTime = 0f;
        Telemetry?.LogEvent("parcel_delivered", a.Full,
            "time_s=" + TownTelemetryLogger.Fmt(spent, 2) +
            ";damage=" + TownTelemetryLogger.Fmt(DamageValue, 1));
        ShowToast("DELIVERED: " + a.Label, true);
        DamageValue = 0f;

        routeIndex++;
        if (routeIndex >= route.Count)
        {
            float ratio = route.Count > 0 ? (float)StarsEarned / route.Count : 0f;
            bool success = ratio >= 0.65f;
            EndMission(success, success ? "success" : "failed_stars",
                new List<string> { $"Earned {StarsEarned} / {route.Count} stars ({Mathf.RoundToInt(ratio * 100f)}%). Goal: 65%." });
        }
        else
        {
            Telemetry?.LogEvent("parcel_pickup", route[routeIndex].Full,
                "parcel=" + (Delivered + 1) + ";of=" + route.Count);
        }
    }

    void ShowToast(string message, bool good)
    {
        ToastMessage = message;
        ToastTime = Time.time;
    }

    void UpdateArrow()
    {
        if (Arrow == null) return;
        bool active = navigationArrow && Phase == TownPhase.Playing && routeIndex < route.Count && Player != null;
        Arrow.gameObject.SetActive(active);
        if (!active) return;
        Vector3 dir = route[routeIndex].Point - Player.Position;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.01f) return;
        Vector3 forward = dir.normalized;
        Arrow.position = Player.Position + Vector3.up * 3f; // floats above the roof instead of sticking out of the car
        Arrow.rotation = Quaternion.LookRotation(forward, Vector3.up);
    }

    void UpdateTargetMarkers()
    {
        bool show = Phase == TownPhase.Countdown || Phase == TownPhase.Playing;
        for (int i = 0; i < TargetMarkers.Count; i++)
        {
            Transform marker = TargetMarkers[i];
            if (marker == null) continue;
            bool active = show && i >= Delivered && i < route.Count;
            marker.gameObject.SetActive(active);
            if (!active) continue;

            TownAddress address = route[i];
            marker.position = address.Point + Vector3.up * 0.06f;
            bool current = i == routeIndex;
            float pulse = current ? 1f + 0.10f * Mathf.Sin(Time.time * 4f) : 0.72f;
            marker.localScale = new Vector3(pulse, current ? 1f : 0.55f, pulse);

            Color color = current ? address.Color : new Color(
                address.Color.r * 0.55f, address.Color.g * 0.55f, address.Color.b * 0.55f);
            foreach (var renderer in marker.GetComponentsInChildren<Renderer>())
            {
                Material material = renderer.material;
                material.color = color;
                if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            }
        }
    }

    void HideTargetMarkers()
    {
        foreach (var marker in TargetMarkers)
            if (marker != null) marker.gameObject.SetActive(false);
    }

    void EndMission(bool success, string code, List<string> messages)
    {
        if (Phase != TownPhase.Playing && Phase != TownPhase.Countdown) return;
        Phase = TownPhase.Finished;
        Success = success;
        OutcomeCode = code;
        OutcomeMessages.Clear();
        OutcomeMessages.AddRange(messages);
        Player.ControlsEnabled = false;
        if (Arrow != null) Arrow.gameObject.SetActive(false);
        HideTargetMarkers();
        Telemetry?.LogEvent("mission_end", success ? "success" : "fail", "outcome=" + code);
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
        Phase = TownPhase.Menu;
        showLevelDetail = false;
        selectedMission = 1;
        if (Player != null)
        {
            Player.ControlsEnabled = false;
            Player.ResetCar(StartPosition, StartHeading);
        }
        if (Arrow != null) Arrow.gameObject.SetActive(false);
        HideTargetMarkers();
        UpdateTrafficVisibility();
    }

    void BuildRoute()
    {
        route.Clear();
        var remaining = new List<TownAddress>(Addresses);
        int count = Mathf.Min(parcelsToDeliver, remaining.Count);
        Vector3 from = StartPosition;
        TownAddress last = null;

        for (int i = 0; i < count; i++)
        {
            var candidates = new List<TownAddress>();
            foreach (var a in remaining)
            {
                if (a == last) continue;
                float distance = RoadDistance(from, a.Point);
                if (distance < minDeliveryDistance) continue;
                if (i == 0 && (distance < firstDeliveryMinDistance || distance > firstDeliveryMaxDistance)) continue;
                candidates.Add(a);
            }

            if (candidates.Count == 0 && i == 0)
            {
                foreach (var a in remaining)
                {
                    if (a == last) continue;
                    if (RoadDistance(from, a.Point) >= firstDeliveryMinDistance) candidates.Add(a);
                }
            }
            if (candidates.Count == 0)
            {
                foreach (var a in remaining)
                    if (a != last) candidates.Add(a);
            }
            if (candidates.Count == 0) break;

            TownAddress pick = candidates[rng.Next(candidates.Count)];
            route.Add(pick);
            remaining.Remove(pick);
            last = pick;
            from = pick.Point;
        }

        if (useDynamicTimeLimit) ApplyDynamicTimeLimit();
    }

    void ApplyDynamicTimeLimit()
    {
        float total = 0f;
        Vector3 from = StartPosition;
        foreach (var a in route)
        {
            total += RoadDistance(from, a.Point);
            from = a.Point;
        }
        float raw = routeSetupSeconds + total / Mathf.Max(1f, effectiveRouteSpeedMs) + secondsPerParcel * route.Count;
        timeLimit = Mathf.CeilToInt(raw * Mathf.Max(1f, timeLimitMultiplier));
    }

    public Vector3 SnapToRoad(Vector3 p)
    {
        if (RoadCoordinates == null || RoadCoordinates.Length == 0)
            return new Vector3(p.x, 0.6f, p.z);
        float x = NearestRoad(RoadCoordinates, p.x);
        float z = NearestRoad(RoadCoordinates, p.z);
        return new Vector3(x, 0.6f, z);
    }

    public float RoadDistance(Vector3 a, Vector3 b)
    {
        if (RoadCoordinates == null || RoadCoordinates.Length == 0)
        {
            Vector3 d = b - a;
            d.y = 0f;
            return d.magnitude;
        }
        Vector3 sa = SnapToRoad(a);
        Vector3 sb = SnapToRoad(b);
        float lateral = Mathf.Abs(a.x - sa.x) + Mathf.Abs(a.z - sa.z) +
                        Mathf.Abs(b.x - sb.x) + Mathf.Abs(b.z - sb.z);
        return Mathf.Abs(sa.x - sb.x) + Mathf.Abs(sa.z - sb.z) + lateral;
    }

    static float NearestRoad(float[] values, float v)
    {
        float best = values[0];
        float bestDistance = Mathf.Abs(v - best);
        for (int i = 1; i < values.Length; i++)
        {
            float distance = Mathf.Abs(v - values[i]);
            if (distance < bestDistance)
            {
                best = values[i];
                bestDistance = distance;
            }
        }
        return best;
    }
}
