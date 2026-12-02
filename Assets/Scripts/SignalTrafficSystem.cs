using System.Collections.Generic;
using UnityEngine;

public class SignalTrafficCar
{
    public int id;
    public GameObject go;
    public Transform tf;
    public int dir;                 // travel direction 0..3
    public int line;                // index of the road (grid coordinate)
    public float axisPos;           // world X (east/west cars) or Z (north/south cars)
    public float speed, cruise;
    public bool active;
    public Vector2Int runRedNode = new Vector2Int(-99, -99);
    public Vector2Int decidedNode = new Vector2Int(-99, -99);
    public float runnerUntil = -1f;
    public float holdUntil, collideCooldownUntil, nearMissUntil;
    public Renderer[] brakeLamps;
    public bool brakeOn;
    public Vector3 Position;

    public Vector3 Forward => SignalCityGrid.DirVec(dir);
    public bool IsEW => dir < 2;
    public float Sign => (dir == 0 || dir == 2) ? 1f : -1f;
    public bool IsRunner => Time.time < runnerUntil;
}

// City traffic: cars drive straight along the grid roads, stop at red / amber, queue behind each other,
// give way to pedestrians, the player and emergency vehicles. A few run red lights (side-traffic aggression).
public class SignalTrafficSystem : MonoBehaviour
{
    public static SignalTrafficSystem Instance { get; private set; }

    public readonly List<SignalTrafficCar> Cars = new List<SignalTrafficCar>();
    public readonly List<Pedestrian> Pedestrians = new List<Pedestrian>();
    public readonly List<EmergencyVehicle> Emergency = new List<EmergencyVehicle>();

    public Transform Player;
    public float cruiseMs = 11f;
    public float aggression = 0.3f;

    // (car, node, distance to stop line) when a car decides by itself to run a red
    public System.Action<SignalTrafficCar, Vector2Int, float> OnCarRunsRed;

    SignalCityGrid grid;
    TrafficLightManager lights;
    System.Random rng;
    int desiredCount;
    Transform root;

    const float CarLength = 4.4f;

    static readonly Color[] Paints =
    {
        new Color(0.85f, 0.85f, 0.87f), new Color(0.12f, 0.12f, 0.14f), new Color(0.55f, 0.57f, 0.6f),
        new Color(0.7f, 0.12f, 0.12f), new Color(0.15f, 0.3f, 0.6f), new Color(0.9f, 0.9f, 0.92f),
        new Color(0.25f, 0.45f, 0.3f), new Color(0.85f, 0.7f, 0.2f), new Color(0.45f, 0.3f, 0.2f)
    };

    void Awake() { Instance = this; }
    void OnDestroy() { if (Instance == this) Instance = null; }

    public void Init(SignalCityGrid g, TrafficLightManager l, Transform player, int seed)
    {
        grid = g;
        lights = l;
        Player = player;
        rng = seed == 0 ? new System.Random() : new System.Random(seed);
        root = new GameObject("CityTraffic").transform;
    }

    public void Configure(int count, float speedKmh, float aggr)
    {
        cruiseMs = Mathf.Max(3f, speedKmh / 3.6f);
        aggression = Mathf.Clamp01(aggr);
        desiredCount = Mathf.Clamp(count, 0, 80);
        while (Cars.Count < desiredCount) Cars.Add(CreateCar(Cars.Count));
        for (int i = 0; i < Cars.Count; i++)
        {
            var c = Cars[i];
            c.cruise = cruiseMs * (0.85f + (float)rng.NextDouble() * 0.3f);
            if (i >= desiredCount) Deactivate(c);
            else if (!c.active) TryPlaceRandom(c);
        }
    }

    SignalTrafficCar CreateCar(int id)
    {
        var c = new SignalTrafficCar { id = id };
        Renderer[] lamps;
        c.go = SignalPrims.BuildCar("TrafficCar_" + id, Paints[rng.Next(Paints.Length)], out lamps);
        c.go.transform.SetParent(root, false);
        c.tf = c.go.transform;
        c.brakeLamps = lamps;
        c.go.SetActive(false);
        return c;
    }

