using UdonSharp;
using UnityEngine;
public class AVTestTurnOff : UdonSharpBehaviour
{
    [UnityEngine.HideInInspector] public VRC.Udon.UdonBehaviour _avatarVerifyScanner; // [AvatarVerify:Field]
    public override void Interact() {
         OnTestTurnOff(); }
    public void OnTestTurnOff() { /* [AvatarVerify:Bind:AvatarVerifySystemOff] */ if (_avatarVerifyScanner != null) _avatarVerifyScanner.SendCustomEvent("AvatarVerifySystemOff"); /* [/AvatarVerify] */ Debug.Log("[AV Test] Turn Off event"); }
}
