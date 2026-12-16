using System;
using System.Globalization;
using System.IO;
using UnityEngine;

// Who is playing. Static, so it survives scene loads: every level reads the same ID, age and gender.
public static class Participant
{
    public static string Id;        // null until typed on a select screen; levels fall back to their own default
    public static string Age = "";
    public static string Gender = "";
    public static string QuestionnaireDoneFor = "";
    public static bool QuestionnaireDone => !string.IsNullOrEmpty(Id) && QuestionnaireDoneFor == Id;

    // Called with the ID typed on a select screen. A new ID is looked up in Questionnaire.csv, so after a restart
    // the participant's answers (age, gender, done) come back without filling the form again.
    public static string SetId(string id)
    {
        if (id == Id) return id;
        Id = id;
        Age = Gender = "";
        foreach (var name in new[] { "Questionnaire.csv", "Questionnaire_backup.csv" })
            RestoreFrom(System.IO.Path.Combine(DataFiles.Folder, name));
        return id;
    }

    static void RestoreFrom(string path)
    {
        if (string.IsNullOrEmpty(Id) || !System.IO.File.Exists(path)) return;
        try
        {
            // FileShare.ReadWrite: still readable while Excel has the file open
            using (var fs = new System.IO.FileStream(path, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.ReadWrite))
            using (var sr = new System.IO.StreamReader(fs))
            {
                var head = (sr.ReadLine() ?? "").Split(',');
                int iId = System.Array.IndexOf(head, "participant_id"), iAge = System.Array.IndexOf(head, "age"), iGender = System.Array.IndexOf(head, "gender");
                if (iId < 0 || iAge < 0 || iGender < 0) return;
                string line;
                while ((line = sr.ReadLine()) != null) // the last row for this ID wins
                {
                    var c = line.Split(',');
                    if (c.Length <= Mathf.Max(iId, iAge, iGender) || c[iId] != DataFiles.Csv(Id)) continue;
                    Age = c[iAge]; Gender = c[iGender]; QuestionnaireDoneFor = Id;
                }
            }
        }
        catch (System.Exception e) { Debug.LogWarning("[Data] Could not read " + path + ": " + e.Message); }
    }
}

