# Avatar Verify

**Standalone VRChat UdonSharp avatar limits checker by projectG.**  
Check approximate **Triangles**, **Materials**, and **estimated VRAM** in your VRChat world with a built-in HUD, local audio alerts, optional analytics, and two-way Udon event hooks.

![Version](https://img.shields.io/badge/version-0.1.2-34D399?style=flat-square)
![Unity](https://img.shields.io/badge/Unity-2022.3%20LTS-111827?style=flat-square)
![VRChat SDK](https://img.shields.io/badge/VRChat%20Worlds%20SDK-%3E%3D3.7.0-2563EB?style=flat-square)
![UdonSharp](https://img.shields.io/badge/UdonSharp-Standalone-7C3AED?style=flat-square)

[Install via VCC](https://projectg-vrc.com/vcc/avatar-verify) · [VPM Repository](https://projectg-vrc.com/vpm/index.json) · [AI Integration Guide](AI_GUIDE.md) · [Terms & Privacy](TERMS_AND_PRIVACY.md) · [Report an Issue](https://github.com/VRCProjectG/Avatar-Verify/issues)

---

## Features

| Area | What It Does |
|---|---|
| **One-Prefab Setup** | Drop `projectG_AvatarVerify.prefab` into any VRChat world scene, or install in one click from `Tools → projectG → Avatar Verify`. |
| **Avatar Limits Check** | Estimates mesh **Triangles**, **Material slots**, and **VRAM (MB)** using a dedicated `ScanCamera` and custom shaders. |
| **Built-in HUD & Sound** | Displays **Checking**, **Pass**, **Over Limit**, and **Unable to Check** states with local-only audio cues (`VerifyPass`, `VerifyLimit`, `VerifyUnavailable`). |
| **Control Panel** | Unified Unity Editor window (`Tools → projectG → Avatar Verify`) for **Rules**, **HUD**, **Sound**, **Events**, and **Analytics**, plus automatic update checks. |
| **Two-Way Udon Events** | Link your own UdonSharp scripts to turn checking on/off, grant bypass, or react to verification results with readable metric variables. |
| **Optional Analytics** | `AvatarVerifyUploader` is **disabled by default** and only sends statistics when explicitly enabled with a valid World Blueprint ID (`wrld_...`). |

---

## Installation

### Option 1: VRChat Creator Companion (VCC) — Recommended
1. Open **[projectg-vrc.com/vcc/avatar-verify](https://projectg-vrc.com/vcc/avatar-verify)** and click **Add to VCC**.
   - Or add the VPM repository URL manually in VCC (**Settings → Packages → Add Repository**):
     ```text
     https://projectg-vrc.com/vpm/index.json
     ```
2. Open your VRChat Worlds project in VCC and install **Avatar Verify** (`com.projectg.avatar-verify`).

### Option 2: Scene Setup in Unity
1. Open **`Tools → projectG → Avatar Verify`** in Unity and click **Install to Scene**  
   *(or drag `Packages/com.projectg.avatar-verify/Prefabs/projectG_AvatarVerify.prefab` into your scene)*.
2. Configure your avatar limits in the **Rules** tab.
3. Adjust **HUD** visibility, **Sound** cues, and **Events** as needed.

---

## Prefab Structure

```text
projectG_AvatarVerify
├── AvatarVerifySystem             (AvatarVerifyScanner + AudioSource)
│   ├── ScanCamera
│   ├── AvatarGVerifyText
│   ├── AvatarGVerifyPanel
│   ├── AvatarGVerifyCardRoot      (HUD Limit Card)
│   └── AvatarVerifyUploader       (Disabled by default)
└── AvatarVerifyPlayerObject       (VRCPlayerObject + AvatarVerifyPlayerSync)
```

> **Why two root children?** VRChat's `VRCPlayerObject` instantiates `AvatarVerifyPlayerObject` per player while keeping a single `AvatarVerifySystem` instance in the scene.

---

## Custom Events (UdonSharp Integration)

You can wire scripts directly from the **Events** tab in `Tools → projectG → Avatar Verify`, or call/listen to events in your own UdonSharp behaviours.

### 1. Control Events (Your Script → Scanner)

| Event Name | Behavior |
|---|---|
| `AvatarVerifySystemToggle` | Toggles avatar verification ON / OFF. |
| `AvatarVerifySystemOn` | Enables avatar verification. |
| `AvatarVerifySystemOff` | Disables avatar verification (players pass with `avResultBypass = 2`). |
| `AvatarVerifyExempt` | Exempts / bypasses the local player (`avResultBypass = 1`). |
| `AvatarVerifyClearExempt` | Clears bypass and re-runs verification if the system is ON. |

### 2. Result Events (Scanner → Your Listener Script)

| Default Event Name | Fired When |
|---|---|
| `OnAvatarVerifyChecking` | A scan starts. |
| `OnAvatarVerifyPass` | Avatar passes limits, is bypassed, or the system is disabled. |
| `OnAvatarVerifyOverLimit` | Avatar exceeds one or more configured limits. |
| `OnAvatarVerifyUnable` | No result arrived within the timeout; the cause is unknown. |
| `OnAvatarVerifyChecksOff` | All metric checks are disabled. |
| `OnAvatarVerifyResult` | Fired on **every** result state change (Any Result). |

### 3. Readable Result Variables on `AvatarVerifyScanner`

| Variable | Type | Meaning |
|---|---|---|
| `avResult` | `int` | `0` Checking, `1` Pass, `2` Over Limit, `3` Unable, `4` Checks Off |
| `avResultBypass` | `int` | `0` Normal check, `1` Exempt (bypass), `2` System off |
| `avResultTriangles` | `int` | Estimated triangle count |
| `avResultMaterials` | `int` | Estimated material slot count |
| `avResultVramMB` | `float` | Estimated VRAM usage in MB |
| `avResultSerial` | `int` | Increments on every dispatched result event |

### Minimal Listener Example

```csharp
using UdonSharp;
using UnityEngine;
using VRC.Udon;

[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class MyAvatarVerifyListener : UdonSharpBehaviour
{
    public UdonBehaviour scanner;

    public void OnAvatarVerifyPass()
    {
        int bypass = (int)scanner.GetProgramVariable("avResultBypass");
        int tris = (int)scanner.GetProgramVariable("avResultTriangles");
        Debug.Log($"[MyWorld] Pass (bypass={bypass}, tris={tris})");
    }

    public void OnAvatarVerifyOverLimit()
    {
        int tris = (int)scanner.GetProgramVariable("avResultTriangles");
        Debug.Log($"[MyWorld] Over limit (tris={tris})");
    }
}
```

### AI & Developer Integration Guide
- Using an AI coding assistant (ChatGPT, Claude, Gemini, Cursor, Copilot, OpenBot)? Give it **[AI_GUIDE.md](AI_GUIDE.md)** — it includes the verified event/variable reference, UdonSharp rules, and copy-paste recipes (gates, VIP bypass, custom HUD, synced world toggle).

---

## Optional Analytics (`AvatarVerifyUploader`)

- **Off by default:** Safe to build and upload new worlds immediately without configuring analytics.
- **Requires a World Blueprint ID (`wrld_...`):** Once your world has a Blueprint ID on `VRCWorld` (`PipelineManager`), you can enable analytics in **`Tools → projectG → Avatar Verify` → Analytics**.
- **Privacy controls:** World creators can toggle shared-data options and must review [TERMS_AND_PRIVACY.md](TERMS_AND_PRIVACY.md) before enabling analytics.

---

## Package Layout

- `Prefabs/` — `projectG_AvatarVerify.prefab`
- `Udon/` — Core scanner, player sync, and optional uploader (`ProjectG.AvatarVerify.Runtime.asmdef`)
- `Editor/` — Control Panel, Inspectors, Event Linker, Build Check, Version Check, and World Limits Sync (`ProjectG.AvatarVerify.Editor.asmdef`)
- `Shaders/` — Triangle/VRAM counting shaders, HUD shader, and materials
- `Audio/` — Local notification sounds (`VerifyPass.wav`, `VerifyLimit.wav`, `VerifyUnavailable.wav`)
- `AI_GUIDE.md` — Ready-to-use integration guide and UdonSharp recipes for AI assistants and developers
- `TERMS_AND_PRIVACY.md` — Terms of Use and Privacy Notice

---

## Requirements & Limitations

- **Requirements:** Unity `2022.3 LTS` and VRChat Worlds SDK (`com.vrchat.worlds >= 3.7.0`) with UdonSharp and TextMeshPro Essentials.
- **Approximate Estimates:** Triangle, material, and VRAM numbers are approximate measurements, not official VRChat SDK performance ranks and not proof of player identity. Do not rely on them as the sole basis for moderation.
- **Single Scanner Per Scene:** Place only one `AvatarVerifyScanner` instance in a scene.
- **Testing:** Control events and simulated result delivery have been checked in Unity Play Mode. End-to-end behaviour in VRChat and installation in a clean VCC project remain unverified.

---

## License & Support

- **Terms & Privacy:** [TERMS_AND_PRIVACY.md](TERMS_AND_PRIVACY.md)
- **Issues & Feedback:** [GitHub Issues](https://github.com/VRCProjectG/Avatar-Verify/issues)
