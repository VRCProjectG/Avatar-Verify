using UdonSharp;
using UnityEngine;
public class AVTestBypass : UdonSharpBehaviour
{
    [UnityEngine.HideInInspector] public VRC.Udon.UdonBehaviour _avatarVerifyScanner; // [AvatarVerify:Field]
    public override void Interact() { OnTestBypass(); }
    public void OnTestBypass() { /* [AvatarVerify:Bind:AvatarVerifyExempt] */ if (_avatarVerifyScanner != null) _avatarVerifyScanner.SendCustomEvent("AvatarVerifyExempt"); /* [/AvatarVerify] */ Debug.Log("[AV Test] Bypass event"); }
}
