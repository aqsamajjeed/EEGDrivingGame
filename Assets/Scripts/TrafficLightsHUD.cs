using UnityEngine;
using UnityEngine.SceneManagement;

// Level 3 (Ambulance Run) UI: menu, in-game HUD (patient, signal repeater, minimap, turn instruction, warnings) and results.
// Everything is drawn in a virtual 1080-pixel-high canvas so it scales with the window.
public class TrafficLightsHUD : MonoBehaviour
{
    const float H = 1080f;

    GUIStyle label, value, small, smallCenter, bigCenter, huge, title, subtitle, button, field, speedStyle;
    Texture2D whiteTex, circleTex;
    bool showStats, confirmClear;
    float confirmClearUntil, clearStatusUntil;
    string clearStatus = "";

    static readonly Color PanelCol = new Color(0.05f, 0.06f, 0.08f, 0.82f);
    static readonly Color Accent = new Color(1f, 0.82f, 0.3f);

    void EnsureStyles()
    {
        if (label != null) return;
        whiteTex = new Texture2D(1, 1);
        whiteTex.SetPixel(0, 0, Color.white);
        whiteTex.Apply();
        circleTex = MakeCircle(64);

        label = new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold, richText = true, alignment = TextAnchor.MiddleLeft, wordWrap = false, clipping = TextClipping.Overflow };
        label.normal.textColor = new Color(0.72f, 0.78f, 0.86f);
        value = new GUIStyle(label) { fontSize = 28 };
        value.normal.textColor = Color.white;
        small = new GUIStyle(GUI.skin.label) { fontSize = 21, richText = true, wordWrap = true };
        small.normal.textColor = new Color(0.84f, 0.88f, 0.93f);
        smallCenter = new GUIStyle(small) { alignment = TextAnchor.MiddleCenter };
        bigCenter = new GUIStyle(GUI.skin.label) { fontSize = 46, fontStyle = FontStyle.Bold, richText = true, alignment = TextAnchor.MiddleCenter, wordWrap = false, clipping = TextClipping.Overflow };
        bigCenter.normal.textColor = Color.white;
        huge = new GUIStyle(bigCenter) { fontSize = 170 };
        title = new GUIStyle(bigCenter) { fontSize = 60 };
        subtitle = new GUIStyle(smallCenter) { fontSize = 26 };
        button = new GUIStyle(GUI.skin.button) { fontSize = 26, fontStyle = FontStyle.Bold };
        field = new GUIStyle(GUI.skin.textField) { fontSize = 26, alignment = TextAnchor.MiddleLeft };
        speedStyle = new GUIStyle(bigCenter) { fontSize = 64 };
    }

    static Texture2D MakeCircle(int n)
    {
        var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
        var px = new Color[n * n];
        float r = n * 0.5f;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = x + 0.5f - r, dy = y + 0.5f - r;
                float a = Mathf.Clamp01(r - Mathf.Sqrt(dx * dx + dy * dy));
                px[y * n + x] = new Color(1f, 1f, 1f, a);
            }
        t.SetPixels(px);
        t.Apply();
        return t;
    }

    void Box(Rect r, Color c)
    {
        var old = GUI.color;
        GUI.color = c;
        GUI.DrawTexture(r, whiteTex);
        GUI.color = old;
    }

    // rotate in the HUD's own (scaled) coordinates; GUIUtility.RotateAroundPivot ignores the scale and draws in the wrong place
    void Rotate(float angle, Vector2 pivot)
    {
        GUI.matrix = GUI.matrix * Matrix4x4.Translate(pivot) * Matrix4x4.Rotate(Quaternion.Euler(0f, 0f, angle)) * Matrix4x4.Translate(-pivot);
    }

    void Circle(Rect r, Color c)
    {
        var old = GUI.color;
        GUI.color = c;
        GUI.DrawTexture(r, circleTex);
        GUI.color = old;
    }

    void OnGUI()
    {
        var gm = TrafficLightsMissionManager.Instance;
        if (gm == null || gm.Player == null || gm.Settings == null) return;
        EnsureStyles();

        float s = Screen.height / H;
        GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
        float W = Screen.width / s;

        if (gm.CurrentPhase != TrafficLightsMissionManager.Phase.Finished) showStats = false;
        if (gm.CurrentPhase != TrafficLightsMissionManager.Phase.Menu) confirmClear = false;

        switch (gm.CurrentPhase)
        {
            case TrafficLightsMissionManager.Phase.Welcome:
            case TrafficLightsMissionManager.Phase.Menu: DrawMenu(gm, W); break;
            case TrafficLightsMissionManager.Phase.Countdown: DrawHud(gm, W); DrawCountdown(gm, W); break;
            case TrafficLightsMissionManager.Phase.Playing: DrawHud(gm, W); break;
            case TrafficLightsMissionManager.Phase.Finished: DrawResults(gm, W); break;
        }
    }

    // ------------------------------------------------------------------ menu

    void DrawMenu(TrafficLightsMissionManager gm, float W)
    {
        if (gm.CurrentPhase == TrafficLightsMissionManager.Phase.Welcome) { DrawWelcome(gm, W); return; }
        if (gm.showLevelDetail && gm.selectedMission == 2) { DrawLevel3Detail(gm, W); return; }
        DrawLevelSelect(gm, W);
    }

    void DrawWelcome(TrafficLightsMissionManager gm, float W) => WelcomeScreen.Draw(W, H, gm.GoToMenu);

    void DrawLevelSelect(TrafficLightsMissionManager gm, float W)
    {
        float pw = Mathf.Min(1100f, W - 40f), ph = 960f;
        Rect r = new Rect((W - pw) / 2f, (H - ph) / 2f, pw, ph);
        Box(r, PanelCol);

        GUILayout.BeginArea(new Rect(r.x + 40f, r.y + 26f, pw - 80f, ph - 52f));
        GUILayout.Label("SELECT LEVEL", title, GUILayout.Height(72f));
        GUILayout.Space(24f);

        GUILayout.BeginHorizontal();
        GUILayout.Label("Participant ID", value, GUILayout.Width(230f), GUILayout.Height(48f));
        gm.participantId = GUILayout.TextField(gm.participantId ?? "", 24, field, GUILayout.Width(360f), GUILayout.Height(48f));
        GUILayout.EndHorizontal();
        GUILayout.Space(26f);

        if (GUILayout.Button("LEVEL 1 - HIGHWAY", WelcomeScreen.LevelButtonSolid(0, button), GUILayout.Height(54f))) LoadLevel(0);
        GUILayout.Space(14f);
        if (GUILayout.Button("LEVEL 2 - PARCEL DELIVERY", WelcomeScreen.LevelButtonSolid(1, button), GUILayout.Height(54f))) LoadLevel(1);
        GUILayout.Space(14f);
        if (GUILayout.Button("LEVEL 3 - AMBULANCE RUN", WelcomeScreen.LevelButtonSolid(2, button), GUILayout.Height(54f))) { gm.selectedMission = 2; gm.showLevelDetail = true; }

        GUILayout.Space(26f);
        if (!confirmClear)
        {
            if (GUILayout.Button("Clear Level 3 data", WelcomeScreen.AccentButton(button), GUILayout.Height(54f)))
            {
                confirmClear = true;
                confirmClearUntil = Time.realtimeSinceStartup + 4f;
            }
        }
        else if (GUILayout.Button("CONFIRM delete", WelcomeScreen.AccentButton(button), GUILayout.Height(54f)))
        {
            bool ok = gm.Telemetry != null && gm.Telemetry.ClearAllData();
            clearStatus = ok ? "Level 3 data cleared." : "Could not clear the data.";
            clearStatusUntil = Time.realtimeSinceStartup + 3f;
            confirmClear = false;
        }
        if (Time.realtimeSinceStartup > confirmClearUntil) confirmClear = false;
        if (Time.realtimeSinceStartup < clearStatusUntil) GUILayout.Label(clearStatus, smallCenter);
        GUILayout.EndArea();
    }

    void DrawLevel3Detail(TrafficLightsMissionManager gm, float W)
    {
        float pw = Mathf.Min(1100f, W - 40f), ph = 960f;
        Rect r = new Rect((W - pw) / 2f, (H - ph) / 2f, pw, ph);
        Box(r, PanelCol);
        WelcomeScreen.LevelHeader(r, 2, 100f, "LEVEL 3 - AMBULANCE RUN");
        var lvlBtn = WelcomeScreen.LevelButton(2, button);
        var lvlGo = WelcomeScreen.LevelButtonSolid(2, button);

        GUILayout.BeginArea(new Rect(r.x + 40f, r.y + 26f, pw - 80f, ph - 52f));
        GUILayout.Space(94f); // title is drawn in the header band
        GUILayout.Label("You drive an ambulance. Find your own way to the crash site (red marker), stop in the yellow bay to pick up the patient, " +
            "then rush them to the hospital's red bay (green marker). The arrow at the bottom points the way. Get every patient there alive.\n" +
            "The patient's condition drops every second - and more with harsh braking, crashes, ignoring pedestrians and illegal reds.\n" +
            "<b>Siren off</b> (no patient): red = stop.   <b>Siren on</b> (patient on board): you may cross a red, but only slowly.\n" +
            "Give way to pedestrians and fire engines. Watch for cars running red lights.", small);
        GUILayout.Space(14f);

        GUILayout.Label("Difficulty", value, GUILayout.Height(40f));
        int cur = Mathf.Clamp(gm.difficultyIndex, 0, 2);
        int sel = GUILayout.Toolbar(cur, TrafficLightsMissionManager.DifficultyNames, lvlBtn, GUILayout.Height(60f));
        if (sel != cur && sel >= 0) gm.SelectDifficulty(sel);

        var st = gm.Settings;
        GUILayout.Space(8f);
        GUILayout.Label(
            "Patients <b>" + st.calls + "</b>     Condition loss <b>" + st.drainWaiting.ToString("0.00") + " / " + st.drainOnBoard.ToString("0.00") +
            " %/s</b> (waiting / on board)     Siren red limit <b>" + st.sirenMaxKmh.ToString("0") + " km/h</b>\n" +
            "Amber <b>" + st.amberDuration.ToString("0.0") + " s</b>     Signals visible <b>" + st.lightVisibilityDistance.ToString("0") + " m</b>     Reds allowed <b>" +
            st.maxRedViolations + "</b>     Collisions allowed <b>" + st.maxCollisions + "</b>     Traffic <b>" + st.trafficCars + "</b> cars\n" +
            "Pedestrians <b>" + Pct(st.pedestrianFrequency) + "</b>     Red-runners <b>" + Pct(st.sideTrafficAggression) +
            "</b>     Fire engines <b>" + Pct(st.emergencyChance) + "</b>     Surprise ambers <b>" + Pct(st.amberTriggerChance) + "</b>", small);

        GUILayout.Space(26f);
        if (GUILayout.Button("BACK   (Esc)", lvlBtn, GUILayout.Height(60f))) { gm.showLevelDetail = false; }
        GUILayout.Space(14f);
        if (GUILayout.Button("START   (Enter)", lvlGo, GUILayout.Height(76f))) gm.StartMission();
        GUILayout.Space(10f);
        GUILayout.Label("W / Up = accelerate     S / Down = brake / reverse     A / D or Left / Right = steer     Esc = back to menu", smallCenter);
        GUILayout.EndArea();
    }

    static string Pct(float v) => Mathf.RoundToInt(v * 100f) + "%";

    static void LoadLevel(int buildIndex)
    {
        WelcomeScreen.LoadLevel(buildIndex);
    }

    // ------------------------------------------------------------------ in-game HUD

    void DrawHud(TrafficLightsMissionManager gm, float W)
    {
        var st = gm.Settings;
        float rowH = 40f;
        Rect r = new Rect(24f, 24f, 470f, rowH * 6 + 24f);
        Box(r, PanelCol);
        float x = r.x + 20f, y = r.y + 12f, lw = 190f, vw = r.width - 40f - lw;

        float cond = gm.Condition;
        string condCol = cond < 25f ? "#ff5a5a" : cond < 50f ? "#ffb347" : "#6dff8a";
        Row(x, ref y, lw, vw, rowH, "PATIENT", "<color=" + condCol + ">" + cond.ToString("0") + " %</color>  <size=20>" +
            (gm.PatientOnBoard ? "on board" : "waiting") + "</size>");
        Box(new Rect(x, y - 4f, r.width - 40f, 8f), new Color(1f, 1f, 1f, 0.15f));
        Box(new Rect(x, y - 4f, (r.width - 40f) * cond / 100f, 8f), cond < 25f ? new Color(1f, 0.35f, 0.35f) : cond < 50f ? new Color(1f, 0.7f, 0.28f) : new Color(0.43f, 1f, 0.54f));
        Row(x, ref y, lw, vw, rowH, "CALL", Mathf.Min(gm.CallIndex + 1, st.calls) + " / " + st.calls);
        string task = !gm.HasSite ? "-" : (gm.PatientOnBoard ? "Hospital" : "Crash site") + "  <size=22>" + gm.DistToSite.ToString("0") + " m</size>";
        Row(x, ref y, lw, vw, rowH, "GO TO", "<color=#ffd166>" + task + "</color>");
        string redCol = gm.RedViolations > st.maxRedViolations - 1 && gm.RedViolations > 0 ? "#ff5a5a" : gm.RedViolations > 0 ? "#ffb347" : "#6dff8a";
        Row(x, ref y, lw, vw, rowH, "RED LIGHTS", "<color=" + redCol + ">" + gm.RedViolations + "</color>  <size=20>allowed " + st.maxRedViolations + "</size>");
        string colCol = gm.Collisions > 0 ? "#ffb347" : "#6dff8a";
        Row(x, ref y, lw, vw, rowH, "COLLISIONS", "<color=" + colCol + ">" + gm.Collisions + "</color>  <size=20>allowed " + st.maxCollisions + "</size>");
        Row(x, ref y, lw, vw, rowH, "SIREN", gm.PatientOnBoard ? "<color=#7fd4ff>ON</color>  <size=20>red: max " + st.sirenMaxKmh.ToString("0") + " km/h</size>" : "off");

        if (gm.SiteStopProgress > 0f)
        {
            Rect pr = new Rect(W * 0.5f - 250f, H * 0.62f, 500f, 64f);
            Box(pr, PanelCol);
            Box(new Rect(pr.x + 10f, pr.yMax - 16f, (pr.width - 20f) * gm.SiteStopProgress, 8f), Accent);
            GUI.Label(new Rect(pr.x, pr.y, pr.width, pr.height - 14f), gm.PatientOnBoard ? "Handing over the patient..." : "Loading the patient...", smallCenter);
        }

        // speed
        Rect sr = new Rect(24f, H - 130f, 240f, 106f);
        Box(sr, PanelCol);
        GUI.Label(new Rect(sr.x, sr.y + 4f, sr.width, 70f), Mathf.Abs(gm.Player.SpeedKmh).ToString("0"), speedStyle);
        GUI.Label(new Rect(sr.x, sr.y + 70f, sr.width, 30f), "km/h", smallCenter);

        DrawSignalRepeater(gm, W);
        DrawCompass(gm, W);
        DrawMinimap(gm, W);
        DrawInstruction(gm, W);
        DrawWarnings(gm, W);

        if (Time.time < gm.FlashUntil && !string.IsNullOrEmpty(gm.FlashText))
        {
            var old = bigCenter.normal.textColor;
            bigCenter.normal.textColor = gm.FlashColor;
            Rect fr = new Rect(W * 0.5f - 420f, H * 0.36f, 840f, 70f);
            Box(fr, new Color(0f, 0f, 0f, 0.55f));
            GUI.Label(fr, gm.FlashText, bigCenter);
            bigCenter.normal.textColor = old;
        }
    }

    void Row(float x, ref float y, float lw, float vw, float h, string name, string val)
    {
        GUI.Label(new Rect(x, y, lw, h), name, label);
        GUI.Label(new Rect(x + lw, y, vw, h), val, value);
        y += h;
    }

    // Repeats the light you are approaching, only once it is within the visibility distance
    void DrawSignalRepeater(TrafficLightsMissionManager gm, float W)
    {
        if (!gm.HasApproach || gm.ApproachLight == null) return;
        if (gm.DistToStopLine > gm.Settings.lightVisibilityDistance) return;
        var st = gm.ApproachLight.State;

        float lamp = 46f, pad = 10f;
        float hw = lamp + pad * 2f, hh = lamp * 3f + pad * 4f;
        Rect housing = new Rect(W * 0.5f - hw * 0.5f, 22f, hw, hh);
        Box(new Rect(housing.x - 3f, housing.y - 3f, housing.width + 6f, housing.height + 6f), new Color(0.6f, 0.6f, 0.6f, 0.5f));
        Box(housing, new Color(0.04f, 0.04f, 0.05f, 0.95f));
        Circle(new Rect(housing.x + pad, housing.y + pad, lamp, lamp), st == TrafficLightState.Red ? new Color(1f, 0.15f, 0.1f) : new Color(0.25f, 0.06f, 0.06f));
        Circle(new Rect(housing.x + pad, housing.y + pad * 2f + lamp, lamp, lamp), st == TrafficLightState.Amber ? new Color(1f, 0.7f, 0.1f) : new Color(0.25f, 0.17f, 0.04f));
        Circle(new Rect(housing.x + pad, housing.y + pad * 3f + lamp * 2f, lamp, lamp), st == TrafficLightState.Green ? new Color(0.2f, 1f, 0.4f) : new Color(0.05f, 0.2f, 0.08f));

        GUI.Label(new Rect(W * 0.5f - 150f, housing.yMax + 6f, 300f, 30f), gm.DistToStopLine.ToString("0") + " m to stop line", smallCenter);
    }

    // Arrow that points straight at the current destination (relative to where the van faces), with the distance
    void DrawCompass(TrafficLightsMissionManager gm, float W)
    {
        if (!gm.HasSite || gm.DistToSite < 25f) return;
        Vector3 to = gm.SitePos - gm.Player.transform.position; to.y = 0f;
        Vector3 f = gm.Player.transform.forward; f.y = 0f;
        float angle = Vector3.SignedAngle(f, to, Vector3.up);
        Vector2 c = new Vector2(W * 0.5f, H - 210f);
        Color col = gm.PatientOnBoard ? new Color(0.3f, 1f, 0.5f) : new Color(1f, 0.3f, 0.25f);
        Circle(new Rect(c.x - 52f, c.y - 52f, 104f, 104f), PanelCol);
        var m = GUI.matrix;
        Rotate(angle, c);
        Box(new Rect(c.x - 6f, c.y - 18f, 12f, 52f), col);
        Rotate(45f, new Vector2(c.x, c.y - 34f));
        Box(new Rect(c.x - 6f, c.y - 36f, 12f, 30f), col);
        Rotate(-90f, new Vector2(c.x, c.y - 34f));
        Box(new Rect(c.x - 6f, c.y - 36f, 12f, 30f), col);
        GUI.matrix = m;
        GUI.Label(new Rect(c.x - 150f, c.y + 54f, 300f, 30f), (gm.PatientOnBoard ? "Hospital  " : "Crash site  ") + gm.DistToSite.ToString("0") + " m", smallCenter);
    }

    void DrawInstruction(TrafficLightsMissionManager gm, float W)
    {
        if (!gm.HasSite || gm.DistToSite > 80f) return;
        string text = gm.PatientOnBoard ? "STOP IN THE RED BAY" : "STOP IN THE YELLOW BAY";
        Rect r = new Rect(W * 0.5f - 300f, H - 120f, 600f, 76f);
        Box(r, PanelCol);
        var old = bigCenter.normal.textColor;
        bigCenter.normal.textColor = Accent;
        GUI.Label(r, text, bigCenter);
        bigCenter.normal.textColor = old;
    }

    void DrawWarnings(TrafficLightsMissionManager gm, float W)
    {
        float y = 250f;
        if (gm.EmergencyWarning)
        {
            bool blink = Mathf.Repeat(Time.time, 0.5f) < 0.25f;
            Rect r = new Rect(W * 0.5f - 330f, y, 660f, 56f);
            Box(r, blink ? new Color(0.75f, 0.08f, 0.08f, 0.85f) : new Color(0.1f, 0.2f, 0.75f, 0.85f));
            GUI.Label(r, "FIRE ENGINE  -  GIVE WAY", bigCenter);
            y += 66f;
        }
        if (gm.PedestrianWarning)
        {
            Rect r = new Rect(W * 0.5f - 330f, y, 660f, 56f);
            Box(r, new Color(0.85f, 0.6f, 0.05f, 0.85f));
            GUI.Label(r, "PEDESTRIAN CROSSING", bigCenter);
        }
    }

    void DrawMinimap(TrafficLightsMissionManager gm, float W)
    {
        var g = gm.Grid;
        if (g == null) return;
        float size = 300f;
        Rect r = new Rect(W - size - 24f, 24f, size, size);
        Box(r, PanelCol);
        float ext = g.Max + g.HalfRoad + 25f;
        float scale = size * 0.5f / (ext * 1.42f); // shrunk so the rotated city still fits the panel
        float cx = r.x + size * 0.5f, cy = r.y + size * 0.5f;
        // heading-up map: turn the whole map so the van always points up and left on the map is left on the road
        float yaw = gm.Player.transform.eulerAngles.y;
        var m = GUI.matrix;
        Rotate(-yaw, new Vector2(cx, cy));

        Color road = new Color(0.45f, 0.48f, 0.52f, 0.9f);
        for (int i = 0; i < g.count; i++)
        {
            float c = g.coords[i];
            Line(cx + g.Min * scale, cy - c * scale, cx + g.Max * scale, cy - c * scale, 4f, road);
            Line(cx + c * scale, cy - g.Min * scale, cx + c * scale, cy - g.Max * scale, 4f, road);
        }

        Vector3 hb = g.BayPos(g.HospitalA, g.HospitalB);
        Box(new Rect(cx + hb.x * scale - 9f, cy - hb.z * scale - 9f, 18f, 18f), Color.white);
        Box(new Rect(cx + hb.x * scale - 2f, cy - hb.z * scale - 7f, 4f, 14f), new Color(0.85f, 0.1f, 0.1f));
        Box(new Rect(cx + hb.x * scale - 7f, cy - hb.z * scale - 2f, 14f, 4f), new Color(0.85f, 0.1f, 0.1f));
        if (gm.HasSite && !gm.PatientOnBoard)
        {
            bool blink = Mathf.Repeat(Time.time, 0.6f) < 0.3f;
            Circle(new Rect(cx + gm.SitePos.x * scale - 10f, cy - gm.SitePos.z * scale - 10f, 20f, 20f), blink ? new Color(1f, 0.85f, 0.1f) : new Color(1f, 0.25f, 0.2f));
        }

        Vector3 p = gm.Player.transform.position;
        Vector3 f = gm.Player.transform.forward;
        float px = Mathf.Clamp(cx + p.x * scale, r.x + 6f, r.xMax - 6f);
        float py = Mathf.Clamp(cy - p.z * scale, r.y + 6f, r.yMax - 6f);
        Circle(new Rect(px - 9f, py - 9f, 18f, 18f), new Color(0.2f, 0.85f, 1f));
        Circle(new Rect(px + f.x * 14f - 4f, py - f.z * 14f - 4f, 8f, 8f), new Color(0.2f, 0.85f, 1f));
        GUI.matrix = m;

        // north marker on the panel edge, turning with the map
        float a = -yaw * Mathf.Deg2Rad, nr = size * 0.5f - 16f;
        GUI.Label(new Rect(cx + Mathf.Sin(a) * nr - 15f, cy - Mathf.Cos(a) * nr - 15f, 30f, 30f), "<b><color=#ff8a8a>N</color></b>", smallCenter);
        GUI.Label(new Rect(r.x, r.yMax + 2f, size, 26f), "your heading = up     <color=#ff5a3a>crash</color>     hospital", smallCenter);
    }

    // axis-aligned line (all city roads are horizontal or vertical on the map)
    void Line(float x0, float y0, float x1, float y1, float w, Color c)
    {
        float minX = Mathf.Min(x0, x1), minY = Mathf.Min(y0, y1);
        float dx = Mathf.Abs(x1 - x0), dy = Mathf.Abs(y1 - y0);
        if (dx >= dy) Box(new Rect(minX - w * 0.5f, y0 - w * 0.5f, dx + w, w), c);
        else Box(new Rect(x0 - w * 0.5f, minY - w * 0.5f, w, dy + w), c);
    }

    void DrawCountdown(TrafficLightsMissionManager gm, float W)
    {
        int n = Mathf.Max(1, Mathf.CeilToInt(gm.CountdownLeft));
        GUI.Label(new Rect(0f, H * 0.32f, W, 220f), n.ToString(), huge);
        GUI.Label(new Rect(0f, H * 0.32f + 210f, W, 40f), "Crash reported!  Pick your own way to the red marker", subtitle);
    }

    // ------------------------------------------------------------------ results

    void DrawResults(TrafficLightsMissionManager gm, float W)
    {
        var st = gm.Settings;
        float pw = Mathf.Min(1000f, W - 40f), ph = showStats ? 880f : 600f;
        Rect r = new Rect((W - pw) / 2f, (H - ph) / 2f, pw, ph);
        Box(r, PanelCol);

        GUILayout.BeginArea(new Rect(r.x + 40f, r.y + 28f, pw - 80f, ph - 56f));
        string head = gm.Success ? "<color=#6dff8a>MISSION COMPLETE</color>"
                    : gm.OutcomeCode == "aborted" ? "MISSION ABORTED"
                    : "<color=#ff5a5a>MISSION FAILED</color>";
        GUILayout.Label(head, title, GUILayout.Height(76f));
        foreach (var m in gm.OutcomeMessages) GUILayout.Label(m, subtitle);
        GUILayout.Space(18f);

        string stars = gm.Success ? new string('*', gm.Stars) + new string('-', 3 - gm.Stars) : "";
        string conds = "";
        foreach (var c in gm.DeliveredConditions) conds += (conds.Length > 0 ? ", " : "") + c.ToString("0") + "%";
        GUILayout.Label(
            "Patients saved   <b>" + gm.DeliveredConditions.Count + " / " + st.calls + "</b>" +
            (conds.Length > 0 ? "     Condition at hospital   <b>" + conds + "</b>" : "") +
            (gm.Success ? "     Rating   <b><color=#ffd166>" + stars + "</color></b>" : "") + "\n" +
            "Time   <b>" + gm.MissionTime.ToString("0.0") + " s</b>          Red lights   <b>" + gm.RedViolations + "</b>          Siren crossings   <b>" +
            gm.SirenCrossings + "</b>          Collisions   <b>" + gm.Collisions + "</b>\n" +
            "Amber: went <b>" + gm.AmberRuns + "</b> / stopped <b>" + gm.AmberStops + "</b>          Harsh braking   <b>" + gm.HarshBrakes + "</b>\n" +
            "Pedestrians: gave way <b>" + gm.PedYields + "</b> / did not <b>" + gm.PedFailures + "</b>          Fire engines: gave way <b>" +
            gm.EvYields + "</b> / did not <b>" + gm.EvFailures + "</b>", small);

        if (showStats)
        {
            GUILayout.Space(16f);
            GUILayout.Label(
                "Difficulty  <b>" + st.label + "</b>     Amber <b>" + st.amberDuration.ToString("0.0") + " s</b>     Green <b>" +
                st.greenDuration.ToString("0") + " s</b>     All-red <b>" + st.allRedDuration.ToString("0.0") + " s</b>\n" +
                "Near misses <b>" + gm.NearMisses + "</b>     Stops at red <b>" + gm.StopsAtRed +
                "</b>     Surprise ambers <b>" + gm.AmberTriggers + "</b>", small);
            if (gm.Telemetry != null && gm.Telemetry.HasSession)
                GUILayout.Label("Data folder:  " + gm.Telemetry.SessionFolder, small);
        }

        GUILayout.FlexibleSpace();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Retry  (R)", button, GUILayout.Height(68f))) gm.StartMission();
        if (GUILayout.Button("Menu  (M)", button, GUILayout.Height(68f))) gm.BackToLevel();
        if (GUILayout.Button(showStats ? "Hide stats" : "Stats", button, GUILayout.Height(68f))) showStats = !showStats;
        if (GUILayout.Button("Open data  (O)", button, GUILayout.Height(68f)) && gm.Telemetry != null) gm.Telemetry.OpenDataFolder();
        GUILayout.EndHorizontal();
        GUILayout.EndArea();
    }
}
