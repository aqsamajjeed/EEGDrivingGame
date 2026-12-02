using System.Globalization;
using UnityEngine;

// All Level 3 difficulty knobs in one place. Edit Preset(...) to tune Easy / Medium / Hard.
[System.Serializable]
public class SignalDifficultySettings
{
    public string label = "Medium";

    [Header("Route & time")]
    [Tooltip("Signalised intersections the player must cross")]
    public int intersections = 6;
    [Tooltip("Time limit = base + intersections x per-intersection (s)")]
    public float timeBase = 20f;
    public float timePerIntersection = 15f;

    [Header("Signals")]
    public float greenDuration = 9f;
    [Tooltip("Shorter amber = harder go/no-go decision")]
    public float amberDuration = 3f;
    [Tooltip("All directions red between phases (s)")]
    public float allRedDuration = 1.5f;
    [Range(0f, 1f)]
    [Tooltip("Chance the player's green turns amber just as they reach the decision zone")]
    public float amberTriggerChance = 0.5f;
    [Tooltip("How far ahead signals can be seen (sets the haze distance)")]
    public float lightVisibilityDistance = 100f;

    [Header("Penalties")]
    public float redPenaltySeconds = 8f;
    [Tooltip("Red-light violations allowed; one more fails the mission")]
    public int maxRedViolations = 2;
    [Tooltip("Collisions allowed; one more fails the mission")]
    public int maxCollisions = 3;
    public float collisionPenaltySeconds = 4f;
    public float emergencyPenaltySeconds = 6f;

    [Header("Hazards")]
    [Range(0f, 1f)] [Tooltip("Chance a pedestrian crosses on each road segment")]
    public float pedestrianFrequency = 0.4f;
    [Range(0f, 1f)] [Tooltip("Chance cross traffic runs its red just as your light turns green")]
    public float sideTrafficAggression = 0.35f;
    [Range(0f, 1f)] [Tooltip("Chance an emergency vehicle crosses at an intersection")]
    public float emergencyChance = 0.25f;
    public int trafficCars = 28;
    public float trafficSpeedKmh = 40f;

    public float TimeLimit => timeBase + intersections * timePerIntersection;

    public SignalDifficultySettings Clone() => (SignalDifficultySettings)MemberwiseClone();

    public static SignalDifficultySettings Preset(int level)
    {
        var s = new SignalDifficultySettings();
        switch (level)
        {
            case 0:
                s.label = "Easy";
                s.intersections = 4; s.timeBase = 25f; s.timePerIntersection = 18f;
                s.greenDuration = 10f; s.amberDuration = 4f; s.allRedDuration = 2f;
                s.amberTriggerChance = 0.35f; s.lightVisibilityDistance = 150f;
                s.redPenaltySeconds = 5f; s.maxRedViolations = 3; s.maxCollisions = 4;
                s.collisionPenaltySeconds = 3f; s.emergencyPenaltySeconds = 5f;
                s.pedestrianFrequency = 0.25f; s.sideTrafficAggression = 0.15f; s.emergencyChance = 0.15f;
                s.trafficCars = 18; s.trafficSpeedKmh = 35f;
                break;
            case 2:
                s.label = "Hard";
                s.intersections = 8; s.timeBase = 15f; s.timePerIntersection = 12.5f;
                s.greenDuration = 8f; s.amberDuration = 2f; s.allRedDuration = 1f;
                s.amberTriggerChance = 0.65f; s.lightVisibilityDistance = 65f;
                s.redPenaltySeconds = 12f; s.maxRedViolations = 1; s.maxCollisions = 2;
                s.collisionPenaltySeconds = 5f; s.emergencyPenaltySeconds = 8f;
                s.pedestrianFrequency = 0.55f; s.sideTrafficAggression = 0.55f; s.emergencyChance = 0.35f;
                s.trafficCars = 38; s.trafficSpeedKmh = 45f;
                break;
            default:
                s.label = level == 3 ? "Custom" : "Medium";
                break; // field defaults above are the Medium values
        }
        return s;
    }

    public const string CsvHeader =
        "set_label,set_intersections,set_time_limit_s,set_green_s,set_amber_s,set_allred_s,set_amber_trigger," +
        "set_visibility_m,set_red_penalty_s,set_max_red,set_max_collisions,set_ped_freq,set_side_aggr," +
        "set_ev_chance,set_traffic_cars,set_traffic_kmh";

    public string ToCsv()
    {
        var c = CultureInfo.InvariantCulture;
        return string.Join(",", new[]
        {
            (label ?? "").Replace(",", ";"), intersections.ToString(c), TimeLimit.ToString("0.0", c),
            greenDuration.ToString("0.00", c), amberDuration.ToString("0.00", c), allRedDuration.ToString("0.00", c),
            amberTriggerChance.ToString("0.00", c), lightVisibilityDistance.ToString("0", c),
            redPenaltySeconds.ToString("0.0", c), maxRedViolations.ToString(c), maxCollisions.ToString(c),
            pedestrianFrequency.ToString("0.00", c), sideTrafficAggression.ToString("0.00", c),
            emergencyChance.ToString("0.00", c), trafficCars.ToString(c), trafficSpeedKmh.ToString("0", c)
        });
    }
}
