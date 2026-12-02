using UnityEngine;

/// <summary>
/// A traffic vehicle. Drives in its lane, slows down behind slower vehicles
/// (and behind the player), sometimes changes lane (after flashing its
/// indicator), and reports when the player has overtaken it.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class TrafficCar : MonoBehaviour
{
    public int Id { get; private set; }
    public int Lane { get; private set; }
    public float SpeedMs { get; private set; }
    public float DesiredSpeedMs { get; private set; }
    public float Length = 4.4f;
    public float Width = 1.8f;
    public bool IsTruck;
    public bool HitByPlayer { get; set; }
    public bool OvertakeResolved { get; private set; }
    public bool IsChangingLane => state != LaneState.None;

    [Header("Indicators (created by HighwayLevelBuilder)")]
    public GameObject indicatorLeft;
    public GameObject indicatorRight;

    [Header("Lane changes")]
    [Tooltip("Sideways speed while changing lane (m/s)")]
    public float lateralSpeed = 1.9f;

    /// <summary>Distance along the road (m).</summary>
    public float Z => roadS;
    /// <summary>Sideways offset from the road centre (m).</summary>
    public float X => laneX;

    enum LaneState { None, Signalling, Moving }

    TrafficSpawner spawner;
    Rigidbody rb;
    bool wasAhead;
    LaneState state;
    float roadS, laneX, targetX, stateTimer, cooldownUntil, latVel;
    int fromLane, targetLane;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
    }

    public void Init(TrafficSpawner owner, int id, int lane, float x, float z, float speedMs)
    {
        spawner = owner;
        Id = id;
        Lane = lane;
        SpeedMs = DesiredSpeedMs = speedMs;
        laneX = x;
        state = LaneState.None;
        cooldownUntil = Time.time + 2f;
        SetIndicators(0);
        if (rb == null) rb = GetComponent<Rigidbody>();
        roadS = z;
        Vector3 p = spawner.Path.Point(z, x);
        Quaternion q = spawner.Path.Rotation(z);
        transform.SetPositionAndRotation(p, q);
        rb.position = p;
        rb.rotation = q;
    }

    void FixedUpdate()
    {
        if (spawner == null) return;
        float dt = Time.fixedDeltaTime;
        float target = DesiredSpeedMs;

        // Don't drive into the vehicle ahead
        TrafficCar ahead = spawner.FindCarAhead(this);
        if (ahead != null)
        {
            float gap = ahead.Z - Z - (ahead.Length + Length) * 0.5f;
            if (gap < 30f) target = Mathf.Min(target, ahead.SpeedMs);
            if (gap < 10f) target = Mathf.Min(target, ahead.SpeedMs * 0.8f);
        }

        // Don't drive into the player from behind
        PlayerCarController player = spawner.Player;
        if (player != null)
        {
            Vector3 pp = player.RoadPos;
            if (Mathf.Abs(pp.x - X) < 2.2f && pp.z > Z)
            {
                float gap = pp.z - Z - (Length + 4.4f) * 0.5f;
                if (gap < 30f) target = Mathf.Min(target, player.SpeedMs);
                if (gap < 8f) target = Mathf.Min(target, player.SpeedMs * 0.7f);
            }
        }

        SpeedMs = Mathf.MoveTowards(SpeedMs, target, 6f * dt);

        UpdateLaneChange(dt);

        roadS += SpeedMs * dt;
        float yaw = Mathf.Atan2(latVel, Mathf.Max(SpeedMs, 3f)) * Mathf.Rad2Deg;
        rb.MovePosition(spawner.Path.Point(roadS, laneX));
        rb.MoveRotation(spawner.Path.Rotation(roadS, yaw));

        CheckOvertake();
    }

    // ------------------------------------------------------------ lane change

    void UpdateLaneChange(float dt)
    {
        var gm = GameManager.Instance;
        latVel = 0f;

        switch (state)
        {
            case LaneState.None:
            {
                if (gm == null || gm.Phase != GamePhase.Playing || Time.time < cooldownUntil) return;
                if (spawner.Player == null) return;
                float rel = Z - spawner.Player.RoadS;
                if (rel < -20f || rel > 160f) return; // only cars the player can see / is dealing with
                if (spawner.NextRandom() >= gm.Settings.trafficLaneChangeChance * dt) return;

                // Cars ahead of the player sometimes deliberately cut into the player's lane
                int playerLane = gm.CurrentLane;
                int dir;
                if (rel > 8f && rel < 90f && Mathf.Abs(playerLane - Lane) == 1 &&
                    spawner.NextRandom() < gm.Settings.trafficCutInBias)
                    dir = playerLane - Lane;
                else
                    dir = spawner.NextRandom() < 0.5f ? -1 : 1;
                int choice = PickTargetLane(dir);
                if (choice < 0) choice = PickTargetLane(-dir);
                if (choice < 0) { cooldownUntil = Time.time + 2f; return; }

                fromLane = Lane;
                targetLane = choice;
                state = LaneState.Signalling;
                stateTimer = gm.Settings.trafficSignalTime;
                break;
            }

            case LaneState.Signalling:
                stateTimer -= dt;
                Blink();
                if (stateTimer <= 0f)
                {
                    if (!spawner.CanChangeLane(this, targetLane)) { EndLaneChange(3f); return; }
                    Lane = targetLane;
                    targetX = spawner.LaneX(targetLane);
                    state = LaneState.Moving;
                    if (gm != null) gm.ReportTrafficLaneChange(this, fromLane, targetLane);
                }
                break;

            case LaneState.Moving:
                Blink();
                float before = laneX;
                laneX = Mathf.MoveTowards(laneX, targetX, lateralSpeed * dt);
                latVel = (laneX - before) / Mathf.Max(dt, 0.0001f);
                if (Mathf.Abs(laneX - targetX) < 0.01f)
                {
                    laneX = targetX;
                    EndLaneChange(3f + spawner.NextRandom() * 4f);
                }
                break;
        }
    }

    int PickTargetLane(int dir)
    {
        int t = Lane + dir;
        if (t < 0 || t >= spawner.LaneCount) return -1;
        return spawner.CanChangeLane(this, t) ? t : -1;
    }

    void EndLaneChange(float cooldown)
    {
        state = LaneState.None;
        cooldownUntil = Time.time + cooldown;
        SetIndicators(0);
    }

    void Blink()
    {
        bool on = Mathf.FloorToInt(Time.time * 4f) % 2 == 0;
        int dir = targetLane > fromLane ? 1 : -1;
        SetIndicators(on ? dir : 0);
    }

    void SetIndicators(int dir)
    {
        if (indicatorLeft != null && indicatorLeft.activeSelf != (dir < 0)) indicatorLeft.SetActive(dir < 0);
        if (indicatorRight != null && indicatorRight.activeSelf != (dir > 0)) indicatorRight.SetActive(dir > 0);
    }

    // --------------------------------------------------------------- overtake

    void CheckOvertake()
    {
        if (OvertakeResolved || spawner.Player == null) return;
        float rel = Z - spawner.Player.RoadS;
        float clear = Length * 0.5f + 2.3f; // half this car + half the player car

        if (rel > clear) wasAhead = true;
        else if (wasAhead && rel < -clear)
        {
            OvertakeResolved = true;
            if (GameManager.Instance != null) GameManager.Instance.ReportOvertake(this);
        }
    }
}