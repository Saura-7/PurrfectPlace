// The whole file only exists in the Unity Editor and in Development Builds.
// A release build (what players buy) does not contain any of it.
#if UNITY_EDITOR || DEVELOPMENT_BUILD

using System;
using System.Collections.Generic;
using System.IO;                  // for reading and writing files
using System.Text;                // for StringBuilder, a fast way to build long text
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

/// <summary>
/// Watches the game while you play and writes a bug report, sorted by severity.
/// It only READS the game. It never changes money, cats or customers.
///   A = Crash / blocker      B = Major / functionality
///   C = Minor / cosmetic     D = Trivial
/// F8 = "I saw something", then press 1, 2, 3 or 4 to rate it A, B, C or D.
/// </summary>
public class GameHealthChecker : MonoBehaviour
{
    // ---------- Limits you can tune ----------
    private const float CheckEvery = 1f;          // seconds between checks
    private const float StuckAfter = 10f;         // a customer not moving for this long is stuck
    private const float FrozenAfter = 10f;        // time stopped for this long with no pause menu
    private const float LastCallStuckAfter = 30f; // customers still inside after the safety limit
    private const float RatingWindow = 6f;        // how long you have to press 1-4 after F8

    // ---------- What one bug looks like ----------
    private class Bug
    {
        public char severity;
        public string title, cause, workaround, where, when, screenshot;
        public int count = 1;          // the same bug again only raises this number
    }

    // ---------- The known-bug list (Resources/KnownBugs.json) ----------
    // [Serializable] lets Unity fill these classes from the JSON text.
    [Serializable] private class KnownBug { public string match, severity, title, cause, workaround; }
    [Serializable] private class KnownBugList { public KnownBug[] bugs; }

    // What we remember about one customer between two checks
    private class Watch
    {
        public Vector3 lastPosition;
        public float stillFor;
        public bool reported;
    }

    private readonly Dictionary<string, Bug> found = new Dictionary<string, Bug>();
    private readonly Dictionary<CustomerAI, Watch> watched = new Dictionary<CustomerAI, Watch>();
    private KnownBug[] known = new KnownBug[0];

    private string folder, reportPath, flagPath, startedAt;
    private float checkTimer, frozenFor, lastCallStuckFor, ratingTimeLeft;
    private bool writing;          // stops our own file errors from reporting themselves forever
    private string manualShot;

    // Unity runs this by itself when you press Play, so you do not add anything to the scene.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void CreateMyself()
    {
        GameObject go = new GameObject("GameHealthChecker");
        DontDestroyOnLoad(go);     // survives "Restart", which reloads the scene
        go.AddComponent<GameHealthChecker>();
    }

    private void Awake()
    {
        // Editor: a BugReports folder next to Assets. Build: the game's save folder.
        folder = Application.isEditor
            ? Path.Combine(Application.dataPath, "../BugReports")
            : Path.Combine(Application.persistentDataPath, "BugReports");
        folder = Path.GetFullPath(folder);
        Directory.CreateDirectory(Path.Combine(folder, "shots"));

        startedAt = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
        reportPath = Path.Combine(folder, $"report_{startedAt}.md");
        flagPath = Path.Combine(folder, "session_running.txt");

        TextAsset file = Resources.Load<TextAsset>("KnownBugs");
        if (file != null)
        {
            KnownBugList list = JsonUtility.FromJson<KnownBugList>(file.text);
            if (list != null && list.bugs != null) known = list.bugs;
        }

        // CRASH CHECK: the flag file is deleted when the game closes properly.
        // If it is still here, last time the game died without saying goodbye.
        if (File.Exists(flagPath))
        {
            Add("crash", 'A', "The last session did not close properly",
                "The game or the Editor crashed or was force closed. Last seen: " + File.ReadAllText(flagPath),
                "Restart the game", takeShot: false);
        }
        File.WriteAllText(flagPath, startedAt);
        WriteReport();
    }

    // "+=" means "also call my method whenever this happens". "-=" stops it.
    private void OnEnable()  { Application.logMessageReceived += OnLog; }
    private void OnDisable() { Application.logMessageReceived -= OnLog; }

