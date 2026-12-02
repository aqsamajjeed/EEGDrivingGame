using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

// Level 3 data: <persistentDataPath>/Telemetry/Level3_TrafficLights/<participant>_<date>_<time>/
//   events.csv, samples.csv (10 Hz), summary.csv (one row per attempt), session_info.txt
// Every row starts with unix_ms (UTC wall clock, for EEG sync) and session_time_s (monotonic clock).
public class SignalTelemetryLogger : MonoBehaviour
{
    public const string EventsHeader =
        "unix_ms,session_time_s,attempt,mission_time_s,difficulty,event,target,details,speed_kmh,pos_x,pos_z";

    public bool HasSession { get; private set; }
    public string SessionId { get; private set; } = "";
    public string SessionFolder { get; private set; } = "";
    public string RootFolder => Path.Combine(Application.persistentDataPath, "Telemetry", "Level3_TrafficLights");

    StreamWriter events, samples, summary;
    string samplesHeader, summaryHeader, participant;
    readonly Stopwatch clock = new Stopwatch();
    float lastFlush;

    static readonly CultureInfo C = CultureInfo.InvariantCulture;

    public double SessionTime => clock.Elapsed.TotalSeconds;

    public void Configure(string samplesCsvHeader, string summaryCsvHeader)
    {
        samplesHeader = samplesCsvHeader;
        summaryHeader = summaryCsvHeader;
    }

    public void EnsureSession(string participantId)
    {
        string pid = Sanitize(string.IsNullOrEmpty(participantId) ? "P00" : participantId);
        if (HasSession && pid == participant) return;
        CloseSession();
        try
        {
            participant = pid;
            SessionId = pid + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", C);
            SessionFolder = Path.Combine(RootFolder, SessionId);
            Directory.CreateDirectory(SessionFolder);
            clock.Reset(); clock.Start();
            events = Open("events.csv", EventsHeader);
            samples = Open("samples.csv", "unix_ms,session_time_s," + samplesHeader);
            summary = Open("summary.csv", "unix_ms,session_time_s," + summaryHeader);
            File.WriteAllText(Path.Combine(SessionFolder, "session_info.txt"),
                "participant=" + pid + "\nlevel=3 traffic lights\nsession_start_local=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", C) +
                "\nsession_start_unix_ms=" + UnixMs() + "\nunity=" + Application.unityVersion + "\ngame_version=" + Application.version + "\n");
            HasSession = true;
            UnityEngine.Debug.Log("[Level3] Saving data to " + SessionFolder);
        }
        catch (Exception e)
        {
            UnityEngine.Debug.LogWarning("[Level3] Could not create data folder: " + e.Message);
            HasSession = false;
        }
    }

    StreamWriter Open(string file, string header)
    {
        var w = new StreamWriter(Path.Combine(SessionFolder, file), false, new UTF8Encoding(false));
        w.WriteLine(header);
        return w;
    }

    public static long UnixMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    string Prefix() => UnixMs().ToString(C) + "," + SessionTime.ToString("0.000", C);

    public void WriteEvent(int attempt, float missionTime, string difficulty, string evt, string target, string details,
                           float speedKmh, float x, float z)
    {
        if (events == null) return;
        events.WriteLine(Prefix() + "," + attempt.ToString(C) + "," + missionTime.ToString("0.000", C) + "," +
                         Sanitize(difficulty) + "," + Sanitize(evt) + "," + Sanitize(target) + "," +
                         (details ?? "").Replace(",", ";") + "," + speedKmh.ToString("0.0", C) + "," +
                         x.ToString("0.00", C) + "," + z.ToString("0.00", C));
        events.Flush();
    }

    public void WriteSample(string row)
    {
        if (samples == null) return;
        samples.WriteLine(Prefix() + "," + row);
        if (Time.realtimeSinceStartup - lastFlush > 1f) { samples.Flush(); lastFlush = Time.realtimeSinceStartup; }
    }

    public void WriteSummary(string row)
    {
        if (summary == null) return;
        summary.WriteLine(Prefix() + "," + row);
        summary.Flush();
        if (samples != null) samples.Flush();
    }

    public static string Sanitize(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var sb = new StringBuilder(s.Length);
        foreach (char ch in s)
            sb.Append(char.IsLetterOrDigit(ch) || ch == '_' || ch == '-' || ch == '.' ? ch : '_');
        return sb.ToString();
    }

    public void CloseSession()
    {
        try
        {
            if (events != null) { events.Flush(); events.Dispose(); }
            if (samples != null) { samples.Flush(); samples.Dispose(); }
            if (summary != null) { summary.Flush(); summary.Dispose(); }
        }
        catch (Exception) { }
        events = samples = summary = null;
        HasSession = false;
    }

    public void OpenDataFolder()
    {
        string path = HasSession ? SessionFolder : RootFolder;
        try
        {
            Directory.CreateDirectory(path);
            Application.OpenURL("file:///" + path.Replace("\\", "/"));
        }
        catch (Exception e) { UnityEngine.Debug.LogWarning("[Level3] " + e.Message); }
    }

    // Deletes all Level 3 data (not Level 1 / 2 data)
    public bool ClearAllData()
    {
        CloseSession();
        try
        {
            if (Directory.Exists(RootFolder)) Directory.Delete(RootFolder, true);
            return true;
        }
        catch (Exception e)
        {
            UnityEngine.Debug.LogWarning("[Level3] Could not clear data: " + e.Message);
            return false;
        }
    }

    void OnDestroy() { CloseSession(); }
    void OnApplicationQuit() { CloseSession(); }
}
