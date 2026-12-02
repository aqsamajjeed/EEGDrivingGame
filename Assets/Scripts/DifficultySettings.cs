using System.Globalization;
using UnityEngine;

public enum DifficultyLevel { Easy, Medium, Hard, Custom }

/// <summary>
/// Every tunable difficulty parameter in one place.
/// The future adaptive system only has to produce one of these and call
/// GameManager.Instance.ApplyDifficulty(newSettings, "reason").
/// </summary>
[System.Serializable]
public class DifficultySettings
{
    public string label = "Medium";

    [Header("Traffic density")]
    [Tooltip("Average seconds between new traffic cars. Lower = denser traffic.")]
    public float spawnInterval = 1.2f;
    [Tooltip("Maximum number of traffic cars alive at once.")]
    public int maxCars = 28;
    [Range(0f, 1f), Tooltip("Chance that a second car spawns side-by-side in the next lane (blocks adjacent lanes).")]
    public float sideBySideChance = 0.3f;

    [Header("Traffic behaviour")]
    public float trafficSpeedMin = 60f;
    public float trafficSpeedMax = 90f;
    [Range(0f, 0.5f), Tooltip("Chance per second that a nearby traffic car changes lane (it flashes its indicator first). 0 = never.")]
    public float trafficLaneChangeChance = 0.15f;
    [Tooltip("Seconds the indicator flashes before a car moves over (warning time). Shorter = harder.")]
    public float trafficSignalTime = 1.2f;
    [Range(0f, 1f), Tooltip("When a car ahead of the player changes lane, chance it deliberately moves INTO the player's lane (cut-in).")]
    public float trafficCutInBias = 0.35f;

    [Header("Mission")]
    [Tooltip("Seconds allowed to reach the checkpoint.")]
    public float timeLimit = 70f;
    [Tooltip("Metres from the start line to the checkpoint.")]
    public float checkpointDistance = 2000f;
    public int requiredOvertakes = 22;
    [Tooltip("Mission fails as soon as collisions go ABOVE this number.")]
    public int maxCollisions = 3;

    [Header("Overtake speed (km/h)")]
    [Tooltip("An overtake only COUNTS if the player is driving at least this fast at the moment of passing.")]
    public float minOvertakeSpeed = 115f;

    public DifficultySettings Clone() => (DifficultySettings)MemberwiseClone();

    public static DifficultySettings Preset(DifficultyLevel level)
    {
        switch (level)
        {
            case DifficultyLevel.Easy:
                return new DifficultySettings
                {
                    label = "Easy",
                    spawnInterval = 1.8f, maxCars = 18, sideBySideChance = 0.15f,
                    trafficSpeedMin = 55f, trafficSpeedMax = 75f,
                    trafficLaneChangeChance = 0.06f, trafficSignalTime = 1.6f, trafficCutInBias = 0.15f,
                    timeLimit = 90f, requiredOvertakes = 12, maxCollisions = 4,
                    minOvertakeSpeed = 95f
                };
            case DifficultyLevel.Hard:
                return new DifficultySettings
                {
                    label = "Hard",
                    spawnInterval = 0.8f, maxCars = 38, sideBySideChance = 0.45f,
                    trafficSpeedMin = 70f, trafficSpeedMax = 100f,
                    trafficLaneChangeChance = 0.25f, trafficSignalTime = 0.9f, trafficCutInBias = 0.55f,
                    timeLimit = 60f, requiredOvertakes = 30, maxCollisions = 2,
                    minOvertakeSpeed = 130f
                };
            default:
                return new DifficultySettings(); // Medium = the defaults above
        }
    }

    public const string CsvHeader =
        "difficulty,spawn_interval,max_cars,side_by_side_chance,traffic_speed_min,traffic_speed_max,traffic_lane_change_chance,traffic_signal_time,traffic_cut_in_bias," +
        "time_limit,checkpoint_distance,required_overtakes,max_collisions," +
        "min_overtake_speed";

    public string ToCsv()
    {
        return string.Join(",",
            (label ?? "").Replace(",", " "), F(spawnInterval), maxCars.ToString(CultureInfo.InvariantCulture),
            F(sideBySideChance), F(trafficSpeedMin), F(trafficSpeedMax), F(trafficLaneChangeChance), F(trafficSignalTime), F(trafficCutInBias),
            F(timeLimit), F(checkpointDistance), requiredOvertakes.ToString(CultureInfo.InvariantCulture),
            maxCollisions.ToString(CultureInfo.InvariantCulture),
            F(minOvertakeSpeed));
    }

    /// <summary>"spawn_interval=1.4;max_cars=25;..." — used in event logs.</summary>
    public string ToKeyValue()
    {
        string[] keys = CsvHeader.Split(',');
        string[] vals = ToCsv().Split(',');
        var parts = new string[keys.Length];
        for (int i = 0; i < keys.Length; i++)
            parts[i] = keys[i] + "=" + (i < vals.Length ? vals[i] : "");
        return string.Join(";", parts);
    }

    static string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);
}