using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Spawns traffic ahead of the player using the CURRENT difficulty settings,
/// so changing GameManager.Settings at runtime immediately changes upcoming traffic.
/// Always leaves at least one lane open so the road is never fully blocked.
/// </summary>
public class TrafficSpawner : MonoBehaviour
{
    [Tooltip("New cars appear this far ahead of the player (metres)")]
    public float spawnAheadMin = 230f;
    public float spawnAheadMax = 300f;
    [Tooltip("Minimum gap between two vehicles in the same lane when spawning")]
    public float minGapSameLane = 22f;
    public float despawnBehind = 60f;
    [Range(0f, 1f)] public float truckChance = 0.15f;

    public bool Spawning { get; set; }
    public int Count => cars.Count;
    public PlayerCarController Player { get; private set; }
    public IReadOnlyList<TrafficCar> Cars => cars;

    readonly List<TrafficCar> cars = new List<TrafficCar>();
    HighwayLevelBuilder level;
    System.Random rng = new System.Random();
    float nextSpawnTime;
    int nextId;

    public void Initialize(HighwayLevelBuilder lvl, PlayerCarController player)
    {
        level = lvl;
        Player = player;
    }

    public void SetSeed(int seed)
    {
        rng = new System.Random(seed);
        nextId = 0;
    }

    public RoadPath Path => level.Path;
    public int LaneCount => level != null ? level.laneCount : 3;
    public float LaneX(int lane) => level.LaneCenterX(lane);
    /// <summary>Random number 0..1 from the seeded generator (keeps traffic reproducible with a fixed seed).</summary>
    public float NextRandom() => (float)rng.NextDouble();

    /// <summary>
    /// Is it fair and safe for this traffic car to move into targetLane now?
    /// Never sideswipes the player, never cuts in so close the player can't react,
    /// never blocks every lane.
    /// </summary>
    public bool CanChangeLane(TrafficCar car, int targetLane)
    {
        if (level == null || targetLane < 0 || targetLane >= level.laneCount) return false;

        // Room in the target lane among other traffic
        foreach (var c in cars)
        {
            if (c == null || c == car) continue;
            if (c.Lane == targetLane && Mathf.Abs(c.Z - car.Z) < 14f + (c.Length + car.Length) * 0.5f) return false;
        }

        // Fair to the player
        if (Player != null)
        {
            Vector3 pp = Player.RoadPos;
            if (Mathf.Abs(pp.x - level.LaneCenterX(targetLane)) < level.laneWidth * 0.75f)
            {
                float gapAhead = car.Z - pp.z; // >0: traffic car is ahead of the player
                float closing = Mathf.Max(0f, Player.SpeedMs - car.SpeedMs);
                if (gapAhead > -10f && gapAhead < 9f + closing * 1.3f) return false;
            }
        }

        // Keep at least one lane open near this car (old + new lane both count as blocked while moving)
        const float window = 18f;
        int blocked = 0;
        for (int lane = 0; lane < level.laneCount; lane++)
        {
            bool isBlocked = lane == targetLane || lane == car.Lane;
            if (!isBlocked)
            {
                foreach (var c in cars)
                {
                    if (c != null && c != car && c.Lane == lane && Mathf.Abs(c.Z - car.Z) < window + c.Length * 0.5f)
                    { isBlocked = true; break; }
                }
            }
            if (isBlocked) blocked++;
        }
        return blocked < level.laneCount;
    }

    float Range(float a, float b) => a + (float)rng.NextDouble() * (b - a);
    float Value => (float)rng.NextDouble();

    void Update()
    {
        if (level == null || Player == null) return;
        float pz = Player.RoadS;

        for (int i = cars.Count - 1; i >= 0; i--)
        {
            var c = cars[i];
            if (c == null) { cars.RemoveAt(i); continue; }
            if (c.Z < pz - despawnBehind || c.Z > level.RoadEndZ)
            {
                Destroy(c.gameObject);
                cars.RemoveAt(i);
            }
        }

        var gm = GameManager.Instance;
        if (!Spawning || gm == null) return;

        if (Time.time >= nextSpawnTime)
        {
            var s = gm.Settings;
            TrySpawnGroup(pz + Range(spawnAheadMin, spawnAheadMax), s);
            nextSpawnTime = Time.time + s.spawnInterval * Range(0.7f, 1.3f);
        }
    }

