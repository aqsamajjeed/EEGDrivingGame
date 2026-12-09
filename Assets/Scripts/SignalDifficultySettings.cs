using System.Globalization;
using UnityEngine;

// All Level 3 difficulty knobs in one place. Edit Preset(...) to tune Easy / Medium / Hard.
[System.Serializable]
public class SignalDifficultySettings
{
    public string label = "Medium";

    [Header("Ambulance calls")]
    [Tooltip("Patients to bring to the hospital in one run")]
    public int calls = 2;
    [Tooltip("Patient condition lost per second while waiting for the ambulance (%)")]
    public float drainWaiting = 0.2f;
    [Tooltip("Patient condition lost per second while on board (%)")]
    public float drainOnBoard = 0.35f;
    [Tooltip("With the siren on, a red may be crossed at or below this speed (km/h)")]
    public float sirenMaxKmh = 20f;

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
    [Tooltip("Red-light violations allowed; one more fails the mission")]
    public int maxRedViolations = 2;
    [Tooltip("Collisions allowed; one more fails the mission")]
    public int maxCollisions = 3;

    [Header("Hazards")]
    [Range(0f, 1f)] [Tooltip("Chance a pedestrian crosses on each road segment")]
    public float pedestrianFrequency = 0.4f;
    [Range(0f, 1f)] [Tooltip("Chance cross traffic runs its red just as your light turns green")]
    public float sideTrafficAggression = 0.35f;
    [Range(0f, 1f)] [Tooltip("Chance a fire engine crosses at an intersection")]
    public float emergencyChance = 0.25f;
    public int trafficCars = 28;
    public float trafficSpeedKmh = 40f;

    public SignalDifficultySettings Clone() => (SignalDifficultySettings)MemberwiseClone();

    public static SignalDifficultySettings Preset(int level)
    {
        var s = new SignalDifficultySettings();
        switch (level)
        {
            case 0:
                s.label = "Easy";
                s.calls = 1; s.drainWaiting = 0.15f; s.drainOnBoard = 0.25f; s.sirenMaxKmh = 25f;
                s.greenDuration = 10f; s.amberDuration = 4f; s.allRedDuration = 2f;
                s.amberTriggerChance = 0.35f; s.lightVisibilityDistance = 150f;
                s.maxRedViolations = 3; s.maxCollisions = 4;
                s.pedestrianFrequency = 0.25f; s.sideTrafficAggression = 0.15f; s.emergencyChance = 0.15f;
                s.trafficCars = 18; s.trafficSpeedKmh = 35f;
                break;
            case 2:
                s.label = "Hard";
                s.calls = 3; s.drainWaiting = 0.3f; s.drainOnBoard = 0.5f; s.sirenMaxKmh = 15f;
                s.greenDuration = 8f; s.amberDuration = 2f; s.allRedDuration = 1f;
                s.amberTriggerChance = 0.65f; s.lightVisibilityDistance = 65f;
                s.maxRedViolations = 1; s.maxCollisions = 2;
                s.pedestrianFrequency = 0.55f; s.sideTrafficAggression = 0.55f; s.emergencyChance = 0.35f;
                s.trafficCars = 38; s.trafficSpeedKmh = 45f;
                break;
            default:
                s.label = "Medium";
                break; // field defaults above are the Medium values
        }
        return s;
    }

    public const string CsvHeader =
        "set_label,set_calls,set_drain_waiting,set_drain_onboard,set_siren_max_kmh,set_green_s,set_amber_s,set_allred_s,set_amber_trigger," +
        "set_visibility_m,set_max_red,set_max_collisions,set_ped_freq,set_side_aggr," +
        "set_ev_chance,set_traffic_cars,set_traffic_kmh";

    public string ToCsv()
    {
        var c = CultureInfo.InvariantCulture;
        return string.Join(",", new[]
        {
            (label ?? "").Replace(",", ";"), calls.ToString(c), drainWaiting.ToString("0.00", c), drainOnBoard.ToString("0.00", c),
            sirenMaxKmh.ToString("0", c),
            greenDuration.ToString("0.00", c), amberDuration.ToString("0.00", c), allRedDuration.ToString("0.00", c),
            amberTriggerChance.ToString("0.00", c), lightVisibilityDistance.ToString("0", c),
            maxRedViolations.ToString(c), maxCollisions.ToString(c),
            pedestrianFrequency.ToString("0.00", c), sideTrafficAggression.ToString("0.00", c),
            emergencyChance.ToString("0.00", c), trafficCars.ToString(c), trafficSpeedKmh.ToString("0", c)
        });
    }
}
