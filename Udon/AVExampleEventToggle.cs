using UdonSharp;
using UnityEngine;

// Example source event. Bind OnTestToggle to Toggle Checking in Avatar Verify > Events.
public class AVExampleEventToggle : UdonSharpBehaviour
{
    [UnityEngine.HideInInspector] public VRC.Udon.UdonBehaviour _avatarVerifyScanner; // [AvatarVerify:Field]
    public override void Interact()
    {
        OnTestToggle();
    }

    public void OnTestToggle()
    {
        if (_avatarVerifyScanner != null) _avatarVerifyScanner.SendCustomEvent("AvatarVerifySystemToggle"); // [AvatarVerify:Bind:AvatarVerifySystemToggle]
        Debug.Log("[Avatar Verify example] OnTestToggle invoked");
    }
}