    /// <summary>Fills the road ahead at mission start so it isn't empty.</summary>
    public void Prepopulate(float fromZ, float toZ)
    {
        var gm = GameManager.Instance;
        if (gm == null) return;
        var s = gm.Settings;
        float spacing = Mathf.Max(12f, s.spawnInterval * 22f);
        for (float z = fromZ; z < toZ; z += spacing * Range(0.7f, 1.3f))
            TrySpawnGroup(z, s);
        nextSpawnTime = Time.time + s.spawnInterval;
    }

    public void Clear()
    {
        foreach (var c in cars)
            if (c != null) Destroy(c.gameObject);
        cars.Clear();
    }

    public TrafficCar FindCarAhead(TrafficCar me)
    {
        TrafficCar best = null;
        float bestDz = float.MaxValue;
        foreach (var c in cars)
        {
            if (c == null || c == me || c.Lane != me.Lane) continue;
            float dz = c.Z - me.Z;
            if (dz > 0f && dz < bestDz) { bestDz = dz; best = c; }
        }
        return best;
    }

    bool TrySpawnGroup(float z, DifficultySettings s)
    {
        var gm = GameManager.Instance;
        if (gm == null || cars.Count >= s.maxCars) return false;
        if (z > gm.MissionCheckpointZ + 150f || z > level.RoadEndZ - 20f) return false;

        int start = rng.Next(0, level.laneCount);
        for (int k = 0; k < level.laneCount; k++)
        {
            int lane = (start + k) % level.laneCount;
            if (!LaneFree(lane, z) || !LeavesALaneOpen(z, lane, -1)) continue;

            Spawn(lane, z, s);

            // Sometimes add a second vehicle side-by-side (blocks an adjacent lane)
            if (Value < s.sideBySideChance && cars.Count < s.maxCars)
            {
                int adj = Value < 0.5f ? lane - 1 : lane + 1;
                if (adj < 0 || adj >= level.laneCount) adj = lane + (lane == 0 ? 1 : -1);
                float z2 = z + Range(-3f, 3f);
                if (adj >= 0 && adj < level.laneCount && LaneFree(adj, z2) && LeavesALaneOpen(z2, adj, lane))
                    Spawn(adj, z2, s);
            }
            return true;
        }
        return false;
    }

    bool LaneFree(int lane, float z)
    {
        foreach (var c in cars)
        {
            if (c == null || c.Lane != lane) continue;
            if (Mathf.Abs(c.Z - z) < minGapSameLane + c.Length) return false;
        }
        // Never spawn on top of / right in front of the player
        Vector3 pp = Player.RoadPos;
        if (Mathf.Abs(pp.x - level.LaneCenterX(lane)) < 2.5f && Mathf.Abs(pp.z - z) < 20f) return false;
        return true;
    }

    /// <summary>True if, after adding a vehicle in newLane (and alsoLane), at least one lane near z is still empty.</summary>
    bool LeavesALaneOpen(float z, int newLane, int alsoLane)
    {
        const float window = 18f;
        int blocked = 0;
        for (int lane = 0; lane < level.laneCount; lane++)
        {
            bool isBlocked = lane == newLane || lane == alsoLane;
            if (!isBlocked)
            {
                foreach (var c in cars)
                {
                    if (c != null && c.Lane == lane && Mathf.Abs(c.Z - z) < window + c.Length * 0.5f)
                    { isBlocked = true; break; }
                }
            }
            if (isBlocked) blocked++;
        }
        return blocked < level.laneCount;
    }

    void Spawn(int lane, float z, DifficultySettings s)
    {
        bool truck = Value < truckChance;
        float kmh = truck
            ? Range(s.trafficSpeedMin, Mathf.Lerp(s.trafficSpeedMin, s.trafficSpeedMax, 0.4f))
            : Range(s.trafficSpeedMin, s.trafficSpeedMax);

        TrafficCar car = level.CreateTrafficCar(truck, rng.Next());
        car.Init(this, nextId++, lane, level.LaneCenterX(lane), z, kmh / 3.6f);
        cars.Add(car);
    }
}
