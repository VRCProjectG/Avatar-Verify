using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon.Common;

/// <summary>
/// Lives on the same VRC Player Object as PlayerStatsReporter (one copy per player, owned by that player).
/// Holds the avatar numbers that the player's OWN client measured (AvatarVerifyScanner scans only the local avatar)
/// and syncs them to everyone. Kept separate from PlayerStatsReporter so the two are sent as separate network
/// packets: an avatar / outfit change sends only these numbers, and the periodic device report (FPS etc.,
/// only when the player shares it) never re-sends the avatar numbers.
/// Always shared: these are the same numbers the board shows for everyone.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
public class AvatarVerifyPlayerSync : UdonSharpBehaviour
{
    [UdonSynced] [HideInInspector] public bool avHas;
    [UdonSynced] [HideInInspector] public byte avStatus;     // 0 = measuring, 1 = settled, 2 = approx (never settled)
    [UdonSynced] [HideInInspector] public byte avProgress;   // identical readings so far
    [UdonSynced] [HideInInspector] public short avGen;       // +1 every time the measurement restarts (avatar / outfit change)
    [UdonSynced] [HideInInspector] public int avTris;
    [UdonSynced] [HideInInspector] public int avParticles;
    [UdonSynced] [HideInInspector] public int avMats;
    [UdonSynced] [HideInInspector] public float avTexMB;
    [UdonSynced] [HideInInspector] public float avTexUniqueMB;
    // [0..3] texture MB by type, [4..7] tris by shader family, [8..11] mats by family, [12..15] texture MB by family
    [UdonSynced] [HideInInspector] public float[] avDetail = new float[16];
    // per texture slot (material property, e.g. _MainTex): the LARGEST texture used in that slot on the visible avatar.
    // avTexSlot = slot index (AvatarVerifyScanner's slot list), avTexKB = its estimated size in KB. Only filled slots are sent.
    [UdonSynced] [HideInInspector] public short[] avTexSlot = new short[0];
    [UdonSynced] [HideInInspector] public float[] avTexKB = new float[0];

    // Only CHANGES are sent, so a lost packet would never be repeated once the numbers settle.
    // A player who just joined measures (and sends) within ~1.5 s, often before their network is ready.
    // -> wait for the network, confirm every send (OnPostSerialization) and retry until it succeeds.
    private bool pending;
    private bool retryScheduled;

    private void Send()
    {
        pending = true;
        if (!Networking.IsNetworkSettled) { ScheduleRetry(); return; }
        RequestSerialization();
    }

    private void ScheduleRetry()
    {
        if (retryScheduled) return;
        retryScheduled = true;
        SendCustomEventDelayedSeconds(nameof(_Retry), 1f);
    }

    public void _Retry()
    {
        retryScheduled = false;
        if (pending && Networking.IsOwner(gameObject)) Send();
    }

    public override void OnPostSerialization(SerializationResult result)
    {
        if (result.success) pending = false;
        else ScheduleRetry();
    }

    // safety net: someone new arrived -> send my current numbers once more
    public override void OnPlayerJoined(VRCPlayerApi player)
    {
        if (avHas && Networking.IsOwner(gameObject)) Send();
    }

    /// Called by AvatarVerifyScanner on the owner after a texture pass. Sends only when the list changed.
    public void SetTextureSlots(short[] slots, float[] kbs, int count)
    {
        if (!Networking.IsOwner(gameObject)) return;
        bool changed = count != avTexSlot.Length;
        for (int k = 0; k < count && !changed; k++)
            if (slots[k] != avTexSlot[k] || Mathf.Abs(kbs[k] - avTexKB[k]) > 1f) changed = true;
        if (!changed) return;
        short[] ns = new short[count];
        float[] nk = new float[count];
        for (int k = 0; k < count; k++) { ns[k] = slots[k]; nk[k] = kbs[k]; }
        avTexSlot = ns;
        avTexKB = nk;
        Send();
    }

    /// Called by AvatarVerifyScanner on the owner after each self scan. Sends only when something changed.
    public void SetAvatarStats(byte status, byte progress, short gen, int tris, int particles, int mats,
                               float texMB, float texUniqueMB, float[] detail)
    {
        if (!Networking.IsOwner(gameObject)) return;
        bool changed = !avHas || status != avStatus || progress != avProgress || gen != avGen || tris != avTris ||
                       particles != avParticles || mats != avMats ||
                       Mathf.Abs(texMB - avTexMB) > 0.05f || Mathf.Abs(texUniqueMB - avTexUniqueMB) > 0.05f;
        for (int k = 0; k < 16 && !changed; k++) if (Mathf.Abs(detail[k] - avDetail[k]) > 0.05f) changed = true;
        if (!changed) return;
        avHas = true;
        avStatus = status;
        avProgress = progress;
        avGen = gen;
        avTris = tris;
        avParticles = particles;
        avMats = mats;
        avTexMB = texMB;
        avTexUniqueMB = texUniqueMB;
        for (int k = 0; k < 16; k++) avDetail[k] = detail[k];
        Send();
    }
}
