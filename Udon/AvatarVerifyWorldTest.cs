using UdonSharp;
using UnityEngine;
using VRC.Udon;

// A local-only test source for the Events tab. Add this to an interactable object.
public class AvatarVerifyWorldTest : UdonSharpBehaviour
{
    public UdonBehaviour scanner;
    public override void Interact() { OnTestEvent(); }
    public void OnTestEvent() { Debug.Log("[AvatarVerify test] Event invoked"); }

    public void OnAvatarVerifyChecking() { LogResult("Checking"); }
    public void OnAvatarVerifyPass() { LogResult("Pass"); }
    public void OnAvatarVerifyOverLimit() { LogResult("OverLimit"); }
    public void OnAvatarVerifyUnable() { LogResult("Unable"); }
    public void OnAvatarVerifyChecksOff() { LogResult("ChecksOff"); }
    public void OnAvatarVerifyResult() { LogResult("AnyResult"); }

    private void LogResult(string name)
    {
        if (scanner == null) { Debug.Log("[AvatarVerify test] " + name + " scanner not assigned"); return; }
        Debug.Log("[AvatarVerify test] " + name + " result=" + scanner.GetProgramVariable("avResult") + " bypass=" + scanner.GetProgramVariable("avResultBypass"));
    }
}

