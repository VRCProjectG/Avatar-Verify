using UdonSharp;
using UnityEngine;
using TMPro;
using VRC.Udon;

// Local-only display for the example scene.
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class AVTestResults : UdonSharpBehaviour
{
    public UdonBehaviour scanner;
    public TMP_Text display;

    private void Start() { if (display != null) display.text = "AVATAR VERIFY\nWaiting for a result"; }
    public void OnAvatarVerifyChecking() { Show("Checking"); }
    public void OnAvatarVerifyPass() { Show("Pass"); }
    public void OnAvatarVerifyOverLimit() { Show("Over limit"); }
    public void OnAvatarVerifyUnable() { Show("Unable to check"); }
    public void OnAvatarVerifyChecksOff() { Show("Checks off"); }
    public void OnAvatarVerifyResult()
    {
        if (display != null) display.text += "\nEvent: Any Result";
        if (scanner != null)
        {
            Debug.Log("[AVTestResults] Event=AnyResult avResult=" + scanner.GetProgramVariable("avResult")
                + " avResultBypass=" + scanner.GetProgramVariable("avResultBypass")
                + " avResultSerial=" + scanner.GetProgramVariable("avResultSerial"));
        }
    }
    private void Show(string status)
    {
        if (scanner == null) return;
        int result = (int)scanner.GetProgramVariable("avResult");
        int bypass = (int)scanner.GetProgramVariable("avResultBypass");
        int serial = (int)scanner.GetProgramVariable("avResultSerial");
        Debug.Log("[AVTestResults] Event=" + status + " avResult=" + result + " avResultBypass=" + bypass + " avResultSerial=" + serial);
        if (display == null) return;
        string note = bypass == 1 ? "\nExempt: no check" : bypass == 2 ? "\nSystem off: no check" : "";
        string values = "";
        if (bypass == 0 && (result == 1 || result == 2))
            values = "\nTriangles: " + scanner.GetProgramVariable("avResultTriangles") + "\nMaterials: " + scanner.GetProgramVariable("avResultMaterials") + "\nVRAM ~ " + scanner.GetProgramVariable("avResultVramMB") + " MB";
        display.text = "AVATAR VERIFY\nEvent: " + status + note + values + "\nLocal player | estimates";
    }
}
