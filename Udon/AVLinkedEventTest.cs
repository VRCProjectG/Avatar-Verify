using UdonSharp;
using UnityEngine;
using TMPro;
using VRC.Udon;

// Optional scene test: calls the creator's actual linked source event, not the scanner directly.
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class AVLinkedEventTest : UdonSharpBehaviour
{
    public UdonBehaviour linkedScript;
    public string linkedEvent;
    public UdonBehaviour scanner;
    public TMP_Text display;
    private bool beforeEnabled;
    private bool beforeExempt;
    private int beforeSerial;
    private bool pending;

    public override void Interact()
    {
        if (linkedScript == null || scanner == null || string.IsNullOrEmpty(linkedEvent))
        {
            if (display != null) display.text = "EVENT TEST\nSet script, event and scanner in Unity";
            return;
        }
        if (pending) return;
        beforeEnabled = (bool)scanner.GetProgramVariable("systemEnabled");
        beforeExempt = (bool)scanner.GetProgramVariable("avExempt");
        beforeSerial = (int)scanner.GetProgramVariable("avResultSerial");
        pending = true;
        if (display != null) display.text = "EVENT TEST\nCalling " + linkedEvent + "\nWaiting for scanner...";
        Debug.Log("[AVLinkedEventTest] Calling " + linkedEvent + " on " + linkedScript.gameObject.name);
        linkedScript.SendCustomEvent(linkedEvent);
        SendCustomEventDelayedSeconds(nameof(ShowOutcome), 1f);
    }

    public void ShowOutcome()
    {
        if (!pending || scanner == null) return;
        pending = false;
        bool enabledNow = (bool)scanner.GetProgramVariable("systemEnabled");
        bool exemptNow = (bool)scanner.GetProgramVariable("avExempt");
        int serialNow = (int)scanner.GetProgramVariable("avResultSerial");
        string outcome = "EVENT TEST: " + linkedEvent
            + "\nChecking: " + (beforeEnabled ? "ON" : "OFF") + " -> " + (enabledNow ? "ON" : "OFF")
            + "\nBypass: " + (beforeExempt ? "ON" : "OFF") + " -> " + (exemptNow ? "ON" : "OFF")
            + "\nResult event count: " + beforeSerial + " -> " + serialNow
            + "\nNo change can be expected if already in that state.";
        if (display != null) display.text = outcome;
        Debug.Log("[AVLinkedEventTest] " + outcome);
    }
}