    void Deactivate(SignalTrafficCar c)
    {
        c.active = false;
        if (c.go != null) c.go.SetActive(false);
    }

    Vector3 WorldPos(int dir, int line, float axisPos)
    {
        Vector3 p = SignalCityGrid.IsEW(dir) ? new Vector3(axisPos, 0f, grid.coords[line]) : new Vector3(grid.coords[line], 0f, axisPos);
        return p + grid.LaneOffsetVec(dir);
    }

    bool LaneClear(int dir, int line, float axisPos, float radius, SignalTrafficCar except)
    {
        foreach (var o in Cars)
        {
            if (!o.active || o == except || o.dir != dir || o.line != line) continue;
            if (Mathf.Abs(o.axisPos - axisPos) < radius) return false;
        }
        return true;
    }

    bool PlayerFar(Vector3 p, float dist)
    {
        return Player == null || SignalPhysics.FlatDistance(Player.position, p) > dist;
    }

    void Place(SignalTrafficCar c, int dir, int line, float axisPos, float speed)
    {
        c.dir = dir; c.line = line; c.axisPos = axisPos; c.speed = speed;
        c.active = true;
        c.runRedNode = new Vector2Int(-99, -99);
        c.decidedNode = new Vector2Int(-99, -99);
        c.runnerUntil = -1f;
        c.holdUntil = 0f;
        c.go.SetActive(true);
        UpdateTransform(c);
    }

    bool TryPlaceRandom(SignalTrafficCar c)
    {
        float lim = grid.RoadEnd - 6f;
        for (int attempt = 0; attempt < 25; attempt++)
        {
            int dir = rng.Next(4);
            int line = rng.Next(grid.count);
            float a = Mathf.Lerp(-lim, lim, (float)rng.NextDouble());
            Vector3 p = WorldPos(dir, line, a);
            if (!LaneClear(dir, line, a, 14f, c) || !PlayerFar(p, 30f)) continue;
            // avoid starting inside an intersection box
            bool inBox = false;
            for (int k = 0; k < grid.count && !inBox; k++)
                if (Mathf.Abs(a - grid.coords[k]) < grid.stopLineOffset + 1f) inBox = true;
            if (inBox) continue;
            Place(c, dir, line, a, c.cruise * 0.7f);
            return true;
        }
        Deactivate(c);
        return false;
    }

    bool TryRespawnAtStart(SignalTrafficCar c)
    {
        int dir = rng.Next(4);
        int line = rng.Next(grid.count);
        float sign = (dir == 0 || dir == 2) ? 1f : -1f;
        float a = -sign * (grid.RoadEnd - 3f);
        Vector3 p = WorldPos(dir, line, a);
        if (!LaneClear(dir, line, a, 16f, c) || !PlayerFar(p, 35f)) return false;
        Place(c, dir, line, a, c.cruise * 0.8f);
        return true;
    }

    public void ClearAround(Vector3 p, float radius)
    {
        foreach (var c in Cars)
            if (c.active && SignalPhysics.FlatDistance(c.Position, p) < radius) Deactivate(c);
    }