    private void OnApplicationQuit()
    {
        if (File.Exists(flagPath)) File.Delete(flagPath);   // closed properly
    }

    private void Update()
    {
        ReadHotkeys();
        CheckFrozen();

        // Time.deltaTime is 0 while paused, so a paused game is never counted as "stuck"
        checkTimer += Time.deltaTime;
        if (checkTimer < CheckEvery) return;
        float passed = checkTimer;
        checkTimer = 0f;

        CheckCustomers(passed);
        CheckLastCall(passed);
        File.WriteAllText(flagPath, Situation());   // "last seen" note for the crash check
    }

    // ==========================================
    // CHECK 1: RED ERRORS
    // ==========================================

    // Unity calls this for every message in the Console
    private void OnLog(string message, string stack, LogType type)
    {
        if (writing) return;

        bool isError = type == LogType.Error || type == LogType.Exception || type == LogType.Assert;
        if (!isError) return;   // normal logs and warnings are ignored

        KnownBug match = FindKnown(message + "\n" + stack);

        string place = FirstScriptLine(stack);
        string key = "log:" + WithoutDigits(message) + place;   // same error = same key

        if (match != null)
        {
            string hint = place == "" ? match.cause : $"{match.cause} Look at {place}.";
            Add(key, match.severity[0], match.title, hint + "\n  Message: " + FirstLine(message), match.workaround);
            return;
        }

        // An exception stops the method halfway, so it is worse than a plain LogError
        char severity = type == LogType.Exception ? 'B' : 'C';
        string cause = Guess(message);

        // ...and an exception on the way through DayManager can stop the day from ever ending
        if (type == LogType.Exception && stack.Contains("DayManager.cs:"))
        {
            severity = 'A';
            cause = "This can stop the day from opening or ending. " + cause;
        }
        if (place != "") cause += $" Look at {place}.";
        Add(key, severity, FirstLine(message), cause, "Not known yet");
    }

    // A best guess from the kind of error. It points you to where to look; it is not proof.
    private static string Guess(string message)
    {
        if (message.Contains("NullReferenceException"))
            return "Something is empty: often an Inspector field not filled in, or a Find() that found nothing.";
        if (message.Contains("MissingReferenceException"))
            return "A script is still using an object that was destroyed.";
        if (message.Contains("IndexOutOfRange") || message.Contains("ArgumentOutOfRange"))
            return "A list was asked for an item it does not have (empty, or counted one too far).";
        if (message.Contains("InvalidOperationException"))
            return "Something was done at the wrong moment, such as changing a list while looping over it.";
        if (message.Contains("KeyNotFoundException"))
            return "A dictionary was asked for an entry that was never added or already removed.";
        return "Read the message and the script line below it.";
    }

    // ==========================================
    // CHECK 2: STUCK CUSTOMERS
    // ==========================================

    private void CheckCustomers(float passed)
    {
        CustomerAI[] customers = FindObjectsByType<CustomerAI>(FindObjectsSortMode.None);

        foreach (CustomerAI customer in customers)
        {
            if (!customer.TryGetComponent(out NavMeshAgent agent)) continue;

            if (!watched.TryGetValue(customer, out Watch watch))
            {
                watch = new Watch { lastPosition = customer.transform.position };
                watched.Add(customer, watch);
                continue;   // first sighting: nothing to compare with yet
            }

            float moved = Vector3.Distance(customer.transform.position, watch.lastPosition);
            watch.lastPosition = customer.transform.position;

            bool wantsToMove = !agent.isOnNavMesh ||
                (!agent.isStopped && !agent.pathPending && agent.remainingDistance > agent.stoppingDistance + 0.3f);

            watch.stillFor = wantsToMove && moved < 0.1f ? watch.stillFor + passed : 0f;

            if (watch.stillFor < StuckAfter || watch.reported) continue;
            watch.reported = true;

            string cause;
            if (!agent.isOnNavMesh) cause = "The customer is standing off the NavMesh. Check the spawn point and re-bake.";
            else if (agent.pathStatus != NavMeshPathStatus.PathComplete) cause = "No full path to the target. Something carves or blocks the floor; re-bake the NavMesh.";
            else cause = "A path exists but the customer is blocked, probably by another customer, a doorway or a collider.";

            Vector3 p = customer.transform.position;
            Add("stuck:" + customer.currentState, 'B', $"Customer stuck while {customer.currentState}",
                $"{cause} Position ({p.x:0.0}, {p.z:0.0}). See CustomerAI.cs.", "Close the shop after last call");
        }

        // Forget customers that have left (a destroyed Unity object equals null)
        List<CustomerAI> gone = new List<CustomerAI>();
        foreach (CustomerAI customer in watched.Keys)
            if (customer == null) gone.Add(customer);
        foreach (CustomerAI customer in gone) watched.Remove(customer);
    }

