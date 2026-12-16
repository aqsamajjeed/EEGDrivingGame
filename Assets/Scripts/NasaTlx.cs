using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

// NASA-TLX (raw), shown to participants as "Feedback": six workload ratings (0-10 buttons, saved as 0-100) after a level,
// opened from the FEEDBACK button on the results screen. Saved to Documents/EEGDrivingGame_Data/NASA_TLX.csv.
public static partial class WelcomeScreen
{
    public static bool TlxOpen;

    static readonly string[] TlxCols = { "mental_demand", "physical_demand", "temporal_demand", "performance", "effort", "frustration" };
    static readonly string[] TlxTitles = { "Mental demand", "Physical demand", "Temporal demand", "Performance", "Effort", "Frustration" };
    static readonly string[] TlxQuestions =
    {
        "How mentally demanding was the task?",
        "How physically demanding was the task?",
        "How hurried or rushed was the pace of the task?",
        "How successful were you in doing what you were asked to do?",
        "How hard did you have to work to reach your level of performance?",
        "How insecure, discouraged, irritated, stressed or annoyed were you?",
    };
    static readonly string[] TlxLow = { "Very low", "Very low", "Very low", "Failure", "Very low", "Very low" };
    static readonly string[] TlxHigh = { "Very high", "Very high", "Very high", "Perfect", "Very high", "Very high" };

    static readonly int[] tlx = new int[6]; // chosen button 0-10 (saved x10, the 0-100 TLX scale); -1 = not answered
    static readonly string[] TlxScale = { "0", "1", "2", "3", "4", "5", "6", "7", "8", "9", "10" };
    static int tlxLevel;
    static string tlxDifficulty = "", tlxOutcome = "", tlxMessage = "";
    static readonly HashSet<string> tlxSaved = new HashSet<string>();
    static GUIStyle tlxTitle, tlxText, tlxAnchor, tlxAnchorRight, tlxButton;

    static string TlxKey(int level, string difficulty) => (Participant.Id ?? "") + "|" + level + "|" + difficulty;

    static void OpenTlx(int level, string difficulty, string outcome)
    {
        tlxLevel = level; tlxDifficulty = difficulty; tlxOutcome = outcome; tlxMessage = "";
        for (int i = 0; i < 6; i++) tlx[i] = -1;
        TlxOpen = true;
    }

    // Called by Results: while the form is open it replaces the results screen.
    static bool TlxBeforeResults(float W, float H, int level, string difficulty, int outcome)
    {
        if (!TlxOpen) return false;
        DrawTlx(W, H);
        return true;
    }

    static string TlxButtonText(int level, string difficulty) => tlxSaved.Contains(TlxKey(level, difficulty)) ? "FEEDBACK  \u2713" : "FEEDBACK";

