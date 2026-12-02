using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

/// <summary>
/// Writes gameplay data to CSV files, one folder per session:
///   events.csv   – every event (overtake, collision, lane change, ...) with timestamps
///   samples.csv  – continuous samples (default 10 Hz) incl. active difficulty settings
///   summary.csv  – one row per mission attempt
///   session_info.txt
/// Timestamps: unix_ms (UTC wall clock, for syncing with EEG recordings) and
/// session_time_s (monotonic, from a high-resolution Stopwatch).
/// </summary>
public class TelemetryLogger : MonoBehaviour
{
    public float sampleRateHz = 10f;

    public string SessionFolder { get; private set; } = "";
    public string SessionId { get; private set; } = "";
    public string ParticipantId { get; private set; } = "";
    public bool HasSession => eventsWriter != null;

    public long NowUnixMs => clock == null
        ? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
        : startUnixMs + clock.ElapsedMilliseconds;
    public double SessionSeconds => clock == null ? 0.0 : clock.Elapsed.TotalSeconds;

    static readonly CultureInfo IC = CultureInfo.InvariantCulture;

    StreamWriter eventsWriter, samplesWriter, summaryWriter;
    Stopwatch clock;
    long startUnixMs;
    float sampleTimer;
    readonly StringBuilder sb = new StringBuilder(512);

    const string EventsHeader =
        "unix_ms,utc_time,session_time_s,attempt,mission_time_s,phase,event,value,details," +
        "speed_kmh,lane,lateral_m,distance_m,overtakes,collisions,lane_changes,difficulty";

    const string SamplesHeaderStart =
        "unix_ms,session_time_s,attempt,mission_time_s,speed_kmh,above_min_speed,lane,lateral_m,distance_m,road_curvature_per_km," +
        "distance_to_checkpoint_m,time_remaining_s,overtakes,collisions,lane_changes,barrier_contacts," +
        "time_above_min_speed_frac,traffic_vehicles,";

    const string SummaryHeaderStart =
        "participant_id,session_id,attempt,mission_start_unix_ms,mission_end_unix_ms,outcome,outcome_code," +
        "reached_checkpoint,completion_time_s,mission_time_s,overtakes,required_overtakes,collisions,max_collisions," +
        "overtakes_too_slow,lane_changes,traffic_lane_changes,barrier_contacts,time_above_min_speed_frac,avg_speed_kmh," +
        "difficulty_changes,traffic_seed,";

    /// <summary>Starts a new session if none is open or the participant changed. Returns true if a new session started.</summary>
    public bool EnsureSession(string participant)
    {
        participant = Sanitize(participant);
        if (HasSession && participant == ParticipantId) return false;
        CloseSession();

        ParticipantId = participant;
        clock = Stopwatch.StartNew();
        startUnixMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        SessionId = participant + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", IC);
        SessionFolder = Path.Combine(Application.persistentDataPath, "Telemetry", SessionId);

        try
        {
            Directory.CreateDirectory(SessionFolder);
            eventsWriter = Open("events.csv", EventsHeader);
            samplesWriter = Open("samples.csv", SamplesHeaderStart + DifficultySettings.CsvHeader);
            summaryWriter = Open("summary.csv", SummaryHeaderStart + DifficultySettings.CsvHeader);

            File.WriteAllText(Path.Combine(SessionFolder, "session_info.txt"),
                "participant_id=" + ParticipantId + "\n" +
                "session_id=" + SessionId + "\n" +
                "session_start_unix_ms=" + startUnixMs + "\n" +
                "session_start_local=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff zzz", IC) + "\n" +
                "game=" + Application.productName + " " + Application.version + "\n" +
                "unity=" + Application.unityVersion + "\n" +
                "screen=" + Screen.width + "x" + Screen.height + "\n" +
                "sample_rate_hz=" + Fmt(sampleRateHz, 1) + "\n" +
                "note=unix_ms is UTC wall-clock time in milliseconds; use it to align with EEG recordings.\n");

            UnityEngine.Debug.Log("[Telemetry] Saving data to: " + SessionFolder);
        }
        catch (Exception e)
        {
            UnityEngine.Debug.LogError("[Telemetry] Could not create log files: " + e.Message);
            CloseSession();
            return false;
        }