// Study data files in Documents/EEGDrivingGame_Data, appended one row at a time.
public static class DataFiles
{
    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "EEGDrivingGame_Data");

    public static string Csv(string v) => string.IsNullOrEmpty(v) ? "" : v.Replace(",", ";").Replace("\n", " ").Replace("\r", "");

    // Returns false if the file was locked (open in Excel); the row then goes to <name>_backup.csv so it is never lost.
    public static bool AppendRow(string fileName, string header, string row)
    {
        Directory.CreateDirectory(Folder);
        string path = Path.Combine(Folder, fileName);
        if (TryAppend(path, header, row)) return true;
        string backup = Path.Combine(Folder, Path.GetFileNameWithoutExtension(fileName) + "_backup.csv");
        if (!TryAppend(backup, header, row)) Debug.LogError("[Data] Could not save row to " + path + " or " + backup + ": " + row);
        return false;
    }

    static bool TryAppend(string path, string header, string row)
    {
        try
        {
            bool isNew = !File.Exists(path);
            File.AppendAllText(path, (isNew ? header + "\n" : "") + row + "\n");
            return true;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    public static string ClockTime(DateTime t) => t.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
}

// Pre-session questionnaire, opened from the level select screen and filled once per participant.
public static partial class WelcomeScreen
{
    public static bool QuestionnaireOpen;

    struct Question { public string col, text; public string[] options; }

    // Option text goes straight into the CSV, so no commas.
    static readonly Question[] Questions =
    {
        new Question { col = "gender", text = "Gender", options = new[] { "Male", "Female" } },
        new Question { col = "handedness", text = "Dominant hand", options = new[] { "Right", "Left", "Both" } },
        new Question { col = "driving_licence", text = "Do you have a driving licence?", options = new[] { "Yes", "No" } },
        new Question { col = "driving_years", text = "Years of driving experience", options = new[] { "None", "<1", "1-3", "3-5", "5-10", "10+" } },
        new Question { col = "driving_frequency", text = "How often do you drive?", options = new[] { "Daily", "Weekly", "Monthly", "Rarely", "Never" } },
        new Question { col = "gaming_frequency", text = "How often do you play video games?", options = new[] { "Daily", "Weekly", "Monthly", "Rarely", "Never" } },
        new Question { col = "driving_games", text = "Have you played driving games before?", options = new[] { "Often", "Sometimes", "Never" } },
        new Question { col = "vision", text = "Eyesight", options = new[] { "Normal", "Glasses / lenses" } },
        new Question { col = "sleep_hours", text = "Hours of sleep last night", options = new[] { "<5", "5-6", "6-7", "7-8", "8+" } },
        new Question { col = "caffeine_last_3h", text = "Coffee / tea / energy drink in the last 3 hours?", options = new[] { "Yes", "No" } },
        new Question { col = "alertness", text = "How alert do you feel right now?", options = new[] { "Very sleepy", "Sleepy", "Neutral", "Alert", "Very alert" } },
        new Question { col = "motion_sickness", text = "Do you get motion sickness?", options = new[] { "Never", "Sometimes", "Often" } },
        new Question { col = "neuro_condition_or_medication", text = "Neurological condition or medication affecting attention?", options = new[] { "No", "Yes", "Prefer not to say" } },
    };

    static int[] answers;
    static string qAge = "", qMessage = "";
    static GUIStyle qLabel, qButton, qField;

    // Text for the select-screen button.
    public static string QuestionnaireButtonText() =>
        Participant.QuestionnaireDone ? "QUESTIONNAIRE   \u2713  " + Participant.Id : "QUESTIONNAIRE";

    public static void DrawQuestionnaire(float W, float H)
    {
        DetailStyles();
        if (answers == null) { answers = new int[Questions.Length]; for (int i = 0; i < answers.Length; i++) answers[i] = -1; }
        if (qLabel == null)
        {
            qLabel = new GUIStyle(GUI.skin.label) { fontSize = 21, richText = true, alignment = TextAnchor.MiddleLeft, wordWrap = true };
            qLabel.normal.textColor = new Color(0.9f, 0.92f, 0.95f);
            qButton = new GUIStyle(GUI.skin.button) { fontSize = 18, fontStyle = FontStyle.Bold };
            qField = new GUIStyle(GUI.skin.textField) { fontSize = 22, alignment = TextAnchor.MiddleLeft };
        }
        var ev = Event.current;
        if (ev.type == EventType.KeyDown && ev.keyCode == KeyCode.Escape) { QuestionnaireOpen = false; ev.Use(); return; }

        const float rowH = 50f;
        float pw = Mathf.Min(1400f, W - 40f), pad = 40f, iw = pw - pad * 2f, lw = iw * 0.42f;
        float ph = 90f + 20f + 44f + rowH * (Questions.Length + 1) + 20f + 34f + 70f + 30f;
        Rect r = new Rect((W - pw) / 2f, (H - ph) / 2f, pw, ph);
        Box(new Rect(0f, 0f, W, H), new Color(0f, 0f, 0f, 0.5f));
        Box(r, new Color(0.05f, 0.06f, 0.08f, 0.96f));
        Box(new Rect(r.x, r.y, pw, 90f), Accent);
        GUI.Label(new Rect(r.x, r.y, pw, 90f), "PARTICIPANT QUESTIONNAIRE", resultTitle);

        float x = r.x + pad, y = r.y + 110f;
        GUI.Label(new Rect(x, y, iw, 40f), "Participant ID:  <b>" + (Participant.Id ?? "") + "</b>     (filled once, before the first level)", qLabel);
        y += 44f;

        bool ageOk = int.TryParse(qAge, out int age) && age >= 10 && age <= 99;
        GUI.Label(new Rect(x, y, lw, rowH), (qMessage != "" && !ageOk ? "<color=#ff6b6b>" : "") + "Age (years)" + (qMessage != "" && !ageOk ? "</color>" : ""), qLabel);
        string typed = GUI.TextField(new Rect(x + lw, y + 6f, 140f, rowH - 12f), qAge, 2, qField);
        qAge = new string(Array.FindAll(typed.ToCharArray(), char.IsDigit));
        y += rowH;

        var choice = LevelButton(3, qButton);
        for (int i = 0; i < Questions.Length; i++)
        {
            var q = Questions[i];
            bool missing = qMessage != "" && answers[i] < 0;
            GUI.Label(new Rect(x, y, lw - 12f, rowH), (missing ? "<color=#ff6b6b>" : "") + q.text + (missing ? "</color>" : ""), qLabel);
            answers[i] = GUI.SelectionGrid(new Rect(x + lw, y + 5f, iw - lw, rowH - 10f), answers[i], q.options, q.options.Length, choice);
            y += rowH;
        }
        y += 20f;
        GUI.Label(new Rect(x, y, iw, 34f), qMessage, goalStyle);
        y += 34f;

        float bw = (iw - 16f) / 2f;
        if (GUI.Button(new Rect(x, y, bw, 70f), "CANCEL   (Esc)", LevelButton(3, detailButton))) QuestionnaireOpen = false;
        if (GUI.Button(new Rect(x + bw + 16f, y, bw, 70f), "SAVE", AccentButton(detailButton))) SubmitQuestionnaire(ageOk);
    }

    static void SubmitQuestionnaire(bool ageOk)
    {
        int missing = 0;
        foreach (int a in answers) if (a < 0) missing++;
        if (!ageOk || missing > 0)
        {
            qMessage = "<color=#ff6b6b>Please answer the questions in red" + (ageOk ? "" : " (age must be 10-99)") + ".</color>";
            return;
        }
        if (string.IsNullOrEmpty(Participant.Id)) { qMessage = "<color=#ff6b6b>Enter a Participant ID on the select screen first.</color>"; return; }

        string header = "saved_time,saved_unix_ms,participant_id,age";
        string row = DataFiles.ClockTime(DateTime.Now) + "," + DateTimeOffset.Now.ToUnixTimeMilliseconds() + "," + DataFiles.Csv(Participant.Id) + "," + qAge;
        for (int i = 0; i < Questions.Length; i++)
        {
            header += "," + Questions[i].col;
            row += "," + Questions[i].options[answers[i]];
        }
        bool ok = DataFiles.AppendRow("Questionnaire.csv", header, row);

        Participant.Age = qAge;
        Participant.Gender = Questions[0].options[answers[0]];
        Participant.QuestionnaireDoneFor = Participant.Id;
        ResetQuestionnaire();
        if (!ok) qMessage = "<color=#ffb347>Saved to Questionnaire_backup.csv - Questionnaire.csv was open in Excel. Close Excel.</color>";
        QuestionnaireOpen = !ok; // stay open so the warning is seen
    }

    // Clear the form for the next participant.
    static void ResetQuestionnaire()
    {
        qAge = ""; qMessage = "";
        if (answers != null) for (int i = 0; i < answers.Length; i++) answers[i] = -1;
    }
}
