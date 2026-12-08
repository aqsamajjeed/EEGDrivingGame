using System;
using UnityEngine;

// Shared welcome screen used by all three level HUDs (drawn in the 1080-high virtual canvas).
public static class WelcomeScreen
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
    static readonly string[] Names = { "HIGHWAY\nOVERTAKE", "PARCEL\nDELIVERY", "TRAFFIC\nLIGHTS" };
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
}
