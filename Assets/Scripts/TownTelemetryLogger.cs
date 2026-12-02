using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

public class TownTelemetryLogger : MonoBehaviour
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
    StreamWriter eventsWriter, samplesWriter;
    Stopwatch clock;
    long startUnixMs;
    float sampleTimer;
    readonly StringBuilder sb = new StringBuilder(512);

    const string EventsHeader =
        "unix_ms,utc_time,session_time_s,mission_time_s,phase,event,value,details," +
        "speed_kmh,pos_x,pos_z,heading,damage,delivered";
    const string SamplesHeader =
        "unix_ms,session_time_s,mission_time_s,speed_kmh,pos_x,pos_z,heading,damage,delivered,on_road";

    public bool EnsureSession(string participant)
    {
        participant = Sanitize(participant);
        if (HasSession && participant == ParticipantId) return false;
        CloseSession();

        ParticipantId = participant;
        clock = Stopwatch.StartNew();
        startUnixMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        SessionId = participant + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", IC);
        SessionFolder = Path.Combine(Application.persistentDataPath, "TownTelemetry", SessionId);

        try
        {
            Directory.CreateDirectory(SessionFolder);
            eventsWriter = Open("events.csv", EventsHeader);
            samplesWriter = Open("samples.csv", SamplesHeader);
            File.WriteAllText(Path.Combine(SessionFolder, "session_info.txt"),
                "participant_id=" + ParticipantId + "\n" +
                "session_id=" + SessionId + "\n" +
                "session_start_unix_ms=" + startUnixMs + "\n" +
                "session_start_local=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff zzz", IC) + "\n" +
                "game=Parcel Delivery 2\n" +
                "unity=" + Application.unityVersion + "\n" +
                "screen=" + Screen.width + "x" + Screen.height + "\n" +
                "sample_rate_hz=" + Fmt(sampleRateHz, 1) + "\n" +
                "note=unix_ms is UTC wall-clock time; align with EEG recordings.\n");
        }
        catch (Exception e)
        {
            UnityEngine.Debug.LogError("[TownTelemetry] Could not create log files: " + e.Message);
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
        var gm = TownMissionManager.Instance;
        if (samplesWriter == null || gm == null || gm.Phase != TownMissionManager.TownPhase.Playing)
        {
            sampleTimer = 0f;
            return;
        }

        float interval = 1f / Mathf.Max(1f, sampleRateHz);
        sampleTimer += Time.deltaTime;
        if (sampleTimer >= interval)
        {
            sampleTimer -= interval;
            if (sampleTimer > interval) sampleTimer = 0f;
            WriteSample();
        }
    }

    public void LogEvent(string evt, string value, string details)
    {
        if (eventsWriter == null) return;
        var gm = TownMissionManager.Instance;
        var car = gm != null ? gm.Player : null;
        long ms = NowUnixMs;

        sb.Clear();
        sb.Append(ms).Append(',')
          .Append(DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", IC)).Append(',')
          .Append(Fmt(SessionSeconds, 3)).Append(',')
          .Append(gm != null ? Fmt(gm.MissionTime, 3) : "").Append(',')
          .Append(gm != null ? gm.Phase.ToString() : "").Append(',')
          .Append(Esc(evt)).Append(',')
          .Append(Esc(value)).Append(',')
          .Append(Esc(details)).Append(',')
          .Append(car != null ? Fmt(car.SpeedKmh, 2) : "").Append(',')
          .Append(car != null ? Fmt(car.Position.x, 2) : "").Append(',')
          .Append(car != null ? Fmt(car.Position.z, 2) : "").Append(',')
          .Append(car != null ? Fmt(car.Heading, 1) : "").Append(',')
          .Append(gm != null ? Fmt(gm.DamageValue, 1) : "").Append(',')
          .Append(gm != null ? gm.Delivered.ToString(IC) : "");
        eventsWriter.WriteLine(sb.ToString());
    }

    void WriteSample()
    {
        var gm = TownMissionManager.Instance;
        var car = gm.Player;
        long ms = NowUnixMs;

        sb.Clear();
        sb.Append(ms).Append(',')
          .Append(Fmt(SessionSeconds, 3)).Append(',')
          .Append(Fmt(gm.MissionTime, 3)).Append(',')
          .Append(Fmt(car.SpeedKmh, 2)).Append(',')
          .Append(Fmt(car.Position.x, 2)).Append(',')
          .Append(Fmt(car.Position.z, 2)).Append(',')
          .Append(Fmt(car.Heading, 1)).Append(',')
          .Append(Fmt(gm.DamageValue, 1)).Append(',')
          .Append(gm.Delivered.ToString(IC)).Append(',')
          .Append(car.OnRoad ? "1" : "0");
        samplesWriter.WriteLine(sb.ToString());
    }

    public bool ClearAllData()
    {
        CloseSession();
        string root = Path.Combine(Application.persistentDataPath, "TownTelemetry");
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
            UnityEngine.Debug.LogError("[TownTelemetry] Could not clear saved data: " + e.Message);
            return false;
        }
    }

    public void OpenDataFolder()
    {
        if (!HasSession) return;
        Application.OpenURL("file:///" + SessionFolder.Replace('\\', '/'));
    }

    void CloseSession()
    {
        if (eventsWriter != null) LogEvent("session_end", "", "");
        eventsWriter?.Dispose(); eventsWriter = null;
        samplesWriter?.Dispose(); samplesWriter = null;
    }

    void OnApplicationQuit() => CloseSession();
    void OnDestroy() => CloseSession();

    public static string Fmt(double v, int decimals) => v.ToString("F" + decimals, IC);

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
