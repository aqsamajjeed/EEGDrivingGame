using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// All on-screen UI (menu, in-game HUD, results), drawn with Unity's
/// immediate-mode GUI so there is nothing to set up in the editor.
/// </summary>
public class HUD : MonoBehaviour
{
    const float H = 1080f; // UI is designed for 1080p and scaled to the real screen

    GUIStyle text, textSmall, textSmallCenter, textBigCenter, textHuge, speedStyle, speedUnitStyle, toastStyle, title, button, field, center;
    Texture2D panelTex, whiteTex;

    const int ToastPoolSize = 5;
    const float ToastLifetime = 1.6f;
    const float ToastRise = 64f;
    const float ToastRow = 60f;
    static readonly string[] Praise = { "+1 OVERTAKE", "NICE!", "GOOD!", "EXCELLENT!" };

    class Toast
    {
        public string Text;
        public float Start;
        public int Sequence;
        public bool Counted;
        public bool Active;
    }
    readonly Toast[] toasts = new Toast[ToastPoolSize];
    int nextToast, toastSequence, seenOvertakes = -1, seenSlowOvertakes = -1;
    bool showStats, confirmClear;
    float confirmClearUntil, clearStatusUntil;
    string clearStatus = "";

    void Awake()
    {
        for (int i = 0; i < toasts.Length; i++) toasts[i] = new Toast();
    }