    // Places a car on the crossing road so that it runs the red through 'node'. Returns null if no room.
    public SignalTrafficCar SpawnRunner(Vector2Int node, int dir, float distFromCentre, float speed)
    {
        SignalTrafficCar pick = null;
        for (int i = 0; i < desiredCount && i < Cars.Count; i++)
            if (!Cars[i].active) { pick = Cars[i]; break; }
        if (pick == null)
        {
            float best = 0f;
            for (int i = 0; i < desiredCount && i < Cars.Count; i++)
            {
                float d = Player == null ? 999f : SignalPhysics.FlatDistance(Cars[i].Position, Player.position);
                if (d > 90f && d > best) { best = d; pick = Cars[i]; }
            }
        }
        if (pick == null) return null;

        bool ew = SignalCityGrid.IsEW(dir);
        int line = ew ? node.y : node.x;
        float sign = (dir == 0 || dir == 2) ? 1f : -1f;
        Vector3 np = grid.NodePos(node);
        float a = (ew ? np.x : np.z) - sign * distFromCentre;
        if (!LaneClear(dir, line, a, 14f, pick)) return null;
        // nothing queued between the spawn point and the intersection
        foreach (var o in Cars)
        {
            if (!o.active || o == pick || o.dir != dir || o.line != line) continue;
            float rel = sign * (o.axisPos - a);
            if (rel > 0f && rel < distFromCentre + 4f) return null;
        }
        Place(pick, dir, line, a, speed);
        pick.cruise = speed;
        pick.runRedNode = node;
        pick.decidedNode = node;
        pick.runnerUntil = Time.time + 8f;
        return pick;
    }

    public int CountCrossTrafficNear(Vector2Int node, int playerDir, float range)
    {
        Vector3 np = grid.NodePos(node);
        bool playerEW = SignalCityGrid.IsEW(playerDir);
        int n = 0;
        foreach (var c in Cars)
        {
            if (!c.active || c.IsEW == playerEW || c.speed < 2f) continue;
            if (SignalPhysics.FlatDistance(c.Position, np) > range) continue;
            if (Vector3.Dot(np - c.Position, c.Forward) > -3f) n++;
        }
        return n;
    }

    bool NextStop(SignalTrafficCar c, out Vector2Int node, out float dist)
    {
        dist = float.MaxValue;
        node = new Vector2Int(-1, -1);
        bool found = false;
        for (int k = 0; k < grid.count; k++)
        {
            float d = c.Sign * (grid.coords[k] - c.axisPos) - grid.stopLineOffset;
            if (d > -0.05f && d < dist)
            {
                dist = d;
                node = c.IsEW ? new Vector2Int(k, c.line) : new Vector2Int(c.line, k);
                found = true;
            }
        }
        return found;
    }

    bool EmergencyNear(Vector2Int node, int dir)
    {
        foreach (var e in Emergency)
        {
            if (e == null || !e.IsActive || e.node != node) continue;
            if (SignalCityGrid.IsEW(e.dir) == SignalCityGrid.IsEW(dir)) continue;
            if (e.Approaching(60f)) return true;
        }
        return false;
    }

