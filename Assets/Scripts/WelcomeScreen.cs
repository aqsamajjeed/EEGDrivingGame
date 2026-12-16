using System;
using UnityEngine;

// Shared welcome screen used by all three level HUDs (drawn in the 1080-high virtual canvas).
public static partial class WelcomeScreen
{
    // Set when a level button loads another scene, so that scene skips Welcome and opens its difficulty screen.
    public static bool OpenLevelOnLoad;

    public static void LoadLevel(int buildIndex)
    {
        if (buildIndex >= UnityEngine.SceneManagement.SceneManager.sceneCountInBuildSettings)
        {
            Debug.LogWarning("Scene " + buildIndex + " is not in File > Build Profiles / Build Settings.");
            return;
        }
        OpenLevelOnLoad = true;
        UnityEngine.SceneManagement.SceneManager.LoadScene(buildIndex);
    }

    static GUIStyle kicker, titleStyle, cardTag, cardName, buttonText, hint;
    static Texture2D white;

    static readonly Color Accent = new Color(1f, 0.82f, 0.3f);
    static readonly string[] Names = { "HIGHWAY\nOVERTAKE", "PARCEL\nDELIVERY", "AMBULANCE\nRUN" };
    static readonly Color[] CardCols =
    {
        new Color(0.30f, 0.62f, 1f),
        new Color(1f, 0.58f, 0.25f),
        new Color(0.22f, 0.62f, 0.36f),
    };