    void EnsureStyles()
    {
        if (text != null) return;
        panelTex = MakeTex(new Color(0.05f, 0.06f, 0.08f, 0.78f));
        whiteTex = MakeTex(Color.white);

        text = new GUIStyle(GUI.skin.label) { fontSize = 28, richText = true, wordWrap = true };
        text.normal.textColor = Color.white;
        textSmall = new GUIStyle(text) { fontSize = 21 };
        textSmall.normal.textColor = new Color(0.82f, 0.86f, 0.92f);
        textSmallCenter = new GUIStyle(textSmall) { alignment = TextAnchor.MiddleCenter };
        center = new GUIStyle(text) { alignment = TextAnchor.MiddleCenter };
        textBigCenter = new GUIStyle(text) { fontSize = 56, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        textHuge = new GUIStyle(text) { fontSize = 160, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        speedStyle = new GUIStyle(text) { fontSize = 92, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        speedUnitStyle = new GUIStyle(textSmall) { alignment = TextAnchor.MiddleLeft };
        toastStyle = new GUIStyle(textBigCenter);
        title = new GUIStyle(text) { fontSize = 64, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        button = new GUIStyle(GUI.skin.button) { fontSize = 28, fontStyle = FontStyle.Bold };
        field = new GUIStyle(GUI.skin.textField) { fontSize = 28, alignment = TextAnchor.MiddleLeft };
    }

    static Texture2D MakeTex(Color c)
    {
        var t = new Texture2D(1, 1);
        t.SetPixel(0, 0, c);
        t.Apply();
        return t;
    }

    void Panel(Rect r) => GUI.DrawTexture(r, panelTex);

    void OnGUI()
    {
        var gm = GameManager.Instance;
        if (gm == null || gm.Player == null || gm.Settings == null) return;
        EnsureStyles();

        float s = Screen.height / H;
        GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
        float W = Screen.width / s;

        if (gm.Phase != GamePhase.Finished) showStats = false;
        if (gm.Phase != GamePhase.Menu) { confirmClear = false; clearStatus = ""; }

        switch (gm.Phase)
        {
            case GamePhase.Menu:
            case GamePhase.Welcome: DrawMenu(gm, W); break;
            case GamePhase.Countdown: DrawHud(gm, W); DrawCountdown(gm, W); break;
            case GamePhase.Playing: DrawHud(gm, W); break;
            case GamePhase.Finished: DrawHud(gm, W); DrawResults(gm, W); break;
        }
    }

    // ------------------------------------------------------------------ menu

    void DrawMenu(GameManager gm, float W)
    {
        if (gm.Phase == GamePhase.Welcome) { DrawWelcome(gm, W); return; }
        if (gm.showLevelDetail && gm.selectedMission == 0) { DrawLevel1Detail(gm, W); return; }
        DrawLevelSelect(gm, W);
    }

    void DrawWelcome(GameManager gm, float W)
    {
        float pw = 1000f, ph = 920f;
        Rect r = new Rect((W - pw) / 2f, (H - ph) / 2f, pw, ph);
        Panel(r);

        GUILayout.BeginArea(new Rect(r.x + 40f, r.y + 30f, pw - 80f, ph - 60f));
        GUILayout.Label("WELCOME", title);
        GUILayout.Space(50f);
        GUILayout.Label("EEG DRIVING GAME", textBigCenter);
        GUILayout.Space(16f);
        GUILayout.Label("Highway Overtake  •  Parcel Delivery  •  Traffic Lights", textSmallCenter);
        GUILayout.Space(70f);
        if (GUILayout.Button("CONTINUE   (Enter)", button, GUILayout.Height(80f))) gm.GoToMenu();
        GUILayout.EndArea();
    }

    void DrawLevelSelect(GameManager gm, float W)
    {
        float pw = 1000f, ph = 920f;
        Rect r = new Rect((W - pw) / 2f, (H - ph) / 2f, pw, ph);
        Panel(r);

        GUILayout.BeginArea(new Rect(r.x + 40f, r.y + 30f, pw - 80f, ph - 60f));
        GUILayout.Label("SELECT LEVEL", title);
        GUILayout.Space(24f);

        GUILayout.BeginHorizontal();
        GUILayout.Label("Participant ID", text, GUILayout.Width(240f));
        gm.participantId = GUILayout.TextField(gm.participantId ?? "", 24, field, GUILayout.Width(360f), GUILayout.Height(48f));
        GUILayout.EndHorizontal();
        GUILayout.Space(30f);

        if (GUILayout.Button("LEVEL 1 - HIGHWAY OVERTAKE", button, GUILayout.Height(80f))) { gm.selectedMission = 0; gm.showLevelDetail = true; }
        GUILayout.Space(16f);
        if (GUILayout.Button("LEVEL 2 - PARCEL DELIVERY", button, GUILayout.Height(80f))) SceneManager.LoadScene(1);
        GUILayout.Space(16f);
        if (GUILayout.Button("LEVEL 3 - TRAFFIC LIGHTS", button, GUILayout.Height(80f))) SceneManager.LoadScene(2);

        GUILayout.Space(34f);
        if (!confirmClear)
        {
            if (GUILayout.Button("Clear Data", button, GUILayout.Height(52f)))
            {
                confirmClear = true;
                confirmClearUntil = Time.realtimeSinceStartup + 4f;
            }
        }
        else if (GUILayout.Button("CONFIRM - delete all saved data", button, GUILayout.Height(52f)))
        {
            bool ok = gm.Telemetry != null && gm.Telemetry.ClearAllData();
            clearStatus = ok ? "Saved data cleared." : "Could not clear saved data.";
            clearStatusUntil = Time.realtimeSinceStartup + 3f;
            confirmClear = false;
        }
        if (Time.realtimeSinceStartup > confirmClearUntil) confirmClear = false;
        if (Time.realtimeSinceStartup < clearStatusUntil) GUILayout.Label(clearStatus, textSmall);
        GUILayout.EndArea();
    }

    void DrawLevel1Detail(GameManager gm, float W)
    {
        float pw = 1000f, ph = 920f;
        Rect r = new Rect((W - pw) / 2f, (H - ph) / 2f, pw, ph);
        Panel(r);

        GUILayout.BeginArea(new Rect(r.x + 40f, r.y + 30f, pw - 80f, ph - 60f));
        GUILayout.Label("LEVEL 1 - HIGHWAY OVERTAKE", title);
        GUILayout.Label("Overtake slower traffic, keep your speed inside the target range, avoid collisions and reach the checkpoint before time runs out.", textSmall);
        GUILayout.Space(20f);

        GUILayout.Label("Difficulty", text);
        int cur = (int)gm.selectedLevel;
        int sel = GUILayout.Toolbar(cur, new[] { "Easy", "Medium", "Hard", "Custom" }, button, GUILayout.Height(64f));
        if (sel != cur && sel >= 0) gm.selectedLevel = (DifficultyLevel)sel;
        if (gm.selectedLevel == DifficultyLevel.Custom) GUILayout.Label("Custom = the values under 'Custom Settings' on the Level object.", textSmall);

        var p = gm.PreviewSettings();
        GUILayout.Space(8f);
        GUILayout.Label(
            $"Time limit {p.timeLimit:0} s   |   Overtakes needed {p.requiredOvertakes}   |   Max collisions {p.maxCollisions}\n" +
            $"Overtakes only count at {p.minOvertakeSpeed:0}+ km/h (green speedometer)\n" +
            $"Traffic: a vehicle every ~{p.spawnInterval:0.0} s, {p.trafficSpeedMin:0}-{p.trafficSpeedMax:0} km/h, " +
            (p.trafficLaneChangeChance > 0f ? "cars CHANGE LANES (watch the orange indicators)" : "no lane changes"), textSmall);

        GUILayout.Space(26f);
        if (GUILayout.Button("BACK   (Esc)", button, GUILayout.Height(64f))) { gm.showLevelDetail = false; }
        GUILayout.Space(14f);
        if (GUILayout.Button("START   (Enter)", button, GUILayout.Height(80f))) gm.StartMission();
        GUILayout.Space(12f);
        GUILayout.Label("W / Up = accelerate     S / Down = brake     A / D or Left / Right = steer     Esc = back to menu", textSmall);
        GUILayout.EndArea();
    }

    // ------------------------------------------------------------- in-game

    void PushToast(string message, bool counted)
    {
        var t = toasts[nextToast];
        nextToast = (nextToast + 1) % toasts.Length;
        t.Text = message;
        t.Counted = counted;
        t.Start = Time.time;
        t.Sequence = ++toastSequence;
        t.Active = true;
    }

    void TrackOvertakes(GameManager gm)
    {
        if (gm.Phase != GamePhase.Playing) return;
        int over = gm.Overtakes, slow = gm.OvertakesTooSlow;
        if (seenOvertakes < 0 || over < seenOvertakes || slow < seenSlowOvertakes)
        {
            seenOvertakes = over;
            seenSlowOvertakes = slow;
            foreach (var t in toasts) t.Active = false;
            return;
        }
        for (int n = seenOvertakes + 1; n <= over; n++)
            PushToast(Praise[(n - 1) % Praise.Length], true);
        for (int n = seenSlowOvertakes + 1; n <= slow; n++)
            PushToast($"TOO SLOW - need {gm.Settings.minOvertakeSpeed:0}+ km/h", false);
        seenOvertakes = over;
        seenSlowOvertakes = slow;
    }

    void DrawToast(string message, float y, float W, float alpha, bool counted)
    {
        float tw = toastStyle.CalcSize(new GUIContent(message)).x;
        float pw = tw + 56f, ph = 78f;
        Rect panel = new Rect((W - pw) * 0.5f, y, pw, ph);
        Color accent = counted ? new Color(0.43f, 1f, 0.54f, alpha) : new Color(1f, 0.71f, 0.28f, alpha);
        Color old = GUI.color;
        GUI.color = new Color(0.05f, 0.06f, 0.08f, 0.82f * alpha);
        GUI.DrawTexture(panel, whiteTex);
        GUI.color = accent;
        GUI.DrawTexture(new Rect(panel.x, panel.y, 6f, ph), whiteTex);
        GUI.color = old;
        toastStyle.normal.textColor = accent;
        GUI.Label(new Rect(panel.x + 28f, panel.y, tw + 8f, ph), message, toastStyle);
    }

    void DrawOvertakes(GameManager gm, float W)
    {
        TrackOvertakes(gm);
        foreach (var t in toasts)
            if (t.Active && Time.time - t.Start >= ToastLifetime) t.Active = false;

        foreach (var t in toasts)
        {
            if (!t.Active) continue;
            float age = Time.time - t.Start;
            float k = Mathf.Clamp01(age / ToastLifetime);
            int newer = 0;
            foreach (var other in toasts)
                if (other.Active && other.Sequence > t.Sequence) newer++;
            float alpha = Mathf.Clamp01(Mathf.Min(age / 0.12f, (ToastLifetime - age) / 0.45f));
            float rise = ToastRise * (1f - (1f - k) * (1f - k));
            DrawToast(t.Text, H * 0.46f - newer * ToastRow - rise, W, alpha, t.Counted);
        }
    }

    void DrawHud(GameManager gm, float W)
    {
        var st = gm.Settings;

        // Objectives (top-left) - only what decides completion/failure
        Rect r = new Rect(30f, 30f, 380f, 164f);
        Panel(r);
        string timeCol = gm.TimeRemaining < 10f ? "#ff5a5a" : "#ffffff";
        string ovCol = gm.Overtakes >= st.requiredOvertakes ? "#6dff8a" : "#ffffff";
        string colCol = gm.Collisions >= st.maxCollisions ? "#ff5a5a" : "#ffffff";
        float x = r.x + 24f, y = r.y + 16f, w = r.width - 48f, labelW = 196f;
        GUI.Label(new Rect(x, y, labelW, 44f), "TIME", text);
        GUI.Label(new Rect(x + labelW, y, w - labelW, 44f), $"<color={timeCol}><b>{gm.TimeRemaining:0.0} s</b></color>", text); y += 44f;
        GUI.Label(new Rect(x, y, labelW, 44f), "OVERTAKES", text);
        GUI.Label(new Rect(x + labelW, y, w - labelW, 44f), $"<color={ovCol}><b>{gm.Overtakes} / {st.requiredOvertakes}</b></color>", text); y += 44f;
        GUI.Label(new Rect(x, y, labelW, 44f), "COLLISIONS", text);
        GUI.Label(new Rect(x + labelW, y, w - labelW, 44f), $"<color={colCol}><b>{gm.Collisions} / {st.maxCollisions}</b></color>", text);

        // Progress bar (top-centre)
        float bw = 600f;
        Rect bar = new Rect((W - bw) / 2f, 36f, bw, 16f);
        GUI.color = new Color(1f, 1f, 1f, 0.25f);
        GUI.DrawTexture(bar, whiteTex);
        GUI.color = new Color(1f, 0.82f, 0.2f);
        GUI.DrawTexture(new Rect(bar.x, bar.y, bw * gm.Progress01, bar.height), whiteTex);
        GUI.color = Color.white;
        GUI.Label(new Rect(bar.x, bar.y + 18f, bw, 30f), "CHECKPOINT", textSmallCenter);

        // Speedometer (bottom-centre)
        Rect sp = new Rect((W - 480f) / 2f, H - 230f, 480f, 200f);
        Panel(sp);
        string spCol = gm.InTargetRange ? "#6dff8a" : "#ffb347";
        string speedValue = gm.Player.SpeedKmh.ToString("0");
        float numW = speedStyle.CalcSize(new GUIContent(speedValue)).x;
        float unitW = speedUnitStyle.CalcSize(new GUIContent("km/h")).x;
        float rowW = numW + 12f + unitW;
        float rowX = sp.center.x - rowW * 0.5f;
        float rowY = sp.y + 4f;
        GUI.Label(new Rect(rowX, rowY, numW, 110f), $"<color={spCol}>{speedValue}</color>", speedStyle);
        GUI.Label(new Rect(rowX + numW + 12f, rowY + 60f, unitW, 40f), "km/h", speedUnitStyle);
        GUI.Label(new Rect(sp.x, sp.y + 110f, sp.width, 36f), $"overtake at {st.minOvertakeSpeed:0}+", textSmallCenter);
        string hint = gm.Player.SpeedKmh < st.minOvertakeSpeed ? "<color=#ffb347>too slow - overtakes won't count</color>"
                    : "<color=#6dff8a>overtakes count</color>";
        GUI.Label(new Rect(sp.x, sp.y + 146f, sp.width, 36f), hint, textSmallCenter);

        if (gm.Phase == GamePhase.Playing)
        {
            if (gm.Player.IsRecovering)
                GUI.Label(new Rect(0f, H * 0.28f, W, 90f), "<color=#ff5a5a>COLLISION!</color>", textBigCenter);
            if (gm.MissionTime < 0.9f)
                GUI.Label(new Rect(0f, H * 0.32f, W, 200f), "<color=#6dff8a>GO!</color>", textHuge);
            if (gm.debugHotkeys)
                GUI.Label(new Rect(W - 620f, H - 50f, 600f, 40f), $"F1 / F2 / F3 = live difficulty change (now: {st.label})", textSmall);
        }
    }

    void DrawCountdown(GameManager gm, float W)
    {
        int n = Mathf.Max(1, Mathf.CeilToInt(gm.CountdownLeft));
        GUI.Label(new Rect(0f, H * 0.32f, W, 200f), n.ToString(), textHuge);
    }

    // -------------------------------------------------------------- results

    void DrawResults(GameManager gm, float W)
    {
        var st = gm.Settings;
        float pw = 940f, ph = showStats ? 900f : 520f;
        Rect r = new Rect((W - pw) / 2f, (H - ph) / 2f, pw, ph);
        Panel(r);

        GUILayout.BeginArea(new Rect(r.x + 40f, r.y + 30f, pw - 80f, ph - 60f));
        string head = gm.Success ? "<color=#6dff8a>MISSION COMPLETE</color>"
                    : gm.OutcomeCode == "aborted" ? "MISSION ABORTED"
                    : "<color=#ff5a5a>MISSION FAILED</color>";
        GUILayout.Label(head, title);
        GUILayout.Space(8f);
        foreach (var m in gm.OutcomeMessages) GUILayout.Label(m, text);
        GUILayout.Space(16f);
        GUILayout.Label($"OVERTAKES   {gm.Overtakes} / {st.requiredOvertakes}" +
                        $"      TIME   {gm.MissionTime:0.0} / {st.timeLimit:0} s" +
                        $"      COLLISIONS   {gm.Collisions} / {st.maxCollisions}", text);

        if (showStats)
        {
            GUILayout.Space(18f);
            GUILayout.Label("STATS", text);
            GUILayout.Label(
                $"Overtakes too slow:  {gm.OvertakesTooSlow}\n" +
                $"Time at {st.minOvertakeSpeed:0}+ km/h:  {gm.SpeedCompliance * 100f:0}%\n" +
                $"Average speed:  {gm.AverageSpeedKmh:0} km/h\n" +
                $"Lane changes:  {gm.LaneChanges}     Barrier contacts:  {gm.BarrierContacts}\n" +
                $"Traffic lane changes:  {gm.TrafficLaneChanges}     Difficulty changes:  {gm.DifficultyChanges}\n" +
                $"Difficulty:  {st.label}     Attempt:  {gm.Attempt}     Checkpoint:  {(gm.ReachedCheckpoint ? "yes" : "no")}", textSmall);
            if (gm.Telemetry != null && gm.Telemetry.HasSession)
                GUILayout.Label("Session: " + gm.Telemetry.SessionId, textSmall);
        }

        GUILayout.FlexibleSpace();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Retry  (R)", button, GUILayout.Height(70f))) gm.StartMission();
        if (GUILayout.Button("Menu  (M)", button, GUILayout.Height(70f))) gm.GoToMenu();
        if (GUILayout.Button(showStats ? "Back" : "Stats", button, GUILayout.Height(70f))) showStats = !showStats;
        if (GUILayout.Button("Open data  (O)", button, GUILayout.Height(70f))) gm.OpenDataFolder();
        GUILayout.EndHorizontal();
        GUILayout.EndArea();
    }
}