    // ==========================================
    // CHECK 3: THE DAY WON'T END, OR THE GAME IS FROZEN
    // ==========================================

    private void CheckLastCall(float passed)
    {
        DayManager day = DayManager.Instance;
        if (day == null || day.Phase != DayPhase.LastCall || !day.LastCallExpired || day.CustomersInside == 0)
        {
            lastCallStuckFor = 0f;
            return;
        }

        // Someone waiting at the desk is waiting for YOU, which is not a bug
        foreach (CustomerAI customer in FindObjectsByType<CustomerAI>(FindObjectsSortMode.None))
        {
            if (customer.currentState == CustomerAI.CustomerState.WaitingAtRegister) { lastCallStuckFor = 0f; return; }
        }

        lastCallStuckFor += passed;
        if (lastCallStuckFor < LastCallStuckAfter) return;

        Add("lastcall", 'B', "Customers never leave after last call",
            "A customer is inside but not heading to the desk or the exit. Check the Leaving state and ExitDoorTarget.",
            "Press the sign to Close anyway");
        lastCallStuckFor = 0f;
    }

    private void CheckFrozen()
    {
        // Time stopped on purpose always goes with the pause menu, a tip card or the day receipt
        bool frozenByMistake = Time.timeScale == 0f && !PauseMenu.IsPaused && !PauseMenu.PauseDisabled;
        float before = frozenFor;
        frozenFor = frozenByMistake ? frozenFor + Time.unscaledDeltaTime : 0f;   // unscaled = real seconds

        if (before < FrozenAfter && frozenFor >= FrozenAfter)
        {
            Add("frozen", 'A', "The game is frozen with no menu open",
                "Time.timeScale was left at 0. Something froze the game and never unfroze it (PauseMenu.cs).",
                "Press Esc twice, or restart");
        }
    }

    // ==========================================
    // MANUAL REPORTS (for things a script cannot see)
    // ==========================================

    private void ReadHotkeys()
    {
        Keyboard keys = Keyboard.current;
        if (keys == null) return;

        if (ratingTimeLeft <= 0f)
        {
            if (!keys.f8Key.wasPressedThisFrame) return;
            manualShot = TakeShot();
            ratingTimeLeft = RatingWindow;
            MessageUI.Notify("Bug marked. Press 1 = A, 2 = B, 3 = C, 4 = D");
            return;
        }

        ratingTimeLeft -= Time.unscaledDeltaTime;

        char severity = ' ';
        if (keys.digit1Key.wasPressedThisFrame) severity = 'A';
        else if (keys.digit2Key.wasPressedThisFrame) severity = 'B';
        else if (keys.digit3Key.wasPressedThisFrame) severity = 'C';
        else if (keys.digit4Key.wasPressedThisFrame) severity = 'D';

        if (severity == ' ' && ratingTimeLeft > 0f) return;   // still waiting

        if (severity == ' ') severity = 'C';   // no key pressed: file it as C so it is not lost
        ratingTimeLeft = 0f;

        Add("manual:" + manualShot, severity, "Seen by the tester: ______ (write what you saw)",
            "Open the screenshot. " + Situation(), "______", takeShot: false, shot: manualShot);
        MessageUI.Notify($"Saved as {severity}.", ToastKind.Good);
    }

