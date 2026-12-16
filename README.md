# Avatar Verify

**Standalone VRChat UdonSharp avatar limits checker by projectG.**  
Check approximate **Triangles**, **Materials**, and **estimated VRAM** in your VRChat world with a built-in HUD, local audio alerts, optional analytics, and two-way Udon event hooks.

![Version](https://img.shields.io/badge/version-0.1.4-34D399?style=flat-square)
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

### Step by Step: Make a Button That Controls Checking (No Code to Write)

Adding a script with `Interact()` alone does **nothing** to Avatar Verify. The link is made in the **Events** tab, where you **choose which function** of your script should trigger which Avatar Verify action.

1. **Make a button script.** Put an UdonSharp script on the object players click. It only needs a public method or `Interact()`; the body can be empty or just a log:
   ```csharp
   public class MyCheckButton : UdonSharpBehaviour
   {
       public override void Interact() { Debug.Log("button pressed"); }
   }
   ```
   The object needs a Collider so players can click it. Let Unity finish compiling.
2. **Open `Tools → projectG → Avatar Verify` → Events** and click **+ Add** (top right of *Event Listeners*).
3. **Drop the button object** (or its UdonBehaviour) into the new empty slot. The card shows the script name and how many functions were found. *"No events found yet"* means the script has not compiled yet.
4. **Click `+ Add ▾`** inside that card and choose what the button should do under **Control (Incoming)**:
   - `Toggle Checking`, `Turn Checking On`, `Turn Checking Off`, `Bypass (Skip Check)`, or `Clear Bypass`.
5. **Pick the function** in the dropdown that appears on the new row. The list shows `Interact` (the click) plus every public method of your script. This is the function that will fire the action.
6. **Click Apply**, then save the scene.
   - **UdonSharp:** the Editor writes one tagged line into the function you picked, for example  
     `/* [AvatarVerify:Bind:AvatarVerifySystemOn] */ if (_avatarVerifyScanner != null) _avatarVerifyScanner.SendCustomEvent("AvatarVerifySystemOn"); /* [/AvatarVerify] */`  
     plus a hidden `_avatarVerifyScanner` field that is linked to the scanner for you. Choosing `-` later and clicking Apply removes the line again. Your own code (such as the log) stays untouched.
   - **Udon Graph:** the Editor cannot edit graphs, so on Apply it links matching **UI Buttons** in the scene instead.
7. **Test:** click the button. Your log runs **and** the HUD changes (for example to `Checking` or `Pass`).

**Reacting to results works the same way:** in the same card choose **Events (Outgoing)** → `Pass`, `Over Limit`, `Any Result`, etc., then pick which of your script's public methods Avatar Verify should call. Nothing is written into your script for these; the scanner calls your method by name.

> Can't see your function in the dropdown? It must be `public`, take no parameters, and not start with `_` (e.g. `_start`). Compile the script, then re-open the Events tab.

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