    static void DrawTlx(float W, float H)
    {
        DetailStyles();
        if (tlxTitle == null)
        {
            tlxTitle = new GUIStyle(GUI.skin.label) { fontSize = 24, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            tlxTitle.normal.textColor = Color.white;
            tlxText = new GUIStyle(GUI.skin.label) { fontSize = 20, alignment = TextAnchor.MiddleLeft, wordWrap = true };
            tlxText.normal.textColor = new Color(0.82f, 0.86f, 0.92f);
            tlxAnchor = new GUIStyle(tlxText) { fontSize = 17 };
            tlxAnchorRight = new GUIStyle(tlxAnchor) { alignment = TextAnchor.MiddleRight };
            tlxButton = new GUIStyle(GUI.skin.button) { fontSize = 20, fontStyle = FontStyle.Bold };
        }

        const float rowH = 112f;
        float pw = Mathf.Min(1300f, W - 40f), pad = 50f, iw = pw - pad * 2f;
        float ph = 90f + 20f + 40f + rowH * 6f + 10f + 34f + 70f + 30f;
        Rect r = new Rect((W - pw) / 2f, (H - ph) / 2f, pw, ph);
        Box(new Rect(0f, 0f, W, H), new Color(0f, 0f, 0f, 0.5f));
        Box(r, new Color(0.05f, 0.06f, 0.08f, 0.96f));
        Box(new Rect(r.x, r.y, pw, 90f), CardCols[tlxLevel]);
        GUI.Label(new Rect(r.x, r.y, pw, 90f), "FEEDBACK", resultTitle);

        float x = r.x + pad, y = r.y + 110f;
        GUI.Label(new Rect(x, y, iw, 36f), "Click a number for each question: how did you feel during the level you just played?", tlxText);
        y += 40f;

        float sx = x + iw * 0.37f, sw = iw * 0.63f;
        for (int i = 0; i < 6; i++)
        {
            bool missing = tlxMessage != "" && tlx[i] < 0;
            tlxTitle.normal.textColor = missing ? new Color(1f, 0.42f, 0.42f) : Color.white;
            GUI.Label(new Rect(x, y + 8f, iw * 0.34f, 32f), TlxTitles[i], tlxTitle);
            GUI.Label(new Rect(x, y + 40f, iw * 0.34f, 60f), TlxQuestions[i], tlxText);

            tlx[i] = GUI.SelectionGrid(new Rect(sx, y + 12f, sw, 52f), tlx[i], TlxScale, TlxScale.Length, LevelButton(tlxLevel, tlxButton));
            GUI.Label(new Rect(sx, y + 68f, 200f, 28f), TlxLow[i], tlxAnchor);
            GUI.Label(new Rect(sx + sw - 200f, y + 68f, 200f, 28f), TlxHigh[i], tlxAnchorRight);
            y += rowH;
        }
        tlxTitle.normal.textColor = Color.white;

        y += 10f;
        GUI.Label(new Rect(x, y, iw, 34f), tlxMessage, goalStyle);
        y += 34f;
        float bw = (iw - 16f) / 2f;
        if (GUI.Button(new Rect(x, y, bw, 70f), "SKIP", LevelButton(tlxLevel, detailButton))) TlxOpen = false;
        if (GUI.Button(new Rect(x + bw + 16f, y, bw, 70f), "SAVE", LevelButtonSolid(tlxLevel, detailButton))) SaveTlx();
    }

    static void SaveTlx()
    {
        for (int i = 0; i < 6; i++)
            if (tlx[i] < 0) { tlxMessage = "<color=#ff6b6b>Please answer every question (the ones in red).</color>"; return; }

        var c = CultureInfo.InvariantCulture;
        string header = "saved_time,saved_unix_ms,participant_id,age,gender,level,difficulty,level_outcome," + string.Join(",", TlxCols) + ",raw_tlx";
        float sum = 0f;
        string row = DataFiles.ClockTime(DateTime.Now) + "," + DateTimeOffset.Now.ToUnixTimeMilliseconds() + "," + DataFiles.Csv(Participant.Id) + "," +
                     Participant.Age + "," + Participant.Gender + "," + (tlxLevel + 1) + "," + DataFiles.Csv(tlxDifficulty) + "," + tlxOutcome;
        for (int i = 0; i < 6; i++)
        {
            // Performance is shown Failure(0)..Perfect(10); store it the standard TLX way (0 = perfect, 100 = failure).
            int v = (i == 3 ? 10 - tlx[i] : tlx[i]) * 10;
            row += "," + v.ToString(c); sum += v;
        }
        row += "," + (sum / 6f).ToString("0.0", c);

        bool ok = DataFiles.AppendRow("NASA_TLX.csv", header, row);
        tlxSaved.Add(TlxKey(tlxLevel, tlxDifficulty));
        tlxMessage = ok ? "" : "<color=#ffb347>Saved to NASA_TLX_backup.csv - NASA_TLX.csv was open in Excel. Close Excel.</color>";
        TlxOpen = !ok; // stay open so the warning is seen; SKIP closes it
        if (!ok) for (int i = 0; i < 6; i++) tlx[i] = -1; // a second SAVE must not duplicate the row
    }
}
