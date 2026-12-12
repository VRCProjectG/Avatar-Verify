using UdonSharp;
using UnityEngine;
public class AVTestTurnOn : UdonSharpBehaviour
{
    [UnityEngine.HideInInspector] public VRC.Udon.UdonBehaviour _avatarVerifyScanner; // [AvatarVerify:Field]
    public override void Interact() {
         OnTestTurnOn(); }
    public void OnTestTurnOn() { /* [AvatarVerify:Bind:AvatarVerifySystemOn] */ if (_avatarVerifyScanner != null) _avatarVerifyScanner.SendCustomEvent("AvatarVerifySystemOn"); /* [/AvatarVerify] */ Debug.Log("[AV Test] Turn On event"); }
}