    static void EnsureStyles()
    {
        if (white != null) return;
        white = new Texture2D(1, 1);
        white.SetPixel(0, 0, Color.white);
        white.Apply();

        kicker = new GUIStyle(GUI.skin.label) { fontSize = 26, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        kicker.normal.textColor = Accent;
        titleStyle = new GUIStyle(kicker) { fontSize = 88 };
        titleStyle.normal.textColor = Color.white;
        cardTag = new GUIStyle(kicker) { fontSize = 18 };
        cardName = new GUIStyle(kicker) { fontSize = 28 };
        cardName.normal.textColor = Color.white;
        buttonText = new GUIStyle(kicker) { fontSize = 32 };
        buttonText.normal.textColor = new Color(0.08f, 0.08f, 0.1f);
        hint = new GUIStyle(kicker) { fontSize = 20, fontStyle = FontStyle.Normal };
        hint.normal.textColor = new Color(0.8f, 0.85f, 0.92f);
    }

    static readonly Color Ink = new Color(0.08f, 0.08f, 0.1f);
    // Keyed by source style too: each level's HUD has its own button font size.
    static readonly System.Collections.Generic.Dictionary<(int, GUIStyle, bool), GUIStyle> levelBtns = new();

    static GUIStyle headerTitle;

    // Solid header band in the level's welcome-card colour, with the title on one line inside it.
    public static void LevelHeader(Rect panel, int level, float height, string title)
    {
        EnsureStyles();
        headerTitle ??= new GUIStyle(kicker) { fontSize = 46, wordWrap = false, clipping = TextClipping.Overflow };
        headerTitle.normal.textColor = Ink;
        Box(new Rect(panel.x, panel.y, panel.width, height), CardCols[level]);
        GUI.Label(new Rect(panel.x, panel.y, panel.width, height), title, headerTitle);
    }

    // Dark tinted button; turns solid when selected (toolbar) or pressed.
    public static GUIStyle LevelButton(int level, GUIStyle from) => CachedButton(level, from, false);

    // Solid level-colour button, for the main action.
    public static GUIStyle LevelButtonSolid(int level, GUIStyle from) => CachedButton(level, from, true);

    // Solid button in the welcome screen's yellow accent.
    public static GUIStyle AccentButton(GUIStyle from) => CachedButton(3, from, true);

    static GUIStyle CachedButton(int level, GUIStyle from, bool solid)
    {
        if (!levelBtns.TryGetValue((level, from, solid), out var st) || st.normal.background == null)
            levelBtns[(level, from, solid)] = st = MakeButton(level, from, solid);
        return st;
    }

    static GUIStyle MakeButton(int level, GUIStyle from, bool solid)
    {
        Color c = level < CardCols.Length ? CardCols[level] : Accent;
        Color dim = Color.Lerp(new Color(0.08f, 0.09f, 0.11f), c, 0.28f);
        Color full = c, light = Color.Lerp(c, Color.white, 0.3f);
        var st = new GUIStyle(from) { border = new RectOffset(0, 0, 0, 0) };
        SetState(st.normal, solid ? full : dim, solid ? Ink : Color.white);
        SetState(st.hover, solid ? light : Color.Lerp(dim, c, 0.35f), solid ? Ink : Color.white);
        SetState(st.active, light, Ink);
        SetState(st.onNormal, full, Ink);
        SetState(st.onHover, light, Ink);
        SetState(st.onActive, light, Ink);
        return st;
    }

    static void SetState(GUIStyleState s, Color bg, Color fg)
    {
        var t = new Texture2D(1, 1);
        t.SetPixel(0, 0, bg);
        t.Apply();
        s.background = t;
        s.textColor = fg;
    }

    static void Box(Rect r, Color c)
    {
        var old = GUI.color;
        GUI.color = c;
        GUI.DrawTexture(r, white);
        GUI.color = old;
    }

    static void Shadowed(Rect r, string s, GUIStyle st)
    {
        var col = st.normal.textColor;
        st.normal.textColor = new Color(0f, 0f, 0f, 0.6f);
        GUI.Label(new Rect(r.x + 4f, r.y + 4f, r.width, r.height), s, st);
        st.normal.textColor = col;
        GUI.Label(r, s, st);
    }

    public static void Draw(float W, float H, Action onContinue)
    {
        EnsureStyles();
        Box(new Rect(0f, 0f, W, H), new Color(0f, 0f, 0f, 0.45f)); // dim the scene behind

        float pw = Mathf.Min(1040f, W - 40f), ph = 700f;
        Rect r = new Rect((W - pw) / 2f, (H - ph) / 2f, pw, ph);
        Box(r, new Color(0.05f, 0.06f, 0.08f, 0.9f));
        Box(new Rect(r.x, r.y, pw, 8f), Accent);
        Box(new Rect(r.x, r.yMax - 3f, pw, 3f), new Color(Accent.r, Accent.g, Accent.b, 0.4f));

        float y = r.y + 50f;
        GUI.Label(new Rect(r.x, y, pw, 36f), "W E L C O M E   T O", kicker); y += 44f;
        Shadowed(new Rect(r.x, y, pw, 110f), "EEG DRIVING GAME", titleStyle); y += 118f;
        Box(new Rect(r.center.x - 70f, y, 140f, 4f), Accent); y += 44f;

        // Level cards
        float gap = 24f, cw = (pw - 80f - gap * 2f) / 3f, chh = 150f;
        for (int i = 0; i < 3; i++)
        {
            Rect c = new Rect(r.x + 40f + i * (cw + gap), y, cw, chh);
            Box(c, new Color(1f, 1f, 1f, 0.06f));
            Box(new Rect(c.x, c.y, cw, 5f), CardCols[i]);
            cardTag.normal.textColor = CardCols[i];
            GUI.Label(new Rect(c.x, c.y + 18f, cw, 28f), "LEVEL " + (i + 1), cardTag);
            GUI.Label(new Rect(c.x, c.y + 50f, cw, 84f), Names[i], cardName);
        }
        y += chh + 50f;

        // Continue button
        Rect b = new Rect(r.center.x - 210f, y, 420f, 84f);
        bool hover = b.Contains(Event.current.mousePosition);
        Box(new Rect(b.x + 4f, b.y + 6f, b.width, b.height), new Color(0f, 0f, 0f, 0.5f));
        Box(b, hover ? Color.Lerp(Accent, Color.white, 0.3f) : Accent);
        if (GUI.Button(b, "CONTINUE", buttonText)) onContinue();
        y += 104f;

        var hc = hint.normal.textColor;
        hint.normal.textColor = new Color(hc.r, hc.g, hc.b, 0.45f + 0.55f * Mathf.PingPong(Time.unscaledTime, 1f));
        GUI.Label(new Rect(r.x, y, pw, 30f), "press  ENTER  to continue", hint);
        hint.normal.textColor = hc;
    }

    static GUIStyle goalStyle, sectionStyle, ruleStyle, statValue, statLabel, detailButton;
    static readonly string[] DifficultyNames = { "EASY", "MEDIUM", "HARD" };

    // Shared difficulty screen for every level: header, one-line goal, a few rules, difficulty, key numbers, Back / Start.
    // stats = label, value, label, value ... for the selected difficulty. Returns the difficulty index the player picked.
    public static int LevelDetail(float W, float H, int level, string title, string goal, string[] rules,
                                  int difficulty, string[] stats, string controls, Action onBack, Action onStart)
    {
        DetailStyles();
        var ev = Event.current;
        if (ev.type == EventType.KeyDown && (ev.keyCode == KeyCode.LeftArrow || ev.keyCode == KeyCode.RightArrow))
        {
            difficulty = Mathf.Clamp(difficulty + (ev.keyCode == KeyCode.LeftArrow ? -1 : 1), 0, 2);
            ev.Use();
        }
        Color c = CardCols[level];

        float pw = Mathf.Min(1000f, W - 40f), pad = 50f, iw = pw - pad * 2f;
        float ph = 100f + 30f + 70f + 44f + rules.Length * 38f + 30f + 44f + 64f + 24f + 96f + 36f + 80f + 20f + 34f + 24f;
        Rect r = new Rect((W - pw) / 2f, (H - ph) / 2f, pw, ph);
        Box(r, new Color(0.05f, 0.06f, 0.08f, 0.92f));
        LevelHeader(r, level, 100f, title);
        float x = r.x + pad, y = r.y + 130f;

        GUI.Label(new Rect(x, y, iw, 70f), goal, goalStyle); y += 70f;

        Section(x, ref y, iw, "RULES", c);
        foreach (var rule in rules)
        {
            Box(new Rect(x + 6f, y + 15f, 8f, 8f), c);
            GUI.Label(new Rect(x + 28f, y, iw - 28f, 38f), rule, ruleStyle);
            y += 38f;
        }
        y += 30f;

        Section(x, ref y, iw, "DIFFICULTY", c);
        int sel = GUI.Toolbar(new Rect(x, y, iw, 64f), Mathf.Clamp(difficulty, 0, 2), DifficultyNames, LevelButton(level, detailButton));
        y += 64f + 24f;

        int n = stats.Length / 2;
        float gap = 16f, tw = (iw - gap * (n - 1)) / Mathf.Max(1, n);
        for (int k = 0; k < n; k++)
        {
            Rect t = new Rect(x + k * (tw + gap), y, tw, 96f);
            Box(t, new Color(1f, 1f, 1f, 0.06f));
            Box(new Rect(t.x, t.y, t.width, 3f), c);
            GUI.Label(new Rect(t.x, t.y + 8f, t.width, 50f), stats[k * 2 + 1], statValue);
            GUI.Label(new Rect(t.x, t.y + 58f, t.width, 30f), stats[k * 2].ToUpperInvariant(), statLabel);
        }
        y += 96f + 36f;

        float bw = iw * 0.32f;
        if (GUI.Button(new Rect(x, y, bw, 80f), "BACK   (Esc)", LevelButton(level, detailButton))) onBack();
        if (GUI.Button(new Rect(x + bw + gap, y, iw - bw - gap, 80f), "START   (Enter)", LevelButtonSolid(level, detailButton))) onStart();
        y += 80f + 20f;

        GUI.Label(new Rect(r.x, y, pw, 34f), controls, statLabel);
        return sel;
    }

    static void Section(float x, ref float y, float w, string name, Color c)
    {
        var old = sectionStyle.normal.textColor;
        sectionStyle.normal.textColor = c;
        GUI.Label(new Rect(x, y, w, 30f), name, sectionStyle);
        sectionStyle.normal.textColor = old;
        Box(new Rect(x, y + 32f, w, 2f), new Color(c.r, c.g, c.b, 0.45f));
        y += 44f;
    }

    static void DetailStyles()
    {
        EnsureStyles();
        if (goalStyle != null) return;
        goalStyle = new GUIStyle(GUI.skin.label) { fontSize = 26, richText = true, wordWrap = true, alignment = TextAnchor.MiddleCenter };
        goalStyle.normal.textColor = Color.white;
        sectionStyle = new GUIStyle(kicker) { fontSize = 20, alignment = TextAnchor.MiddleLeft };
        ruleStyle = new GUIStyle(GUI.skin.label) { fontSize = 22, richText = true, wordWrap = true, alignment = TextAnchor.MiddleLeft };
        ruleStyle.normal.textColor = new Color(0.86f, 0.89f, 0.94f);
        statValue = new GUIStyle(kicker) { fontSize = 34 };
        statValue.normal.textColor = Color.white;
        statLabel = new GUIStyle(hint) { fontSize = 17 };
        detailButton = new GUIStyle(GUI.skin.button) { fontSize = 28, fontStyle = FontStyle.Bold };
        resultTitle = new GUIStyle(kicker) { fontSize = 46, wordWrap = false, clipping = TextClipping.Overflow };
        resultTitle.normal.textColor = Ink;
    }

    static GUIStyle resultTitle;

    // Shared results screen: outcome banner, the reason (failures only), key numbers, Retry / Menu / Open data.
    // outcome: 0 = complete, 1 = failed, 2 = aborted. stats = label, value, label, value ...
    public static void Results(float W, float H, int level, string difficulty, int outcome, string reason, string[] stats,
                               Action onRetry, Action onMenu, Action onOpenData)
    {
        DetailStyles();
        if (TlxBeforeResults(W, H, level, difficulty, outcome)) return;
        Color c = CardCols[level];
        Color band = outcome == 0 ? new Color(0.30f, 0.85f, 0.45f) : outcome == 1 ? new Color(0.95f, 0.32f, 0.30f) : new Color(0.6f, 0.62f, 0.66f);
        string title = outcome == 0 ? "MISSION COMPLETE" : outcome == 1 ? "MISSION FAILED" : "MISSION ABORTED";
        bool hasReason = outcome == 1 && !string.IsNullOrEmpty(reason);

        float pw = Mathf.Min(900f, W - 40f), pad = 50f, iw = pw - pad * 2f, gap = 16f;
        float ph = 100f + 30f + (hasReason ? 80f : 0f) + 110f + 40f + 80f + 20f + 34f + 20f;
        Rect r = new Rect((W - pw) / 2f, (H - ph) / 2f, pw, ph);
        Box(r, new Color(0.05f, 0.06f, 0.08f, 0.92f));
        Box(new Rect(r.x, r.y, pw, 100f), band);
        GUI.Label(new Rect(r.x, r.y, pw, 100f), title, resultTitle);
        float x = r.x + pad, y = r.y + 130f;

        if (hasReason) { GUI.Label(new Rect(x, y, iw, 70f), reason, goalStyle); y += 80f; }

        int n = stats.Length / 2;
        float tw = (iw - gap * (n - 1)) / Mathf.Max(1, n);
        for (int k = 0; k < n; k++)
        {
            Rect t = new Rect(x + k * (tw + gap), y, tw, 110f);
            Box(t, new Color(1f, 1f, 1f, 0.06f));
            Box(new Rect(t.x, t.y, t.width, 3f), c);
            GUI.Label(new Rect(t.x, t.y + 12f, t.width, 56f), stats[k * 2 + 1], statValue);
            GUI.Label(new Rect(t.x, t.y + 70f, t.width, 30f), stats[k * 2].ToUpperInvariant(), statLabel);
        }
        y += 110f + 40f;

        float bw = (iw - gap * 3f) / 4f;
        if (GUI.Button(new Rect(x, y, bw, 80f), "RETRY  (R)", LevelButtonSolid(level, detailButton))) onRetry();
        if (GUI.Button(new Rect(x + bw + gap, y, bw, 80f), "MENU  (M)", LevelButton(level, detailButton))) onMenu();
        if (GUI.Button(new Rect(x + (bw + gap) * 2f, y, bw, 80f), TlxButtonText(level, difficulty), LevelButton(level, detailButton)))
            OpenTlx(level, difficulty, outcome == 0 ? "complete" : outcome == 1 ? "failed" : "aborted");
        if (GUI.Button(new Rect(x + (bw + gap) * 3f, y, bw, 80f), "DATA  (O)", LevelButton(level, detailButton))) onOpenData();
        y += 80f + 20f;
        GUI.Label(new Rect(r.x, y, pw, 34f), "Your drive is saved automatically", statLabel);
    }

    // ------------------------------------------------------------------ keyboard menu (level select)

    public static int MenuFocus = -1; // highlighted level on the select screen; static so it survives scene loads
    static int lastSelectFrame = -10, openedFrame;

    // Up / Down move the highlight, Enter opens it. Call before drawing the select screen. Returns the level to open, or -1.
    public static int LevelSelectKeys(int currentLevel)
    {
        if (MenuFocus < 0) MenuFocus = currentLevel;
        if (lastSelectFrame < Time.frameCount - 1) openedFrame = Time.frameCount; // screen just appeared
        lastSelectFrame = Time.frameCount;

        var e = Event.current;
        if (e.type != EventType.KeyDown) return -1;
        bool enter = e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter;
        if (GUIUtility.keyboardControl != 0) // typing the participant ID: Enter / Down leaves the field
        {
            if (enter || e.keyCode == KeyCode.DownArrow) { GUIUtility.keyboardControl = 0; e.Use(); }
            return -1;
        }
        if (e.keyCode == KeyCode.UpArrow) { MenuFocus = (MenuFocus + 2) % 3; e.Use(); }
        else if (e.keyCode == KeyCode.DownArrow) { MenuFocus = (MenuFocus + 1) % 3; e.Use(); }
        else if (enter && Time.frameCount != openedFrame) { e.Use(); return MenuFocus; } // not the Enter that opened this screen
        return -1;
    }

    // White frame around the level button just drawn (GUILayout), if it is the highlighted one.
    public static void FocusFrame(int level)
    {
        if (level != MenuFocus || Event.current.type != EventType.Repaint) return;
        EnsureStyles();
        Rect b = GUILayoutUtility.GetLastRect();
        float t = 4f;
        Box(new Rect(b.x - t, b.y - t, b.width + t * 2f, t), Color.white);
        Box(new Rect(b.x - t, b.yMax, b.width + t * 2f, t), Color.white);
        Box(new Rect(b.x - t, b.y, t, b.height), Color.white);
        Box(new Rect(b.xMax, b.y, t, b.height), Color.white);
    }
}
