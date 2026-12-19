using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDK3.Rendering;
using VRC.SDKBase;
using VRC.Udon.Common.Interfaces;

/// <summary>
/// Counts the triangles of every player's avatar WITHOUT any badge.
///
/// How: a disabled world camera renders the Player / PlayerLocal layers with a replacement shader
/// (Hidden/projectG/AvatarVerify/TriangleCounter). Its geometry shader emits one point per rendered triangle
/// into the pixel of the nearest player (additive), so pixel i of a 1-row RFloat RenderTexture holds the
/// triangle count of player slot i. VRCAsyncGPUReadback brings the numbers back into Udon.
///
/// Notes: counts what is actually RENDERED on this client -- toggled-off meshes are not counted (VRChat's
/// Avatar Stats does count them), and avatars hidden by safety settings count as their fallback/impostor.
/// Runs locally on every client; nothing is synced.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class AvatarVerifyScanner : UdonSharpBehaviour
{
    [Header("Setup (filled by Tools > projectG > Avatar Verify > Add Avatar Verify to Current Scene)")]
    public Camera scanCamera;
    public Shader counterShader;
    [Tooltip("Hidden/projectG/AvatarVerify/TriangleCounterTex: the texture pass, rendered only when a player's textures need re-checking")]
    public Shader textureShader;
    [Tooltip("Re-check the textures of a settled player at most this often (seconds). Avatar changes are re-checked right away.")]
    public float textureRescan = 30f;
    public RenderTexture resultTexture; // 16384 x 1 RFloat: 80 players x 20 values, then 80 players x 167 texture slots

    [Header("Settings")]
    public int limit = 300000;
    [Tooltip("Off: limit is checked against mesh triangles only (like Avatar Stats 'Triangles'). On: against mesh + particles.")]
    public bool limitIncludesParticles = true;
    [Header("Avatar check limits (0 disables a check)")]
    [Tooltip("Maximum visible material slots. This is a provisional world setting.")]
    public int verifyMaterialLimit = 40;
    [Tooltip("Maximum estimated visible avatar VRAM in MB. This is not actual measured VRAM.")]
    public float verifyVramLimitMB = 200f;
    [Header("Check switches (Off = not checked; the limit number above is kept)")]
    [Tooltip("Check triangles against 'limit'. A check is on only when its switch is on AND its limit is above 0.")]
    public bool checkTriangles = true;
    [Tooltip("Check material slots against 'verifyMaterialLimit'.")]
    public bool checkMaterials = true;
    [Tooltip("Check the VRAM estimate against 'verifyVramLimitMB'.")]
    public bool checkVram = true;

    [Header("Creator events (optional, local player only, nothing is synced)")]
    [Tooltip("Your own Udon/UdonSharp behaviours that should hear the local player's result. Avatar Verify only calls " +
             "the event names below on them, one frame later, and never reads, changes, enables or disables anything of theirs. " +
             "Empty = no events are sent.")]
    public VRC.Udon.UdonBehaviour[] eventListeners;
    // Standard fallback names. Not shown in the Editor any more: each listener's dropdown choice (listenerOn* below)
    // is what gets sent. These are used only for a listener entry that is empty or missing (older scenes, a listener
    // added through the raw array), so such listeners still get the standard event names.
    [HideInInspector] public string eventOnPass = "OnAvatarVerifyPass";
    [HideInInspector] public string eventOnOverLimit = "OnAvatarVerifyOverLimit";
    [HideInInspector] public string eventOnUnable = "OnAvatarVerifyUnable";
    [HideInInspector] public string eventOnChecksOff = "OnAvatarVerifyChecksOff";
    // Checking: sent once when a new check starts, when the built-in HUD would show 'Checking'
    // (not for an outfit change on a passing avatar).
    [HideInInspector] public string eventOnChecking = "OnAvatarVerifyChecking";
    // Any Result: sent after every one of the above; the script reads avResult.
    [HideInInspector] public string eventOnResultChanged = "OnAvatarVerifyResult";
    [Tooltip("Per-listener choice, same index as eventListeners, filled by the Editor's event picker. " +
             "Empty entry or missing index = standard event name. \"-\" = send nothing to that listener for this result.")]
    public string[] listenerOnPass;
    public string[] listenerOnOverLimit;
    public string[] listenerOnUnable;
    public string[] listenerOnChecksOff;
    public string[] listenerOnResult;
    public string[] listenerOnChecking;
    [Tooltip("Off: the built-in HUD capsule/card is never shown, but checking, sounds (see Sound settings) and events run " +
             "exactly the same, so a creator can draw their own HUD from the events. Default on.")]
    public bool showBuiltInHud = true;

    [Header("Creator control (local player only, nothing is synced)")]
    [Tooltip("Off = Avatar Verify lets the local player pass without checking (pass HUD, no sound, Pass event with avResultBypass = 2). " +
             "Creator scripts switch it with AvatarVerifySystemOn / AvatarVerifySystemOff. An exemption (AvatarVerifyExempt) overrides this switch.")]
    public bool systemEnabled = true;
    // Exemption granted by a creator script for this local player (AvatarVerifyExempt / AvatarVerifyClearExempt).
    // It wins over systemEnabled: switching the system back on does not check an exempt player.
    [System.NonSerialized] public bool avExempt = false;
    // Control picked per listener in the Editor (same index as eventListeners), like the outgoing event picker:
    // the name of a public bool variable on that listener. Empty or "-" = not bound. A leading "!" reads it inverted.
    // listenerExemptVar: true = the local player is exempt.  listenerSystemVar: false = checking is off.
    // Read about 5 times a second, read-only; nothing of the listener is changed.
    // Exempt stays a level (not a one-time event): the player is exempt WHILE the bound bool is true.
    // Editor wording: "Let this player pass without checking while <variable> is On / Off" ("!" = Off).
    [Tooltip("Per-listener bool variable: while it is true, the local player passes without checking. Empty or \"-\" = not bound. \"!name\" = while it is false.")]
    public string[] listenerExemptVar;
    // Older single switch (level): false = checking off while it stays false. Kept so existing scenes still work;
    // the Editor now offers the separate Turn On / Turn Off pickers below instead.
    [HideInInspector] public string[] listenerSystemVar;
    // Separate Turn On / Turn Off (like two events): each bound bool acts once at the moment it becomes true
    // (also when it is already true at world start). Setting it back to false does nothing, so the switch stays
    // where the last one left it. Both turning true in the same read: Turn On wins (checking is the safe side).
    [Tooltip("Per-listener bool variable: when it becomes true, checking turns ON. Empty or \"-\" = not bound. \"!name\" = when it becomes false.")]
    public string[] listenerSystemOnVar;
    [Tooltip("Per-listener bool variable: when it becomes true, checking turns OFF. Empty or \"-\" = not bound. \"!name\" = when it becomes false.")]
    public string[] listenerSystemOffVar;
    private bool boundExempt = false;
    private bool boundSystemOff = false;
    private bool[] prevSystemOn;
    private bool[] prevSystemOff;
    private float lastBindingRead = -1f;

    // Read-only result snapshot for creator scripts (written only here; values a listener writes are overwritten).
    // avResult: 0 = no result yet / checking, 1 = pass, 2 = over limit, 3 = unable to check, 4 = all checks off.
    [System.NonSerialized] public int avResult = 0;
    [System.NonSerialized] public int avResultTriangles = 0;
    [System.NonSerialized] public int avResultMaterials = 0;
    [System.NonSerialized] public float avResultVramMB = 0f;
    [System.NonSerialized] public bool avResultTriOver = false;
    [System.NonSerialized] public bool avResultMatOver = false;
    [System.NonSerialized] public bool avResultVramOver = false;
    [System.NonSerialized] public bool avResultApproximate = false;
    [System.NonSerialized] public int avResultSerial = 0;   // +1 on every event, so a script can tell repeats apart
    // Why the result is a pass without a check: 0 = real check, 1 = exempt, 2 = system off.
    [System.NonSerialized] public int avResultBypass = 0;
    private int avNotifiedResult = 0;
    private int avNotifiedGeneration = -1;
    private int avNotifiedBypass = 0;

    // ---- Inbound events: creator scripts call these with SendCustomEvent("...") or directly from UdonSharp. ----
    // Priority: exempt  >  system off  >  normal check.
    /// Let the local player pass without checking. Stays until AvatarVerifyClearExempt, also across avatar changes
    /// and while the system is switched back on.
    public void AvatarVerifyExempt()
    {
        avExempt = true;
    }
    /// Remove the exemption: back to the system switch (off = pass, on = check again from "Checking").
    public void AvatarVerifyClearExempt() { avExempt = false; }
    /// Switch checking off: everyone not already exempt passes without a check.
    public void AvatarVerifySystemOff()
    {
        systemEnabled = false;
    }
    /// Switch checking back on: non-exempt players are checked again from "Checking". Exempt players stay passed.
    public void AvatarVerifySystemOn() { systemEnabled = true; }
    /// Toggle the local checking switch; explicit exemptions still take precedence.
    public void AvatarVerifySystemToggle()
    {
        if (systemEnabled) AvatarVerifySystemOff();
        else AvatarVerifySystemOn();
    }
    /// 0 = checked normally, 1 = exempt, 2 = system off.
    /// Manual events and bound variables are combined: exempt if either says exempt, off if either says off.
    public int GetBypassReason() { return (avExempt || boundExempt) ? 1 : ((!systemEnabled || boundSystemOff) ? 2 : 0); }

    /// Reads the bound bool variables (listenerExemptVar / listenerSystemVar). Missing, renamed or non-bool
    /// variables count as not bound, so a broken binding never blocks or exempts anyone by accident.
    private void ReadControlBindings()
    {
        if (Time.time - lastBindingRead < 0.2f && lastBindingRead >= 0f) return;
        lastBindingRead = Time.time;
        bool ex = false;
        bool off = false;
        bool turnOn = false;
        bool turnOff = false;
        if (eventListeners != null)
        {
            int n = eventListeners.Length;
            if (prevSystemOn == null || prevSystemOn.Length != n) { prevSystemOn = new bool[n]; prevSystemOff = new bool[n]; }
            for (int k = 0; k < n; k++)
            {
                VRC.Udon.UdonBehaviour target = eventListeners[k];
                if (!Utilities.IsValid(target)) { prevSystemOn[k] = false; prevSystemOff[k] = false; continue; }
                if (ReadBoundBool(target, listenerExemptVar, k) == 1) ex = true;
                if (ReadBoundBool(target, listenerSystemVar, k) == 0) off = true;
                bool onNow = ReadBoundBool(target, listenerSystemOnVar, k) == 1;
                bool offNow = ReadBoundBool(target, listenerSystemOffVar, k) == 1;
                if (onNow && !prevSystemOn[k]) turnOn = true;
                if (offNow && !prevSystemOff[k]) turnOff = true;
                prevSystemOn[k] = onNow;
                prevSystemOff[k] = offNow;
            }
        }
        if (turnOn) systemEnabled = true;
        else if (turnOff) systemEnabled = false;
        boundExempt = ex;
        boundSystemOff = off;
    }

    /// -1 = not bound / unreadable, 0 = false, 1 = true (after the optional "!" inversion).
    private int ReadBoundBool(VRC.Udon.UdonBehaviour target, string[] names, int index)
    {
        if (names == null || index >= names.Length) return -1;
        string n = names[index];
        if (string.IsNullOrEmpty(n)) return -1;
        n = n.Trim();
        bool invert = n.StartsWith("!");
        if (invert) n = n.Substring(1).Trim();
        if (n.Length == 0 || n == "-") return -1;
        if (target.GetProgramVariableType(n) != typeof(bool)) return -1;
        object v = target.GetProgramVariable(n);
        if (v == null) return -1;
        bool b = (bool)v;
        if (invert) b = !b;
        return b ? 1 : 0;
    }

    [Tooltip("Mesh VRAM estimate per rendered triangle: ~0.6 vertices/triangle x (80 B vertex data + 40 B GPU-skinning buffer) + 6 B indices. Blendshapes not included.")]
    public float meshBytesPerTriangle = 78f;
    [Tooltip("Mesh RAM estimate per rendered triangle: ~0.6 vertices/triangle x 80 B (CPU copy kept because avatar meshes must be Read/Write) + 6 B indices.")]
    public float meshRamBytesPerTriangle = 54f;
    [Tooltip("Pause between self scans while your reading is still settling (seconds)")]
    public float interval = 0.5f;
    [Tooltip("Once settled: re-check your own avatar this often (seconds) to catch outfit / toggle changes. Nothing is sent unless a number changes.")]
    public float selfCheckInterval = 1f;

    [Header("Stability")]
    [Tooltip("Mesh count must be identical this many scans in a row before it is shown as final")]
    public int stableReadings = 3;
    [Tooltip("If the mesh count never settles, show the latest value marked '~' after this many seconds")]
    public float measureTimeout = 10f;
    [Tooltip("Particle value shown = highest reading within this many recent seconds (rolling window, like an FPS counter)")]
    public float particleWindow = 10f;
    [Tooltip("If a player's numbers never arrive at all within this many seconds, say so instead of " +
             "showing 'Measuring...' forever. Their client measures itself and sends the result, so " +
             "nothing arrives when they are still loading in, blocked, or on a broken connection.")]
    public float unavailableAfter = 25f;
    public bool includeLocalPlayer = true;

    [Header("Display")]
    public TextMeshPro boardText;
    [Header("AvatarG Verify HUD")]
    public TextMeshPro verifyHudText;
    public GameObject verifyHudPanel;
    [Header("AvatarG Verify Sound (local only)")]
    public AudioSource verifySoundSource;
    public AudioClip verifyPassSound;
    public AudioClip verifyLimitSound;
    public AudioClip verifyUnavailableSound;
    public bool verifySoundEnabled = true;
    [Range(0f, 1f)] public float verifySoundVolume = 0.35f;
    public float verifySoundRepeatSeconds = 30f;
    private int verifySoundLastState = -1;
    private float verifySoundLastAt = -1000f;
    [Header("AvatarG Verify Limit Card (Neon v11)")]
    public GameObject verifyCardRoot;
    public TextMeshPro verifyCardHeaderText;
    public TextMeshPro verifyCardOverBadgeText;
    public TextMeshPro[] verifyCardRowLeft;
    public TextMeshPro[] verifyCardRowRight;
    public TextMeshPro verifyCardTryBadgeText;
    public TextMeshPro verifyCardTryBodyText;
    public TextMeshPro verifyCardTrySubText;
    public TextMeshPro verifyCardOptBadgeText;
    public TextMeshPro verifyCardOptBodyText;
    [Tooltip("Distance in metres in front of the viewer, including in VR.")]
    public float verifyHudDistance = 1.25f;
    [Tooltip("Vertical offset from eye level (matches legacy bottom-aligned AlertText around -0.45m to -0.50m).")]
    public float verifyHudVerticalOffset = -0.45f;
    [Tooltip("Seconds to show a passing result before hiding the HUD.")]
    public float verifyPassDisplaySeconds = 5f;
    private int verifyLastGeneration = -1;
    private float verifyPassedAt = -1f;
    private bool verifyHudVisible = true;
    private float verifyNextTextUpdate;
    private Material verifyPanelMaterial;
    private int verifyState = -1;
    private float verifyStateAt;
    private float verifyOpenedAt;
    private float verifyGenerationAt;
    private float verifyAvatarWaitStarted;
    private bool verifySawLocalAvatar;
    private float verifyReturnContentAlpha;
    private float verifyReturnTextAlpha;
    private Vector3 verifyOutfitRedStartScale;
    private int verifyOutfitGeneration = -1;
    private bool verifyOutfitPending;
    private bool verifyOutfitResult;
    private int verifyOutfitPreviousState = -1;
    private bool verifyWelcomeShown;
    private float verifyOutfitSeriesStarted;
    private bool verifyAmberReturning;
    // Thai tone-mark adjustment runs only when a text changes, never every frame.
    private string verifyHudRawCache = null, verifyHudAdjCache = "";
    private string verifyCachedRawName = null, verifyCachedWelcomeName = "";
    private int verifyCachedNameLang = -1;
    private int verifyUnableCacheLang = -1;
    private int verifyRedCacheLang = -1, verifyRedCacheTris = -1, verifyRedCacheMats = -1;
    private int verifyRedCacheLimit = -1, verifyRedCacheMatLimit = -1;
    private float verifyRedCacheVram = -1f, verifyRedCacheVramLimit = -1f;
    private float verifyCachedOverPill, verifyCachedTryPill, verifyCachedOptPill;
    private float verifyRedLastAlpha = -1f, verifyRedLastLayoutH = -1f;
    private int[] verifyRedRowIds = new int[3];
    private bool[] verifyRedRowIsOver = new bool[3];
    private float[] verifyRedRowRatios = new float[3];
    private bool verifyRedSteadyReady;
    private float verifySteadyH, verifySteadyW, verifySteadyContent, verifySteadyFill, verifySteadyExpand, verifySteadyGlint, verifySteadyProgress, verifySteadyTextAlpha;
    private int idCardMode, idCardH, idCardAspect, idPillWidths, idOverCount, idOkCount, idRowRatios, idCardContentAlpha, idBarFill, idState, idTransition, idProgress, idGlint, idBreathe;
    private bool verifyShowWelcome;
    private float verifyWidth = 0.43f;
    // Preserve the displayed shape when a new scan interrupts an open or closing panel.
    private float verifyLastAlpha, verifyLastUnfold, verifyLastScaleY = 0.55f, verifyLastPull = -0.06f;
    private float verifyBlendAlpha, verifyBlendUnfold, verifyBlendScaleY, verifyBlendPull;
    private float verifyBlendAt = -100f;
    private float verifyReturnAt = -100f;
    private float verifyPassReturnAt = -100f;
    private float verifyPassReturnTransition;
    private float verifyPassReturnTextAlpha;
    private string verifyPassReturnText;
    private Vector3 verifyReturnPanelScale;
    private Vector3 verifyReturnCardScale;
    private float verifyReturnCardMode = 1f;
    // Smooth only the discontinuity seen during an avatar change; normal head motion stays direct.
    private Vector3 verifyPreviousHeadPosition;
    private Vector3 verifyPreviousPlayerPosition;
    private int verifyAnchorMatrixId;
    private Vector3 verifyHeadCorrection;
    private float verifyPreviousHeadTime = -100f;
    private float verifyHeightHoldUntil = -100f;






    [Header("Avatar CPU impact (measured on this client)")]
    [Tooltip("Estimate each avatar's CPU cost from how 'CPU logic' time changes when that player joins or changes avatar")]
    public bool estimateCpuImpact = false;   // off: per-avatar CPU estimates were unreliable in busy rooms
    [Tooltip("TESTING ONLY: extra milliseconds added to every measured frame (simulates CPU load in ClientSim)")]
    public float debugInjectMs = 0f;

    [Header("Avatar change alerts")]
    [Tooltip("Floating text in front of the local player's view (HUD)")]
    public TextMeshPro alertText;
    public float alertDuration = 6f;
    [Tooltip("Only show the result alert when the new avatar is over the limit")]
    public bool alertOnlyWhenOver = false;

    private const int MaxPlayers = 96;
    private const int LayerPlayer = 9;
    private const int LayerPlayerLocal = 10;

    private VRCPlayerApi[] players = new VRCPlayerApi[MaxPlayers];
    private VRCPlayerApi[] slotPlayers = new VRCPlayerApi[MaxPlayers];
    // what is DISPLAYED per slot (filled from the per-player state below)
    private int[] slotTris = new int[MaxPlayers];        // mesh triangles
    private int[] slotParticles = new int[MaxPlayers];   // particle / trail triangles (peak of the rolling window)
    private int[] slotMaterials = new int[MaxPlayers];   // material slots (mesh draw calls)
    private float[] slotTextureMB = new float[MaxPlayers]; // ESTIMATED texture memory (known slots only)
    private const int Stride = 20;                        // pixels per player in the result texture (see shader)
    private const int ShaderMaxPlayers = 80;              // must match MAX_PLAYERS in TriangleCounter.shader
    private const int UniqueBase = ShaderMaxPlayers * Stride; // start of the per-slot "largest texture" region
    private const int TextureSlots = 167;                 // must match NSLOTS in TriangleCounter.shader
    private float[] slotTextureUniqueMB = new float[MaxPlayers]; // deduplicated estimate (largest texture per slot)
    // BEGIN GENERATED SLOT TYPES (same order as the shader's texture slots: 0 color, 1 normal, 2 emission, 3 other)
    // texture slot names, same order as the shader's slot list (sorted union of all families' properties)
    private string[] slotNames = {
        "_ALDecalColorMask", "_AlphaMask", "_AlphaTexture", "_AnisoColorMap", "_AnisoNoiseMap", "_AnisotropyScaleMask",
        "_AnisotropyShiftNoiseMask", "_AnisotropyTangentMap", "_AudioLinkLocalMap", "_AudioLinkMask", "_BackFaceMask", "_BackFaceTexture",
        "_BacklightColorTex", "_BlueTexture", "_Bump2ndMap", "_Bump2ndScaleMask", "_BumpMap", "_ClearCoatMaps",
        "_ClothDFG", "_ClothMetallicSmoothnessMap", "_CubeMapMask", "_DecalMask", "_DecalTexture", "_DecalTexture1",
        "_DecalTexture2", "_DecalTexture3", "_DepthBulgeMask", "_DepthMask", "_DepthTexture", "_DetailAlbedoMap",
        "_DetailMask", "_DetailNormalMap", "_DetailTex", "_DissolveDetailNoise", "_DissolveEdgeGradient", "_DissolveMask",
        "_DissolveNoiseMask", "_DissolveNoiseTexture", "_DissolveToTexture", "_DistortionFlowTexture", "_DistortionFlowTexture1", "_DistortionMask",
        "_DitherTex", "_Emission2ndBlendMask", "_Emission2ndGradTex", "_Emission2ndMap", "_EmissionBlendMask", "_EmissionGradTex",
        "_EmissionMap", "_EmissionMap1", "_EmissionMap2", "_EmissionMap3", "_EmissionMask", "_EmissionMask1",
        "_EmissionMask2", "_EmissionMask3", "_EmissionScrollingCurve", "_EmissionScrollingCurve1", "_EmissionScrollingCurve2", "_EmissionScrollingCurve3",
        "_FlipbookMask", "_GlitterColorMap", "_GlitterColorTex", "_GlitterMask", "_GlitterShapeTex", "_GlitterTexture",
        "_GlobalMaskTexture0", "_GlobalMaskTexture1", "_GlobalMaskTexture2", "_GlobalMaskTexture3", "_GreenTexture", "_HeightMap",
        "_Heightmask", "_HighColorMask", "_LightingAOMaps", "_LightingDetailShadowMaps", "_LightingShadowMasks", "_Main2ndBlendMask",
        "_Main2ndDissolveMask", "_Main2ndDissolveNoiseMask", "_Main2ndTex", "_Main3rdBlendMask", "_Main3rdDissolveMask", "_Main3rdDissolveNoiseMask",
        "_Main3rdTex", "_MainColorAdjustMask", "_MainColorAdjustTexture", "_MainGradationTex", "_MainTex", "_MatCap2ndBlendMask",
        "_MatCap2ndBumpMap", "_MatCap2ndTex", "_MatCapBlendMask", "_MatCapBumpMap", "_MatCapTex", "_Matcap",
        "_Matcap0NormalMap", "_Matcap1NormalMap", "_Matcap2", "_Matcap2Mask", "_Matcap2NormalMap", "_Matcap3",
        "_Matcap3Mask", "_Matcap3NormalMap", "_Matcap4", "_Matcap4Mask", "_MatcapMask", "_MetallicGlossMap",
        "_MirrorTexture", "_MochieMetallicMaps", "_MultilayerMathBlurMap", "_OcclusionMap", "_OutlineMask", "_OutlineTex",
        "_OutlineTexture", "_OutlineVectorTex", "_OutlineWidthMask", "_PPMask", "_ParallaxInternalMap", "_ParallaxInternalMapMask",
        "_ParallaxMap", "_PathingColorMap", "_PathingMap", "_RGBAMetallicMaps", "_RGBASmoothnessMaps", "_RGBMask",
        "_Ramp", "_RedTexture", "_ReflectionColorTex", "_RgbNormalA", "_RgbNormalB", "_RgbNormalG",
        "_RgbNormalR", "_Rim2ColorTex", "_Rim2LightMask", "_Rim2Mask", "_Rim2Tex", "_RimColorTex",
        "_RimEnviroMask", "_RimLightMask", "_RimMask", "_RimShadeMask", "_RimTex", "_SDFShadingTexture",
        "_SSSThicknessMap", "_ShadeMap", "_Shadow2ndColorTex", "_Shadow3rdColorTex", "_ShadowBlurMask", "_ShadowBorderMask",
        "_ShadowColorTex", "_ShadowStrengthMask", "_SkinLUT", "_SkinThicknessMap", "_SmoothnessTex", "_SpecGlossMap",
        "_Tex", "_TextGlyphs", "_ToonRamp", "_VertexGlitchMap", "_VertexManipulationHeightMask", "_VideoGameboyRamp",
        "_VideoMaskTexture", "_VideoPixelTexture", "_VideoTex", "_VoronoiMask", "_VoronoiNoise"
    };
    private int[] slotTypeOf = {
        3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 1, 1, 1, 3, 3, 3, 3, 3, 0, 0, 0, 0, 3, 3, 3, 0, 3, 1, 0, 3, 3, 3, 3, 3, 3, 3,
        3, 3, 3, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3,
        0, 3, 3, 3, 0, 3, 3, 3, 0, 3, 1, 3, 3, 1, 3, 3, 1, 1, 3, 3, 1, 3, 3, 1, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3,
        3, 3, 3, 3, 3, 3, 3, 3, 3, 1, 1, 1, 1, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3,
        3, 3, 3, 3, 3, 3, 3,
    };
    // END GENERATED SLOT TYPES
    // breakdowns, 4 entries per slot [slot * 4 + k]
    private float[] slotTexTypeMB = new float[MaxPlayers * 4]; // color, normal, emission, other
    private int[] slotFamTris = new int[MaxPlayers * 4];       // lilToon, Poiyomi, Standard, other/unclear
    private int[] slotFamMats = new int[MaxPlayers * 4];
    private float[] slotFamTexMB = new float[MaxPlayers * 4];
    private string[] familyNames = { "lilToon", "Poiyomi", "Standard", "Other" };
    private string[] texTypeNames = { "color", "normal", "emission", "other" };
    private int[] slotStatus = new int[MaxPlayers];      // 0 = measuring, 1 = stable, 2 = approx (timed out)
    private int[] slotProgress = new int[MaxPlayers];    // identical readings so far

    // per-player state, keyed by playerId (slots get reordered when people join/leave)
    private int stCount;
    private int[] stId = new int[MaxPlayers];
    private int[] stLastMesh = new int[MaxPlayers];
    private int[] stSame = new int[MaxPlayers];
    private bool[] stStable = new bool[MaxPlayers];
    private int[] stPeak = new int[MaxPlayers];          // rolling-window max (recomputed every reading)
    private float[] stStart = new float[MaxPlayers];
    private int[] stLastMats = new int[MaxPlayers];
    private float[] stLastTexMB = new float[MaxPlayers];
    private float[] stLastTexUniqueMB = new float[MaxPlayers];
    // per-player detail kept between scans (a player is not counted in every scan any more):
    // [0..3] texture MB by type, [4..7] tris by shader family, [8..11] mats by family, [12..15] texture MB by family
    private const int DetailN = 16;
    private float[] stDetail = new float[MaxPlayers * DetailN];
    private bool[] stHasData = new bool[MaxPlayers];
    private bool[] slotInGroup = new bool[MaxPlayers];
    private bool[] slotTexScanned = new bool[MaxPlayers];
    private float[] stTexTime = new float[MaxPlayers];
    private float[] texData = new float[ShaderMaxPlayers * 4];
    private int groupCursor;
    private int scanCounter;
    private bool nextScheduled;
    private float lastScanTime = -10f;
    private float[] stLastScanned = new float[MaxPlayers];
    // self scan
    private AvatarVerifyPlayerSync myAvatar;
    private short myGen;                 // +1 whenever my measurement restarts (sent with the numbers)
    private bool selfTexScanned;
    private float[] selfDetail = new float[16];
    private const int MaxTexSlots = 64;
    private short[] selfTexSlot = new short[MaxTexSlots];
    private float[] selfTexKB = new float[MaxTexSlots];
    private AvatarVerifyPlayerSync[] slotAvatar = new AvatarVerifyPlayerSync[MaxPlayers];
    private int[] sortIdx = new int[MaxTexSlots];
    // other players' numbers come over the network: alert bookkeeping per player
    private bool[] stSawMeasuring = new bool[MaxPlayers];
    private short[] stWaitGen = new short[MaxPlayers];
    private int scanFrame = -1;
    private bool boardDirty;
    private float lastBoardTime = -10f;
    private int[] stPrevMesh = new int[MaxPlayers];        // settled mesh count of the previous avatar
    private bool[] stPendingAlert = new bool[MaxPlayers];  // waiting to announce the new avatar's result
    private float[] stLastAlert = new float[MaxPlayers];

    // alert lines (newest last)
    private const int MaxAlerts = 4;
    private string[] alertLines = new string[MaxAlerts];
    private float[] alertTimes = new float[MaxAlerts];
    private int alertCount;
    private Transform alertTransform;

    // rolling window of particle readings: BufSize samples per player, flattened [player * BufSize + k]
    private const int BufSize = 64;
    private int[] stBufValue = new int[MaxPlayers * BufSize];
    private float[] stBufTime = new float[MaxPlayers * BufSize];
    private int[] stBufHead = new int[MaxPlayers];
    private float[] playerData = new float[MaxPlayers * 4];
    private float[] readback;
    private int slotCount;
    private int measuredCount;          // slots that have a finished measurement
    private bool busy;
    private int idPlayers, idCount, idWidth;

    // ---- HUD language (VRChat menu language of THIS player; local only, never synced) ----------
    // 0 = English (also the fallback for every language without a translation), 1 = Thai, 2 = Japanese.
    // Codes come from VRCPlayerApi.GetCurrentLanguage(): "en", "th", "ja", "zh-CN", "pt-BR", ...
    private int hudLang = 0;
    private const int LangEn = 0, LangTh = 1, LangJa = 2, LangEs = 3,
        LangFr = 4, LangDe = 5, LangIt = 6, LangPt = 7, LangId = 8, LangTok = 9,
        LangPl = 10, LangRu = 11, LangUk = 12, LangKo = 13, LangZhCn = 14, LangZhTw = 15, LangHe = 16;
    private const int T_Verified = 0, T_LimitExceeded = 1, T_UnableShort = 2, T_Welcome = 3, T_ExceedsShort = 4,
        T_TryAgain = 5, T_ExceedsWorld = 6, T_Over = 7, T_Triangles = 8, T_Materials = 9, T_Vram = 10,
        T_TryNow = 11, T_SwitchLighter = 12, T_HideOrSwitch = 13, T_OptimizeLater = 14,
        T_OptAll = 15, T_OptTriMat = 16, T_OptTriVram = 17, T_OptMatVram = 18, T_OptTri = 19, T_OptMat = 20, T_OptVram = 21,
        T_UnableTitle = 22, T_UnableSub = 23, T_Try = 24, T_UnableTry = 25, T_UnablePersist = 26;
    private string[] hudTextEn = {
        "Avatar verified", "Limit exceeded", "Unable to check", "Welcome, ", "Avatar exceeds limits",
        "Please try again", "Avatar exceeds world limits", "OVER", "Triangles", "Materials", "VRAM",
        "TRY NOW", "Switch to a lighter avatar", "Hide extra outfits or switch avatar", "OPTIMIZE LATER",
        "Reduce mesh, materials & textures", "Reduce mesh & merge materials", "Reduce mesh & texture size",
        "Merge materials & texture size", "Decimate mesh or trim parts", "Merge materials / atlases", "Lower texture size & compress",
        "Unable to check avatar", "Avatar data did not arrive in time.", "TRY", "Wait a moment or switch avatar.",
        "If it persists, rejoin the world."
    };
    private string[] hudTextTh = {
        "อวาตาร์ผ่านการตรวจ", "เกินลิมิต", "ตรวจสอบไม่ได้", "ยินดีต้อนรับ ", "อวาตาร์เกินลิมิต",
        "ลองใหม่อีกครั้ง", "อวาตาร์เกินลิมิตของโลกนี้", "เกิน", "โพลิกอน", "แมททีเรียล", "VRAM",
        "ลองตอนนี้", "เปลี่ยนเป็นอวาตาร์ที่เบากว่า", "ปิดชุดเสริมหรือเปลี่ยนอวาตาร์", "แก้ภายหลัง",
        "ลดโพลิกอน แมททีเรียล และเท็กซ์เจอร์", "ลดโพลิกอนและรวมแมททีเรียล", "ลดโพลิกอนและลดขนาดเท็กซ์เจอร์",
        "รวมแมททีเรียลและลดขนาดเท็กซ์เจอร์", "ลดโพลิกอนหรือตัดส่วนเกินออก", "รวมแมททีเรียลหรือทำ Atlas", "ลดขนาดและบีบอัดเท็กซ์เจอร์",
        "ตรวจสอบอวาตาร์ไม่ได้", "ยังไม่ได้รับข้อมูลอวาตาร์ในเวลาที่กำหนด", "แนะนำ", "รอสักครู่หรือลองเปลี่ยนอวาตาร์",
        "หากยังไม่หาย ลองเข้าโลกใหม่อีกครั้ง"
    };
    private string[] hudTextJa = {
        "アバター確認OK", "制限超過", "確認できません", "ようこそ、", "制限を超えています",
        "もう一度お試しください", "ワールドの制限を超えています", "超過", "ポリゴン", "マテリアル", "VRAM",
        "今すぐ対処", "軽いアバターに変更", "衣装をオフにするかアバターを変更", "後で最適化",
        "メッシュ・マテリアル・テクスチャを削減", "メッシュ削減とマテリアル統合", "メッシュ削減とテクスチャ縮小",
        "マテリアル統合とテクスチャ縮小", "メッシュ削減またはパーツ削除", "マテリアル統合 / アトラス化", "テクスチャを縮小・圧縮",
        "アバターを確認できません", "アバター情報を時間内に取得できませんでした", "対処法", "少し待つか、アバターを変更してください",
        "改善しない場合は入り直してください"
    };

    // Spanish UI strings (Unicode escapes prevent file-encoding corruption).
    private string[] hudTextEs = {
        "Avatar verificado", "L\u00edmite superado", "No se pudo verificar", "Bienvenido, ", "Tu avatar supera los l\u00edmites",
        "Int\u00e9ntalo de nuevo", "Tu avatar supera los l\u00edmites del mundo", "EXCEDIDO", "Pol\u00edgonos", "Materiales", "VRAM",
        "PRUEBA AHORA", "Cambia a un avatar m\u00e1s ligero", "Oculta accesorios o cambia de avatar", "OPTIMIZAR LUEGO",
        "Reduce malla, materiales y texturas", "Reduce malla y combina materiales", "Reduce malla y texturas",
        "Combina materiales y reduce texturas", "Reduce malla o elimina piezas", "Combina materiales y atlas", "Reduce y comprime texturas",
        "No se pudo verificar el avatar", "Los datos del avatar no llegaron a tiempo.", "PRUEBA", "Espera un momento o cambia de avatar.",
        "Si contin\u00faa, vuelve a entrar al mundo."
    };
    private string[] hudTextFr = {
        "Avatar v\u00e9rifi\u00e9", "Limite d\u00e9pass\u00e9e", "V\u00e9rification impossible", "Bienvenue, ", "L'avatar d\u00e9passe les limites",
        "Veuillez r\u00e9essayer", "Votre avatar d\u00e9passe les limites du monde", "D\u00c9PASS\u00c9", "Polygones", "Mat\u00e9riaux", "VRAM",
        "ESSAYER", "Passez \u00e0 un avatar plus l\u00e9ger", "Masquez des tenues ou changez d'avatar", "OPTIMISER",
        "R\u00e9duisez maillage, mat\u00e9riaux et textures", "R\u00e9duisez maillage et fusionnez mat\u00e9riaux", "R\u00e9duisez maillage et taille des textures",
        "Fusionnez mat\u00e9riaux et r\u00e9duisez textures", "All\u00e9gez le maillage ou retirez des pi\u00e8ces", "Fusionnez les mat\u00e9riaux / atlas", "R\u00e9duisez et compressez les textures",
        "Impossible de v\u00e9rifier l'avatar", "Les donn\u00e9es ne sont pas arriv\u00e9es \u00e0 temps.", "ESSAYER", "Patientez ou changez d'avatar.",
        "Si \u00e7a persiste, rejoignez le monde."
    };
    private string[] hudTextDe = {
        "Avatar gepr\u00fcft", "Limit \u00fcberschritten", "Pr\u00fcfung fehlgeschlagen", "Willkommen, ", "Avatar \u00fcberschreitet Limits",
        "Bitte erneut versuchen", "Dein Avatar \u00fcberschreitet Welt-Limits", "\u00dcBER", "Polygone", "Materialien", "VRAM",
        "SOFORT", "Wechsle zu einem leichteren Avatar", "Blende Extras aus oder wechsle Avatar", "SP\u00c4TER OPTIMIEREN",
        "Mesh, Materialien & Texturen reduzieren", "Mesh reduzieren & Materialien vereinen", "Mesh & Texturgr\u00f6\u00dfe reduzieren",
        "Materialien vereinen & Texturen verkleinern", "Mesh reduzieren oder Teile entfernen", "Materialien zusammenfassen / Atlas", "Texturen verkleinern & komprimieren",
        "Avatar nicht pr\u00fcfbar", "Avatardaten kamen nicht rechtzeitig an.", "TIPP", "Kurz warten oder Avatar wechseln.",
        "Sonst Welt neu betreten."
    };
    private string[] hudTextIt = {
        "Avatar verificato", "Limite superato", "Verifica non riuscita", "Benvenuto, ", "L'avatar supera i limiti",
        "Riprova pi\u00f9 tardi", "Il tuo avatar supera i limiti del mondo", "OLTRE", "Poligoni", "Materiali", "VRAM",
        "PROVA ORA", "Passa a un avatar pi\u00f9 leggero", "Nascondi accessori o cambia avatar", "OTTIMIZZA DOPO",
        "Riduci mesh, materiali e texture", "Riduci mesh e unisci materiali", "Riduci mesh e dimensioni texture",
        "Unisci materiali e riduci texture", "Riduci la mesh o rimuovi parti", "Unisci materiali / crea atlas", "Riduci e comprimi le texture",
        "Impossibile verificare l'avatar", "I dati dell'avatar non sono arrivati in tempo.", "PROVA", "Attendi un momento o cambia avatar.",
        "Se persiste, rientra nel mondo."
    };
    private string[] hudTextPt = {
        "Avatar verificado", "Limite excedido", "N\u00e3o foi poss\u00edvel verificar", "Bem-vindo, ", "Avatar excede os limites",
        "Tente novamente", "Seu avatar excede os limites do mundo", "ACIMA", "Pol\u00edgonos", "Materiais", "VRAM",
        "TENTE AGORA", "Troque para um avatar mais leve", "Desative roupas extras ou troque de avatar", "OTIMIZE DEPOIS",
        "Reduza malha, materiais e texturas", "Reduza malha e una materiais", "Reduza malha e tamanho das texturas",
        "Una materiais e reduza texturas", "Reduza a malha ou remova partes", "Una materiais / fa\u00e7a atlas", "Reduza e comprima as texturas",
        "N\u00e3o foi poss\u00edvel verificar", "Os dados do avatar n\u00e3o chegaram a tempo.", "TENTE", "Aguarde um pouco ou troque de avatar.",
        "Se continuar, entre de novo no mundo."
    };
    private string[] hudTextId = {
        "Avatar lolos", "Melebihi batas", "Tidak dapat memeriksa", "Selamat datang, ", "Avatar melebihi batas",
        "Silakan coba lagi", "Avatar melebihi batas dunia ini", "LEBIH", "Poligon", "Material", "VRAM",
        "COBA DULU", "Ganti ke avatar yang lebih ringan", "Lepas baju ekstra atau ganti avatar", "OPTIMALKAN NANTI",
        "Kurangi mesh, material & tekstur", "Kurangi mesh & gabungkan material", "Kurangi mesh & ukuran tekstur",
        "Gabungkan material & perkecil tekstur", "Kurangi poligon atau hapus aksesori", "Gabungkan material / buat atlas", "Perkecil & kompres tekstur",
        "Tidak dapat memeriksa avatar", "Data avatar tidak diterima tepat waktu.", "COBA", "Tunggu sebentar atau ganti avatar.",
        "Jika berlanjut, masuk ulang ke dunia."
    };
    private string[] hudTextTok = {
        "sijelo li pona", "sijelo li suli ike", "mi ken ala lukin", "kama pona, ", "sijelo li suli mute",
        "o kama sin", "sijelo sina li suli ike lon ma ni", "SULI", "kiwen lili", "kule selo", "VRAM",
        "O PALI NI", "o kepeken sijelo lili", "o weka e len anu o ante e sijelo", "O PONA LON TENPO KAMA",
        "o lili e kiwen, kule en sitelen", "o lili e kiwen o wan e kule", "o lili e kiwen en sitelen",
        "o wan e kule o lili e sitelen", "o lili e kiwen sijelo", "o wan e kule selo", "o lili e sitelen selo",
        "mi ken ala lukin e sijelo", "sona sijelo li kama ala lon tenpo.", "O PALI", "o awen lili anu o ante e sijelo.",
        "ni li awen la, o kama sin lon ma ni."
    };
    private string[] hudTextPl = {
        "Awatar sprawdzony", "Przekroczono limit", "Nie uda\u0142o si\u0119 sprawdzi\u0107", "Witaj, ", "Awatar przekracza limity",
        "Spr\u00f3buj ponownie", "Tw\u00f3j awatar przekracza limity \u015bwiata", "PONAD", "Poligony", "Materia\u0142y", "VRAM",
        "TERAZ", "Zmie\u0144 na l\u017cejszy awatar", "Wy\u0142\u0105cz dodatki lub zmie\u0144 awatar", "P\u00d3\u0179NIEJ",
        "Zmniejsz siatk\u0119, materia\u0142y i tekstury", "Zmniejsz siatk\u0119 i po\u0142\u0105cz materia\u0142y", "Zmniejsz siatk\u0119 i rozmiar tekstur",
        "Po\u0142\u0105cz materia\u0142y i zmniejsz tekstury", "Zmniejsz siatk\u0119 lub usu\u0144 elementy", "Po\u0142\u0105cz materia\u0142y / utw\u00f3rz atlas", "Zmniejsz i skompresuj tekstury",
        "Nie mo\u017cna sprawdzi\u0107 awatara", "Dane awatara nie dotar\u0142y na czas.", "SPR\u00d3BUJ", "Poczekaj chwil\u0119 lub zmie\u0144 awatar.",
        "Je\u015bli nie pomo\u017ce, wejd\u017a ponownie."
    };
    private string[] hudTextRu = {
        "\u0410\u0432\u0430\u0442\u0430\u0440 \u043f\u0440\u043e\u0432\u0435\u0440\u0435\u043d", "\u041b\u0438\u043c\u0438\u0442 \u043f\u0440\u0435\u0432\u044b\u0448\u0435\u043d", "\u041d\u0435 \u0443\u0434\u0430\u043b\u043e\u0441\u044c \u043f\u0440\u043e\u0432\u0435\u0440\u0438\u0442\u044c", "\u041f\u0440\u0438\u0432\u0435\u0442, ", "\u0410\u0432\u0430\u0442\u0430\u0440 \u043f\u0440\u0435\u0432\u044b\u0448\u0430\u0435\u0442 \u043b\u0438\u043c\u0438\u0442\u044b",
        "\u041f\u043e\u043f\u0440\u043e\u0431\u0443\u0439\u0442\u0435 \u0441\u043d\u043e\u0432\u0430", "\u0410\u0432\u0430\u0442\u0430\u0440 \u043f\u0440\u0435\u0432\u044b\u0448\u0430\u0435\u0442 \u043b\u0438\u043c\u0438\u0442\u044b \u043c\u0438\u0440\u0430", "\u041f\u0420\u0415\u0412\u042b\u0428.", "\u041f\u043e\u043b\u0438\u0433\u043e\u043d\u044b", "\u041c\u0430\u0442\u0435\u0440\u0438\u0430\u043b\u044b", "VRAM",
        "\u0421\u0415\u0419\u0427\u0410\u0421", "\u0421\u043c\u0435\u043d\u0438\u0442\u0435 \u0430\u0432\u0430\u0442\u0430\u0440 \u043d\u0430 \u0431\u043e\u043b\u0435\u0435 \u043b\u0451\u0433\u043a\u0438\u0439", "\u0421\u043d\u0438\u043c\u0438\u0442\u0435 \u043b\u0438\u0448\u043d\u0435\u0435 \u0438\u043b\u0438 \u0441\u043c\u0435\u043d\u0438\u0442\u0435 \u0430\u0432\u0430\u0442\u0430\u0440", "\u041f\u041e\u0417\u0416\u0415",
        "\u0423\u043c\u0435\u043d\u044c\u0448\u0438\u0442\u0435 \u043c\u0435\u0448, \u043c\u0430\u0442\u0435\u0440\u0438\u0430\u043b\u044b \u0438 \u0442\u0435\u043a\u0441\u0442\u0443\u0440\u044b", "\u0423\u043c\u0435\u043d\u044c\u0448\u0438\u0442\u0435 \u043c\u0435\u0448 \u0438 \u043e\u0431\u044a\u0435\u0434\u0438\u043d\u0438\u0442\u0435 \u043c\u0430\u0442\u0435\u0440\u0438\u0430\u043b\u044b", "\u0423\u043c\u0435\u043d\u044c\u0448\u0438\u0442\u0435 \u043c\u0435\u0448 \u0438 \u0440\u0430\u0437\u043c\u0435\u0440 \u0442\u0435\u043a\u0441\u0442\u0443\u0440",
        "\u041e\u0431\u044a\u0435\u0434\u0438\u043d\u0438\u0442\u0435 \u043c\u0430\u0442\u0435\u0440\u0438\u0430\u043b\u044b \u0438 \u0441\u043e\u0436\u043c\u0438\u0442\u0435 \u0442\u0435\u043a\u0441\u0442\u0443\u0440\u044b", "\u0423\u043f\u0440\u043e\u0441\u0442\u0438\u0442\u0435 \u043c\u0435\u0448 \u0438\u043b\u0438 \u0443\u0431\u0435\u0440\u0438\u0442\u0435 \u0447\u0430\u0441\u0442\u0438", "\u041e\u0431\u044a\u0435\u0434\u0438\u043d\u0438\u0442\u0435 \u043c\u0430\u0442\u0435\u0440\u0438\u0430\u043b\u044b / \u0430\u0442\u043b\u0430\u0441", "\u0423\u043c\u0435\u043d\u044c\u0448\u0438\u0442\u0435 \u0438 \u0441\u043e\u0436\u043c\u0438\u0442\u0435 \u0442\u0435\u043a\u0441\u0442\u0443\u0440\u044b",
        "\u041d\u0435 \u0443\u0434\u0430\u043b\u043e\u0441\u044c \u043f\u0440\u043e\u0432\u0435\u0440\u0438\u0442\u044c \u0430\u0432\u0430\u0442\u0430\u0440", "\u0414\u0430\u043d\u043d\u044b\u0435 \u0430\u0432\u0430\u0442\u0430\u0440\u0430 \u043d\u0435 \u043f\u043e\u0441\u0442\u0443\u043f\u0438\u043b\u0438 \u0432\u043e\u0432\u0440\u0435\u043c\u044f.", "\u0421\u041e\u0412\u0415\u0422", "\u041f\u043e\u0434\u043e\u0436\u0434\u0438\u0442\u0435 \u0438\u043b\u0438 \u0441\u043c\u0435\u043d\u0438\u0442\u0435 \u0430\u0432\u0430\u0442\u0430\u0440.",
        "\u0415\u0441\u043b\u0438 \u043d\u0435 \u043f\u043e\u043c\u043e\u0436\u0435\u0442, \u043f\u0435\u0440\u0435\u0437\u0430\u0439\u0434\u0438\u0442\u0435 \u0432 \u043c\u0438\u0440."
    };
    private string[] hudTextUk = {
        "\u0410\u0432\u0430\u0442\u0430\u0440 \u043f\u0435\u0440\u0435\u0432\u0456\u0440\u0435\u043d\u043e", "\u041b\u0456\u043c\u0456\u0442 \u043f\u0435\u0440\u0435\u0432\u0438\u0449\u0435\u043d\u043e", "\u041d\u0435 \u0432\u0434\u0430\u043b\u043e\u0441\u044f \u043f\u0435\u0440\u0435\u0432\u0456\u0440\u0438\u0442\u0438", "\u0412\u0456\u0442\u0430\u0454\u043c\u043e, ", "\u0410\u0432\u0430\u0442\u0430\u0440 \u043f\u0435\u0440\u0435\u0432\u0438\u0449\u0443\u0454 \u043b\u0456\u043c\u0456\u0442\u0438",
        "\u0421\u043f\u0440\u043e\u0431\u0443\u0439\u0442\u0435 \u0449\u0435 \u0440\u0430\u0437", "\u0410\u0432\u0430\u0442\u0430\u0440 \u043f\u0435\u0440\u0435\u0432\u0438\u0449\u0443\u0454 \u043b\u0456\u043c\u0456\u0442\u0438 \u0441\u0432\u0456\u0442\u0443", "\u041f\u041e\u041d\u0410\u0414", "\u041f\u043e\u043b\u0456\u0433\u043e\u043d\u0438", "\u041c\u0430\u0442\u0435\u0440\u0456\u0430\u043b\u0438", "VRAM",
        "\u0417\u0410\u0420\u0410\u0417", "\u0417\u043c\u0456\u043d\u0456\u0442\u044c \u0430\u0432\u0430\u0442\u0430\u0440 \u043d\u0430 \u043b\u0435\u0433\u0448\u0438\u0439", "\u0412\u0438\u043c\u043a\u043d\u0456\u0442\u044c \u0437\u0430\u0439\u0432\u0438\u0439 \u043e\u0434\u044f\u0433 \u0430\u0431\u043e \u0437\u043c\u0456\u043d\u0456\u0442\u044c \u0430\u0432\u0430\u0442\u0430\u0440", "\u041f\u0406\u0417\u041d\u0406\u0428\u0415",
        "\u0417\u043c\u0435\u043d\u0448\u0442\u0435 \u043c\u0435\u0448, \u043c\u0430\u0442\u0435\u0440\u0456\u0430\u043b\u0438 \u0442\u0430 \u0442\u0435\u043a\u0441\u0442\u0443\u0440\u0438", "\u0417\u043c\u0435\u043d\u0448\u0442\u0435 \u043c\u0435\u0448 \u0456 \u043e\u0431'\u0454\u0434\u043d\u0430\u0439\u0442\u0435 \u043c\u0430\u0442\u0435\u0440\u0456\u0430\u043b\u0438", "\u0417\u043c\u0435\u043d\u0448\u0442\u0435 \u043c\u0435\u0448 \u0456 \u0440\u043e\u0437\u043c\u0456\u0440 \u0442\u0435\u043a\u0441\u0442\u0443\u0440",
        "\u041e\u0431'\u0454\u0434\u043d\u0430\u0439\u0442\u0435 \u043c\u0430\u0442\u0435\u0440\u0456\u0430\u043b\u0438 \u0442\u0430 \u0437\u043c\u0435\u043d\u0448\u0442\u0435 \u0442\u0435\u043a\u0441\u0442\u0443\u0440\u0438", "\u0421\u043f\u0440\u043e\u0441\u0442\u0456\u0442\u044c \u043c\u0435\u0448 \u0430\u0431\u043e \u043f\u0440\u0438\u0431\u0435\u0440\u0456\u0442\u044c \u0447\u0430\u0441\u0442\u0438\u043d\u0438", "\u041e\u0431'\u0454\u0434\u043d\u0430\u0439\u0442\u0435 \u043c\u0430\u0442\u0435\u0440\u0456\u0430\u043b\u0438 / \u0430\u0442\u043b\u0430\u0441", "\u0417\u043c\u0435\u043d\u0448\u0442\u0435 \u0442\u0430 \u0441\u0442\u0438\u0441\u043d\u0456\u0442\u044c \u0442\u0435\u043a\u0441\u0442\u0443\u0440\u0438",
        "\u041d\u0435 \u0432\u0434\u0430\u043b\u043e\u0441\u044f \u043f\u0435\u0440\u0435\u0432\u0456\u0440\u0438\u0442\u0438 \u0430\u0432\u0430\u0442\u0430\u0440", "\u0414\u0430\u043d\u0456 \u0430\u0432\u0430\u0442\u0430\u0440\u0430 \u043d\u0435 \u043d\u0430\u0434\u0456\u0439\u0448\u043b\u0438 \u0432\u0447\u0430\u0441\u043d\u043e.", "\u041f\u041e\u0420\u0410\u0414\u0410", "\u0417\u0430\u0447\u0435\u043a\u0430\u0439\u0442\u0435 \u0430\u0431\u043e \u0437\u043c\u0456\u043d\u0456\u0442\u044c \u0430\u0432\u0430\u0442\u0430\u0440.",
        "\u042f\u043a\u0449\u043e \u043d\u0435 \u0434\u043e\u043f\u043e\u043c\u043e\u0436\u0435, \u043f\u0435\u0440\u0435\u0437\u0430\u0439\u0434\u0456\u0442\u044c \u0443 \u0441\u0432\u0456\u0442."
    };
    private string[] hudTextKo = {
        "\uC544\uBC14\uD0C0 \uD655\uC778 \uC644\uB8CC", "\uC81C\uD55C \uCD08\uACFC", "\uD655\uC778 \uBD88\uAC00", "\uD658\uC601\uD569\uB2C8\uB2E4, ", "\uC544\uBC14\uD0C0\uAC00 \uC81C\uD55C\uC744 \uCD08\uACFC\uD588\uC2B5\uB2C8\uB2E4",
        "\uB2E4\uC2DC \uC2DC\uB3C4\uD574 \uC8FC\uC138\uC694", "\uC544\uBC14\uD0C0\uAC00 \uC6D4\uB4DC \uC81C\uD55C\uC744 \uCD08\uACFC\uD588\uC2B5\uB2C8\uB2E4", "\uCD08\uACFC", "\uD3F4\uB9AC\uACE4", "\uBA38\uD2F0\uB9AC\uC5BC", "VRAM",
        "\uBC14\uB85C \uD574\uACB0", "\uB354 \uAC00\uBCBC\uC6B4 \uC544\uBC14\uD0C0\uB85C \uBCC0\uACBD", "\uC758\uC0C1\uC744 \uB044\uAC70\uB098 \uC544\uBC14\uD0C0 \uBCC0\uACBD", "\uCD94\uD6C4 \uCD5C\uC801\uD654",
        "\uBA54\uC2DC\u00B7\uBA38\uD2F0\uB9AC\uC5BC\u00B7\uD14D\uC2A4\uCC98 \uC904\uC774\uAE30", "\uBA54\uC2DC \uCD95\uC18C \uBC0F \uBA38\uD2F0\uB9AC\uC5BC \uD1B5\uD569", "\uBA54\uC2DC \uBC0F \uD14D\uC2A4\uCC98 \uD06C\uAE30 \uCD95\uC18C",
        "\uBA38\uD2F0\uB9AC\uC5BC \uD1B5\uD569 \uBC0F \uD14D\uC2A4\uCC98 \uCD95\uC18C", "\uBA54\uC2DC \uAC04\uC18C\uD654 \uB610\uB294 \uD30C\uCE20 \uC81C\uAC70", "\uBA38\uD2F0\uB9AC\uC5BC \uD1B5\uD569 / \uC544\uD2C0\uB77C\uC2A4\uD654", "\uD14D\uC2A4\uCC98 \uD06C\uAE30 \uCD95\uC18C \uBC0F \uC555\uCD95",
        "\uC544\uBC14\uD0C0\uB97C \uD655\uC778\uD560 \uC218 \uC5C6\uC2B5\uB2C8\uB2E4", "\uC2DC\uAC04 \uB0B4\uC5D0 \uC544\uBC14\uD0C0 \uC815\uBCF4\uB97C \uBC1B\uC9C0 \uBABB\uD588\uC2B5\uB2C8\uB2E4.", "\uD574\uACB0 \uBC29\uBC95", "\uC7A0\uC2DC \uAE30\uB2E4\uB9AC\uAC70\uB098 \uC544\uBC14\uD0C0\uB97C \uBCC0\uACBD\uD558\uC138\uC694.",
        "\uACC4\uC18D\uB418\uBA74 \uC6D4\uB4DC\uC5D0 \uB2E4\uC2DC \uC785\uC7A5\uD558\uC138\uC694."
    };
    private string[] hudTextZhCn = {
        "\u6A21\u578B\u68C0\u6D4B\u901A\u8FC7", "\u8D85\u51FA\u9650\u5236", "\u65E0\u6CD5\u68C0\u6D4B", "\u6B22\u8FCE\uFF0C", "\u6A21\u578B\u8D85\u51FA\u9650\u5236",
        "\u8BF7\u7A0D\u540E\u91CD\u8BD5", "\u5F53\u524D\u6A21\u578B\u8D85\u51FA\u4E16\u754C\u9650\u5236", "\u8D85\u6807", "\u9762\u6570", "\u6750\u8D28", "VRAM",
        "\u7ACB\u5373\u5904\u7406", "\u5207\u6362\u5230\u66F4\u8F7B\u7684\u6A21\u578B", "\u5173\u95ED\u591A\u4F59\u670D\u88C5\u6216\u5207\u6362\u6A21\u578B", "\u540E\u7EED\u4F18\u5316",
        "\u964D\u4F4E\u9762\u6570\u3001\u6750\u8D28\u4E0E\u8D34\u56FE", "\u964D\u4F4E\u9762\u6570\u5E76\u5408\u5E76\u6750\u8D28", "\u964D\u4F4E\u9762\u6570\u5E76\u7F29\u5C0F\u8D34\u56FE",
        "\u5408\u5E76\u6750\u8D28\u5E76\u7F29\u5C0F\u8D34\u56FE", "\u7CBE\u7B80\u7F51\u683C\u6216\u79FB\u9664\u90E8\u4EF6", "\u5408\u5E76\u6750\u8D28 / \u56FE\u96C6", "\u7F29\u5C0F\u5E76\u538B\u7F29\u8D34\u56FE",
        "\u65E0\u6CD5\u68C0\u6D4B\u6A21\u578B", "\u672A\u5728\u65F6\u9650\u5185\u83B7\u53D6\u5230\u6A21\u578B\u6570\u636E\u3002", "\u5EFA\u8BAE", "\u8BF7\u7A0D\u7B49\u7247\u523B\u6216\u5207\u6362\u6A21\u578B\u3002",
        "\u82E5\u4ECD\u65E0\u6548\uFF0C\u8BF7\u91CD\u65B0\u8FDB\u5165\u4E16\u754C\u3002"
    };
    private string[] hudTextZhTw = {
        "\u6A21\u578B\u6AA2\u6E2C\u901A\u904E", "\u8D85\u51FA\u9650\u5236", "\u7121\u6CD5\u6AA2\u6E2C", "\u6B61\u8FCE\uFF0C", "\u6A21\u578B\u8D85\u51FA\u9650\u5236",
        "\u8ACB\u7A0D\u5F8C\u91CD\u8A66", "\u76EE\u524D\u6A21\u578B\u8D85\u51FA\u4E16\u754C\u9650\u5236", "\u8D85\u6A19", "\u9762\u6578", "\u6750\u8CEA", "VRAM",
        "\u7ACB\u5373\u8655\u7406", "\u5207\u63DB\u81F3\u8F03\u8F15\u7684\u6A21\u578B", "\u95DC\u9589\u591A\u9918\u670D\u88DD\u6216\u5207\u63DB\u6A21\u578B", "\u5F8C\u7E8C\u512A\u5316",
        "\u964D\u4F4E\u9762\u6578\u3001\u6750\u8CEA\u8207\u8CBC\u5716", "\u964D\u4F4E\u9762\u6578\u4E26\u5408\u4F75\u6750\u8CEA", "\u964D\u4F4E\u9762\u6578\u4E26\u7E2E\u5C0F\u8CBC\u5716",
        "\u5408\u4F75\u6750\u8CEA\u4E26\u7E2E\u5C0F\u8CBC\u5716", "\u7CBE\u7C21\u7DB2\u683C\u6216\u79FB\u9664\u90E8\u4EF6", "\u5408\u4F75\u6750\u8CEA / \u5716\u96C6", "\u7E2E\u5C0F\u4E26\u58D3\u7E2E\u8CBC\u5716",
        "\u7121\u6CD5\u6AA2\u6E2C\u6A21\u578B", "\u672A\u5728\u6642\u9650\u5167\u53D6\u5F97\u6A21\u578B\u8CC7\u6599\u3002", "\u5EFA\u8B70", "\u8ACB\u7A0D\u5019\u7247\u523B\u6216\u5207\u63DB\u6A21\u578B\u3002",
        "\u82E5\u4ECD\u7121\u6548\uFF0C\u8ACB\u91CD\u65B0\u9032\u5165\u4E16\u754C\u3002"
    };
    // Hebrew strings stored in logical order; ReverseHebrewRuns() renders them visually RTL in TMP.
    private string[] hudTextHe = {
        "\u05D4\u05D0\u05D5\u05D5\u05D8\u05D0\u05E8 \u05D0\u05D5\u05DE\u05EA", "\u05D7\u05E8\u05D9\u05D2\u05D4 \u05DE\u05D4\u05DE\u05D2\u05D1\u05DC\u05D4", "\u05DC\u05D0 \u05E0\u05D9\u05EA\u05DF \u05DC\u05D1\u05D3\u05D5\u05E7", "\u05D1\u05E8\u05D5\u05DA \u05D4\u05D1\u05D0, ", "\u05D4\u05D0\u05D5\u05D5\u05D8\u05D0\u05E8 \u05D7\u05D5\u05E8\u05D2 \u05DE\u05D4\u05DE\u05D2\u05D1\u05DC\u05D5\u05EA",
        "\u05E0\u05E1\u05D4 \u05E9\u05D5\u05D1", "\u05D4\u05D0\u05D5\u05D5\u05D8\u05D0\u05E8 \u05D7\u05D5\u05E8\u05D2 \u05DE\u05DE\u05D2\u05D1\u05DC\u05D5\u05EA \u05D4\u05E2\u05D5\u05DC\u05DD", "\u05D7\u05E8\u05D9\u05D2\u05D4", "\u05DE\u05E9\u05D5\u05DC\u05E9\u05D9\u05DD", "\u05D7\u05D5\u05DE\u05E8\u05D9\u05DD", "VRAM",
        "\u05E0\u05E1\u05D4 \u05E2\u05DB\u05E9\u05D9\u05D5", "\u05D4\u05D7\u05DC\u05E3 \u05DC\u05D0\u05D5\u05D5\u05D8\u05D0\u05E8 \u05E7\u05DC \u05D9\u05D5\u05EA\u05E8", "\u05D4\u05E1\u05EA\u05E8 \u05DC\u05D1\u05D5\u05E9 \u05E0\u05D5\u05E1\u05E3 \u05D0\u05D5 \u05D4\u05D7\u05DC\u05E3 \u05D0\u05D5\u05D5\u05D8\u05D0\u05E8", "\u05E9\u05E4\u05E8 \u05D1\u05D4\u05DE\u05E9\u05DA",
        "\u05D4\u05E4\u05D7\u05EA \u05E8\u05E9\u05EA, \u05D7\u05D5\u05DE\u05E8\u05D9\u05DD \u05D5\u05D8\u05E7\u05E1\u05D8\u05D5\u05E8\u05D5\u05EA", "\u05D4\u05E4\u05D7\u05EA \u05E8\u05E9\u05EA \u05D5\u05D0\u05D7\u05D3 \u05D7\u05D5\u05DE\u05E8\u05D9\u05DD", "\u05D4\u05E4\u05D7\u05EA \u05E8\u05E9\u05EA \u05D5\u05D2\u05D5\u05D3\u05DC \u05D8\u05E7\u05E1\u05D8\u05D5\u05E8\u05D5\u05EA",
        "\u05D0\u05D7\u05D3 \u05D7\u05D5\u05DE\u05E8\u05D9\u05DD \u05D5\u05D4\u05E7\u05D8\u05DF \u05D8\u05E7\u05E1\u05D8\u05D5\u05E8\u05D5\u05EA", "\u05E6\u05DE\u05E6\u05DD \u05E8\u05E9\u05EA \u05D0\u05D5 \u05D4\u05E1\u05E8 \u05D7\u05DC\u05E7\u05D9\u05DD", "\u05D0\u05D7\u05D3 \u05D7\u05D5\u05DE\u05E8\u05D9\u05DD / \u05D0\u05D8\u05DC\u05E1", "\u05D4\u05E7\u05D8\u05DF \u05D5\u05D3\u05D7\u05D5\u05E1 \u05D8\u05E7\u05E1\u05D8\u05D5\u05E8\u05D5\u05EA",
        "\u05DC\u05D0 \u05E0\u05D9\u05EA\u05DF \u05DC\u05D1\u05D3\u05D5\u05E7 \u05D0\u05EA \u05D4\u05D0\u05D5\u05D5\u05D8\u05D0\u05E8", "\u05E0\u05EA\u05D5\u05E0\u05D9 \u05D4\u05D0\u05D5\u05D5\u05D8\u05D0\u05E8 \u05DC\u05D0 \u05D4\u05D2\u05D9\u05E2\u05D5 \u05D1\u05D6\u05DE\u05DF.", "\u05E2\u05E6\u05D4", "\u05D4\u05DE\u05EA\u05DF \u05E8\u05D2\u05E2 \u05D0\u05D5 \u05D4\u05D7\u05DC\u05E3 \u05D0\u05D5\u05D5\u05D8\u05D0\u05E8.",
        "\u05D0\u05DD \u05D6\u05D4 \u05E0\u05DE\u05E9\u05DA, \u05D4\u05D9\u05DB\u05E0\u05E1 \u05DE\u05D7\u05D3\u05E9 \u05DC\u05E2\u05D5\u05DC\u05DD."
    };

    private string FormatOverBadge(int count)
    {
        if (hudLang == LangTh) return "\u0e40\u0e01\u0e34\u0e19 " + count + " \u0e04\u0e48\u0e32";
        if (hudLang == LangJa) return count + "\u4ef6\u8d85\u904e";
        if (hudLang == LangEs) return count == 1 ? "1 EXCEDIDO" : count + " EXCEDIDOS";
        if (hudLang == LangFr) return count == 1 ? "1 D\u00c9PASS\u00c9" : count + " D\u00c9PASS\u00c9S";
        if (hudLang == LangDe) return count + " \u00dcBER LIMIT";
        if (hudLang == LangIt) return count + " OLTRE";
        if (hudLang == LangPt) return count + " ACIMA";
        if (hudLang == LangId) return count + " MELEBIHI";
        if (hudLang == LangTok) return count + " LI SULI";
        if (hudLang == LangPl) return count + " PONAD LIMIT";
        if (hudLang == LangRu) return count == 1 ? "1 \u041f\u0420\u0415\u0412\u042b\u0428\u0415\u041d" : count + " \u041f\u0420\u0415\u0412\u042b\u0428\u0415\u041d\u041e";
        if (hudLang == LangUk) return count + " \u041f\u041e\u041d\u0410\u0414 \u041b\u0406\u041c\u0406\u0422";
        if (hudLang == LangKo) return count + "\uAC1C \uCD08\uACFC";
        if (hudLang == LangZhCn) return count + "\u9879\u8D85\u6807";
        if (hudLang == LangZhTw) return count + "\u9805\u8D85\u6A19";
        if (hudLang == LangHe) return ReverseHebrewRuns(count == 1 ? "1 \u05D7\u05E8\u05D9\u05D2\u05D4" : count + " \u05D7\u05E8\u05D9\u05D2\u05D5\u05EA");
        return count + " OVER";
    }

    private string ReverseHebrewRuns(string input)
    {
        if (string.IsNullOrEmpty(input)) return input;
        // Reverse overall visual order for pure Hebrew phrases while preserving embedded digits/ASCII tokens.
        int len = input.Length;
        char[] dst = new char[len];
        for (int idx = 0; idx < len; idx++) dst[idx] = input[len - 1 - idx];
        // Re-reverse contiguous ASCII/digit runs so numbers and "VRAM" read left-to-right.
        int p = 0;
        while (p < len)
        {
            char ch = dst[p];
            bool isLtr = (ch >= '0' && ch <= '9') || (ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z');
            if (!isLtr) { p++; continue; }
            int start = p;
            while (p < len && ((dst[p] >= '0' && dst[p] <= '9') || (dst[p] >= 'A' && dst[p] <= 'Z') || (dst[p] >= 'a' && dst[p] <= 'z'))) p++;
            int lo = start, hi = p - 1;
            while (lo < hi) { char tmp = dst[lo]; dst[lo] = dst[hi]; dst[hi] = tmp; lo++; hi--; }
        }
        return new string(dst);
    }

    private string T(int key)
    {
        string[] table = hudTextEn;
        if (hudLang == LangTh) table = hudTextTh;
        else if (hudLang == LangJa) table = hudTextJa;
        else if (hudLang == LangEs) table = hudTextEs;
        else if (hudLang == LangFr) table = hudTextFr;
        else if (hudLang == LangDe) table = hudTextDe;
        else if (hudLang == LangIt) table = hudTextIt;
        else if (hudLang == LangPt) table = hudTextPt;
        else if (hudLang == LangId) table = hudTextId;
        else if (hudLang == LangTok) table = hudTextTok;
        else if (hudLang == LangPl) table = hudTextPl;
        else if (hudLang == LangRu) table = hudTextRu;
        else if (hudLang == LangUk) table = hudTextUk;
        else if (hudLang == LangKo) table = hudTextKo;
        else if (hudLang == LangZhCn) table = hudTextZhCn;
        else if (hudLang == LangZhTw) table = hudTextZhTw;
        else if (hudLang == LangHe) table = hudTextHe;

        string val = (key >= 0 && key < table.Length && !string.IsNullOrEmpty(table[key]))
            ? table[key]
            : (key >= 0 && key < hudTextEn.Length ? hudTextEn[key] : "");
        if (hudLang == LangHe && key != T_Vram) return ReverseHebrewRuns(val);
        return val;
    }

    private void ApplyLanguage(string code)
    {
        string c = string.IsNullOrEmpty(code) ? "" : code.ToLower();
        if (c.StartsWith("th")) hudLang = LangTh;
        else if (c.StartsWith("ja")) hudLang = LangJa;
        else if (c.StartsWith("es")) hudLang = LangEs;
        else if (c.StartsWith("fr")) hudLang = LangFr;
        else if (c.StartsWith("de")) hudLang = LangDe;
        else if (c.StartsWith("it")) hudLang = LangIt;
        else if (c.StartsWith("pt")) hudLang = LangPt;
        else if (c.StartsWith("id") || c.StartsWith("in")) hudLang = LangId;
        else if (c.StartsWith("tok")) hudLang = LangTok;
        else if (c.StartsWith("pl")) hudLang = LangPl;
        else if (c.StartsWith("ru")) hudLang = LangRu;
        else if (c.StartsWith("uk")) hudLang = LangUk;
        else if (c.StartsWith("ko")) hudLang = LangKo;
        else if (c.StartsWith("zh-tw") || c.StartsWith("zh-hant") || c.StartsWith("zh-hk") || c.StartsWith("zh-mo")) hudLang = LangZhTw;
        else if (c.StartsWith("zh")) hudLang = LangZhCn;
        else if (c.StartsWith("he") || c.StartsWith("iw")) hudLang = LangHe;
        else hudLang = LangEn;
        Debug.Log("[PolygonScanner] HUD language: '" + code + "' -> " + hudLang);
    }

    public override void OnLanguageChanged(string language)
    {
        ApplyLanguage(language);
    }

    private void Start()
    {
        verifyAvatarWaitStarted = Time.time;
        ApplyLanguage(VRCPlayerApi.GetCurrentLanguage());
        idCardMode = VRCShader.PropertyToID("_CardMode"); idCardH = VRCShader.PropertyToID("_CardH"); idCardAspect = VRCShader.PropertyToID("_CardAspect");
        idPillWidths = VRCShader.PropertyToID("_PillWidths"); idOverCount = VRCShader.PropertyToID("_OverCount"); idOkCount = VRCShader.PropertyToID("_OkCount"); idRowRatios = VRCShader.PropertyToID("_RowRatios");
        idCardContentAlpha = VRCShader.PropertyToID("_CardContentAlpha"); idBarFill = VRCShader.PropertyToID("_BarFill"); idState = VRCShader.PropertyToID("_State"); idTransition = VRCShader.PropertyToID("_Transition");
        idProgress = VRCShader.PropertyToID("_Progress"); idGlint = VRCShader.PropertyToID("_Glint"); idBreathe = VRCShader.PropertyToID("_Breathe");
        verifyAnchorMatrixId = VRCShader.PropertyToID("_Udon_AVAnchorWorldToLocal");
        idPlayers = VRCShader.PropertyToID("_UdonPCPlayers");
        idCount = VRCShader.PropertyToID("_UdonPCCount");
        idWidth = VRCShader.PropertyToID("_UdonPCWidth");
        readback = new float[resultTexture.width];
        scanCamera.enabled = false;
        if (alertText != null)
        {
            alertTransform = alertText.gameObject.transform;
            alertText.text = "";
            alertText.gameObject.SetActive(false);
        }

        // first scan right away, then keep scanning on the interval
        SendCustomEventDelayedFrames(nameof(_ScanOnce), 2);
        SendCustomEventDelayedSeconds(nameof(_Loop), interval);
    }

    /// Watchdog only: scans normally chain (one finishes -> the next is queued). If the chain stopped
    /// (nobody to scan, a failed readback), start it again.
    public void _Loop()
    {
        SendCustomEventDelayedSeconds(nameof(_Loop), 2f);
        if (!busy && !nextScheduled && Time.time - lastScanTime > 2f) _ScanOnce();
    }

    private void ScheduleNext(float delay)
    {
        if (nextScheduled) return;   // one chain only
        nextScheduled = true;
        if (delay <= 0f) SendCustomEventDelayedFrames(nameof(_ScanTick), 1);   // right after "done"
        else SendCustomEventDelayedSeconds(nameof(_ScanTick), delay);
    }

    public void _ScanTick()
    {
        nextScheduled = false;
        _ScanOnce();
    }

    // new player / new avatar -> start measuring again (mesh stability + particle peak reset)
    public override void OnPlayerJoined(VRCPlayerApi player)
    {
        if (Utilities.IsValid(player))
        {
            int k = ImpactIndex(player.playerId);
            impJoinTime[k] = Time.time;
        }
        ScheduleNext(0.5f);
    }

    public override void OnAvatarChanged(VRCPlayerApi player)
    {
        if (Utilities.IsValid(player))
        {
            RegisterImpactEvent(player);
            int st = StateIndex(player.playerId);
            // announce only real changes: the player had a settled reading before (not the first load
            // on join), and not again within 3 s (the event can fire several times for remote players)
            if (stStable[st] && Time.time - stLastAlert[st] > 3f)
            {
                stPrevMesh[st] = stLastMesh[st];
                stPendingAlert[st] = true;
                stLastAlert[st] = Time.time;
                PushAlert("<color=#FFC040>" + player.displayName + " changed avatar</color> \u2014 measuring...");
            }
            ResetState(st);
            if (player.isLocal) { verifySawLocalAvatar = true; myGen++; verifyOutfitGeneration = -1; verifyOutfitPending = false; verifySoundLastState = -1; }
            else
            {
                // remote: their own client re-measures; wait until their numbers show a new measurement
                AvatarVerifyPlayerSync r = FindAvatar(player);
                stWaitGen[st] = r != null ? r.avGen : (short)0;
                stSawMeasuring[st] = false;
            }
            for (int i = 0; i < measuredCount; i++)
                if (Utilities.IsValid(slotPlayers[i]) && slotPlayers[i].playerId == player.playerId) slotStatus[i] = 0;
            RefreshBoard();
        }
        ScheduleNext(0.5f);
    }

    public override void OnPlayerLeft(VRCPlayerApi player)
    {
        if (!Utilities.IsValid(player)) return;
        RemoveImpact(player.playerId);
        MarkPendingNoisy(-1);   // someone leaving changes CPU load too
        for (int s = 0; s < stCount; s++)
        {
            if (stId[s] != player.playerId) continue;
            stCount--;
            stId[s] = stId[stCount]; stLastMesh[s] = stLastMesh[stCount]; stSame[s] = stSame[stCount];
            stStable[s] = stStable[stCount]; stPeak[s] = stPeak[stCount]; stStart[s] = stStart[stCount];
            stPrevMesh[s] = stPrevMesh[stCount]; stPendingAlert[s] = stPendingAlert[stCount]; stLastAlert[s] = stLastAlert[stCount];
            stLastMats[s] = stLastMats[stCount]; stLastTexMB[s] = stLastTexMB[stCount]; stLastTexUniqueMB[s] = stLastTexUniqueMB[stCount];
            stBufHead[s] = stBufHead[stCount];
            stHasData[s] = stHasData[stCount];
            stTexTime[s] = stTexTime[stCount];
            stLastScanned[s] = stLastScanned[stCount];
            for (int k = 0; k < DetailN; k++) stDetail[s * DetailN + k] = stDetail[stCount * DetailN + k];
            for (int k = 0; k < BufSize; k++)
            {
                stBufValue[s * BufSize + k] = stBufValue[stCount * BufSize + k];
                stBufTime[s * BufSize + k] = stBufTime[stCount * BufSize + k];
            }
            return;
        }
    }

    // ------------------------------------------------------------ per-player state

    private int StateIndex(int playerId)
    {
        for (int s = 0; s < stCount; s++)
            if (stId[s] == playerId) return s;
        if (stCount >= MaxPlayers) return MaxPlayers - 1;
        int n = stCount++;
        stId[n] = playerId;
        stPendingAlert[n] = false;
        stLastAlert[n] = -1000f;
        stHasData[n] = false;
        ResetState(n);
        return n;
    }

    private void ResetState(int s)
    {
        stLastMesh[s] = -1;
        stSame[s] = 0;
        stStable[s] = false;
        stPeak[s] = 0;
        stStart[s] = Time.time;
        stTexTime[s] = -100000f;   // textures are re-checked for a new avatar
        ClearParticleWindow(s);
    }

    private void ClearParticleWindow(int s)
    {
        stBufHead[s] = 0;
        for (int k = 0; k < BufSize; k++)
        {
            stBufValue[s * BufSize + k] = 0;
            stBufTime[s * BufSize + k] = -1000000f;
        }
    }

    /// Adds a particle reading and returns the max of the readings inside the rolling window.
    private int PushParticle(int s, int value)
    {
        float now = Time.time;
        int head = stBufHead[s];
        stBufValue[s * BufSize + head] = value;
        stBufTime[s * BufSize + head] = now;
        stBufHead[s] = (head + 1) % BufSize;

        int best = 0;
        float oldest = now - particleWindow;
        for (int k = 0; k < BufSize; k++)
        {
            int idx = s * BufSize + k;
            if (stBufTime[idx] >= oldest && stBufValue[idx] > best) best = stBufValue[idx];
        }
        return best;
    }

    /// Feeds one new reading into a player's state and returns the state index.
    private int Accumulate(int playerId, int mesh, int particle)
    {
        int s = StateIndex(playerId);
        if (mesh != stLastMesh[s])
        {
            if (stStable[s])
            {
                // something changed after it had settled (outfit toggle, etc.) -> measure again
                stStable[s] = false;
                stStart[s] = Time.time;
                ClearParticleWindow(s);
            }
            stLastMesh[s] = mesh;
            stSame[s] = 1;
        }
        else stSame[s]++;

        if (!stStable[s] && stSame[s] >= stableReadings) stStable[s] = true;
        // particles fluctuate -> show the highest reading of the last `particleWindow` seconds;
        // if particles really drop, old peaks fall out of the window and the value goes down
        stPeak[s] = PushParticle(s, particle);
        return s;
    }

    // ---------------------------------------------------------------- self scan
    // Every client measures only ITS OWN avatar (camera sees only the PlayerLocal layer) and shares the
    // numbers through its PlayerStatsReporter. The board shows everyone's shared numbers, so each client
    // redraws exactly one avatar, however many people are in the instance, and players standing close
    // together can no longer mix up each other's numbers.
    public void _ScanOnce()
    {
        if (busy) return;
        VRCPlayerApi local = Networking.LocalPlayer;
        if (!Utilities.IsValid(local)) return;
        lastScanTime = Time.time;

        Vector3 pos = local.GetPosition();
        float h = Mathf.Max(0.3f, local.GetAvatarEyeHeightAsMeters() * 1.12f);
        playerData[0] = pos.x;
        playerData[1] = pos.y;
        playerData[2] = pos.z;
        playerData[3] = h;
        VRCShader.SetGlobalFloatArray(idPlayers, playerData);
        VRCShader.SetGlobalFloat(idCount, 1);
        VRCShader.SetGlobalFloat(idWidth, resultTexture.width);

        // top-down orthographic camera around me only (+ margin for wings, tails, long hair)
        float extent = h + 5f;
        float top = pos.y + h + 20f;
        scanCamera.transform.SetPositionAndRotation(new Vector3(pos.x, top, pos.z), Quaternion.Euler(90f, 0f, 0f));
        scanCamera.orthographic = true;
        scanCamera.orthographicSize = extent;
        scanCamera.nearClipPlane = 0.01f;
        scanCamera.farClipPlane = top - pos.y + 25f;
        scanCamera.useOcclusionCulling = false;
        scanCamera.targetTexture = resultTexture;
        scanCamera.cullingMask = 1 << LayerPlayerLocal;   // my avatar only - other avatars are never redrawn

        scanCamera.RenderWithShader(counterShader, "");
        scanFrame = Time.frameCount;

        // texture pass only while settling or every `textureRescan` seconds
        int st = StateIndex(local.playerId);
        selfTexScanned = textureShader != null && (!stStable[st] || Time.time - stTexTime[st] >= textureRescan);
        if (selfTexScanned)
        {
            CameraClearFlags clear = scanCamera.clearFlags;
            scanCamera.clearFlags = CameraClearFlags.Nothing;   // keep pass 1's results in the same texture
            scanCamera.RenderWithShader(textureShader, "");
            scanCamera.clearFlags = clear;
        }

        busy = true;
        VRCAsyncGPUReadback.Request(resultTexture, 0, TextureFormat.RFloat, (IUdonEventReceiver)this);
    }

    public override void OnAsyncGpuReadbackComplete(VRCAsyncGPUReadbackRequest request)
    {
        busy = false;
        VRCPlayerApi local = Networking.LocalPlayer;
        if (request.hasError || !request.TryGetData(readback, 0) || !Utilities.IsValid(local))
        {
            ScheduleNext(selfCheckInterval);
            return;
        }

        int mesh = Mathf.RoundToInt(readback[0]);
        int part = Mathf.RoundToInt(readback[1]);
        int mats = Mathf.RoundToInt(readback[2]);
        float texMB = readback[3] / 1024f;
        int s = StateIndex(local.playerId);

        // deduplicated texture estimate: largest texture per slot, split by texture type
        float uniqueKB = 0f;
        float typeColor = 0f, typeNormal = 0f, typeEmission = 0f, typeOther = 0f;
        int texN = 0;
        if (selfTexScanned)
        {
            for (int k = 0; k < TextureSlots; k++)
            {
                float kb = readback[UniqueBase + k];
                if (kb <= 0f) continue;
                if (texN < MaxTexSlots) { selfTexSlot[texN] = (short)k; selfTexKB[texN] = kb; texN++; }
                uniqueKB += kb;
                int type = slotTypeOf[k];
                if (type == 0) typeColor += kb;
                else if (type == 1) typeNormal += kb;
                else if (type == 2) typeEmission += kb;
                else typeOther += kb;
            }
            stTexTime[s] = Time.time;
        }
        else
        {
            int dx = s * DetailN;
            uniqueKB = stLastTexUniqueMB[s] * 1024f;
            typeColor = stDetail[dx] * 1024f;
            typeNormal = stDetail[dx + 1] * 1024f;
            typeEmission = stDetail[dx + 2] * 1024f;
            typeOther = stDetail[dx + 3] * 1024f;
        }

        bool wasStable = stStable[s];
        Accumulate(local.playerId, mesh, part);
        if (wasStable && !stStable[s]) { myGen++; verifyOutfitGeneration = myGen; } // outfit / toggle changed

        // my new avatar just settled -> announce old -> new
        if (!wasStable && stStable[s] && stPendingAlert[s])
        {
            stPendingAlert[s] = false;
            AlertChange(local, stPrevMesh[s], mesh, stPeak[s]);
        }

        stLastMats[s] = mats;
        stLastTexMB[s] = texMB;
        stLastTexUniqueMB[s] = uniqueKB / 1024f;
        selfDetail[0] = typeColor / 1024f;
        selfDetail[1] = typeNormal / 1024f;
        selfDetail[2] = typeEmission / 1024f;
        selfDetail[3] = typeOther / 1024f;
        for (int k = 0; k < 4; k++)
        {
            selfDetail[4 + k] = Mathf.Round(readback[8 + k]);
            selfDetail[8 + k] = Mathf.Round(readback[12 + k]);
            selfDetail[12 + k] = readback[16 + k] / 1024f;
        }
        int d = s * DetailN;
        for (int k = 0; k < DetailN; k++) stDetail[d + k] = selfDetail[k];
        stHasData[s] = true;

        byte status = (byte)(stStable[s] ? 1 : (Time.time - stStart[s] > measureTimeout ? 2 : 0));
        byte progress = (byte)Mathf.Min(stSame[s], stableReadings);
        if (myAvatar == null) myAvatar = FindAvatar(local);
        if (myAvatar != null)
        {
            myAvatar.SetAvatarStats(status, progress, myGen, mesh, stPeak[s], mats, texMB, stLastTexUniqueMB[s], selfDetail);
            if (selfTexScanned) myAvatar.SetTextureSlots(selfTexSlot, selfTexKB, texN);
        }

        // settling: check again soon; settled: a light check every selfCheckInterval
        ScheduleNext(stStable[s] ? selfCheckInterval : interval);
        RefreshBoard();
    }

    private void AlertChange(VRCPlayerApi p, int oldMesh, int newMesh, int particles)
    {
        bool newOver = IsTriangleCheckOn() && (limitIncludesParticles ? newMesh + particles : newMesh) > limit;
        if (newOver || !alertOnlyWhenOver)
        {
            PushAlert(p.displayName + ": " + oldMesh.ToString("N0") + " \u2192 " +
                      (newOver ? "<color=#FF5050>" : "<color=#50E070>") + newMesh.ToString("N0") + " tris</color>" +
                      (newOver ? "  <color=#FF5050>OVER " + limit.ToString("N0") + "</color>" : "  OK"));
        }
    }

    // ---------------------------------------------------------------- everyone's numbers (from the network)
    /// Fills the board slots from every player's shared numbers (their own client measured them).
    private void FillFromNetwork()
    {
        int n = VRCPlayerApi.GetPlayerCount();
        VRCPlayerApi.GetPlayers(players);
        slotCount = 0;
        for (int i = 0; i < n && slotCount < MaxPlayers; i++)
        {
            VRCPlayerApi p = players[i];
            if (!Utilities.IsValid(p)) continue;
            if (p.isLocal && !includeLocalPlayer) continue;
            int k = slotCount++;
            AvatarVerifyPlayerSync r = FindAvatar(p);
            slotAvatar[k] = r;
            slotPlayers[k] = p;
            if (r == null || !r.avHas)
            {
                // their numbers have not arrived yet
                slotTris[k] = 0; slotParticles[k] = 0; slotMaterials[k] = 0;
                slotTextureMB[k] = 0f; slotTextureUniqueMB[k] = 0f;
                for (int j = 0; j < 4; j++)
                {
                    slotTexTypeMB[k * 4 + j] = 0f; slotFamTris[k * 4 + j] = 0;
                    slotFamMats[k * 4 + j] = 0; slotFamTexMB[k * 4 + j] = 0f;
                }
                // Nothing has arrived for this player. That is normal for a few seconds after they join,
                // but if it stays empty their avatar genuinely cannot be checked from here -- say so
                // rather than showing "Measuring..." for the rest of the session.
                int stNo = StateIndex(p.playerId);
                slotStatus[k] = Time.time - stStart[stNo] > unavailableAfter ? 3 : 0;
                slotProgress[k] = 0;
                continue;
            }
            slotTris[k] = r.avTris;
            slotParticles[k] = r.avParticles;
            slotMaterials[k] = r.avMats;
            slotTextureMB[k] = r.avTexMB;
            slotTextureUniqueMB[k] = r.avTexUniqueMB;
            for (int j = 0; j < 4; j++)
            {
                slotTexTypeMB[k * 4 + j] = r.avDetail[j];
                slotFamTris[k * 4 + j] = Mathf.RoundToInt(r.avDetail[4 + j]);
                slotFamMats[k * 4 + j] = Mathf.RoundToInt(r.avDetail[8 + j]);
                slotFamTexMB[k * 4 + j] = r.avDetail[12 + j];
            }
            slotStatus[k] = r.avStatus;
            slotProgress[k] = r.avProgress;
            if (!p.isLocal) RemoteAlert(p, r);
        }
        measuredCount = slotCount;
    }

    /// "X changed avatar: old -> new" for other players, once their client has measured the new avatar.
    private void RemoteAlert(VRCPlayerApi p, AvatarVerifyPlayerSync r)
    {
        int st = StateIndex(p.playerId);
        if (r.avStatus != 1)
        {
            stSawMeasuring[st] = true;
            return;
        }
        if (stPendingAlert[st] && (stSawMeasuring[st] || r.avGen != stWaitGen[st] || Time.time - stLastAlert[st] > 6f))
        {
            stPendingAlert[st] = false;
            AlertChange(p, stPrevMesh[st], r.avTris, r.avParticles);
        }
        stLastMesh[st] = r.avTris;
        stStable[st] = true;
    }

    // ------------------------------------------------------------ alerts (local HUD - disabled)

    private void PushAlert(string line)
    {
        // On-screen avatar change/update alerts removed per user request.
        return;
    }

    private void RefreshAlertText()
    {
        if (alertText != null) alertText.text = "";
    }

    private void UpdateAlerts(VRCPlayerApi local)
    {
        return;
    }

    // ------------------------------------------------------------ avatar CPU impact
    // Every frame we time Update -> PostLateUpdate (animation, IK, PhysBones, scripts) and keep one average per
    // second for the last minute. When a player joins or changes avatar, the median of the seconds BEFORE is
    // compared with the median of seconds 2..6 AFTER their new avatar finished loading (the first seconds are
    // skipped: loading hitches). The difference is that avatar's CPU cost on THIS machine. Events that overlap
    // (two players changing at once, someone leaving) are marked noisy.

    private const int SecBuf = 64;
    private float[] secValues = new float[SecBuf];
    private float[] secTimes = new float[SecBuf];
    private float[] secFrameMs = new float[SecBuf];   // average frame time of that second
    private float secDtSum;
    private int secHead;
    private int secFilled;
    private float secSum;
    private int secFrames;
    private float secStart;
    private long logicStamp;

    private const int MaxPending = 16;
    private int[] penId = new int[MaxPending];
    private float[] penTime = new float[MaxPending];
    private bool[] penJoin = new bool[MaxPending];
    private bool[] penNoisy = new bool[MaxPending];
    private int penCount;
    private float lastImpactEvent = -100f;
    private int lastImpactEventId = -1;

    private int impCount;
    private int[] impId = new int[MaxPlayers];
    private float[] impJoinTime = new float[MaxPlayers];
    private float[] impCost = new float[MaxPlayers];      // estimated CPU ms of the current avatar (-1 = unknown)
    private float[] impLastDelta = new float[MaxPlayers]; // change at the last avatar change
    private float[] impFrameMs = new float[MaxPlayers];   // this client's frame time when it was measured (for %)
    private bool[] impHasDelta = new bool[MaxPlayers];
    private bool[] impNoisy = new bool[MaxPlayers];
    private bool[] impPending = new bool[MaxPlayers];
    private float[] medianBuf = new float[SecBuf];

    public override void PostLateUpdate()
    {
        if (!estimateCpuImpact || logicStamp == 0) return;
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        float ms = (float)((now - logicStamp) * 1000.0 / System.Diagnostics.Stopwatch.Frequency) + debugInjectMs;
        secSum += ms;
        secDtSum += Time.unscaledDeltaTime;
        secFrames++;
        if (Time.time - secStart < 1f) return;
        secValues[secHead] = secSum / secFrames;
        secFrameMs[secHead] = secDtSum / secFrames * 1000f;
        secTimes[secHead] = Time.time;
        secDtSum = 0f;
        secHead = (secHead + 1) % SecBuf;
        if (secFilled < SecBuf) secFilled++;
        secSum = 0f;
        secFrames = 0;
        secStart = Time.time;
        EvaluatePending();
    }

    private int ImpactIndex(int playerId)
    {
        for (int k = 0; k < impCount; k++) if (impId[k] == playerId) return k;
        if (impCount >= MaxPlayers) return MaxPlayers - 1;
        int n = impCount++;
        impId[n] = playerId;
        impJoinTime[n] = -1000f;
        impCost[n] = -1f;
        impHasDelta[n] = false;
        impNoisy[n] = false;
        impPending[n] = false;
        return n;
    }

    private void RemoveImpact(int playerId)
    {
        for (int k = 0; k < impCount; k++)
        {
            if (impId[k] != playerId) continue;
            impCount--;
            impId[k] = impId[impCount]; impJoinTime[k] = impJoinTime[impCount]; impCost[k] = impCost[impCount];
            impLastDelta[k] = impLastDelta[impCount]; impHasDelta[k] = impHasDelta[impCount]; impFrameMs[k] = impFrameMs[impCount];
            impNoisy[k] = impNoisy[impCount]; impPending[k] = impPending[impCount];
            break;
        }
        for (int p = penCount - 1; p >= 0; p--) if (penId[p] == playerId) RemovePending(p);
    }

    private void MarkPendingNoisy(int exceptPlayerId)
    {
        // only measurements whose "after" window is still running can be disturbed
        for (int p = 0; p < penCount; p++)
            if (penId[p] != exceptPlayerId && Time.time < penTime[p] + 6.5f) penNoisy[p] = true;
    }

    private void RemovePending(int p)
    {
        penCount--;
        penId[p] = penId[penCount]; penTime[p] = penTime[penCount]; penJoin[p] = penJoin[penCount]; penNoisy[p] = penNoisy[penCount];
    }

    private void RegisterImpactEvent(VRCPlayerApi player)
    {
        if (!estimateCpuImpact) return;
        int id = player.playerId;
        int k = ImpactIndex(id);
        // the event may fire several times for one change: restart this player's measurement
        for (int p = penCount - 1; p >= 0; p--) if (penId[p] == id) RemovePending(p);
        // overlap = ANOTHER player's event close by (repeats of this player's own event are expected)
        bool overlap = Time.time - lastImpactEvent < 6f && lastImpactEventId != id;
        MarkPendingNoisy(id);
        lastImpactEvent = Time.time;
        lastImpactEventId = id;
        if (penCount >= MaxPending) return;
        int n = penCount++;
        penId[n] = id;
        penTime[n] = Time.time;
        // first avatar after joining: "before" did not include this player at all -> gives the full cost
        penJoin[n] = Time.time - impJoinTime[k] < 30f && impCost[k] < 0f;
        penNoisy[n] = overlap;
        impPending[k] = true;
    }

    private float WindowMedian(float from, float to)
    {
        return WindowMedianOf(secValues, from, to);
    }

    private float WindowMedianOf(float[] values, float from, float to)
    {
        int c = 0;
        for (int j = 0; j < secFilled; j++)
        {
            float t = secTimes[j];
            if (t >= from && t <= to)
            {
                medianBuf[c] = values[j];
                c++;
            }
        }
        if (c == 0) return -1f;
        for (int a = 1; a < c; a++)
        {
            float v = medianBuf[a];
            int b = a - 1;
            while (b >= 0 && medianBuf[b] > v) { medianBuf[b + 1] = medianBuf[b]; b--; }
            medianBuf[b + 1] = v;
        }
        return (c % 2 == 1) ? medianBuf[c / 2] : 0.5f * (medianBuf[c / 2 - 1] + medianBuf[c / 2]);
    }

    private void EvaluatePending()
    {
        for (int p = penCount - 1; p >= 0; p--)
        {
            float t0 = penTime[p];
            if (Time.time < t0 + 6.5f) continue;
            float before = WindowMedian(t0 - 4.5f, t0 - 0.3f);
            float after = WindowMedian(t0 + 2f, t0 + 6.5f);
            int k = ImpactIndex(penId[p]);
            impPending[k] = false;
            if (before >= 0f && after >= 0f)
            {
                float delta = after - before;
                float frameMs = WindowMedianOf(secFrameMs, t0 + 2f, t0 + 6.5f);
                impFrameMs[k] = frameMs > 0f ? frameMs : 16.7f;
                impLastDelta[k] = delta;
                impHasDelta[k] = true;
                impNoisy[k] = penNoisy[p];
                if (penJoin[p]) impCost[k] = Mathf.Max(0f, delta);
                else if (impCost[k] >= 0f) impCost[k] = Mathf.Max(0f, impCost[k] + delta);
            }
            RemovePending(p);
        }
        RefreshBoard();
    }

    /// "CPU impact ~2.3 ms (last change +1.8 ms)" for the board, measured on this client.
    private string ImpactText(int i)
    {
        if (!estimateCpuImpact || !Utilities.IsValid(slotPlayers[i])) return "";
        int k = -1;
        for (int j = 0; j < impCount; j++) if (impId[j] == slotPlayers[i].playerId) { k = j; break; }
        if (k < 0) return "avatar CPU: waiting for a join / avatar change";
        if (impPending[k]) return "avatar CPU: measuring...";
        if (!impHasDelta[k]) return "avatar CPU: waiting for a join / avatar change";
        string noisy = impNoisy[k] ? " <color=#FFC040>(noisy)</color>" : "";
        float frame = impFrameMs[k] > 0f ? impFrameMs[k] : 16.7f;
        float lastPct = impLastDelta[k] / frame * 100f;
        string last = (impLastDelta[k] >= 0f ? "+" : "") + lastPct.ToString("0") + "% (" +
                      (impLastDelta[k] >= 0f ? "+" : "") + impLastDelta[k].ToString("0.0") + " ms)";
        if (impCost[k] >= 0f)
        {
            float pct = impCost[k] / frame * 100f;
            return "avatar CPU ~" + pct.ToString("0") + "% of frame (" + impCost[k].ToString("0.0") + " ms) \u00B7 last change " + last + noisy;
        }
        return "avatar CPU: last change " + last + noisy;
    }

    /// <summary>Estimated CPU cost of a player's current avatar as % of this client's frame time, or -1.</summary>
    public float GetPlayerAvatarCpuPercent(VRCPlayerApi player)
    {
        if (!Utilities.IsValid(player)) return -1f;
        for (int j = 0; j < impCount; j++)
            if (impId[j] == player.playerId) return impCost[j] < 0f ? -1f : impCost[j] / Mathf.Max(impFrameMs[j], 0.1f) * 100f;
        return -1f;
    }

    /// <summary>Estimated CPU ms of a player's current avatar on this machine, or -1 if unknown.</summary>
    public float GetPlayerAvatarCpuMs(VRCPlayerApi player)
    {
        if (!Utilities.IsValid(player)) return -1f;
        for (int j = 0; j < impCount; j++) if (impId[j] == player.playerId) return impCost[j];
        return -1f;
    }

    private void Update()
    {
        logicStamp = System.Diagnostics.Stopwatch.GetTimestamp();
        VRCPlayerApi local = Networking.LocalPlayer;
        if (!Utilities.IsValid(local)) return;
        ReadControlBindings();
        UpdateAlerts(local);
        UpdateVerifyHud(local);

        // board: rebuild when something changed (at most every 0.5 s) or once a second for the live numbers,
        // but not in the frame that rendered a scan
        float since = Time.time - lastBoardTime;
        if (Time.frameCount != scanFrame && ((boardDirty && since >= 0.5f) || since >= 1f))
        {
            boardDirty = false;
            lastBoardTime = Time.time;
            FillFromNetwork();
            BuildBoard();
        }
    }

    // ---- check switches: the ONE place that decides whether a limit is checked -------------------
    // A check is on only when its switch is on AND its limit is above 0 (NaN counts as off).
    // Every path (HUD, limit card, sounds, board, alerts) goes through these.
    public bool IsTriangleCheckOn() { return checkTriangles && limit > 0; }
    public bool IsMaterialCheckOn() { return checkMaterials && verifyMaterialLimit > 0; }
    public bool IsVramCheckOn() { return checkVram && verifyVramLimitMB > 0f; }
    /// <summary>False = nothing is checked: the HUD stays hidden and no pass is ever shown or played.</summary>
    public bool IsAnyCheckOn() { return IsTriangleCheckOn() || IsMaterialCheckOn() || IsVramCheckOn(); }
    private int EffTriLimit() { return IsTriangleCheckOn() ? limit : 0; }
    private int EffMatLimit() { return IsMaterialCheckOn() ? verifyMaterialLimit : 0; }
    private float EffVramLimit() { return IsVramCheckOn() ? verifyVramLimitMB : 0f; }
    private int CheckedTris(int slot) { return limitIncludesParticles ? slotTris[slot] + slotParticles[slot] : slotTris[slot]; }
    private float SlotVramMB(int slot) { return slotTextureUniqueMB[slot] + MeshMB(slot); }

    /// Over ANY enabled limit. With every check off this is always false, but callers must also
    /// check IsAnyCheckOn() so that "not over" is never shown as a pass.
    private bool IsOver(int slot)
    {
        return (IsTriangleCheckOn() && CheckedTris(slot) > limit)
            || (IsMaterialCheckOn() && slotMaterials[slot] > verifyMaterialLimit)
            || (IsVramCheckOn() && SlotVramMB(slot) > verifyVramLimitMB);
    }

    /// Publishes the local player's final result to creator scripts once per (result, avatar generation).
    /// "Checking" moments in between (animations, outfit changes) are not sent.
    private void NotifyCreatorResult(int result, int slot)
    {
        if (result < 0 || result > 4) return;
        if (result == 0)
        {
            // "Checking": once per avatar generation, and never between a result and a later one of the same generation.
            if (avNotifiedGeneration == myGen) return;
        }
        int bypass = result == 1 ? GetBypassReason() : 0;
        if (result != 0 && result == avNotifiedResult && bypass == avNotifiedBypass
            && (result == 4 || bypass != 0 || avNotifiedGeneration == myGen)) return;
        avNotifiedResult = result;
        avNotifiedBypass = bypass;
        // After "checks off" or a bypass pass, a real check that starts again reports Checking again.
        avNotifiedGeneration = (result == 4 || bypass != 0) ? -1 : myGen;
        avResultBypass = bypass;
        bool hasSlot = bypass == 0 && slot >= 0 && slot < measuredCount && result != 4 && result != 3 && result != 0;
        avResultTriangles = hasSlot ? CheckedTris(slot) : 0;
        avResultMaterials = hasSlot ? slotMaterials[slot] : 0;
        avResultVramMB = hasSlot ? SlotVramMB(slot) : 0f;
        avResultTriOver = hasSlot && IsTriangleCheckOn() && avResultTriangles > limit;
        avResultMatOver = hasSlot && IsMaterialCheckOn() && avResultMaterials > verifyMaterialLimit;
        avResultVramOver = hasSlot && IsVramCheckOn() && avResultVramMB > verifyVramLimitMB;
        avResultApproximate = hasSlot && slotStatus[slot] == 2;
        avResult = result;
        avResultSerial++;
        if (eventListeners == null || eventListeners.Length == 0) return;
        string specific = result == 0 ? eventOnChecking : result == 1 ? eventOnPass : result == 2 ? eventOnOverLimit : result == 3 ? eventOnUnable : eventOnChecksOff;
        string[] perListener = result == 0 ? listenerOnChecking : result == 1 ? listenerOnPass : result == 2 ? listenerOnOverLimit : result == 3 ? listenerOnUnable : listenerOnChecksOff;
        for (int k = 0; k < eventListeners.Length; k++)
        {
            VRC.Udon.UdonBehaviour target = eventListeners[k];
            if (!Utilities.IsValid(target)) continue;
            string a = ListenerEventName(perListener, k, specific);
            string b = ListenerEventName(listenerOnResult, k, eventOnResultChanged);
            // One frame later: a listener that throws stops only itself, never this scanner or the HUD.
            if (a.Length > 0) target.SendCustomEventDelayedFrames(a, 1, VRC.Udon.Common.Enums.EventTiming.Update);
            if (b.Length > 0 && b != a) target.SendCustomEventDelayedFrames(b, 1, VRC.Udon.Common.Enums.EventTiming.Update);
        }
    }

    /// Per-listener event name: chosen entry, else the shared default. "-" (or blank default) = none.
    private string ListenerEventName(string[] names, int index, string fallback)
    {
        string n = (names != null && index < names.Length) ? names[index] : null;
        if (string.IsNullOrEmpty(n)) n = fallback;
        if (string.IsNullOrEmpty(n) || n == "-") return "";
        return n.Trim();
    }

    private int SlotOf(VRCPlayerApi player)
    {
        if (!Utilities.IsValid(player)) return -1;
        for (int i = 0; i < measuredCount; i++)
            if (Utilities.IsValid(slotPlayers[i]) && slotPlayers[i].playerId == player.playerId)
                return i;
        return -1;
    }

    /// <summary>Mesh triangles of a player's avatar, or -1 if not measured.</summary>
    public int GetPlayerTris(VRCPlayerApi player) { int i = SlotOf(player); return i < 0 ? -1 : slotTris[i]; }

    /// <summary>Particle / trail triangles of a player's avatar, or -1 if not measured.</summary>
    public int GetPlayerParticleTris(VRCPlayerApi player) { int i = SlotOf(player); return i < 0 ? -1 : slotParticles[i]; }

    /// <summary>Mesh + particle triangles of a player's avatar, or -1 if not measured.</summary>
    public int GetPlayerTotalTris(VRCPlayerApi player) { int i = SlotOf(player); return i < 0 ? -1 : slotTris[i] + slotParticles[i]; }

    /// <summary>Material slots (mesh draw calls) of a player's avatar, or -1 if not measured.</summary>
    public int GetPlayerMaterialSlots(VRCPlayerApi player) { int i = SlotOf(player); return i < 0 ? -1 : slotMaterials[i]; }

    /// <summary>ESTIMATED texture memory in MB (well-known texture slots only, assumes compression), or -1.</summary>
    public float GetPlayerTextureMB(VRCPlayerApi player) { int i = SlotOf(player); return i < 0 ? -1f : slotTextureMB[i]; }

    /// <summary>Deduplicated texture estimate in MB (largest texture per slot; lower bound-ish), or -1.</summary>
    public float GetPlayerTextureUniqueMB(VRCPlayerApi player) { int i = SlotOf(player); return i < 0 ? -1f : slotTextureUniqueMB[i]; }

    /// "low-high MB": deduplicated estimate (same texture per slot shared by all materials)
    /// to the plain sum over every material (each material's textures counted separately).
    private string TextureRange(int i)
    {
        return slotTextureUniqueMB[i].ToString("0") + "\u2013" + slotTextureMB[i].ToString("0") + " MB";
    }

    /// Main texture figure for labels: deduplicated estimate of the VISIBLE parts at full resolution
    /// (hidden outfits are not seen; VRChat's own Avatar Stats includes them; mip streaming can lower real use).
    /// Estimated mesh VRAM of the visible parts (from rendered triangles; blendshapes not included).
    private float MeshMB(int i)
    {
        return slotTris[i] * meshBytesPerTriangle / (1024f * 1024f);
    }

    /// <summary>Estimated mesh VRAM (MB) of a player's visible avatar parts, or -1.</summary>
    public float GetPlayerMeshMB(VRCPlayerApi player) { int i = SlotOf(player); return i < 0 ? -1f : MeshMB(i); }

    /// "VRAM (visible) ~50 MB" = textures + meshes of the parts currently shown
    private string VramText(int i)
    {
        return "VRAM ~" + (slotTextureUniqueMB[i] + MeshMB(i)).ToString("0") + " MB \u00B7 RAM ~" + RamMB(i).ToString("0") + " MB (visible)";
    }

    /// Estimated system RAM of the visible parts: textures (VRChat: texture memory occupies both RAM and VRAM)
    /// + CPU-side mesh copies (avatar meshes are Read/Write). Animations, PhysBones and blendshapes not included.
    private float RamMB(int i)
    {
        return slotTextureUniqueMB[i] + slotTris[i] * meshRamBytesPerTriangle / (1024f * 1024f);
    }

    /// <summary>Estimated VRAM (MB) of a player's visible avatar parts: textures + meshes, or -1.</summary>
    public float GetPlayerVramMB(VRCPlayerApi player) { int i = SlotOf(player); return i < 0 ? -1f : slotTextureUniqueMB[i] + MeshMB(i); }

    /// <summary>Estimated system RAM (MB) of a player's visible avatar parts, or -1.</summary>
    public float GetPlayerRamMB(VRCPlayerApi player) { int i = SlotOf(player); return i < 0 ? -1f : RamMB(i); }

    private string TextureMain(int i)
    {
        return slotTextureUniqueMB[i].ToString("0") + " MB";
    }

    /// Marks the board for rebuilding; the text is rebuilt in Update at most twice a second and never in the
    /// frame that renders a scan (rebuilding the text costs ~1-2 ms of CPU, the scan costs GPU).
    private void RefreshBoard()
    {
        boardDirty = true;
    }

    private void BuildBoard()
    {
        if (boardText == null) return;
        string s = "<b>Polygon Scanner</b>  (" +
                   (IsTriangleCheckOn() ? "limit " + limit.ToString("N0") + (limitIncludesParticles ? ", mesh + particle" : ", mesh only") : "triangle check off") + ")\n" +
                   LocalAvatarCheck() +
                   "<size=70%>name  \u2014  total  (mesh | particle)  mats  VRAM / RAM (est.)</size>\n";
        int sumMesh = 0, sumPart = 0, sumMats = 0;
        float sumTex = 0f, sumTexUnique = 0f, sumMeshMB = 0f, sumRamMB = 0f;
        for (int i = 0; i < slotCount; i++)
        {
            VRCPlayerApi p = slotPlayers[i];
            if (!Utilities.IsValid(p)) continue;
            int mesh = slotTris[i];
            int part = slotParticles[i];
            string who = "\n" + AdjustThaiString("<noparse>" + SafeDisplayName(p.displayName) + "</noparse>") + (p.isLocal ? " (you)" : "") + "  \u2014  ";
            string nums = "  <size=80%>(" + mesh.ToString("N0") + " | " + part.ToString("N0") + ")  " +
                          slotMaterials[i] + " mats  " + VramText(i) + "</size>";
            if (slotStatus[i] == 3)
            {
                s += who + "<color=#FF5050>Can't check</color>" +
                     "<color=#AAAAAA>  <size=70%>(no numbers received)</size></color>";
            }
            else if (slotStatus[i] == 0)
            {
                s += who + "<color=#FFC040>Measuring " + slotProgress[i] + "/" + stableReadings + "</color>" +
                     "<color=#AAAAAA>" + nums + "</color>";
            }
            else
            {
                bool over = IsOver(i);
                s += who + (over ? "<color=#FF5050>" : "<color=#50E070>") +
                     (slotStatus[i] == 2 ? "~" : "") + (mesh + part).ToString("N0") + "</color>" + nums +
                     
                     (over ? "  <color=#FF5050>OVER</color>" : "");
            }
            s += BreakdownLines(i);
            sumMesh += mesh;
            sumPart += part;
            sumMats += slotMaterials[i];
            sumTex += slotTextureMB[i];
            sumTexUnique += slotTextureUniqueMB[i];
            sumMeshMB += MeshMB(i);
            sumRamMB += RamMB(i);
        }
        s += YourPcText(sumMesh, sumPart, sumMats, sumTexUnique + sumMeshMB, sumRamMB) +
             "\n<size=55%><color=#999999>VRAM / RAM = estimate for the parts currently shown (hidden outfits, blendshapes, animations and PhysBones not included). " +
             "Shader = guessed from the material. Device = measured on each player's own PC.</color></size>";
        if (boardText.text != s) boardText.text = s;   // identical text: skip the mesh rebuild
    }

    private string LocalAvatarCheck()
    {
        int i = SlotOf(Networking.LocalPlayer);
        string header = "<b>AVATAR CHECK</b>  <size=70%>(world limits)</size>\n";
        int bypassReason = GetBypassReason();
        if (bypassReason == 1)
            return header + "<color=#50E070>Passed</color> <color=#AAAAAA>(exempt by this world)</color>\n";
        if (bypassReason == 2)
            return header + "<color=#50E070>Passed</color> <color=#AAAAAA>(checking switched off by this world)</color>\n";
        // Every check switched off: nothing is verified, so never say "within limits".
        if (!IsAnyCheckOn())
            return header + "<color=#AAAAAA>Checks off (no limit enabled)</color>\n";
        if (i < 0 || slotStatus[i] == 0)
            return header + "<color=#FFC040>Checking avatar...</color>\n";
        if (slotStatus[i] == 3)
            return header + "<color=#FF6666>Cannot check avatar</color>\n";
        // A settled reading of 0 triangles and 0 material slots is not a real avatar (not loaded yet,
        // blocked, fallback, or nothing rendered): never report it as within limits.
        if (IsEmptyReading(i))
            return header + (Time.time - verifyGenerationAt > unavailableAfter
                ? "<color=#FF6666>Cannot check avatar</color>\n"
                : "<color=#FFC040>Checking avatar...</color>\n");

        int tris = CheckedTris(i);
        int mats = slotMaterials[i];
        float vram = SlotVramMB(i);
        bool triOn = IsTriangleCheckOn(), matOn = IsMaterialCheckOn(), vramOn = IsVramCheckOn();
        bool triOver = triOn && tris > limit;
        bool matOver = matOn && mats > verifyMaterialLimit;
        bool vramOver = vramOn && vram > verifyVramLimitMB;
        string approx = slotStatus[i] == 2 ? "~" : "";
        string result = triOver || matOver || vramOver
            ? "<color=#FF6666>LIMIT EXCEEDED</color>"
            : "<color=#50E070>WITHIN LIMITS</color>";
        string t = triOn ? (triOver ? "<color=#FF6666>OVER</color>" : "<color=#50E070>OK</color>") + " " + approx + tris.ToString("N0") + "/" + limit.ToString("N0") : "off";
        string m = matOn ? (matOver ? "<color=#FF6666>OVER</color>" : "<color=#50E070>OK</color>") + " " + mats + "/" + verifyMaterialLimit : "off";
        string v = vramOn ? (vramOver ? "<color=#FF6666>OVER</color>" : "<color=#50E070>OK</color>") + " ~" + vram.ToString("0") + "/" + verifyVramLimitMB.ToString("0") + " MB" : "off";
        return header + result + (slotStatus[i] == 2 ? " <color=#FFC040>(approximate)</color>" : "") +
               "\n<size=70%>Triangles: " + t + "  |  Materials: " + m + "  |  VRAM estimate: " + v + "</size>\n";
    }

    /// Settled numbers for slot i that cannot belong to a real avatar.
    private bool IsEmptyReading(int i)
    {
        return slotStatus[i] != 0 && slotStatus[i] != 3 && slotTris[i] <= 0 && slotMaterials[i] <= 0;
    }

    private void HideVerifyHud()
    {
        if (verifyHudText != null && verifyHudText.gameObject.activeSelf) verifyHudText.gameObject.SetActive(false);
        if (verifyHudPanel != null && verifyHudPanel.activeSelf) verifyHudPanel.SetActive(false);
        if (verifyCardRoot != null && verifyCardRoot.activeSelf) verifyCardRoot.SetActive(false);
    }

    private bool verifyShowingBypass;

    private bool RenderVerifyBypassOrChecksOff(VRCPlayerApi local, float now)
    {
        bool bypassed = GetBypassReason() != 0;
        if (!bypassed && IsAnyCheckOn())
        {
            if (verifyShowingBypass)
            {
                verifyShowingBypass = false;
                verifyState = -1;
                verifyGenerationAt = now;
            }
            return false;
        }

        verifyOutfitPending = false;
        verifyAmberReturning = false;
        verifyLastGeneration = myGen;
        verifyGenerationAt = now;
        if (bypassed)
        {
            if (!verifyShowingBypass)
            {
                verifyShowingBypass = true;
                verifyState = 1;
                verifyStateAt = now;
                verifyOpenedAt = now - 0.50f;
                verifyShowWelcome = false;
                verifyOutfitResult = false;
                verifyBlendAt = now - 1f;
            }
            NotifyCreatorResult(1, -1);
            RenderVerifyHud(local, now, -1, false, false);
        }
        else
        {
            verifyShowingBypass = false;
            verifyState = -1;
            verifyLastAlpha = 0f;
            HideVerifyHud();
            NotifyCreatorResult(4, -1);
        }
        return true;
    }

    private void UpdateVerifyHud(VRCPlayerApi local)
    {
        float now = Time.time;
        if (RenderVerifyBypassOrChecksOff(local, now)) return;
        if (verifyHudText == null || verifyHudPanel == null) return;
        bool newGeneration = verifyLastGeneration != myGen;
        if (newGeneration)
        {
            bool continuingOutfit = verifyOutfitPending && verifyOutfitPreviousState == 1;
            bool outfitChange = verifyOutfitGeneration == myGen && (verifyState == 1 || continuingOutfit);
            verifyOutfitPending = outfitChange;
            if (outfitChange && !continuingOutfit) { verifyOutfitPreviousState = verifyState; verifyOutfitSeriesStarted = now; BeginVerifyPassReturn(); }
            else if (verifyState == 2 || verifyState == 3) BeginVerifyReturn();
            else if (verifyState == 1) BeginVerifyPassReturn();
            verifyLastGeneration = myGen;
            verifyState = -1;
            // If the HUD is still visible, head toward its open shape instead of restarting the entrance.
            verifyOpenedAt = verifyLastAlpha > 0.001f ? now - 0.50f : now;
            verifyGenerationAt = now;
        }
        int i = SlotOf(local);
        int next = 0;
        bool outfitResolution = verifyOutfitPending;
        bool outfitClosing = false;
        bool over = false;
        bool emptyReading = i >= 0 && IsEmptyReading(i);
        if (i < 0) next = now - verifyGenerationAt > unavailableAfter ? 3 : 0;
        else if (slotStatus[i] == 3) next = 3;
        else if (emptyReading)
        {
            // 0 tris / 0 materials: keep checking, then show "unable to check" -- never a false pass.
            next = now - verifyGenerationAt > unavailableAfter ? 3 : 0;
        }
        else if (i >= 0)
        {
            over = IsOver(i);
            if (slotStatus[i] != 0) next = over ? 2 : 1;
        }
        if (!verifySawLocalAvatar && now - verifyAvatarWaitStarted < 45f && next == 1) next = 0;
        if (verifyOutfitPending)
        {
            bool fresh = i >= 0 && slotAvatar[i] != null && slotAvatar[i].avGen == myGen && slotAvatar[i].avHas;
            bool settled = fresh && slotStatus[i] != 0 && !emptyReading && (verifySawLocalAvatar || now - verifyAvatarWaitStarted >= 45f);
            if (!settled && now - verifyOutfitSeriesStarted > unavailableAfter) { next = 3; settled = true; }
            // Fold the visible passed capsule away before hiding it, without
            // displaying a checking spinner for an outfit-only change. A fresh
            // over-limit reading is allowed to show the warning immediately.
            bool freshOver = fresh && over && slotStatus[i] != 3;
            outfitClosing = !freshOver && verifyState != 2 && now - verifyPassReturnAt < 0.32f;
            if (outfitClosing) { next = 0; settled = false; }
            else if (freshOver) next = 2;
            else if (!settled && verifyState == 2) next = 2;
            else if (!settled && !outfitClosing)
            {
                if (verifyHudText.gameObject.activeSelf) verifyHudText.gameObject.SetActive(false);
                if (verifyHudPanel.activeSelf) verifyHudPanel.SetActive(false);
                if (verifyCardRoot != null && verifyCardRoot.activeSelf) verifyCardRoot.SetActive(false);
                verifyLastAlpha = 0f;
                return;
            }
            if (settled)
            {
                verifyOutfitPending = false;
                if (next == 1 && verifyOutfitPreviousState == 1 && verifyState != 2)
                {
                    verifyState = 1;
                    verifyStateAt = now - verifyPassDisplaySeconds - 1f;
                }
            }
        }
        else if (now - verifyGenerationAt < 1f) next = 0;
        // Suppress a transient measuring status only after a passing result.
        // Warning and unavailable states must be able to return to checking.
        if (i >= 0 && !newGeneration && !verifyOutfitPending && next == 0 && verifyState == 1)
            next = verifyState;
        if (!newGeneration && verifyState == 3 && (next == 1 || next == 2) && verifyHudPanel.activeSelf)
        {
            BeginVerifyReturn();
            verifyAmberReturning = true;
            next = 0;
        }
        if (verifyAmberReturning)
        {
            if (newGeneration) verifyAmberReturning = false;
            else if (now - verifyReturnAt < 0.32f) next = 0;
            else verifyAmberReturning = false;
        }
        if (next != verifyState)
        {
            if ((verifyState == 2 || verifyState == 3) && next == 0 && !verifyAmberReturning) BeginVerifyReturn();
            else if (verifyState == 1 && next == 0) BeginVerifyPassReturn();
            if (verifyState >= 0 || newGeneration)
            {
                verifyBlendAlpha = verifyLastAlpha;
                verifyBlendUnfold = verifyLastUnfold;
                verifyBlendScaleY = verifyLastScaleY;
                verifyBlendPull = verifyLastPull;
                verifyBlendAt = now;
            }
            if (next == 2) { verifyRedCacheLang = -1; verifyRedLastAlpha = -1f; verifyRedLastLayoutH = -1f; verifyRedSteadyReady = false; }
            if (outfitResolution && next == 2 && verifyHudPanel.activeSelf)
                verifyOutfitRedStartScale = verifyHudPanel.transform.localScale;
            else if (next == 2) verifyOutfitRedStartScale = Vector3.zero;
            verifyState = next;
            if (next > 0) PlayVerifySound(next);
            verifyStateAt = now;
            verifyHudVisible = true;
            verifyOutfitResult = outfitResolution && next != 0;
            if (next == 1) verifyShowWelcome = !verifyWelcomeShown;
            if (verifyLastAlpha <= 0.001f) verifyOpenedAt = now;
        }
        if (verifyState >= 1) NotifyCreatorResult(verifyState, i);
        else if (verifyState == 0 && !verifyOutfitPending) NotifyCreatorResult(0, i);
        // Recheck after callbacks, which can change the effective bypass.
        if (RenderVerifyBypassOrChecksOff(local, now)) return;
        RenderVerifyHud(local, now, i, newGeneration, outfitClosing);
    }

    private void RenderVerifyHud(VRCPlayerApi local, float now, int i, bool newGeneration, bool outfitClosing)
    {
        if (verifyHudText == null || verifyHudPanel == null) return;
        float age = now - verifyStateAt;
        if (verifyState == 1 && verifyShowWelcome && age >= 1.5f) verifyWelcomeShown = true;
        float openRaw = Mathf.Clamp01((now - verifyOpenedAt) / 0.50f);
        float closeRaw = 0f;
        if (verifyState == 1) closeRaw = Mathf.Clamp01((age - verifyPassDisplaySeconds) / 0.38f);
        else if (verifyState == 3) closeRaw = Mathf.Clamp01((age - 6.0f) / 0.38f);

        bool closing = closeRaw > 0f;
        bool show = (!closing && (now - verifyOpenedAt < 0.6f || openRaw > 0.001f)) || (closing && closeRaw < 0.999f);
        if (!showBuiltInHud) show = false;   // same state machine and events; only the built-in visuals are skipped
        if (!show)
        {
            HideVerifyHud();
            verifyWidth = 0.43f;
            verifyLastAlpha = 0f;
            verifyLastUnfold = 0f;
            verifyLastScaleY = 0.55f;
            verifyLastPull = -0.06f;
            return;
        }
        if (!verifyHudPanel.activeSelf) verifyHudPanel.SetActive(true);
        if (verifyPanelMaterial == null) verifyPanelMaterial = verifyHudPanel.GetComponent<Renderer>().material;

        float alpha, unfold, scaleY, yPull, xNudge, breathe, transition, glint, textAlpha, txtOpen, txtClose;
        bool useChecking;
        bool steadyRed = verifyState == 2 && verifyRedSteadyReady && !newGeneration && i >= 0 && age > 0.70f
            && now - verifyBlendAt > 0.35f && now - verifyOpenedAt > 0.50f
            && hudLang == verifyRedCacheLang && EffTriLimit() == verifyRedCacheLimit
            && EffMatLimit() == verifyRedCacheMatLimit && EffVramLimit() == verifyRedCacheVramLimit
            && CheckedTris(i) == verifyRedCacheTris
            && slotMaterials[i] == verifyRedCacheMats && SlotVramMB(i) == verifyRedCacheVram;
        if (steadyRed)
        {
            alpha = unfold = scaleY = transition = textAlpha = txtOpen = txtClose = 1f;
            yPull = xNudge = glint = 0f;
            breathe = 0.5f + 0.5f * Mathf.Sin((age - 0.52f) * 3.0f);
            useChecking = false;
            verifyLastAlpha = verifyLastUnfold = verifyLastScaleY = 1f;
            verifyLastPull = 0f;
        }
        else
        {
        // Neon 4 signature motion: depth pull from bottom + fade + gentle spring unfold

        if (closing)
        {
            float cEase = closeRaw * closeRaw * closeRaw;
            yPull = -0.06f * cEase;
            alpha = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((closeRaw - 0.30f) / 0.70f));
            unfold = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((closeRaw - 0.15f) / 0.75f));
            scaleY = Mathf.Lerp(1f, 0.55f, cEase);
        }
        else
        {
            float inv = 1f - openRaw;
            float oEase = 1f - inv * inv * inv;
            yPull = -0.06f * (1f - oEase);
            alpha = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(openRaw / 0.45f));
            float ut = Mathf.Clamp01((openRaw - 0.15f) / 0.85f) - 1f;
            float back = 1f + ut * ut * (1.85f * ut + 0.85f);
            unfold = Mathf.Clamp01(back);
            scaleY = Mathf.Lerp(0.55f, 1f, oEase);
        }

        // Blend from the last rendered shape rather than jumping back to a tiny droplet.
        float blend = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((now - verifyBlendAt) / 0.35f));
        alpha = Mathf.Lerp(verifyBlendAlpha, alpha, blend);
        if (outfitClosing)
            alpha *= 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((now - verifyPassReturnAt) / 0.32f));
        unfold = Mathf.Lerp(verifyBlendUnfold, unfold, blend);
        scaleY = Mathf.Lerp(verifyBlendScaleY, scaleY, blend);
        yPull = Mathf.Lerp(verifyBlendPull, yPull, blend);
        verifyLastAlpha = alpha;
        verifyLastUnfold = unfold;
        verifyLastScaleY = scaleY;
        verifyLastPull = yPull;

        // A short, damped warning shake right as the limit card finishes unfolding.
        xNudge = 0f;
        breathe = 0f;
        if (verifyState == 2)
        {
            if (age >= 0.24f && age < 0.56f)
            {
                float shake = (age - 0.24f) / 0.32f;
                xNudge = 0.009f * Mathf.Sin(shake * 12.56637f) * (1f - shake);
            }
            if (age > 0.52f)
            {
                breathe = 0.5f + 0.5f * Mathf.Sin((age - 0.52f) * 3.0f);
            }
        }

        transition = verifyShowingBypass ? 1f : verifyState == 0 ? 0f : Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(age / 0.50f));
        float glintDuration = verifyState == 1 ? 0.75f : 0.60f;
        glint = verifyState == 0 ? 0f : Mathf.Clamp01((age - 0.03f) / glintDuration);
        if (age > glintDuration + 0.06f) glint = 0f;

        // Sequential text reveal & swap (zero overlap)
        txtOpen = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((openRaw - 0.65f) / 0.35f));
        txtClose = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(closeRaw / 0.28f));
        float swapAlpha = 1f;
        useChecking = verifyState == 0;
        if (verifyState != 0 && !verifyOutfitResult && !verifyShowingBypass)
        {
            if (age < 0.13f)
            {
                useChecking = true;
                swapAlpha = 1f - Mathf.SmoothStep(0f, 1f, age / 0.13f);
            }
            else if (age < 0.17f)
            {
                useChecking = false;
                swapAlpha = 0f;
            }
            else
            {
                useChecking = false;
                swapAlpha = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((age - 0.17f) / 0.18f));
            }
        }
        textAlpha = txtOpen * txtClose * alpha * swapAlpha;

        }

        // Compute head-follow frame (unchanged continuity & jump damping)
        VRCPlayerApi.TrackingData head = local.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
        Vector3 playerPosition = local.GetPosition();
        // Height can jump before OnAvatarChanged fires. Catch abrupt vertical jumps even
        // before the new scan, then damp smaller consecutive shifts during avatar loading.
        if (now - verifyPreviousHeadTime < 0.2f)
        {
            Vector3 jump = verifyPreviousHeadPosition - head.position;
            Vector3 playerJump = verifyPreviousPlayerPosition - playerPosition;
            if (jump.magnitude >= 1.5f || playerJump.magnitude >= 1.5f)
            {
                verifyHeadCorrection = Vector3.zero; // teleport: follow immediately
                verifyHeightHoldUntil = -100f;
            }
            else
            {
                float relativeJumpY = jump.y - playerJump.y;
                if (Mathf.Abs(relativeJumpY) > 0.03f) verifyHeightHoldUntil = now + 0.35f;
                if (now - verifyGenerationAt < 1.5f || now < verifyHeightHoldUntil)
                    verifyHeadCorrection += new Vector3(0f, relativeJumpY, 0f);
            }
        }
        verifyPreviousHeadPosition = head.position;
        verifyPreviousPlayerPosition = playerPosition;
        verifyPreviousHeadTime = now;
        Vector3 fwd = head.rotation * Vector3.forward;
        Vector3 up = head.rotation * Vector3.up;
        Vector3 right = head.rotation * Vector3.right;
        Quaternion rotation = Quaternion.LookRotation(fwd, up);
        // Anchor every HUD renderer to the same corrected head frame.
        VRCShader.SetGlobalMatrix(verifyAnchorMatrixId, Matrix4x4.TRS(head.position + verifyHeadCorrection, rotation, Vector3.one).inverse);
        Vector3 position = head.position + verifyHeadCorrection + fwd * Mathf.Max(0.7f, verifyHudDistance) + up * (verifyHudVerticalOffset + yPull) + right * xNudge;

        bool returningToCheck = verifyState == 0 && now - verifyReturnAt < 0.32f && verifyCardRoot != null;
        bool useLimitCard = verifyState == 2 && verifyCardRoot != null && i >= 0;
        bool useUnableCard = verifyState == 3 && verifyCardRoot != null;
        if (returningToCheck)
        {
            verifyRedSteadyReady = false; verifyRedLastAlpha = -1f;
            float t = Mathf.Clamp01((now - verifyReturnAt) / 0.32f);
            float ease = Mathf.SmoothStep(0f, 1f, t);
            float capsuleH = Mathf.Max(0.02f, 0.168f * scaleY);
            float capsuleW = capsuleH;
            float panelW = Mathf.Lerp(verifyReturnPanelScale.x, capsuleW, ease);
            float panelH = Mathf.Lerp(verifyReturnPanelScale.y, capsuleH, ease);
            Vector3 cardPos = position + up * ((panelH - capsuleH) * 0.5f);
            verifyHudPanel.transform.localScale = new Vector3(panelW, panelH, 1f);
            verifyHudPanel.transform.SetPositionAndRotation(cardPos, rotation);
            verifyCardRoot.transform.SetPositionAndRotation(cardPos, rotation);
            verifyCardRoot.transform.localScale = new Vector3(verifyReturnCardScale.x * panelW / Mathf.Max(0.01f, verifyReturnPanelScale.x), verifyReturnCardScale.y * panelH / Mathf.Max(0.01f, verifyReturnPanelScale.y), 1f);
            float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.4f));
            verifyPanelMaterial.SetFloat("_CardMode", verifyReturnCardMode);
            verifyPanelMaterial.SetFloat("_CardAspect", panelW / Mathf.Max(0.01f, panelH));
            verifyPanelMaterial.SetFloat("_CardContentAlpha", verifyReturnContentAlpha * fade);
            verifyPanelMaterial.SetFloat("_Transition", 1f - ease);
            verifyPanelMaterial.SetFloat("_Progress", alpha);
            SetVerifyCardTextAlpha(verifyReturnTextAlpha * fade);
            if (verifyCardRoot.activeSelf != (fade > 0.005f)) verifyCardRoot.SetActive(fade > 0.005f);
            if (!verifyHudText.gameObject.activeSelf) verifyHudText.gameObject.SetActive(true);
            verifyHudText.text = "";
            float checkingAlpha = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.65f) / 0.35f));
            verifyHudText.color = new Color(1f, 1f, 1f, checkingAlpha * alpha);
            verifyHudText.gameObject.transform.SetPositionAndRotation(position + right * 0.06f - fwd * 0.01f, rotation);
        }
        else if (useLimitCard)
        {
            // Fade out the Checking text quickly before the capsule lifts far upward.
            bool showFadeOutChecking = age < 0.07f;
            if (verifyHudText.gameObject.activeSelf != showFadeOutChecking) verifyHudText.gameObject.SetActive(showFadeOutChecking);
            if (showFadeOutChecking)
            {
                float chkFade = 1f - Mathf.SmoothStep(0f, 1f, age / 0.07f);
                verifyHudText.text = "";
                verifyHudText.color = new Color(1f, 1f, 1f, txtOpen * txtClose * alpha * chkFade);
                verifyHudText.gameObject.transform.SetPositionAndRotation(position + right * 0.06f - fwd * 0.01f, rotation);
            }

            float contentAlpha = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((age - 0.15f) / 0.14f));
            bool showCardText = contentAlpha > 0.005f;
            if (verifyCardRoot.activeSelf != showCardText) verifyCardRoot.SetActive(showCardText);

            verifyUnableCacheLang = -1; // the red card overwrites the shared card texts
            float cardTextAlpha = txtOpen * txtClose * alpha * contentAlpha;
            RenderVerifyLimitCard(i, age, alpha, unfold, scaleY, contentAlpha, cardTextAlpha, transition, glint, breathe, position, up, right, rotation);
        }
        else if (useUnableCard)
        {
            verifyRedSteadyReady = false; verifyRedCacheLang = -1; verifyRedLastAlpha = -1f;
            bool showFadeOutChecking = age < 0.07f;
            if (verifyHudText.gameObject.activeSelf != showFadeOutChecking) verifyHudText.gameObject.SetActive(showFadeOutChecking);
            if (showFadeOutChecking)
            {
                float chkFade = 1f - Mathf.SmoothStep(0f, 1f, age / 0.07f);
                verifyHudText.text = "";
                verifyHudText.color = new Color(1f, 1f, 1f, txtOpen * txtClose * alpha * chkFade);
                verifyHudText.gameObject.transform.SetPositionAndRotation(position + right * 0.06f - fwd * 0.01f, rotation);
            }

            float contentAlpha = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((age - 0.15f) / 0.14f));
            bool showCardText = contentAlpha > 0.005f;
            if (verifyCardRoot.activeSelf != showCardText) verifyCardRoot.SetActive(showCardText);

            float cardTextAlpha = txtOpen * txtClose * alpha * contentAlpha;
            RenderVerifyUnableCard(age, alpha, scaleY, contentAlpha, cardTextAlpha, glint, position, up, rotation);
        }
        else
        {
            if (!verifyHudText.gameObject.activeSelf) verifyHudText.gameObject.SetActive(true);
            if (verifyCardRoot != null && verifyCardRoot.activeSelf) verifyCardRoot.SetActive(false);

            // Approximate glyph advances for the active text so the capsule fits tightly without extra empty space or clipping.
            string heading = verifyState == 1 ? (verifyShowingBypass ? (hudLang == LangTh ? "ผ่าน" : "Passed") : T(T_Verified)) : verifyState == 2 ? T(T_LimitExceeded) : T(T_UnableShort);
            string welcomeName = GetSafeWelcomeName(local.displayName);
            string detailsPlain = verifyState == 1 ? (hudLang == LangHe ? welcomeName + " " + T(T_Welcome) : T(T_Welcome) + welcomeName) : verifyState == 2 ? T(T_ExceedsShort) : T(T_TryAgain);
            bool compactVerified = verifyState == 1 && !verifyShowWelcome;
            float headW = EstimateCapsuleTextWidth(heading, compactVerified ? 1.20f : 1.0f);
            float detailW = compactVerified ? 0f : EstimateCapsuleTextWidth(detailsPlain, 0.80f);
            // Leave room for mixed-script and wide-name estimation error.
            if (verifyState == 1 && verifyShowWelcome) detailW += 0.05f;
            float widthTarget = Mathf.Clamp(0.185f + Mathf.Max(headW, detailW), 0.34f, 0.92f);
            // Snap upward immediately so the capsule never lags behind text; widthBlend handles the smooth circle -> capsule unfold.
            if (verifyState != 0)
                verifyWidth = widthTarget > verifyWidth ? widthTarget : Mathf.Lerp(verifyWidth, widthTarget, Mathf.Clamp01(Time.deltaTime * 10f));
            float passReturnAge = now - verifyPassReturnAt;
            bool returningFromPass = verifyState == 0 && passReturnAge < 0.32f;
            float passReturnT = Mathf.Clamp01(passReturnAge / 0.32f);
            float passReturnEase = Mathf.SmoothStep(0f, 1f, passReturnT);
            float widthBlend = verifyShowingBypass ? 1f : verifyState == 0 ? (returningFromPass ? 1f - passReturnEase : 0f) : Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(age / 0.32f));
            float panelHeight = Mathf.Max(0.02f, Mathf.Lerp(0.168f, 0.14f, widthBlend) * scaleY);
            float panelWidth = Mathf.Lerp(panelHeight, Mathf.Max(panelHeight, Mathf.Lerp(panelHeight, verifyWidth, unfold)), widthBlend);

            verifyHudPanel.transform.localScale = new Vector3(panelWidth, panelHeight, 1f);
            verifyPanelMaterial.SetFloat("_CardMode", 0f);
            verifyPanelMaterial.SetFloat("_Width", panelWidth / panelHeight);
            verifyPanelMaterial.SetFloat("_State", returningFromPass ? 1f : verifyState);
            verifyPanelMaterial.SetFloat("_Transition", returningFromPass ? verifyPassReturnTransition * (1f - passReturnEase) : transition);
            verifyPanelMaterial.SetFloat("_Progress", alpha);
            verifyPanelMaterial.SetFloat("_Glint", glint);
            verifyPanelMaterial.SetFloat("_Breathe", breathe);

            string details = verifyState == 1 ? (hudLang == LangHe ? "<noparse>" + welcomeName + "</noparse> " + T(T_Welcome) : T(T_Welcome) + "<noparse>" + welcomeName + "</noparse>") : verifyState == 2 ? T(T_ExceedsShort) : T(T_TryAgain);
            string hudRaw = useChecking ? "" : (compactVerified ? "<size=120%>" + heading + "</size>" : "<line-height=115%>" + heading + "\n<size=80%><color=#F0F4F8>" + details + "</color></size></line-height>");
            // Adjust Thai marks (names can be Thai in any language) only when the text changes.
            if (hudRaw != verifyHudRawCache) { verifyHudRawCache = hudRaw; verifyHudAdjCache = AdjustThaiString(hudRaw); }
            if (verifyHudText.text != verifyHudAdjCache) verifyHudText.text = verifyHudAdjCache;
            verifyHudText.color = new Color(1f, 1f, 1f, textAlpha);
            if (returningFromPass)
            {
                if (passReturnT < 0.5f)
                {
                    verifyHudText.text = verifyPassReturnText;
                    verifyHudText.color = new Color(1f, 1f, 1f, verifyPassReturnTextAlpha * (1f - Mathf.SmoothStep(0f, 1f, passReturnT * 2f)));
                }
                else
                {
                    verifyHudText.color = new Color(1f, 1f, 1f, textAlpha * Mathf.SmoothStep(0f, 1f, (passReturnT - 0.5f) * 2f));
                }
            }

            // Center the entire capsule horizontally while keeping MidlineLeft text (rect width 0.34, pivot 0.5) right after the left icon cap.
            float capsuleHalfW = panelWidth * 0.5f;
            float iconCapW = panelHeight * 0.90f;
            verifyHudText.gameObject.transform.SetPositionAndRotation(position + right * (-capsuleHalfW + iconCapW + 0.17f) - fwd * 0.01f, rotation);
            verifyHudPanel.transform.SetPositionAndRotation(position, rotation);
        }

        // Thai tone marks are adjusted where each text is set (capsule above, cards in their render
        // functions), so no per-frame character scan runs here.

        // Decay after the full correction has been applied for this frame.
        if (now >= verifyHeightHoldUntil)
            verifyHeadCorrection *= Mathf.Exp(-Mathf.Max(0f, Time.deltaTime) * 6f);
    }

    public void ToggleVerifySound() { verifySoundEnabled = !verifySoundEnabled; }

    private void PlayVerifySound(int state)
    {
        if (!verifySoundEnabled || verifySoundSource == null) return;
        if (state == verifySoundLastState && Time.time - verifySoundLastAt < verifySoundRepeatSeconds) return;
        AudioClip clip = state == 1 ? verifyPassSound : state == 2 ? verifyLimitSound : verifyUnavailableSound;
        if (clip == null) return;
        verifySoundSource.PlayOneShot(clip, Mathf.Clamp01(verifySoundVolume));
        verifySoundLastState = state;
        verifySoundLastAt = Time.time;
    }

    // Only raise a tone mark following a Thai upper vowel. Preserve TMP tags and
    // temporarily leave noparse for names so the adjustment cannot interpret a name as markup.
    private void AdjustThaiMarks(TextMeshPro target)
    {
        if (target == null || !target.gameObject.activeSelf) return;
        string input = target.text;
        string adjusted = AdjustThaiString(input);
        if (adjusted != input) target.text = adjusted;
    }

    // Card texts: called once after they are (re)set, Thai only.
    private void AdjustCardThaiMarks()
    {
        AdjustThaiMarks(verifyCardHeaderText);
        AdjustThaiMarks(verifyCardOverBadgeText);
        AdjustThaiMarks(verifyCardTryBadgeText);
        AdjustThaiMarks(verifyCardTryBodyText);
        AdjustThaiMarks(verifyCardOptBadgeText);
        AdjustThaiMarks(verifyCardOptBodyText);
        if (verifyCardRowLeft != null) for (int n = 0; n < verifyCardRowLeft.Length; n++) AdjustThaiMarks(verifyCardRowLeft[n]);
        if (verifyCardRowRight != null) for (int n = 0; n < verifyCardRowRight.Length; n++) AdjustThaiMarks(verifyCardRowRight[n]);
    }

    private string AdjustThaiString(string input)
    {
        if (string.IsNullOrEmpty(input) || input.IndexOf("<voffset=") >= 0) return input;
        bool need = false;
        for (int i = 1; i < input.Length; i++)
            if (IsThaiUpperVowel(input[i - 1]) && input[i] >= '\u0E48' && input[i] <= '\u0E4C') { need = true; break; }
        if (!need) return input;
        string result = "";
        bool noParse = false;
        for (int i = 0; i < input.Length; i++)
        {
            if (input[i] == '<')
            {
                int end = input.IndexOf('>', i);
                if (end >= 0)
                {
                    string tag = input.Substring(i, end - i + 1);
                    if (tag == "<noparse>") noParse = true;
                    else if (tag == "</noparse>") noParse = false;
                    result += tag; i = end; continue;
                }
            }
            char c = input[i];
            if (i > 0 && IsThaiUpperVowel(input[i - 1]) && c >= '\u0E48' && c <= '\u0E4C')
            {
                if (noParse) result += "</noparse>";
                result += "<voffset=0.2em>" + c + "</voffset>";
                if (noParse) result += "<noparse>";
            }
            else result += c;
        }
        return result;
    }

    private bool IsThaiUpperVowel(char c)
    {
        return c == '\u0E31' || (c >= '\u0E34' && c <= '\u0E37' );
    }

    private void BeginVerifyPassReturn()
    {
        if (verifyHudPanel == null || !verifyHudPanel.activeSelf || verifyHudText == null) return;
        verifyPassReturnAt = Time.time;
        verifyPassReturnText = verifyHudText.text;
        verifyPassReturnTextAlpha = verifyHudText.color.a;
        verifyPassReturnTransition = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((Time.time - verifyStateAt) / 0.50f));
    }

    private void BeginVerifyReturn()
    {
        if (verifyCardRoot == null || verifyHudPanel == null || !verifyHudPanel.activeSelf) return;
        verifyReturnAt = Time.time;
        verifyReturnPanelScale = verifyHudPanel.transform.localScale;
        verifyReturnCardScale = verifyCardRoot.transform.localScale;
        verifyReturnCardMode = verifyState == 3 ? 2f : 1f;
        verifyReturnContentAlpha = verifyPanelMaterial != null ? verifyPanelMaterial.GetFloat("_CardContentAlpha") : 0f;
        verifyReturnTextAlpha = verifyCardHeaderText != null ? verifyCardHeaderText.color.a : 0f;
    }

    private void SetVerifyCardTextAlpha(float alpha)
    {
        SetVerifyTextAlpha(verifyCardHeaderText, alpha);
        SetVerifyTextAlpha(verifyCardOverBadgeText, alpha);
        SetVerifyTextAlpha(verifyCardTryBadgeText, alpha);
        SetVerifyTextAlpha(verifyCardTryBodyText, alpha);
        SetVerifyTextAlpha(verifyCardOptBadgeText, alpha);
        SetVerifyTextAlpha(verifyCardOptBodyText, alpha);
        if (verifyCardRowLeft != null) for (int n = 0; n < verifyCardRowLeft.Length; n++) SetVerifyTextAlpha(verifyCardRowLeft[n], alpha);
        if (verifyCardRowRight != null) for (int n = 0; n < verifyCardRowRight.Length; n++) SetVerifyTextAlpha(verifyCardRowRight[n], alpha);
    }

    private void SetVerifyTextAlpha(TextMeshPro text, float alpha)
    {
        if (text == null) return;
        Color c = text.color;
        c.a = alpha;
        text.color = c;
    }

    private void RenderVerifyLimitCard(int i, float age, float alpha, float unfold, float scaleY, float contentAlpha, float textAlpha, float transition, float glint, float breathe, Vector3 basePos, Vector3 up, Vector3 right, Quaternion rotation)
    {
        int tris = CheckedTris(i);
        int mats = slotMaterials[i];
        // Estimated visible avatar VRAM (texture estimate + mesh estimate; not direct GPU VRAM).
        float vram = SlotVramMB(i);

        bool triEnabled = IsTriangleCheckOn();
        bool matEnabled = IsMaterialCheckOn();
        bool vramEnabled = IsVramCheckOn();

        bool triOver = triEnabled && tris > limit;
        bool matOver = matEnabled && mats > verifyMaterialLimit;
        bool vramOver = vramEnabled && vram > verifyVramLimitMB;

        // Order active metrics: OVER rows first, then OK rows (disabled limits are omitted).
        int[] rowIds = verifyRedRowIds;
        bool[] rowIsOver = verifyRedRowIsOver;
        float[] rowRatios = verifyRedRowRatios;
        int overCount = 0;
        int totalActive = 0;

        if (triOver)  { rowIds[totalActive] = 0; rowIsOver[totalActive] = true; rowRatios[totalActive] = (float)tris / limit; totalActive++; overCount++; }
        if (matOver)  { rowIds[totalActive] = 1; rowIsOver[totalActive] = true; rowRatios[totalActive] = (float)mats / verifyMaterialLimit; totalActive++; overCount++; }
        if (vramOver) { rowIds[totalActive] = 2; rowIsOver[totalActive] = true; rowRatios[totalActive] = vram / verifyVramLimitMB; totalActive++; overCount++; }

        if (triEnabled && !triOver)   { rowIds[totalActive] = 0; rowIsOver[totalActive] = false; rowRatios[totalActive] = (float)tris / limit; totalActive++; }
        if (matEnabled && !matOver)   { rowIds[totalActive] = 1; rowIsOver[totalActive] = false; rowRatios[totalActive] = (float)mats / verifyMaterialLimit; totalActive++; }
        if (vramEnabled && !vramOver) { rowIds[totalActive] = 2; rowIsOver[totalActive] = false; rowRatios[totalActive] = vram / verifyVramLimitMB; totalActive++; }

        for (int unused = totalActive; unused < 3; unused++) rowRatios[unused] = 0f;
        int okCount = totalActive - overCount;
        if (overCount < 1) overCount = 1; // safety guard

        // Exact Neon v11 design-unit height (width = 700 units, 108-unit guidance box matching metric row font size)
        float overGrpH = 12f + overCount * 72f;
        float okGrpH = okCount > 0 ? (12f + okCount * 62f) : 0f;
        float okGap = okCount > 0 ? 12f : 0f;
        float cardH = 34f + 88f + overGrpH + okGap + okGrpH + 14f + 108f + 20f;

        // Smooth upward morph from the Checking capsule into the Neon v11 card.
        float expandT = Mathf.Clamp01(age / 0.24f);
        float invE = 1f - expandT;
        float expandEase = 1f - invE * invE * invE;

        float capsuleH = Mathf.Max(0.02f, 0.168f * scaleY);
        float capsuleW = capsuleH;
        float cardWidth = 0.66f;
        float cardWorldH = cardWidth * (cardH / 700f);

        float targetCardH = Mathf.Max(0.02f, cardWorldH * scaleY);
        float startW = verifyOutfitResult && verifyOutfitRedStartScale.x > 0.01f ? verifyOutfitRedStartScale.x : capsuleW;
        float startH = verifyOutfitResult && verifyOutfitRedStartScale.y > 0.01f ? verifyOutfitRedStartScale.y : capsuleH;
        float panelW = Mathf.Lerp(startW, cardWidth, expandEase);
        float panelH = Mathf.Lerp(startH, targetCardH, expandEase);
        // Keep bottom edge pinned to the capsule's bottom baseline (expands upward).
        Vector3 cardPos = basePos + up * ((panelH - capsuleH) * 0.5f);

        // Smooth progress bar sweep from 0 -> actual ratio as card content appears.
        float barT = Mathf.Clamp01((age - 0.18f) / 0.36f);
        float invB = 1f - barT;
        float barFill = 1f - invB * invB * invB;

        verifyHudPanel.transform.localScale = new Vector3(panelW, panelH, 1f);
        verifyHudPanel.transform.SetPositionAndRotation(cardPos, rotation);
        verifyCardRoot.transform.SetPositionAndRotation(cardPos, rotation);
        // Track exact current quad scale during the final stretch of expansion so header text never touches the top border.
        verifyCardRoot.transform.localScale = new Vector3(panelW / cardWidth, panelH / targetCardH, 1f);

        bool textDirty = hudLang != verifyRedCacheLang || tris != verifyRedCacheTris || mats != verifyRedCacheMats || vram != verifyRedCacheVram || EffTriLimit() != verifyRedCacheLimit || EffMatLimit() != verifyRedCacheMatLimit || EffVramLimit() != verifyRedCacheVramLimit;
        // Keep the head-following transforms above current even when card contents are unchanged.
        if (verifyRedSteadyReady && !textDirty && age > 0.6f && cardH == verifySteadyH && panelW == verifySteadyW && panelH == verifySteadyExpand && contentAlpha == verifySteadyContent && barFill == verifySteadyFill && glint == verifySteadyGlint && alpha == verifySteadyProgress && textAlpha == verifySteadyTextAlpha)
        {
            verifyPanelMaterial.SetFloat(idBreathe, breathe);
            return;
        }
        verifyRedSteadyReady = contentAlpha > 0.005f;
        verifySteadyH = cardH; verifySteadyW = panelW; verifySteadyExpand = panelH; verifySteadyContent = contentAlpha; verifySteadyFill = barFill; verifySteadyGlint = glint; verifySteadyProgress = alpha; verifySteadyTextAlpha = textAlpha;
        string overBadgePlain = "", tryBadgePlain = "", optBadgePlain = "";
        if (textDirty)
        {
            overBadgePlain = FormatOverBadge(overCount);
            tryBadgePlain = T(T_TryNow);
            optBadgePlain = T(T_OptimizeLater);
            verifyCachedOverPill = Mathf.Clamp(EstimateCardDesignWidth(overBadgePlain, 0.165f) * 1.12f + 42f, 78f, 215f);
            verifyCachedTryPill = Mathf.Clamp(EstimateCardDesignWidth(tryBadgePlain, 0.16f) * 1.12f + 38f, 70f, 245f);
            verifyCachedOptPill = Mathf.Clamp(EstimateCardDesignWidth(optBadgePlain, 0.16f) * 1.12f + 38f, 80f, 260f);
        }
        float overPillW = verifyCachedOverPill, tryPillW = verifyCachedTryPill, optPillW = verifyCachedOptPill;

        verifyPanelMaterial.SetFloat(idCardMode, 1f);
        verifyPanelMaterial.SetFloat(idCardH, cardH);
        verifyPanelMaterial.SetFloat(idCardAspect, panelW / Mathf.Max(0.01f, panelH));
        verifyPanelMaterial.SetVector(idPillWidths, new Vector4(overPillW, tryPillW, optPillW, 74f));
        verifyPanelMaterial.SetFloat(idOverCount, overCount);
        verifyPanelMaterial.SetFloat(idOkCount, okCount);
        verifyPanelMaterial.SetVector(idRowRatios, new Vector4(rowRatios[0], rowRatios[1], rowRatios[2], 0f));
        verifyPanelMaterial.SetFloat(idCardContentAlpha, contentAlpha);
        verifyPanelMaterial.SetFloat(idBarFill, barFill);
        verifyPanelMaterial.SetFloat(idState, verifyState);
        verifyPanelMaterial.SetFloat(idTransition, expandEase);
        verifyPanelMaterial.SetFloat(idProgress, alpha);
        verifyPanelMaterial.SetFloat(idGlint, glint);
        verifyPanelMaterial.SetFloat(idBreathe, breathe);

        if (contentAlpha <= 0.005f) return;

        if (textDirty)
        {
            verifyRedCacheLang = hudLang; verifyRedCacheTris = tris; verifyRedCacheMats = mats; verifyRedCacheVram = vram;
            verifyRedCacheLimit = EffTriLimit(); verifyRedCacheMatLimit = EffMatLimit(); verifyRedCacheVramLimit = EffVramLimit();
        }
        bool updateAlpha = textDirty || Mathf.Abs(textAlpha - verifyRedLastAlpha) > 0.0001f;
        bool updateLayout = textDirty || Mathf.Abs(cardH - verifyRedLastLayoutH) > 0.0001f;
        verifyRedLastAlpha = textAlpha; verifyRedLastLayoutH = cardH;
        // Header text & right pill (natural wording, centered beside the X circle)
        if (verifyCardHeaderText != null)
        {
            if (!verifyCardHeaderText.gameObject.activeSelf) verifyCardHeaderText.gameObject.SetActive(true);
            if (textDirty) verifyCardHeaderText.text = "<line-height=90%><b>" + T(T_LimitExceeded) + "</b>\n<size=64%><color=#BCC2CE>" + T(T_ExceedsWorld) + "</color></size></line-height>";
            if (updateAlpha) verifyCardHeaderText.color = new Color(1f, 1f, 1f, textAlpha);
            if (updateLayout) PlaceCardTmp(verifyCardHeaderText, 82f, 46f, cardWidth, cardWorldH, cardH);
        }
        if (verifyCardOverBadgeText != null)
        {
            if (!verifyCardOverBadgeText.gameObject.activeSelf) verifyCardOverBadgeText.gameObject.SetActive(true);
            if (textDirty) verifyCardOverBadgeText.text = "<b>" + overBadgePlain + "</b>";
            if (updateAlpha) verifyCardOverBadgeText.color = new Color(1f, 0.541f, 0.569f, textAlpha);
            if (updateLayout) PlaceCardTmp(verifyCardOverBadgeText, 676f - overPillW * 0.5f, 45f, cardWidth, cardWorldH, cardH);
        }

        // Metric rows (0..2)
        float grpY0 = 102f;
        float okY0 = grpY0 + overGrpH + 12f;
        for (int s = 0; s < 3; s++)
        {
            TextMeshPro leftTmp = verifyCardRowLeft != null && s < verifyCardRowLeft.Length ? verifyCardRowLeft[s] : null;
            TextMeshPro rightTmp = verifyCardRowRight != null && s < verifyCardRowRight.Length ? verifyCardRowRight[s] : null;
            bool activeSlot = s < totalActive;
            if (leftTmp != null && leftTmp.gameObject.activeSelf != activeSlot) leftTmp.gameObject.SetActive(activeSlot);
            if (rightTmp != null && rightTmp.gameObject.activeSelf != activeSlot) rightTmp.gameObject.SetActive(activeSlot);
            if (!activeSlot) continue;

            int metricId = rowIds[s];
            bool isOver = rowIsOver[s];
            float rowY = isOver ? (grpY0 + 6f + s * 72f + 22f) : (okY0 + 6f + (s - overCount) * 62f + 19f);

            if (textDirty)
            {
            string mName = metricId == 0 ? T(T_Triangles) : (metricId == 1 ? T(T_Materials) : T(T_Vram));
            string valStr;
            string deltaStr = "";
            if (metricId == 0)
            {
                valStr = FormatCardK(tris) + " / " + FormatCardK(limit);
                if (isOver) deltaStr = "+" + FormatCardK(tris - limit);
            }
            else if (metricId == 1)
            {
                valStr = mats + " / " + verifyMaterialLimit;
                if (isOver) deltaStr = "+" + (mats - verifyMaterialLimit);
            }
            else
            {
                int vNow = Mathf.RoundToInt(vram);
                int vLim = Mathf.RoundToInt(verifyVramLimitMB);
                valStr = vNow + " / " + vLim + " MB";
                if (isOver) deltaStr = "+" + Mathf.Max(1, vNow - vLim) + " MB";
            }

            if (leftTmp != null)
            {
                leftTmp.text = isOver
                    ? "<b>" + mName + "</b>  <size=76%><color=#FF8A91><b>" + T(T_Over) + "</b></color></size>"
                    : "<color=#BCC2CE>" + mName + "</color>";
            }
            if (rightTmp != null)
            {
                rightTmp.text = isOver
                    ? "<b>" + valStr + "</b>  <size=92%><color=#FF8A91><b>" + deltaStr + "</b></color></size>"
                    : "<color=#BCC2CE>" + valStr + "</color>";
            }
            }
            if (leftTmp != null) { if (updateAlpha) leftTmp.color = new Color(1f, 1f, 1f, textAlpha); if (updateLayout) PlaceCardTmp(leftTmp, 40f, rowY, cardWidth, cardWorldH, cardH); }
            if (rightTmp != null) { if (updateAlpha) rightTmp.color = new Color(1f, 1f, 1f, textAlpha); if (updateLayout) PlaceCardTmp(rightTmp, 652f, rowY, cardWidth, cardWorldH, cardH); }
        }

        // Combined Guidance Box (2-row TRY NOW + OPTIMIZE LATER with dynamic pill widths & overflow protection)
        float gY0 = (okCount > 0 ? (okY0 + okGrpH) : (grpY0 + overGrpH)) + 14f;
        float tryBodyX = 38f + tryPillW + 14f;
        float optBodyX = 38f + optPillW + 14f;
        if (verifyCardTryBadgeText != null)
        {
            if (!verifyCardTryBadgeText.gameObject.activeSelf) verifyCardTryBadgeText.gameObject.SetActive(true);
            if (textDirty) verifyCardTryBadgeText.text = "<b>" + tryBadgePlain + "</b>";
            if (updateAlpha) verifyCardTryBadgeText.color = new Color(0.588f, 0.816f, 1f, textAlpha);
            if (updateLayout) PlaceCardTmp(verifyCardTryBadgeText, 38f + tryPillW * 0.5f, gY0 + 27f, cardWidth, cardWorldH, cardH);
        }
        if (verifyCardTryBodyText != null)
        {
            if (!verifyCardTryBodyText.gameObject.activeSelf) verifyCardTryBodyText.gameObject.SetActive(true);
            // Do not promise toggles reduce VRAM; when only VRAM is over, advise switching avatar directly.
            if (textDirty) { string tryBodyPlain = (vramOver && !triOver && !matOver) ? T(T_SwitchLighter) : T(T_HideOrSwitch);
            verifyCardTryBodyText.text = "<b>" + FitCardText(tryBodyPlain, 650f - tryBodyX, 0.215f, true) + "</b>"; }
            if (updateAlpha) verifyCardTryBodyText.color = new Color(0.933f, 0.949f, 0.973f, textAlpha);
            if (updateLayout) PlaceCardTmp(verifyCardTryBodyText, tryBodyX, gY0 + 27f, cardWidth, cardWorldH, cardH);
        }
        if (verifyCardTrySubText != null && verifyCardTrySubText.gameObject.activeSelf)
        {
            verifyCardTrySubText.gameObject.SetActive(false);
        }
        if (verifyCardOptBadgeText != null)
        {
            if (!verifyCardOptBadgeText.gameObject.activeSelf) verifyCardOptBadgeText.gameObject.SetActive(true);
            if (textDirty) verifyCardOptBadgeText.text = "<b>" + optBadgePlain + "</b>";
            if (updateAlpha) verifyCardOptBadgeText.color = new Color(0.949f, 0.769f, 0.486f, textAlpha);
            if (updateLayout) PlaceCardTmp(verifyCardOptBadgeText, 38f + optPillW * 0.5f, gY0 + 81f, cardWidth, cardWorldH, cardH);
        }
        if (verifyCardOptBodyText != null)
        {
            if (!verifyCardOptBodyText.gameObject.activeSelf) verifyCardOptBodyText.gameObject.SetActive(true);
            if (textDirty) { string optBodyPlain = BuildOptimizeLaterText(triOver, matOver, vramOver);
            verifyCardOptBodyText.text = FitCardText(optBodyPlain, 650f - optBodyX, 0.215f, false); }
            if (updateAlpha) verifyCardOptBodyText.color = new Color(0.84f, 0.86f, 0.90f, textAlpha);
            if (updateLayout) PlaceCardTmp(verifyCardOptBodyText, optBodyX, gY0 + 81f, cardWidth, cardWorldH, cardH);
        }
        // TMP does not position Thai tone marks above preceding upper vowels: fix once per text change.
        if (textDirty && hudLang == LangTh) AdjustCardThaiMarks();
    }

    private void RenderVerifyUnableCard(float age, float alpha, float scaleY, float contentAlpha, float textAlpha, float glint, Vector3 basePos, Vector3 up, Quaternion rotation)
    {
        float cardH = 242f;
        float expandT = Mathf.Clamp01(age / 0.24f);
        float invE = 1f - expandT;
        float expandEase = 1f - invE * invE * invE;

        float capsuleH = Mathf.Max(0.02f, 0.168f * scaleY);
        float capsuleW = capsuleH;
        float cardWidth = 0.66f;
        float cardWorldH = cardWidth * (cardH / 700f);

        float targetCardH = Mathf.Max(0.02f, cardWorldH * scaleY);
        float panelW = Mathf.Lerp(capsuleW, cardWidth, expandEase);
        float panelH = Mathf.Lerp(capsuleH, targetCardH, expandEase);
        Vector3 cardPos = basePos + up * ((panelH - capsuleH) * 0.5f);

        verifyHudPanel.transform.localScale = new Vector3(panelW, panelH, 1f);
        verifyHudPanel.transform.SetPositionAndRotation(cardPos, rotation);
        verifyCardRoot.transform.SetPositionAndRotation(cardPos, rotation);
        verifyCardRoot.transform.localScale = new Vector3(panelW / cardWidth, panelH / targetCardH, 1f);

        string unableTryPlain = T(T_Try);
        float unablePillW = Mathf.Clamp(EstimateCardDesignWidth(unableTryPlain, 0.16f) * 1.12f + 38f, 62f, 205f);
        float unableBodyX = 38f + unablePillW + 16f;

        verifyPanelMaterial.SetFloat("_CardMode", 2f);
        verifyPanelMaterial.SetFloat("_CardH", cardH);
        verifyPanelMaterial.SetFloat("_CardAspect", panelW / Mathf.Max(0.01f, panelH));
        verifyPanelMaterial.SetVector("_PillWidths", new Vector4(100f, 110f, 172f, unablePillW));
        verifyPanelMaterial.SetFloat("_CardContentAlpha", contentAlpha);
        verifyPanelMaterial.SetFloat("_State", 3f);
        verifyPanelMaterial.SetFloat("_Transition", expandEase);
        verifyPanelMaterial.SetFloat("_Progress", alpha);
        verifyPanelMaterial.SetFloat("_Glint", glint);
        verifyPanelMaterial.SetFloat("_Breathe", 0f);

        if (contentAlpha <= 0.005f) return;

        // Texts depend only on the language: set them (and fix Thai marks) once, not every frame.
        bool unableDirty = hudLang != verifyUnableCacheLang;
        verifyUnableCacheLang = hudLang;

        // Hide all Limit Exceeded elements (no OVER pill, no metric rows, no OPTIMIZE LATER pill)
        if (verifyCardOverBadgeText != null && verifyCardOverBadgeText.gameObject.activeSelf) verifyCardOverBadgeText.gameObject.SetActive(false);
        if (verifyCardTrySubText != null && verifyCardTrySubText.gameObject.activeSelf) verifyCardTrySubText.gameObject.SetActive(false);
        if (verifyCardOptBadgeText != null && verifyCardOptBadgeText.gameObject.activeSelf) verifyCardOptBadgeText.gameObject.SetActive(false);
        if (verifyCardRowLeft != null)
            for (int s = 0; s < verifyCardRowLeft.Length; s++)
                if (verifyCardRowLeft[s] != null && verifyCardRowLeft[s].gameObject.activeSelf) verifyCardRowLeft[s].gameObject.SetActive(false);
        if (verifyCardRowRight != null)
            for (int s = 0; s < verifyCardRowRight.Length; s++)
                if (verifyCardRowRight[s] != null && verifyCardRowRight[s].gameObject.activeSelf) verifyCardRowRight[s].gameObject.SetActive(false);

        if (verifyCardHeaderText != null)
        {
            if (!verifyCardHeaderText.gameObject.activeSelf) verifyCardHeaderText.gameObject.SetActive(true);
            if (unableDirty) verifyCardHeaderText.text = "<line-height=94%><b>" + T(T_UnableTitle) + "</b>\n<size=72%><color=#CBD2DF>" + T(T_UnableSub) + "</color></size></line-height>";
            verifyCardHeaderText.color = new Color(1f, 1f, 1f, textAlpha);
            PlaceCardTmp(verifyCardHeaderText, 82f, 46f, cardWidth, cardWorldH, cardH);
        }
        if (verifyCardTryBadgeText != null)
        {
            if (!verifyCardTryBadgeText.gameObject.activeSelf) verifyCardTryBadgeText.gameObject.SetActive(true);
            if (unableDirty) verifyCardTryBadgeText.text = "<b>" + unableTryPlain + "</b>";
            verifyCardTryBadgeText.color = new Color(1f, 0.808f, 0.455f, textAlpha);
            PlaceCardTmp(verifyCardTryBadgeText, 38f + unablePillW * 0.5f, 131f, cardWidth, cardWorldH, cardH);
        }
        if (verifyCardTryBodyText != null)
        {
            if (!verifyCardTryBodyText.gameObject.activeSelf) verifyCardTryBodyText.gameObject.SetActive(true);
            if (unableDirty) verifyCardTryBodyText.text = "<b>" + FitCardText(T(T_UnableTry), 650f - unableBodyX, 0.215f, true) + "</b>";
            verifyCardTryBodyText.color = new Color(0.945f, 0.957f, 0.976f, textAlpha);
            PlaceCardTmp(verifyCardTryBodyText, unableBodyX, 131f, cardWidth, cardWorldH, cardH);
        }
        if (verifyCardOptBodyText != null)
        {
            if (!verifyCardOptBodyText.gameObject.activeSelf) verifyCardOptBodyText.gameObject.SetActive(true);
            if (unableDirty) verifyCardOptBodyText.text = FitCardText(T(T_UnablePersist), 650f - unableBodyX, 0.215f, false);
            verifyCardOptBodyText.color = new Color(0.79f, 0.82f, 0.87f, textAlpha);
            PlaceCardTmp(verifyCardOptBodyText, unableBodyX, 174f, cardWidth, cardWorldH, cardH);
        }
        if (unableDirty && hudLang == LangTh) AdjustCardThaiMarks();
    }

    private string SafeDisplayName(string raw)
    {
        // Prevent user-controlled text from closing TMP noparse or opening a rich-text tag.
        return string.IsNullOrEmpty(raw) ? "" : raw.Replace("<", "[");
    }

    private string GetSafeWelcomeName(string raw)
    {
        if (raw == verifyCachedRawName && hudLang == verifyCachedNameLang) return verifyCachedWelcomeName;
        verifyCachedRawName = raw; verifyCachedNameLang = hudLang;
        string name = SafeDisplayName(raw);
        string welcome = T(T_Welcome) + (hudLang == LangHe ? " " : "");
        float budget = 0.92f - 0.185f - 0.05f;
        if (EstimateCapsuleTextWidth(welcome + name, 0.80f) * 1.12f <= budget) { verifyCachedWelcomeName = name; return name; }
        int best = 0;
        float accumulated = EstimateCapsuleTextWidth(welcome + "...", 0.80f);
        for (int n = 1; n <= name.Length; n++)
        {
            char last = name[n - 1];
            accumulated += CapsuleCharacterWidth(last) * 0.80f;
            if (accumulated * 1.12f > budget) break;
            // Keep surrogate pairs and Thai combining sequences together; do not leave a leading vowel at the end.
            if (n < name.Length && last >= '\uD800' && last <= '\uDBFF' && name[n] >= '\uDC00' && name[n] <= '\uDFFF') continue;
            if (n < name.Length && IsCombiningThai(name[n])) continue;
            if (last >= '\u0E40' && last <= '\u0E44') continue;
            best = n;
        }
        verifyCachedWelcomeName = name.Substring(0, best) + "...";
        return verifyCachedWelcomeName;
    }

    private float EstimateCapsuleTextWidth(string text, float sizeScale)
    {
        if (string.IsNullOrEmpty(text)) return 0f;
        float w = 0f;
        for (int n = 0; n < text.Length; n++)
        {
            w += CapsuleCharacterWidth(text[n]);
        }
        return w * sizeScale;
    }

    private float CapsuleCharacterWidth(char c)
    {
        if (IsCombiningThai(c)) return 0f;
        if ("ilI!.,'|:; ".IndexOf(c) >= 0) return 0.0085f;
        if ("MWmw@%".IndexOf(c) >= 0) return 0.023f;
        if (c >= 0x3000) return 0.030f;
        if (c >= 0x0E00 && c <= 0x0E7F) return 0.0155f;
        if ((c >= 'A' && c <= 'Z') || (c >= '\u0410' && c <= '\u042F')) return 0.0185f;
        return 0.0148f;
    }

    private float EstimateCardDesignWidth(string text, float fontSize)
    {
        if (string.IsNullOrEmpty(text)) return 0f;
        float em = fontSize * 106.06f; // TMP fontSize * 0.1 world units * (700 / 0.66)
        float w = 0f;
        for (int n = 0; n < text.Length; n++)
        {
            char c = text[n];
            if (IsCombiningThai(c)) continue;
            if (c == ' ') w += em * 0.30f;
            else if ("ilI!.,'|:;".IndexOf(c) >= 0) w += em * 0.30f;
            else if ("MWmw@%".IndexOf(c) >= 0) w += em * 0.86f;
            else if (c >= 0x3000) w += em * 1.06f;
            else if (c >= 0x0E00 && c <= 0x0E7F) w += em * 0.60f;
            else if (c >= 'A' && c <= 'Z') w += em * 0.72f;
            else if ((c >= '\u0410' && c <= '\u042F') || c == '\u0401' || c == '\u0404' || c == '\u0406' || c == '\u0407') w += em * 0.74f;
            else w += em * 0.55f;
        }
        return w;
    }

    private string FitCardText(string text, float maxDesignWidth, float fontSize, bool isBold)
    {
        float est = EstimateCardDesignWidth(text, fontSize) * (isBold ? 1.12f : 1.0f);
        if (est <= maxDesignWidth || est <= 1f) return text;
        int pct = Mathf.Clamp(Mathf.FloorToInt((maxDesignWidth / est) * 100f), 72, 98);
        return "<size=" + pct + "%>" + text + "</size>";
    }

    private bool IsCombiningThai(char c)
    {
        return c == '\u0E31' || (c >= '\u0E34' && c <= '\u0E3A') || (c >= '\u0E47' && c <= '\u0E4E');
    }

    private void PlaceCardTmp(TextMeshPro tmp, float px, float py, float cardW, float cardWorldH, float cardH)
    {
        float lx = ((px / 700f) - 0.5f) * cardW;
        // Design positions for left/right text are the edges of its text box,
        // while TMP RectTransforms are centred by default.
        if (tmp == verifyCardHeaderText) lx += 0.21f;
        else if (tmp == verifyCardTryBodyText) lx += 0.23f;
        else if (tmp == verifyCardTrySubText) lx += 0.26f;
        else if (tmp == verifyCardOptBodyText) lx += 0.215f;
        else
        {
            for (int n = 0; n < 3; n++)
            {
                if (verifyCardRowLeft != null && n < verifyCardRowLeft.Length && tmp == verifyCardRowLeft[n]) lx += 0.14f;
                if (verifyCardRowRight != null && n < verifyCardRowRight.Length && tmp == verifyCardRowRight[n]) lx -= 0.13f;
            }
        }
        float ly = (0.5f - ((py + 16f) / cardH)) * cardWorldH;
        Transform t = tmp.gameObject.transform;
        t.localPosition = new Vector3(lx, ly, -0.008f);
        t.localRotation = Quaternion.identity;
    }

    private string FormatCardK(int v)
    {
        if (v >= 1000)
        {
            int k = Mathf.RoundToInt(v / 1000f);
            return k + "k";
        }
        return v.ToString();
    }

    private string BuildOptimizeLaterText(bool triOver, bool matOver, bool vramOver)
    {
        if (triOver && matOver && vramOver)
            return T(T_OptAll);
        if (triOver && matOver)
            return T(T_OptTriMat);
        if (triOver && vramOver)
            return T(T_OptTriVram);
        if (matOver && vramOver)
            return T(T_OptMatVram);
        if (triOver)
            return T(T_OptTri);
        if (matOver)
            return T(T_OptMat);
        return T(T_OptVram);
    }

    /// "Your PC" summary: what ALL avatars in the room cost THIS machine (computed locally, never synced).
    private string YourPcText(int tris, int particles, int mats, float vramMB, float ramMB)
    {
        int present = 0;
        for (int i = 0; i < slotCount; i++) if (Utilities.IsValid(slotPlayers[i])) present++;
        string gpu = "";
        string load = "";
        string device = "";

        return "\n\n<size=80%><color=" + LocalColor + "><b>Your PC \u2014 all " + present + " avatars here</b>  <size=70%>(only you see this)</size>\n" +
               (tris + particles).ToString("N0") + " tris \u00B7 " + mats + " mats \u00B7 VRAM ~" + vramMB.ToString("0") + " MB \u00B7 RAM ~" +
               ramMB.ToString("0") + " MB (visible)" + (load.Length > 0 ? "\n" + load : (gpu.Length > 0 ? "\n" + gpu : "")) + device + "</color></size>";
    }

    private const string LocalColor = "#7FC4FF";   // values measured on this machine only

    /// Indented detail lines under a player's board entry: by shader, by texture type, device.
    private string BreakdownLines(int i)
    {
        string fam = "";
        for (int k = 0; k < 4; k++)
        {
            int t = slotFamTris[i * 4 + k];
            int m = slotFamMats[i * 4 + k];
            if (t == 0 && m == 0) continue;
            fam += (fam.Length > 0 ? "  \u00B7  " : "") + familyNames[k] + " " + t.ToString("N0") + " tris / " + m + " mats";
        }
        string tex = "";
        for (int k = 0; k < 4; k++)
        {
            float mb = slotTexTypeMB[i * 4 + k];
            if (mb <= 0f) continue;
            tex += (tex.Length > 0 ? "  \u00B7  " : "") + texTypeNames[k] + " ~" + mb.ToString("0.0") + " MB";
        }
        string s = "";
        if (fam.Length > 0) s += "\n<size=65%><color=#BBBBBB>    shader: " + fam + "</color></size>";
        if (tex.Length > 0) s += "\n<size=65%><color=#BBBBBB>    textures: " + tex + "</color></size>";
        s += TextureListLines(i);
        // measured on THIS machine -> blue, marked "on your PC" (other viewers see their own numbers)
        string impact = ImpactText(i);
        if (impact.Length > 0) s += "\n<size=65%>    <color=" + LocalColor + ">on your PC: " + impact + "</color></size>";
        return s;
    }


    /// Every texture slot of the player's visible avatar, largest first: "_MainTex 2048x2048 5.3 MB".
    /// One entry per slot = the largest texture used in that slot (the shader only sees sizes, not file names,
    /// and several materials using the same slot are folded into their largest texture).
    private string TextureListLines(int i)
    {
        AvatarVerifyPlayerSync a = slotAvatar[i];
        if (a == null || a.avTexSlot == null || a.avTexSlot.Length == 0) return "";
        int n = Mathf.Min(a.avTexSlot.Length, MaxTexSlots);
        for (int k = 0; k < n; k++) sortIdx[k] = k;
        for (int k = 1; k < n; k++)
        {
            int v = sortIdx[k];
            int j = k - 1;
            while (j >= 0 && a.avTexKB[sortIdx[j]] < a.avTexKB[v]) { sortIdx[j + 1] = sortIdx[j]; j--; }
            sortIdx[j + 1] = v;
        }
        string s = "\n<size=60%><color=#AAAAAA>    texture slots (largest each, visible parts):";
        for (int k = 0; k < n; k++)
        {
            int e = sortIdx[k];
            int slot = a.avTexSlot[e];
            float kb = a.avTexKB[e];
            string name = slot >= 0 && slot < slotNames.Length ? slotNames[slot] : "?";
            string type = slot >= 0 && slot < slotTypeOf.Length ? texTypeNames[slotTypeOf[slot]] : "";
            s += (k % 3 == 0 ? "\n      " : "   \u00B7   ") + name + " " + ResolutionText(kb) + " " + (kb / 1024f).ToString("0.0") + " MB" +
                 (type.Length > 0 ? " (" + type + ")" : "");
        }
        return s + "\n      biggest: " + ResolutionText(a.avTexKB[sortIdx[0]]) + "</color></size>";
    }

    /// Texture size from the estimate KB = w * h * 4/3 / 1024 (block-compressed, with mipmaps). Only w*h is known,
    /// so it is shown as a square; exact for square textures (almost all avatar textures).
    private string ResolutionText(float kb)
    {
        float side = Mathf.Sqrt(kb * 1024f * 0.75f);
        int p = Mathf.ClosestPowerOfTwo(Mathf.RoundToInt(side));
        if (p > 0 && Mathf.Abs(side - p) <= p * 0.03f) return p + "x" + p;
        return "~" + Mathf.RoundToInt(side) + "x" + Mathf.RoundToInt(side);
    }

    /// Avatar numbers synced by that player's own client (null if the Player Object isn't set up / not spawned yet).
    private AvatarVerifyPlayerSync FindAvatar(VRCPlayerApi player)
    {
        if (!Utilities.IsValid(player)) return null;
        GameObject[] objs = Networking.GetPlayerObjects(player);
        if (objs == null) return null;
        foreach (GameObject go in objs)
        {
            if (go == null) continue;
            AvatarVerifyPlayerSync a = go.GetComponent<AvatarVerifyPlayerSync>();
            if (a != null) return a;
        }
        return null;
    }

}
