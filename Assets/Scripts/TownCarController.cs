using System;
using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class TownCarController : MonoBehaviour
{
    public float maxSpeedKmh = 70f;
    public float maxReverseKmh = 18f;
    public float acceleration = 9f;
    public float reverseAcceleration = 5f;
    public float brakeDeceleration = 16f;
    public float coastDeceleration = 2.5f;
    public float steerBuildTime = 0.35f;
    public float steerReturnTime = 0.18f;
    public float maxSteerAngle = 30f;

    [Header("Rough driving thresholds")]
    public float collisionDamageMultiplier = 7f;
    public float minimumImpactSpeed = 3f;
    public float maxSafeLateralAcceleration = 6f;
    public float hardBrakeThreshold = 9f;
    public float offRoadDamageSpeed = 11f;
    public float lateralDamagePerSecond = 12f;
    public float hardBrakeDamagePerSecond = 14f;
    public float offRoadDamagePerSecond = 14f;
    public float damageTickCooldown = 0.4f;
    public float poleDamageScale = 0.35f; // trees/lamp posts: ~6 damage at 20 km/h, ~20 at 40, drop (30) from ~55 km/h

    static readonly Vector2 HalfSize = new Vector2(0.95f, 1.95f);      // this van, x = half width, y = half length
    static readonly Vector2 TrafficHalf = new Vector2(0.85f, 1.75f);   // traffic vans

    public Func<Vector3, bool> RoadCheck;
    public List<Bounds> Obstacles = new List<Bounds>();
    public List<Bounds> Poles = new List<Bounds>();
    public List<TownTrafficCar> Traffic = new List<TownTrafficCar>();

    public bool ControlsEnabled { get; set; }
    public float SpeedMs { get; private set; }
    public float SpeedKmh => SpeedMs * 3.6f;
    public float Heading { get; private set; }
    public Vector3 Position => pos;
    public bool OnRoad { get; private set; }
    public float DamageRate { get; private set; }
    public float PendingDamage => pendingDamage;
    public string DamageSource { get; private set; } = "";
    public bool HitObstacle { get; private set; }
    public Action<string> OnImpact;

    Rigidbody rb;
    Vector3 pos;
    float throttle, steerInput, steer;
    float damageCooldown, previousSpeed, pendingDamage;
    string pendingSource = "";

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        pos = transform.position;
        previousSpeed = 0f;
    }

    void Update()
    {
        throttle = ControlsEnabled ? InputHelper.Throttle() : 0f;
        steerInput = ControlsEnabled ? InputHelper.Steer() : 0f;
    }

    void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        float startSpeed = SpeedMs;
        float steerTime = Mathf.Abs(steerInput) > 0.01f ? steerBuildTime : steerReturnTime;
        steer = Mathf.MoveTowards(steer, steerInput, dt / Mathf.Max(0.01f, steerTime));

        float maxSpeed = maxSpeedKmh / 3.6f;
        float maxReverse = maxReverseKmh / 3.6f;
        if (throttle > 0.01f)
        {
            if (SpeedMs < -0.05f) SpeedMs += brakeDeceleration * throttle * dt;
            else SpeedMs += acceleration * throttle * (1f - 0.55f * SpeedMs / maxSpeed) * dt;
        }
        else if (throttle < -0.01f)
        {
            if (SpeedMs > 0.05f) SpeedMs += brakeDeceleration * throttle * dt;
            else SpeedMs += reverseAcceleration * throttle * dt;
        }
        else
        {
            float coast = coastDeceleration * dt;
            if (SpeedMs > coast) SpeedMs -= coast;
            else if (SpeedMs < -coast) SpeedMs += coast;
            else SpeedMs = 0f;
        }
        SpeedMs = Mathf.Clamp(SpeedMs, -maxReverse, maxSpeed);

        float speedAbs = Mathf.Abs(SpeedMs);
        // Signed by speed so that in reverse, holding left swings the car back to the left, like a real car.
        float yawRateDeg = steer * maxSteerAngle * Mathf.Clamp(SpeedMs / 5f, -1f, 1f);
        float lateralAcceleration = Mathf.Abs(yawRateDeg * Mathf.Deg2Rad) * speedAbs;
        float longitudinalAcceleration = (SpeedMs - startSpeed) / Mathf.Max(0.0001f, dt);

        Heading += yawRateDeg * dt;
        Vector3 next = pos + Quaternion.Euler(0f, Heading, 0f) * Vector3.forward * (SpeedMs * dt);
        OnRoad = RoadCheck == null || RoadCheck(next);

        DamageRate = 0f;
        damageCooldown -= dt;

        float candidateAmount = 0f;
        string candidateSource = "";
        if (throttle < -0.1f && startSpeed > 0f && -longitudinalAcceleration > hardBrakeThreshold)
        {
            candidateAmount = hardBrakeDamagePerSecond * dt;
            candidateSource = "hard_brake";
        }
        if (lateralAcceleration > maxSafeLateralAcceleration)
        {
            float amount = lateralDamagePerSecond * dt * (lateralAcceleration / maxSafeLateralAcceleration - 1f);
            if (amount > candidateAmount)
            {
                candidateAmount = amount;
                candidateSource = "fast_corner";
            }
        }
        if (!OnRoad && speedAbs > offRoadDamageSpeed)
        {
            float amount = offRoadDamagePerSecond * dt;
            if (amount > candidateAmount)
            {
                candidateAmount = amount;
                candidateSource = "off_road";
            }
        }
        if (candidateAmount > 0f && damageCooldown <= 0f)
        {
            AddPendingDamage(candidateAmount, candidateSource);
            DamageRate = candidateAmount / dt;
            damageCooldown = damageTickCooldown;
        }

        HitObstacle = false;
        string hit = Collides(next, Heading);
        // Already overlapping (e.g. a van turned into us): let the car move so it can drive out.
        if (hit != null && Collides(pos, Heading) == null)
        {
            next = pos;
            SpeedMs *= 0.15f;
            HitObstacle = true;
            ReportImpact(Mathf.Abs(startSpeed), hit, hit == "pole_tree_hit" ? poleDamageScale : 1f);
        }

        pos = next;
        rb.MovePosition(pos);
        rb.MoveRotation(Quaternion.Euler(0f, Heading, 0f));
        previousSpeed = SpeedMs;
    }

    void AddPendingDamage(float amount, string source)
    {
        if (amount <= 0f) return;
        pendingDamage += amount;
        if (string.IsNullOrEmpty(pendingSource) || source == "building_hit" || source == "traffic_collision" || source == "pole_tree_hit")
        {
            pendingSource = source;
            DamageSource = source;
        }
    }

    public float ConsumePendingDamage(out string source)
    {
        float amount = pendingDamage;
        source = pendingSource;
        pendingDamage = 0f;
        pendingSource = "";
        return amount;
    }

    // Returns the damage source of whatever the van's footprint at p overlaps, or null.
    string Collides(Vector3 p, float heading)
    {
        Quaternion rot = Quaternion.Euler(0f, heading, 0f);
        for (int i = 0; i < 8; i++)
        {
            // Four corners plus the middle of each side.
            float sx = i < 4 ? (i % 2 == 0 ? -1f : 1f) : (i == 4 ? -1f : i == 5 ? 1f : 0f);
            float sz = i < 4 ? (i < 2 ? -1f : 1f) : (i < 6 ? 0f : i == 6 ? -1f : 1f);
            Vector3 c = p + rot * new Vector3(sx * HalfSize.x, 0f, sz * HalfSize.y);
            if (InAny(Obstacles, c)) return "building_hit";
            foreach (var t in Traffic)
            {
                if (t == null || !t.gameObject.activeSelf) continue;
                Vector3 l = t.transform.InverseTransformPoint(c);
                if (Mathf.Abs(l.x) < TrafficHalf.x && Mathf.Abs(l.z) < TrafficHalf.y) return "traffic_collision";
            }
        }
        Quaternion inv = Quaternion.Inverse(rot);
        // Trunks and poles are thinner than the gap between sample points, so test them against the whole footprint.
        foreach (var b in Poles)
        {
            Vector3 l = inv * (b.center - p);
            if (Mathf.Abs(l.x) < HalfSize.x + b.extents.x && Mathf.Abs(l.z) < HalfSize.y + b.extents.z) return "pole_tree_hit";
        }
        // A traffic van's corner poking into our side.
        foreach (var t in Traffic)
        {
            if (t == null || !t.gameObject.activeSelf) continue;
            for (int i = 0; i < 4; i++)
            {
                Vector3 c = t.transform.TransformPoint(new Vector3((i % 2 == 0 ? -1f : 1f) * TrafficHalf.x, 0f, (i < 2 ? -1f : 1f) * TrafficHalf.y));
                Vector3 l = inv * (c - p);
                if (Mathf.Abs(l.x) < HalfSize.x && Mathf.Abs(l.z) < HalfSize.y) return "traffic_collision";
            }
        }
        return null;
    }

    static bool InAny(List<Bounds> list, Vector3 c)
    {
        foreach (var b in list)
            if (b.Contains(new Vector3(c.x, Mathf.Clamp(c.y, b.min.y, b.max.y), c.z))) return true;
        return false;
    }

    public void ReportImpact(float impactSpeed, string source, float scale = 1f)
    {
        float amount = Mathf.Max(0f, impactSpeed - minimumImpactSpeed) * collisionDamageMultiplier * scale;
        if (amount <= 0f) return;
        AddPendingDamage(amount, source);
        damageCooldown = Mathf.Max(damageCooldown, damageTickCooldown);
        OnImpact?.Invoke(source);
    }

    public void ResetCar(Vector3 start, float heading)
    {
        pos = start;
        Heading = heading;
        SpeedMs = 0f;
        previousSpeed = 0f;
        DamageRate = 0f;
        pendingDamage = 0f;
        pendingSource = "";
        DamageSource = "";
        damageCooldown = 0f;
        steer = 0f;
        steerInput = 0f;
        throttle = 0f;
        OnRoad = true;
        HitObstacle = false;
        rb.position = pos;
        rb.rotation = Quaternion.Euler(0f, heading, 0f);
        transform.SetPositionAndRotation(pos, rb.rotation);
    }
}