    // ==========================================
    // SAVING
    // ==========================================

    private void Add(string key, char severity, string title, string cause, string workaround,
                     bool takeShot = true, string shot = "")
    {
        if (found.TryGetValue(key, out Bug old))
        {
            old.count++;
            if (old.count % 25 == 0) WriteReport();   // don't write the file every frame
            return;
        }

        found.Add(key, new Bug
        {
            severity = char.ToUpper(severity),
            title = title,
            cause = cause,
            workaround = workaround,
            where = Situation(),
            when = DateTime.Now.ToString("HH:mm:ss"),
            screenshot = takeShot ? TakeShot() : shot
        });
        WriteReport();   // saved straight away, so a crash cannot lose it
    }

    private string TakeShot()
    {
        string name = $"shots/{DateTime.Now:yyyy-MM-dd_HH-mm-ss-fff}.png";
        ScreenCapture.CaptureScreenshot(Path.Combine(folder, name));
        return name;
    }

    private void WriteReport()
    {
        writing = true;
        try
        {
            StringBuilder text = new StringBuilder();
            text.AppendLine($"# Bug report, session {startedAt}");
            text.AppendLine();
            text.AppendLine($"A: {Count('A')}   B: {Count('B')}   C: {Count('C')}   D: {Count('D')}");

            AddSection(text, 'A', "Crash / Blocker");
            AddSection(text, 'B', "Major / Functionality");
            AddSection(text, 'C', "Minor / Cosmetic");
            AddSection(text, 'D', "Trivial");

            File.WriteAllText(reportPath, text.ToString());
        }
        catch (IOException) { }   // e.g. the file is open in another program; the next save retries
        finally { writing = false; }
    }

    private void AddSection(StringBuilder text, char severity, string name)
    {
        text.AppendLine();
        text.AppendLine($"## {severity} - {name}");
        if (Count(severity) == 0) { text.AppendLine("None."); return; }

        foreach (Bug bug in found.Values)
        {
            if (bug.severity != severity) continue;
            text.AppendLine();
            text.AppendLine($"### {bug.title}  (seen {bug.count}x)");
            text.AppendLine($"- First seen: {bug.when}, {bug.where}");
            text.AppendLine($"- Likely cause: {bug.cause}");
            text.AppendLine($"- Workaround: {bug.workaround}");
            if (!string.IsNullOrEmpty(bug.screenshot)) text.AppendLine($"- Screenshot: {bug.screenshot}");
        }
    }

    // ==========================================
    // SMALL HELPERS
    // ==========================================

    private int Count(char severity)
    {
        int n = 0;
        foreach (Bug bug in found.Values) if (bug.severity == severity) n++;
        return n;
    }

    private static string Situation()
    {
        DayManager day = DayManager.Instance;
        return day == null ? "no day running" : $"Day {day.Day}, {day.Phase}";
    }

    private KnownBug FindKnown(string text)
    {
        foreach (KnownBug bug in known)
            if (!string.IsNullOrEmpty(bug.match) && text.Contains(bug.match)) return bug;
        return null;
    }

    private static string FirstLine(string text) => text.Split('\n')[0].Trim();

    // Finds "(at Assets/.../Script.cs:42)" in the error's call stack, skipping this script
    private static string FirstScriptLine(string stack)
    {
        foreach (string line in stack.Split('\n'))
        {
            int start = line.IndexOf("(at Assets/", StringComparison.Ordinal);
            if (start < 0 || line.Contains("GameHealthChecker")) continue;
            return line.Substring(start + 4).Trim().TrimEnd(')');
        }
        return "";
    }

    // "Cage 3 failed" and "Cage 4 failed" should count as the same bug
    private static string WithoutDigits(string text)
    {
        StringBuilder result = new StringBuilder();
        foreach (char c in FirstLine(text))
            if (!char.IsDigit(c)) result.Append(c);
        return result.ToString();
    }
}

#endif