    void Update()
    {
        if (grid == null) return;
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        float now = Time.time;

        for (int i = 0; i < Cars.Count; i++)
        {
            var c = Cars[i];
            if (i >= desiredCount) continue;
            if (!c.active) { TryRespawnAtStart(c); continue; }

            Vector3 pos = c.Position;
            Vector3 f = c.Forward;
            Vector3 r = SignalCityGrid.RightOf(f);
            float gap = float.MaxValue;

            // --- signals
            Vector2Int node; float distStop;
            if (NextStop(c, out node, out distStop) && distStop < 70f)
            {
                var light = lights != null ? lights.Get(node, c.dir) : null;
                bool mustStop = false;
                if (light != null && node != c.runRedNode)
                {
                    if (light.State == TrafficLightState.Red)
                    {
                        if (node != c.decidedNode)
                        {
                            c.decidedNode = node;
                            if (distStop < 22f && distStop > 3f && c.speed > 6f && light.StateElapsed < 1.2f &&
                                rng.NextDouble() < aggression * 0.4f)
                            {
                                c.runRedNode = node;
                                c.runnerUntil = now + 6f;
                                if (OnCarRunsRed != null) OnCarRunsRed(c, node, distStop);
                            }
                        }
                        if (node != c.runRedNode) mustStop = true;
                    }
                    else
                    {
                        if (c.decidedNode == node) c.decidedNode = new Vector2Int(-99, -99);
                        if (light.State == TrafficLightState.Amber)
                        {
                            float stopDist = c.speed * c.speed / (2f * 4f);
                            if (distStop > stopDist + 2f) mustStop = true;
                        }
                    }
                }
                if (!mustStop && distStop > 0.5f && EmergencyNear(node, c.dir)) mustStop = true;
                if (mustStop) gap = Mathf.Min(gap, distStop);
            }

            // --- other cars
            foreach (var o in Cars)
            {
                if (o == c || !o.active) continue;
                Vector3 rel = o.Position - pos;
                float fwd = Vector3.Dot(rel, f);
                if (fwd <= 0f || fwd > 45f) continue;
                if (o.dir == c.dir && o.line == c.line) gap = Mathf.Min(gap, fwd - CarLength - 1.5f);
                else if (fwd < 14f && Mathf.Abs(Vector3.Dot(rel, r)) < 2.4f) gap = Mathf.Min(gap, fwd - 3.2f);
            }

            // --- player
            if (Player != null)
            {
                Vector3 rel = Player.position - pos; rel.y = 0f;
                float fwd = Vector3.Dot(rel, f);
                float lat = Mathf.Abs(Vector3.Dot(rel, r));
                if (fwd > 0f && fwd < 45f && lat < 2.3f)
                {
                    bool aligned = Mathf.Abs(Vector3.Dot(Player.forward, f)) > 0.6f;
                    if (aligned) gap = Mathf.Min(gap, fwd - CarLength - 1f);
                    else if (fwd < 9f) gap = Mathf.Min(gap, fwd - 3f); // late reaction to a car crossing in front
                }
            }

            // --- pedestrians
            foreach (var p in Pedestrians)
            {
                if (p == null || !p.OnRoad) continue;
                Vector3 rel = p.transform.position - pos;
                float fwd = Vector3.Dot(rel, f);
                if (fwd > 0f && fwd < 35f && Mathf.Abs(Vector3.Dot(rel, r)) < 2.8f) gap = Mathf.Min(gap, fwd - 3.5f);
            }

            // --- emergency vehicles directly ahead
            foreach (var e in Emergency)
            {
                if (e == null || !e.IsActive) continue;
                Vector3 rel = e.transform.position - pos;
                float fwd = Vector3.Dot(rel, f);
                if (fwd > 0f && fwd < 30f && Mathf.Abs(Vector3.Dot(rel, r)) < 2.6f) gap = Mathf.Min(gap, fwd - 5f);
            }

            float target = now < c.holdUntil ? 0f : c.cruise;
            if (gap < float.MaxValue)
            {
                float g = gap - 0.5f;
                float vStop = g <= 0f ? 0f : Mathf.Sqrt(2f * 5f * g);
                target = Mathf.Min(target, vStop);
            }
            float prev = c.speed;
            if (target > c.speed) c.speed = Mathf.Min(target, c.speed + 2.6f * dt);
            else c.speed = Mathf.Max(target, c.speed - 9f * dt);
            c.axisPos += c.Sign * c.speed * dt;

            SetBrake(c, c.speed < prev - 0.01f || c.speed < 0.3f);

            if (c.Sign * c.axisPos > grid.RoadEnd - 2f) Deactivate(c);
            else UpdateTransform(c);
        }
    }

    void UpdateTransform(SignalTrafficCar c)
    {
        c.Position = WorldPos(c.dir, c.line, c.axisPos);
        c.tf.position = c.Position;
        c.tf.rotation = Quaternion.Euler(0f, SignalCityGrid.YawOf(c.dir), 0f);
    }

    static void SetBrake(SignalTrafficCar c, bool on)
    {
        if (c.brakeOn == on || c.brakeLamps == null) return;
        c.brakeOn = on;
        var m = on ? SignalPrims.BrakeOn : SignalPrims.BrakeOff;
        foreach (var l in c.brakeLamps) if (l != null) l.sharedMaterial = m;
    }
}
