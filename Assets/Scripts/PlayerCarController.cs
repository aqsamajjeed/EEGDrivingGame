using UnityEngine;

/// <summary>
/// Arcade-style car: W/S changes speed, A/D slides between lanes.
/// Deliberately simple (no wheel physics) so it is predictable for players
/// and easy to tune for experiments.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class PlayerCarController : MonoBehaviour
{
    [Header("Speed")]
    public float maxSpeedKmh = 150f;
    [Tooltip("m/s per second at low speed")]
    public float acceleration = 9f;
    public float brakeDeceleration = 20f;
    [Tooltip("Slow-down when neither accelerating nor braking")]
    public float coastDeceleration = 2.5f;

    [Header("Steering")]
    [Tooltip("Sideways speed in m/s at full steering")]
    public float maxLateralSpeed = 7f;
    public float steeringResponse = 6f;
    [Tooltip("Seconds for steering to build from 0 to full when a direction is held")]
    public float steerBuildTime = 0.4f;
    [Tooltip("Seconds for steering to return to 0 when released (shorter than build time)")]
    public float steerReturnTime = 0.2f;
    [Tooltip("Below this speed (m/s) steering is weaker, so the car can't slide sideways while stopped")]
    public float fullSteeringSpeed = 8f;

    [Header("Bends")]
    [Tooltip("How strongly bends push the car towards the outside at speed. 0 = bends have no effect. Faster = stronger push.")]
    public float curveDrift = 0.45f;

    [Header("Collision penalty")]
    [Range(0f, 1f)] public float collisionSpeedFactor = 0.45f;
    [Tooltip("Seconds the car flashes after a crash. Further crashes are ignored during this time.")]
    public float recoveryTime = 1.5f;

    [HideInInspector] public float roadHalfWidth = 6.6f;
    [HideInInspector] public float carHalfWidth = 0.95f;

    public bool ControlsEnabled { get; set; }
    public bool AutoBrake { get; set; }
    public float SpeedMs { get; private set; }
    public float SpeedKmh => SpeedMs * 3.6f;
    public float LateralSpeed => lateralVel;
    public bool IsRecovering => Time.time < recoverUntil;
    public bool TouchingBarrier { get; private set; }

    /// <summary>The road the car drives on (set by HighwayLevelBuilder).</summary>
    public RoadPath Path { get; set; }
    /// <summary>Distance along the road (m).</summary>
    public float RoadS { get; private set; }
    /// <summary>Sideways offset from the road centre (m, + = right).</summary>
    public float RoadD { get; private set; }
    /// <summary>Road coordinates packed as (d, 0, s).</summary>
    public Vector3 RoadPos => new Vector3(RoadD, 0f, RoadS);
    /// <summary>Smoothed (interpolated) road position that matches what is drawn on screen. Use these for the camera.</summary>
    public float VisualRoadS => Mathf.Lerp(prevS, RoadS, InterpAlpha);
    public float VisualRoadD => Mathf.Lerp(prevD, RoadD, InterpAlpha);
    static float InterpAlpha => Mathf.Clamp01((Time.time - Time.fixedTime) / Time.fixedDeltaTime);
    float prevS, prevD;
    public float CurrentCurvature => Path != null ? Path.CurvatureAt(RoadS) : 0f;

    Rigidbody rb;
    Renderer[] renderers;
    float lateralVel, throttle, steer, steerInput, recoverUntil;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
    }

    public void CacheRenderers()
    {
        renderers = GetComponentsInChildren<Renderer>(true);
    }

    void Update()
    {
        throttle = ControlsEnabled ? InputHelper.Throttle() : 0f;
        steerInput = ControlsEnabled ? InputHelper.Steer() : 0f;

        // Flash the car while recovering from a crash
        if (renderers == null) CacheRenderers();
        bool visible = !IsRecovering || Mathf.FloorToInt(Time.time * 12f) % 2 == 0;
        foreach (var r in renderers)
            if (r != null && r.enabled != visible) r.enabled = visible;
    }

    void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        float steerTime = Mathf.Abs(steerInput) > 0.01f ? steerBuildTime : steerReturnTime;
        steer = Mathf.MoveTowards(steer, steerInput, dt / Mathf.Max(0.01f, steerTime));
        float maxSpeed = maxSpeedKmh / 3.6f;

        if (AutoBrake) SpeedMs -= brakeDeceleration * 0.6f * dt;
        else if (throttle > 0.01f) SpeedMs += acceleration * throttle * (1f - 0.6f * SpeedMs / maxSpeed) * dt;
        else if (throttle < -0.01f) SpeedMs += brakeDeceleration * throttle * dt; // throttle is negative here
        else SpeedMs -= coastDeceleration * dt;
        SpeedMs = Mathf.Clamp(SpeedMs, 0f, maxSpeed);

        float authority = Mathf.Clamp01(SpeedMs / Mathf.Max(0.1f, fullSteeringSpeed));
        // In a bend the car is pushed to the outside (more at higher speed), so the player has to steer.
        float drift = -CurrentCurvature * SpeedMs * SpeedMs * curveDrift;
        float targetLat = steer * maxLateralSpeed * authority + drift;
        lateralVel = Mathf.Lerp(lateralVel, targetLat, 1f - Mathf.Exp(-steeringResponse * dt));

        float s = RoadS + SpeedMs * dt;
        float d = RoadD + lateralVel * dt;

        // Keep the car on the road (crash barriers)
        float limit = roadHalfWidth - carHalfWidth;
        bool touching = false;
        if (d > limit || d < -limit)
        {
            d = Mathf.Clamp(d, -limit, limit);
            touching = true;
            if (!TouchingBarrier && Mathf.Abs(lateralVel) > 1f)
            {
                SpeedMs *= 0.85f;
                if (GameManager.Instance != null) GameManager.Instance.ReportBarrierContact();
            }
            lateralVel = 0f;
        }
        TouchingBarrier = touching;
        prevS = RoadS;
        prevD = RoadD;
        RoadS = s;
        RoadD = d;

        float yaw = Mathf.Atan2(lateralVel, Mathf.Max(SpeedMs, 3f)) * Mathf.Rad2Deg;
        rb.MovePosition(WorldPos(RoadS, RoadD));
        rb.MoveRotation(WorldRot(RoadS, yaw));
    }

    Vector3 WorldPos(float s, float d) => Path != null ? Path.Point(s, d) : new Vector3(d, 0f, s);
    Quaternion WorldRot(float s, float yaw) => Path != null ? Path.Rotation(s, yaw) : Quaternion.Euler(0f, yaw, 0f);

    /// <summary>roadPosition = (sideways d, unused, distance s).</summary>
    public void ResetCar(Vector3 roadPosition)
    {
        SpeedMs = 0f;
        lateralVel = 0f;
        steer = 0f;
        steerInput = 0f;
        recoverUntil = 0f;
        TouchingBarrier = false;
        RoadS = roadPosition.z;
        RoadD = roadPosition.x;
        prevS = RoadS;
        prevD = RoadD;
        if (rb == null) rb = GetComponent<Rigidbody>();
        Vector3 p = WorldPos(RoadS, RoadD);
        Quaternion q = WorldRot(RoadS, 0f);
        rb.position = p;
        rb.rotation = q;
        transform.SetPositionAndRotation(p, q);
    }
    public void ApplyCollisionPenalty(float otherCarSpeedMs)
    {
        SpeedMs = Mathf.Min(SpeedMs * collisionSpeedFactor, otherCarSpeedMs * 0.85f);
        lateralVel *= -0.3f;
        recoverUntil = Time.time + recoveryTime;
    }

    void OnTriggerEnter(Collider other)
    {
        if (IsRecovering) return;
        var car = other.GetComponentInParent<TrafficCar>();
        if (car != null && GameManager.Instance != null)
            GameManager.Instance.ReportCollision(car);
    }
}