        LogEvent("session_start", ParticipantId, "");
        return true;
    }

    StreamWriter Open(string file, string header)
    {
        var w = new StreamWriter(Path.Combine(SessionFolder, file), false, new UTF8Encoding(false)) { AutoFlush = true };
        w.WriteLine(header);
        return w;
    }

    void Update()
    {
        var gm = GameManager.Instance;
        if (samplesWriter == null || gm == null || gm.Phase != GamePhase.Playing) { sampleTimer = 0f; return; }

        float interval = 1f / Mathf.Max(1f, sampleRateHz);
        sampleTimer += Time.deltaTime;
        if (sampleTimer >= interval)
        {
            sampleTimer -= interval;
            if (sampleTimer > interval) sampleTimer = 0f;
            WriteSample(gm);
        }
    }

    public void LogEvent(string evt, string value, string details)
    {
        if (eventsWriter == null) return;
        var gm = GameManager.Instance;
        var p = gm != null ? gm.Player : null;
        long ms = NowUnixMs;

        sb.Clear();
        sb.Append(ms).Append(',')
          .Append(DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", IC)).Append(',')
          .Append(Fmt(SessionSeconds, 3)).Append(',')
          .Append(gm != null ? gm.Attempt : 0).Append(',')
          .Append(gm != null ? Fmt(gm.MissionTime, 3) : "").Append(',')
          .Append(gm != null ? gm.Phase.ToString() : "").Append(',')
          .Append(Esc(evt)).Append(',')
          .Append(Esc(value)).Append(',')
          .Append(Esc(details)).Append(',')
          .Append(p != null ? Fmt(p.SpeedKmh, 2) : "").Append(',')
          .Append(gm != null ? gm.CurrentLane : 0).Append(',')
          .Append(p != null ? Fmt(p.RoadD, 2) : "").Append(',')
          .Append(p != null ? Fmt(p.RoadS, 2) : "").Append(',')
          .Append(gm != null ? gm.Overtakes : 0).Append(',')
          .Append(gm != null ? gm.Collisions : 0).Append(',')
          .Append(gm != null ? gm.LaneChanges : 0).Append(',')
          .Append(gm != null && gm.Settings != null ? Esc(gm.Settings.label) : "");
        eventsWriter.WriteLine(sb.ToString());
    }

    void WriteSample(GameManager gm)
    {
        var p = gm.Player;
        sb.Clear();
        sb.Append(NowUnixMs).Append(',')
          .Append(Fmt(SessionSeconds, 3)).Append(',')
          .Append(gm.Attempt).Append(',')
          .Append(Fmt(gm.MissionTime, 3)).Append(',')
          .Append(Fmt(p.SpeedKmh, 2)).Append(',')
          .Append(gm.InTargetRange ? 1 : 0).Append(',')
          .Append(gm.CurrentLane).Append(',')
          .Append(Fmt(p.RoadD, 2)).Append(',')
          .Append(Fmt(p.RoadS, 2)).Append(',')
          .Append(Fmt(p.CurrentCurvature * 1000f, 3)).Append(',')
          .Append(Fmt(gm.DistanceToCheckpoint, 1)).Append(',')
          .Append(Fmt(gm.TimeRemaining, 2)).Append(',')
          .Append(gm.Overtakes).Append(',')
          .Append(gm.Collisions).Append(',')
          .Append(gm.LaneChanges).Append(',')
          .Append(gm.BarrierContacts).Append(',')
          .Append(Fmt(gm.SpeedCompliance, 3)).Append(',')
          .Append(gm.TrafficCount).Append(',')
          .Append(gm.Settings.ToCsv());
        samplesWriter.WriteLine(sb.ToString());
    }

    public void WriteSummary(GameManager gm)
    {
        if (summaryWriter == null) return;
        var s = gm.Settings;
        string outcome = gm.Success ? "success" : (gm.OutcomeCode == "aborted" ? "aborted" : "fail");

        sb.Clear();
        sb.Append(Esc(ParticipantId)).Append(',')
          .Append(Esc(SessionId)).Append(',')
          .Append(gm.Attempt).Append(',')
          .Append(gm.MissionStartUnixMs > 0 ? gm.MissionStartUnixMs.ToString(IC) : "").Append(',')
          .Append(NowUnixMs).Append(',')
          .Append(outcome).Append(',')
          .Append(Esc(gm.OutcomeCode)).Append(',')
          .Append(gm.ReachedCheckpoint ? 1 : 0).Append(',')
          .Append(gm.ReachedCheckpoint ? Fmt(gm.MissionTime, 3) : "").Append(',')
          .Append(Fmt(gm.MissionTime, 3)).Append(',')
          .Append(gm.Overtakes).Append(',')
          .Append(s.requiredOvertakes).Append(',')
          .Append(gm.Collisions).Append(',')
          .Append(s.maxCollisions).Append(',')
          .Append(gm.OvertakesTooSlow).Append(',')
          .Append(gm.LaneChanges).Append(',')
          .Append(gm.TrafficLaneChanges).Append(',')
          .Append(gm.BarrierContacts).Append(',')
          .Append(Fmt(gm.SpeedCompliance, 3)).Append(',')
          .Append(Fmt(gm.AverageSpeedKmh, 2)).Append(',')
          .Append(gm.DifficultyChanges).Append(',')
          .Append(gm.ActiveSeed).Append(',')
          .Append(s.ToCsv());
        summaryWriter.WriteLine(sb.ToString());
    }

    /// <summary>Deletes every saved telemetry session. Safe to call from the menu.</summary>
    public bool ClearAllData()
    {
        CloseSession();
        string root = Path.Combine(Application.persistentDataPath, "Telemetry");
        try
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
            SessionFolder = "";
            SessionId = "";
            ParticipantId = "";
            return true;
        }
        catch (Exception e)
        {
            UnityEngine.Debug.LogError("[Telemetry] Could not clear saved data: " + e.Message);
            return false;
        }
    }

    void CloseSession()
    {
        if (eventsWriter != null) LogEvent("session_end", "", "");
        eventsWriter?.Dispose(); eventsWriter = null;
        samplesWriter?.Dispose(); samplesWriter = null;
        summaryWriter?.Dispose(); summaryWriter = null;
    }

    void OnApplicationQuit() => CloseSession();
    void OnDestroy() => CloseSession();

    // ---------------------------------------------------------------- helpers

    public static string Fmt(double v, int decimals)
    {
        return v.ToString("F" + decimals, IC);
    }

    static string Esc(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        if (s.IndexOfAny(new[] { ',', '"', '\n', '\r' }) < 0) return s;
        return "\"" + s.Replace("\"", "\"\"") + "\"";
    }

    static string Sanitize(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return "anon";
        var b = new StringBuilder();
        foreach (char c in id.Trim())
            b.Append(char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_');
        return b.ToString();
    }
}
