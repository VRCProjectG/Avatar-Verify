using UdonSharp;
using UnityEngine;

public class AVTestClearBypass : UdonSharpBehaviour
{
    [UnityEngine.HideInInspector] public VRC.Udon.UdonBehaviour _avatarVerifyScanner; // [AvatarVerify:Field]
    public override void Interact()
    {
        OnTestClearBypass();
    }

    public void OnTestClearBypass()
    {
        if (_avatarVerifyScanner != null) _avatarVerifyScanner.SendCustomEvent("AvatarVerifyClearExempt"); // [AvatarVerify:Bind:AvatarVerifyClearExempt]
        Debug.Log("[AV Test] Clear Bypass event");
    }
}
