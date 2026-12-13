using UdonSharp;
using UnityEngine;
using TMPro;
using VRC.Udon;

// In-world self-test board for real VRChat (local only, nothing synced, nothing uploaded).
// It watches the scanner and proves both directions of the Editor-linked events end to end:
//   1. Control in:  a button script calls the scanner (AvatarVerifySystemOn/Off/Toggle/Exempt/ClearExempt)
//                   -> the scanner state changes -> this board shows "State changed".
//   2. Result out:  the scanner then sends its result event -> avResultSerial goes up -> this board
//                   checks it matches what should be sent and shows PASS or FAIL.
// Only needs: scanner = the AvatarVerifyScanner UdonBehaviour, display = a TextMeshPro.
// It does not need to be in the scanner's listener list and changes nothing on the scanner.
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class AVEventProbe : UdonSharpBehaviour
{
    public UdonBehaviour scanner;
    public TMP_Text display;
    [Tooltip("Seconds to wait for the result event after a state change before calling it FAIL.")]
    public float waitSeconds = 3f;

    private const int HistoryMax = 8;
    private string[] history;
    private int historyCount = 0;

    private bool ready = false;
    private bool lastSystem;
    private int lastReason;
    private int lastSerial;
    private int changes = 0;
    private int passes = 0;
    private int fails = 0;

    // pending check after a state change
    private bool pending = false;
    private int pendingReason;
    private int pendingSerial;
    private float pendingAt;
    private bool sawChecking;

    private void Start()
    {
        history = new string[HistoryMax];
        SendCustomEventDelayedSeconds(nameof(_Tick), 1f);
        Render("Waiting for the scanner");
    }

    public void _Tick()
    {
        SendCustomEventDelayedSeconds(nameof(_Tick), 0.2f);
        if (scanner == null) { Render("Scanner not assigned"); return; }

        bool system = ReadBool("systemEnabled", true);
        bool exempt = ReadBool("avExempt", false) || ReadBool("boundExempt", false);
        bool boundOff = ReadBool("boundSystemOff", false);
        int reason = exempt ? 1 : ((!system || boundOff) ? 2 : 0);
        int serial = ReadInt("avResultSerial");
        int result = ReadInt("avResult");
        int bypass = ReadInt("avResultBypass");

        if (!ready)
        {
            ready = true;
            lastSystem = system; lastReason = reason; lastSerial = serial;
            Add("Start: " + StateText(system, reason));
            Render(null);
            return;
        }

        bool changed = system != lastSystem || reason != lastReason;
        if (changed)
        {
            changes++;
            Add("State changed: " + StateText(lastSystem, lastReason) + " -> " + StateText(system, reason));
            if (pending) Finish(false, "replaced by a newer change before its event");
            // A change that keeps the same bypass reason (e.g. Turn On while exempt) sends nothing by design.
            if (reason != lastReason)
            {
                pending = true;
                pendingReason = reason;
                pendingSerial = lastSerial;
                pendingAt = Time.time;
                sawChecking = false;
            }
            else Add("  no event expected (same result)");
            lastSystem = system; lastReason = reason;
        }

        if (serial != lastSerial)
        {
            Add("Event #" + serial + ": " + ResultText(result, bypass));
            if (pending && serial > pendingSerial) Judge(result, bypass);
            lastSerial = serial;
        }

        if (pending && Time.time - pendingAt > waitSeconds)
        {
            if (pendingReason == 0 && sawChecking) Finish(true, "Checking sent, real result still measuring");
            else Finish(false, "no event within " + waitSeconds.ToString("0") + " s");
        }
        Render(null);
    }

    private void Judge(int result, int bypass)
    {
        if (pendingReason != 0)
        {
            // Turned off or exempt: expect Pass with the matching bypass reason.
            if (result == 1 && bypass == pendingReason) Finish(true, "Pass with bypass " + bypass);
            else Finish(false, "expected Pass bypass " + pendingReason + ", got " + ResultText(result, bypass));
            return;
        }
        // Back to real checking: expect Checking, then a real result (Pass/Over/Unable) or Checks off.
        if (result == 0) { sawChecking = true; return; }
        if (bypass == 0 && result >= 1 && result <= 4) Finish(true, "real result " + ResultText(result, bypass));
        else Finish(false, "expected a real check, got " + ResultText(result, bypass));
    }

    private void Finish(bool ok, string why)
    {
        pending = false;
        if (ok) passes++; else fails++;
        string line = (ok ? "  PASS: " : "  FAIL: ") + why + " (" + (Time.time - pendingAt).ToString("0.0") + " s)";
        Add(line);
        Debug.Log("[AVEventProbe]" + line);
    }

    private string StateText(bool system, int reason)
    {
        return "System " + (system ? "ON" : "OFF") + (reason == 1 ? ", Bypass" : "");
    }

    private string ResultText(int result, int bypass)
    {
        string r = result == 0 ? "Checking" : result == 1 ? "Pass" : result == 2 ? "Over limit" : result == 3 ? "Unable" : result == 4 ? "Checks off" : "?";
        if (result == 1 && bypass == 1) r += " (bypass)";
        else if (result == 1 && bypass == 2) r += " (system off)";
        return r;
    }

    private void Add(string line)
    {
        string stamped = Time.time.ToString("0.0") + "s " + line;
        Debug.Log("[AVEventProbe] " + stamped);
        if (historyCount < HistoryMax) { history[historyCount] = stamped; historyCount++; return; }
        for (int i = 1; i < HistoryMax; i++) history[i - 1] = history[i];
        history[HistoryMax - 1] = stamped;
    }

    private void Render(string message)
    {
        if (display == null) return;
        string s = "EVENT SELF-TEST\n";
        if (message != null) { display.text = s + message; return; }
        s += "Now: " + StateText(lastSystem, lastReason) + "  | events " + lastSerial + "\n";
        s += "Changes " + changes + "  PASS " + passes + "  FAIL " + fails + (pending ? "  (waiting...)" : "") + "\n";
        for (int i = 0; i < historyCount; i++) s += "\n" + history[i];
        display.text = s;
    }

    private bool ReadBool(string name, bool fallback)
    {
        if (scanner.GetProgramVariableType(name) != typeof(bool)) return fallback;
        object v = scanner.GetProgramVariable(name);
        return v == null ? fallback : (bool)v;
    }

    private int ReadInt(string name)
    {
        if (scanner.GetProgramVariableType(name) != typeof(int)) return 0;
        object v = scanner.GetProgramVariable(name);
        return v == null ? 0 : (int)v;
    }
}
