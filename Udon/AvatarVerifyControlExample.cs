using UdonSharp;
using UnityEngine;
using VRC.Udon;

/// <summary>Example local controls for Avatar Verify. Assign the scanner's UdonBehaviour.</summary>
public class AvatarVerifyControlExample : UdonSharpBehaviour
{
    [Tooltip("The UdonBehaviour backing the Avatar Verify Scanner in this scene.")]
    public UdonBehaviour scanner;

    public void TurnCheckingOn() { SendControl("AvatarVerifySystemOn"); }
    public void TurnCheckingOff() { SendControl("AvatarVerifySystemOff"); }
    public void BypassPlayer() { SendControl("AvatarVerifyExempt"); }
    public void ClearBypass() { SendControl("AvatarVerifyClearExempt"); }

    private void SendControl(string eventName)
    {
        if (scanner != null) scanner.SendCustomEvent(eventName);
    }
}
