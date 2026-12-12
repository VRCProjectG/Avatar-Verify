using UdonSharp;
using UnityEngine;
public class AVTestResults : UdonSharpBehaviour
{
    public void OnAvatarVerifyChecking() { Debug.Log("[AV Test] Checking"); }
    public void OnAvatarVerifyPass() { Debug.Log("[AV Test] Pass"); }
    public void OnAvatarVerifyOverLimit() { Debug.Log("[AV Test] Over Limit"); }
    public void OnAvatarVerifyUnable() { Debug.Log("[AV Test] Unable"); }
    public void OnAvatarVerifyChecksOff() { Debug.Log("[AV Test] Checks Off"); }
    public void OnAvatarVerifyResult() { Debug.Log("[AV Test] Result"); }
}
