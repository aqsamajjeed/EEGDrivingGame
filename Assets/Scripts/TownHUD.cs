using UnityEngine;
using UnityEngine.SceneManagement;

public class TownHUD : MonoBehaviour
{
    const float H = 1080f;

    GUIStyle text, textSmall, textSmallCenter, textBigCenter, textHuge, title, button, field, center, mapLabelStyle;
    Texture2D panelTex, whiteTex, circleTex;
    bool showStats, confirmClear;
    float confirmClearUntil, clearStatusUntil;
    string clearStatus = "";

    void EnsureStyles()
    {
        if (text != null) return;
        panelTex = MakeTex(new Color(0.05f, 0.06f, 0.08f, 0.78f));
        whiteTex = MakeTex(Color.white);
        circleTex = MakeCircleTex(Color.white);
        text = new GUIStyle(GUI.skin.label) { fontSize = 28, richText = true, wordWrap = true };
        text.normal.textColor = Color.white;
        textSmall = new GUIStyle(text) { fontSize = 21 };
        textSmall.normal.textColor = new Color(0.82f, 0.86f, 0.92f);
        textSmallCenter = new GUIStyle(textSmall) { alignment = TextAnchor.MiddleCenter };
        center = new GUIStyle(text) { alignment = TextAnchor.MiddleCenter };
        textBigCenter = new GUIStyle(text) { fontSize = 56, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        textHuge = new GUIStyle(text) { fontSize = 160, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        title = new GUIStyle(text) { fontSize = 64, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        button = new GUIStyle(GUI.skin.button) { fontSize = 28, fontStyle = FontStyle.Bold };
        field = new GUIStyle(GUI.skin.textField) { fontSize = 28, alignment = TextAnchor.MiddleLeft };
        mapLabelStyle = new GUIStyle(textSmall)
        {
            fontSize = 15,
            alignment = TextAnchor.MiddleLeft,
            wordWrap = false,
            clipping = TextClipping.Clip
        };
        mapLabelStyle.normal.textColor = new Color(0.80f, 0.87f, 0.94f, 0.95f);
    }

    static Texture2D MakeTex(Color c)
    {
        var t = new Texture2D(1, 1);
        t.SetPixel(0, 0, c);
        t.Apply();
        return t;
    }

    static Texture2D MakeCircleTex(Color c)
    {
        const int n = 32;
        var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
        var pixels = new Color[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float nx = x / (n - 1f) * 2f - 1f;
                float ny = y / (n - 1f) * 2f - 1f;
                pixels[y * n + x] = nx * nx + ny * ny <= 0.85f ? c : Color.clear;
            }
        t.SetPixels(pixels);
        t.Apply();
        return t;
    }

    void Panel(Rect r) => GUI.DrawTexture(r, panelTex);

    static string Bearing(Vector3 from, Vector3 to)
    {
        float dx = to.x - from.x;
        float dz = to.z - from.z;
        if (dx * dx + dz * dz < 4f) return "here";
        float a = Mathf.Repeat(Mathf.Atan2(dx, dz) * Mathf.Rad2Deg, 360f);
        string[] dirs = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
        return dirs[Mathf.RoundToInt(a / 45f) % 8];
    }

    string TargetHint(TownMissionManager gm, int index)
    {
        if (index < 0 || index >= gm.Route.Count) return "";
        Vector3 d = gm.Route[index].Point - gm.Player.Position;
        d.y = 0f;
        return Mathf.RoundToInt(d.magnitude) + " m " + Bearing(gm.Player.Position, gm.Route[index].Point);
    }

    void OnGUI()
    {
        var gm = TownMissionManager.Instance;
        if (gm == null || gm.Player == null) return;
        EnsureStyles();

        float s = Screen.height / H;
        GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
        float W = Screen.width / s;

        if (gm.Phase != TownMissionManager.TownPhase.Finished) showStats = false;
        if (gm.Phase != TownMissionManager.TownPhase.Menu) { confirmClear = false; clearStatus = ""; }

        switch (gm.Phase)
        {
            case TownMissionManager.TownPhase.Welcome:
            case TownMissionManager.TownPhase.Menu: DrawMenu(gm, W); break;
            case TownMissionManager.TownPhase.Countdown: DrawHud(gm, W); DrawCountdown(gm, W); break;
            case TownMissionManager.TownPhase.Playing: DrawHud(gm, W); break;
            case TownMissionManager.TownPhase.Finished: DrawHud(gm, W); DrawResults(gm, W); break;
        }
    }

    void DrawMenu(TownMissionManager gm, float W)
    {
        if (gm.Phase == TownMissionManager.TownPhase.Welcome) { DrawWelcome(gm, W); return; }
        if (gm.showLevelDetail && gm.selectedMission == 1) { DrawLevel2Detail(gm, W); return; }
        DrawLevelSelect(gm, W);
    }

    void DrawWelcome(TownMissionManager gm, float W)
    {
        float pw = 1000f, ph = 930f;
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

    void DrawLevelSelect(TownMissionManager gm, float W)
    {
        float pw = 1000f, ph = 930f;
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

        if (GUILayout.Button("LEVEL 1 - HIGHWAY OVERTAKE", button, GUILayout.Height(80f))) SceneManager.LoadScene(0);
        GUILayout.Space(16f);
        if (GUILayout.Button("LEVEL 2 - PARCEL DELIVERY", button, GUILayout.Height(80f))) { gm.selectedMission = 1; gm.showLevelDetail = true; }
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

    void DrawLevel2Detail(TownMissionManager gm, float W)
    {
        float pw = 1000f, ph = 930f;
        Rect r = new Rect((W - pw) / 2f, (H - ph) / 2f, pw, ph);
        Panel(r);

        GUILayout.BeginArea(new Rect(r.x + 40f, r.y + 30f, pw - 80f, ph - 60f));
        GUILayout.Label("LEVEL 2 - PARCEL DELIVERY", title);
        GUILayout.Label("Memorise the delivery list, then find the coloured addresses using the road map. Drive carefully: hard braking, fast corners, kerbs and crashes damage the parcel.", textSmall);
        GUILayout.Space(20f);

        GUILayout.Label("Difficulty", text);
        int cur = Mathf.Clamp(gm.difficulty, 0, 2);
        int sel = GUILayout.Toolbar(cur, new[] { "Easy", "Medium", "Hard" }, button, GUILayout.Height(64f));
        if (sel != cur && sel >= 0) gm.ApplyDifficulty(sel);

        GUILayout.Space(8f);
        GUILayout.Label(
            $"Parcels {gm.parcelsToDeliver}   |   Time {gm.timeLimit:0} s   |   List shown {gm.addressListSeconds:0} s\n" +
            $"Addresses: {(gm.showAllAddresses ? "all shown" : "one at a time")}   |   Arrow: {(gm.navigationArrow ? "on" : "off")}\n" +
            $"Fragility {gm.parcelFragility:0.0}   |   Order changes every {(gm.orderChangeInterval > 0f ? gm.orderChangeInterval.ToString("0") + " s" : "never")}   |   Traffic {gm.trafficCount}", textSmall);

        GUILayout.Space(26f);
        if (GUILayout.Button("BACK   (Esc)", button, GUILayout.Height(64f))) { gm.showLevelDetail = false; }
        GUILayout.Space(14f);
        if (GUILayout.Button("START   (Enter)", button, GUILayout.Height(80f))) gm.StartMission();
        GUILayout.Space(12f);
        GUILayout.Label("W / Up = accelerate     S / Down = brake / reverse     A / D or Left / Right = steer     Esc = back to menu", textSmall);
        GUILayout.Label("Map: Tab = full map     V = north-up / heading-up     + / - = zoom", textSmall);
        GUILayout.EndArea();
    }

    void DrawHud(TownMissionManager gm, float W)
    {
        string timeCol = gm.MissionTime > gm.timeLimit - 10f ? "#ff5a5a" : "#ffffff";
        string dmgCol = gm.DamagePercent > 75f ? "#ff5a5a" : gm.DamagePercent > 45f ? "#ffb347" : "#6dff8a";

        Rect r = new Rect(30f, 30f, 360f, 190f);
        Panel(r);
        float x = r.x + 24f, y = r.y + 16f, w = r.width - 48f, labelW = 130f;
        GUI.Label(new Rect(x, y, labelW, 44f), "TIME", text);
        GUI.Label(new Rect(x + labelW, y, w - labelW, 44f), $"<color={timeCol}><b>{Mathf.Max(0f, gm.timeLimit - gm.MissionTime):0.0} s</b></color>", text); y += 44f;
        GUI.Label(new Rect(x, y, labelW, 44f), "PARCELS", text);
        string stars = "";
        for (int i = 0; i < gm.ParcelStates.Count; i++)
        {
            if (i > 0) stars += " ";
            switch (gm.ParcelStates[i])
            {
                case TownMissionManager.ParcelState.Delivered:
                    stars += "<color=#ffd166>★</color>";
                    break;
                case TownMissionManager.ParcelState.Dropped:
                    stars += "<color=#ff5a5a>★</color>";
                    break;
                default:
                    stars += "<color=#606872>★</color>";
                    break;
            }
        }
        if (string.IsNullOrEmpty(stars)) stars = "—";
        GUI.Label(new Rect(x + labelW, y, w - labelW, 44f), stars, text); y += 44f;
        GUI.Label(new Rect(x, y, labelW, 44f), "DAMAGE", text);
        GUI.Label(new Rect(x + labelW, y, w - labelW, 44f), $"<color={dmgCol}><b>{gm.DamagePercent:0}%</b></color>", text);
        Rect bar = new Rect(x, r.y + r.height - 18f, w, 8f);
        GUI.color = new Color(1f, 1f, 1f, 0.22f);
        GUI.DrawTexture(bar, whiteTex);
        GUI.color = gm.DamagePercent > 75f ? new Color(1f, 0.35f, 0.35f) : new Color(0.43f, 1f, 0.54f);
        GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * gm.DamagePercent / 100f, bar.height), whiteTex);
        GUI.color = Color.white;

        bool listVisible = Time.time < gm.ListVisibleUntil;
        float ah = listVisible ? Mathf.Min(280f, 96f + gm.Route.Count * 28f) : 96f;
        Rect addr = new Rect((W - 620f) / 2f, 30f, 620f, ah);
        Panel(addr);
        int targetIndex = gm.RouteIndex < gm.Route.Count ? gm.RouteIndex : gm.Route.Count - 1;
        string hint = TargetHint(gm, targetIndex);
        if (listVisible)
        {
            string list = "DELIVERY LIST";
            for (int i = 0; i < gm.Route.Count; i++)
                list += "\n" + (i + 1) + ". " + gm.Route[i].Full;
            GUI.Label(new Rect(addr.x + 20f, addr.y + 8f, addr.width - 40f, ah - 34f), list, textSmall);
            GUI.Label(new Rect(addr.x + 20f, addr.y + ah - 26f, addr.width - 40f, 20f),
                "MAP: street names at left edge  |  green block = park", textSmall);
        }
        else if (gm.Route.Count > 0)
        {
            if (gm.showAllAddresses)
            {
                string list = "DELIVER TO   " + hint;
                for (int i = gm.RouteIndex; i < gm.Route.Count; i++)
                    list += "\n" + gm.Route[i].Full;
                GUI.Label(new Rect(addr.x + 20f, addr.y + 8f, addr.width - 40f, ah - 16f), list, textSmall);
            }
            else
                GUI.Label(new Rect(addr.x + 20f, addr.y + 8f, addr.width - 40f, 80f),
                    "DELIVER TO   <b><color=#ffd166>" + gm.Route[targetIndex].Full + "</color></b>   " + hint, text);
        }

        DrawMinimap(gm, W);

        if (gm.Phase == TownMissionManager.TownPhase.Playing)
        {
            float since = Time.time - gm.ToastTime;
            if (since < 1.4f && !string.IsNullOrEmpty(gm.ToastMessage))
            {
                string col = gm.ToastMessage.StartsWith("WRONG") ? "#ff5a5a" : "#6dff8a";
                GUI.Label(new Rect(0f, H * 0.24f, W, 90f), $"<color={col}>{gm.ToastMessage}</color>", textBigCenter);
            }
            if (gm.MissionTime < 0.9f)
                GUI.Label(new Rect(0f, H * 0.32f, W, 200f), "<color=#6dff8a>GO!</color>", textHuge);
            if (Mathf.Abs(gm.Player.SpeedKmh) > gm.deliverySpeedLimitKmh)
                GUI.Label(new Rect(0f, H - 70f, W, 40f), "slow down to deliver", textSmallCenter);
        }
    }

    void DrawMinimap(TownMissionManager gm, float W)
    {
        var mini = gm.Minimap;
        if (mini == null || mini.Texture == null || mini.MapCamera == null) return;

        float size = mini.fullMap ? 720f : 260f;
        Rect r = mini.fullMap
            ? new Rect((W - size) * 0.5f, (H - size) * 0.5f, size, size)
            : new Rect(W - size - 30f, 30f, size, size);
        Panel(r);
        GUI.DrawTexture(r, mini.Texture, ScaleMode.ScaleToFit, false);

        Color old = GUI.color;
        System.Func<Vector3, Vector2> toLocal = world =>
        {
            Vector3 vp = mini.MapCamera.WorldToViewportPoint(world);
            return new Vector2(vp.x * size, (1f - vp.y) * size);
        };
        Vector2 center = new Vector2(size * 0.5f, size * 0.5f);
        int targetIndex = gm.RouteIndex < gm.Route.Count ? gm.RouteIndex : gm.Route.Count - 1;

        GUI.BeginGroup(r);

        if (targetIndex >= 0)
            DrawRouteLocal(gm, toLocal, gm.Player.Position, gm.Route[targetIndex].Point);

        mapLabelStyle.fontSize = mini.fullMap ? 20 : 15;
        GUI.color = new Color(0.88f, 0.92f, 0.97f, 0.95f);
        foreach (var label in gm.MapLabels)
        {
            Vector2 p = toLocal(new Vector3(gm.Player.Position.x, 0f, label.Position.y));
            if (p.y < 8f || p.y > size - 26f) continue;
            GUI.Label(new Rect(7f, p.y - 10f, 96f, 20f), label.Text, mapLabelStyle);
        }

        if (targetIndex >= 0)
        {
            TownAddress target = gm.Route[targetIndex];
            Vector2 marker = toLocal(target.Point);
            bool onMap = marker.x >= 0f && marker.x <= size && marker.y >= 0f && marker.y <= size;
            if (!onMap)
            {
                Vector2 dir = marker - center;
                if (dir.sqrMagnitude > 1f)
                {
                    Vector2 half = new Vector2(size * 0.5f - 22f, size * 0.5f - 22f);
                    float tx = Mathf.Abs(dir.x) > 0.001f ? half.x / Mathf.Abs(dir.x) : float.MaxValue;
                    float ty = Mathf.Abs(dir.y) > 0.001f ? half.y / Mathf.Abs(dir.y) : float.MaxValue;
                    marker = center + dir * Mathf.Min(tx, ty);
                }
            }
            GUI.color = new Color(0f, 0f, 0f, 0.75f);
            GUI.DrawTexture(new Rect(marker.x - 15f, marker.y - 15f, 30f, 30f), circleTex);
            GUI.color = target.Color;
            GUI.DrawTexture(new Rect(marker.x - 11f, marker.y - 11f, 22f, 22f), circleTex);
            if (!onMap)
            {
                GUI.color = Color.white;
                GUI.DrawTexture(new Rect(marker.x + Mathf.Clamp((marker.x - center.x) * 0.08f, -7f, 7f) - 3f,
                    marker.y + Mathf.Clamp((marker.y - center.y) * 0.08f, -7f, 7f) - 3f, 6f, 6f), circleTex);
            }
        }

        Vector2 playerOnMap = toLocal(gm.Player.Position);
        float heading = mini.northUp ? gm.Player.Heading * Mathf.Deg2Rad : 0f;
        Vector2 headingDir = new Vector2(Mathf.Sin(heading), -Mathf.Cos(heading));
        GUI.color = new Color(0f, 0f, 0f, 0.85f);
        GUI.DrawTexture(new Rect(playerOnMap.x - 17f, playerOnMap.y - 17f, 34f, 34f), circleTex);
        GUI.color = new Color(1f, 0.82f, 0.2f, 1f);
        GUI.DrawTexture(new Rect(playerOnMap.x - 13f, playerOnMap.y - 13f, 26f, 26f), circleTex);
        GUI.color = Color.white;
        GUI.DrawTexture(new Rect(playerOnMap.x + headingDir.x * 8f - 4f,
            playerOnMap.y + headingDir.y * 8f - 4f, 8f, 8f), circleTex);

        GUI.EndGroup();
        GUI.color = old;
        GUI.Label(new Rect(r.x + 6f, r.yMax - 22f, r.width - 12f, 18f),
            mini.fullMap
                ? "Tab = close   |   red hatch = restricted   |   cyan = road route"
                : "Tab = full map   |   V = " + (mini.northUp ? "north-up" : "heading-up") + "   |   +/- = zoom",
            mapLabelStyle);
    }

    void DrawRouteLocal(TownMissionManager gm, System.Func<Vector3, Vector2> toLocal, Vector3 from, Vector3 to)
    {
        Vector3 a = gm.SnapToRoad(from);
        Vector3 b = gm.SnapToRoad(to);
        Vector3[] points =
        {
            from, a, new Vector3(b.x, a.y, a.z), b, to
        };
        GUI.color = new Color(0.25f, 0.90f, 1f, 0.9f);
        for (int i = 0; i < points.Length - 1; i++)
        {
            Vector2 p0 = toLocal(points[i]);
            Vector2 p1 = toLocal(points[i + 1]);
            float length = Vector2.Distance(p0, p1);
            if (length < 2f) continue;
            int steps = Mathf.Min(240, Mathf.CeilToInt(length / 5f));
            for (int s = 0; s <= steps; s++)
            {
                Vector2 p = Vector2.Lerp(p0, p1, s / (float)steps);
                GUI.DrawTexture(new Rect(p.x - 2f, p.y - 2f, 4f, 4f), circleTex);
            }
        }
    }

    void DrawCountdown(TownMissionManager gm, float W)
    {
        int n = Mathf.Max(1, Mathf.CeilToInt(gm.CountdownLeft));
        GUI.Label(new Rect(0f, H * 0.32f, W, 200f), n.ToString(), textHuge);
    }

    void DrawResults(TownMissionManager gm, float W)
    {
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
        GUILayout.Label($"STARS   ⭐ {gm.StarsEarned} / {gm.Route.Count}      DELIVERED   {gm.Delivered} / {gm.Route.Count}      TIME   {gm.MissionTime:0.0} / {gm.timeLimit:0} s", text);

        if (showStats)
        {
            GUILayout.Space(18f);
            GUILayout.Label("STATS", text);
            GUILayout.Label(
                $"Difficulty:  {(gm.difficulty == 0 ? "Easy" : gm.difficulty == 1 ? "Medium" : "Hard")}\n" +
                $"Fragility:  {gm.parcelFragility:0.0}     Order changes:  {(gm.orderChangeInterval > 0f ? "every " + gm.orderChangeInterval.ToString("0") + " s" : "off")}\n" +
                $"Addresses shown at once:  {(gm.showAllAddresses ? "all" : "one")}     Navigation arrow:  {(gm.navigationArrow ? "on" : "off")}", textSmall);
            if (gm.Telemetry != null && gm.Telemetry.HasSession)
                GUILayout.Label("Session: " + gm.Telemetry.SessionId, textSmall);
        }

        GUILayout.FlexibleSpace();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Retry  (R)", button, GUILayout.Height(70f))) gm.StartMission();
        if (GUILayout.Button("Menu  (M)", button, GUILayout.Height(70f))) gm.GoToMenu();
        if (GUILayout.Button(showStats ? "Back" : "Stats", button, GUILayout.Height(70f))) showStats = !showStats;
        if (GUILayout.Button("Open data  (O)", button, GUILayout.Height(70f))) gm.Telemetry?.OpenDataFolder();
        GUILayout.EndHorizontal();
        GUILayout.EndArea();
    }
}
