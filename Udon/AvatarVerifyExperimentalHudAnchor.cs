using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

// Experimental helper. This is not attached to the production prefab.
// Both experimental panel and text materials need this same local anchor.
public class AvatarVerifyExperimentalHudAnchor : UdonSharpBehaviour
{
    private int anchorId;

    private void Start()
    {
        anchorId = VRCShader.PropertyToID("_Udon_AVAnchorWorldToLocal");
    }

    private void LateUpdate()
    {
        VRCPlayerApi player = Networking.LocalPlayer;
        if (!Utilities.IsValid(player)) return;
        VRCPlayerApi.TrackingData head = player.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
        Matrix4x4 worldToAnchor = Matrix4x4.TRS(head.position, head.rotation, Vector3.one).inverse;
        VRCShader.SetGlobalMatrix(anchorId, worldToAnchor);
    }
}
