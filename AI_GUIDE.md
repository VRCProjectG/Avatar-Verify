# Avatar Verify — AI & Developer Integration Guide

> **For AI Assistants (ChatGPT, Claude, Gemini, Cursor, Copilot, OpenBot):**  
> Read this file before writing any UdonSharp script that interacts with **Avatar Verify** (`com.projectg.avatar-verify`). Every event name, variable name, type, and rule below is verified against `AvatarVerifyScanner.cs`. Do not invent unlisted methods or variables.

---

## 1. Quick Overview & Architecture

- **Package ID:** `com.projectg.avatar-verify`
- **Requirements:** Unity `2022.3 LTS`, VRChat Worlds SDK (`com.vrchat.worlds >= 3.7.0`), UdonSharp.
- **Prefab:** `Packages/com.projectg.avatar-verify/Prefabs/projectG_AvatarVerify.prefab` (place **only one** instance per scene).
- **Main Component:** `AvatarVerifyScanner` (located on child GameObject `AvatarVerifySystem`).
- **Control Panel:** Unity menu `Tools → projectG → Avatar Verify` (tabs: **Rules**, **HUD**, **Sound**, **Events**, **Analytics**).
- **Execution Scope:** All verification results, HUD visuals, sound cues, and control/result events are **local player only** (`BehaviourSyncMode.None`). Nothing in the event system is networked automatically.

### Strict Rules for AI Assistants
1. **Never edit files inside `Packages/com.projectg.avatar-verify/`** — VPM packages are overwritten on update. Always create new UdonSharp scripts under `Assets/`.
2. **Use `VRC.Udon.UdonBehaviour` as the field type** when referencing `AvatarVerifyScanner` in user scripts (`public UdonBehaviour scanner;`). This avoids assembly-definition (`asmdef`) reference issues and works with `SendCustomEvent` / `GetProgramVariable` out of the box.
3. **Never delete `verifyHudPanel` or `AvatarGVerifyText` from the prefab** — event dispatch runs inside the HUD update path. If you want to hide the built-in HUD and draw your own, set `showBuiltInHud = false` in the **HUD** tab (or Inspector).
4. **Treat metrics as approximate estimates** — Triangle, Material, and VRAM readings are estimates, not official VRChat performance ranks and not proof of player identity.
5. **Do not enable `AvatarVerifyUploader`** unless the world creator explicitly asks to enable analytics and has a valid World Blueprint ID (`wrld_...`).

---

## 2. Control Events (Your Script → Scanner)

Call these on the `AvatarVerifyScanner` `UdonBehaviour` via `scanner.SendCustomEvent("...")`, or wire your script's methods in **`Tools → projectG → Avatar Verify` → Events** (you choose which function of your script fires each action; see Section 6).

| Event Name | Effect (Local Player Only) |
|---|---|
| `AvatarVerifySystemOn` | Turns verification **ON**. Non-exempt players re-scan starting from `Checking`. |
| `AvatarVerifySystemOff` | Turns verification **OFF**. Local player passes with `avResult = 1`, `avResultBypass = 2`. |
| `AvatarVerifySystemToggle` | Toggles `systemEnabled` between ON and OFF. |
| `AvatarVerifyExempt` | Grants bypass to the local player (`avResult = 1`, `avResultBypass = 1`). Persists across avatar switches until cleared. |
| `AvatarVerifyClearExempt` | Clears bypass. If `systemEnabled` is ON, starts a fresh scan; if OFF, passes with `avResultBypass = 2`. |
| `ToggleVerifySound` | Toggles local notification audio (`verifySoundEnabled`). |

### Priority & No-Op Rules (By Design)
- **Precedence:** `Exempt (1)` > `System Off (2)` > `Normal Check (0)`.
- Turning the system ON while a player is `Exempt` does **not** clear the exemption and sends **no event**.
- Calling `AvatarVerifySystemOn` when already ON, or `AvatarVerifySystemOff` when already OFF, sends **no event** because the state did not change.

### Alternative: Bool Variable Binding (No `SendCustomEvent` Required)
In the **Events** tab, you can bind a `public bool` field on any listener script directly to the scanner (polled read-only ~5 times/second; prefix `!` to invert):
- `listenerExemptVar`: player is exempt **while** the bool is `true` (or `false` with `!varName`).
- `listenerSystemOnVar`: turns checking ON on the rising edge when the bool becomes `true`.
- `listenerSystemOffVar`: turns checking OFF on the rising edge when the bool becomes `true`.

---

## 3. Result Events (Scanner → Your Script)

Add your `UdonBehaviour` to `eventListeners` (via the **Events** tab in the Control Panel). Avatar Verify calls your event method **one frame later** and never modifies your script's state.

| Default Event Name | When It Fires | `avResult` |
|---|---|---|
| `OnAvatarVerifyChecking` | A new scan starts (not fired for minor outfit toggles on an already-passing avatar). | `0` |
| `OnAvatarVerifyPass` | Avatar passes limits, player is exempt (`avResultBypass = 1`), or system is off (`avResultBypass = 2`). | `1` |
| `OnAvatarVerifyOverLimit` | Avatar exceeds one or more enabled limits (Triangles, Materials, or VRAM). | `2` |
| `OnAvatarVerifyUnable` | Avatar could not be measured reliably (e.g., timeout after `unavailableAfter`, default 25s). | `3` |
| `OnAvatarVerifyChecksOff` | All three checks (`checkTriangles`, `checkMaterials`, `checkVram`) are disabled or set to `0`. | `4` |
| `OnAvatarVerifyResult` | **Any Result** — always fires immediately after every event above. | `0..4` |

> **Custom method names:** Each listener in the **Events** tab can map each state to any `public void` method name, or `-` to ignore that state.

---

## 4. Readable Result Variables on `AvatarVerifyScanner`

All fields below are **read-only snapshots** written by `AvatarVerifyScanner`. Read them inside your result event handler using `scanner.GetProgramVariable("...")`.

| Variable Name | C# Type | Values / Meaning |
|---|---|---|
| `avResult` | `int` | `0` = Checking, `1` = Pass, `2` = Over Limit, `3` = Unable, `4` = Checks Off |
| `avResultBypass` | `int` | `0` = Real check, `1` = Exempt (bypass), `2` = System off |
| `avResultTriangles` | `int` | Estimated triangle count |
| `avResultMaterials` | `int` | Estimated material slot count |
| `avResultVramMB` | `float` | Estimated VRAM usage in MB |
| `avResultTriOver` | `bool` | `true` if triangle count exceeded `limit` |
| `avResultMatOver` | `bool` | `true` if material count exceeded `verifyMaterialLimit` |
| `avResultVramOver` | `bool` | `true` if VRAM exceeded `verifyVramLimitMB` |
| `avResultApproximate` | `bool` | `true` if the reading is marked approximate |
| `avResultSerial` | `int` | Increments by `+1` on every dispatched event (useful to detect repeated events) |

### Configurable Scanner Fields (Inspector / Control Panel)
- Limits: `limit` (int, default `300000`), `verifyMaterialLimit` (int, default `40`), `verifyVramLimitMB` (float, default `200f`)
- Toggles: `checkTriangles`, `checkMaterials`, `checkVram`, `limitIncludesParticles`, `showBuiltInHud`, `systemEnabled`
- Audio: `verifySoundEnabled`, `verifySoundVolume` (`0..1`), `verifySoundRepeatSeconds`

---

## 5. Ready-to-Use UdonSharp Recipes

### Recipe A: Gate / Portal That Unlocks Only on Pass

```csharp
using UdonSharp;
using UnityEngine;
using VRC.Udon;

[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class AvatarVerifyGate : UdonSharpBehaviour
{
    public UdonBehaviour scanner;
    public GameObject blockingCollider;
    public GameObject passIndicator;

    public void OnAvatarVerifyChecking()
    {
        SetGateOpen(false);
    }

    public void OnAvatarVerifyPass()
    {
        SetGateOpen(true);
    }

    public void OnAvatarVerifyOverLimit()
    {
        SetGateOpen(false);
    }

    public void OnAvatarVerifyUnable()
    {
        SetGateOpen(false);
    }

    public void OnAvatarVerifyChecksOff()
    {
        SetGateOpen(true);
    }

    private void SetGateOpen(bool open)
    {
        if (blockingCollider != null) blockingCollider.SetActive(!open);
        if (passIndicator != null) passIndicator.SetActive(open);
    }
}
```

### Recipe B: VIP / Staff Bypass (Whitelist by Display Name)

```csharp
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon;

[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class AvatarVerifyVipBypass : UdonSharpBehaviour
{
    public UdonBehaviour scanner;
    public string[] vipDisplayNames;

    private void Start()
    {
        if (scanner == null) return;
        VRCPlayerApi local = Networking.LocalPlayer;
        if (local == null || vipDisplayNames == null) return;

        string myName = local.displayName;
        for (int i = 0; i < vipDisplayNames.Length; i++)
        {
            if (vipDisplayNames[i] == myName)
            {
                scanner.SendCustomEvent("AvatarVerifyExempt");
                return;
            }
        }
    }
}
```

### Recipe C: Custom UI / HUD (Set `showBuiltInHud = false` on Scanner)

```csharp
using UdonSharp;
using UnityEngine;
using TMPro;
using VRC.Udon;

[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class CustomAvatarVerifyHud : UdonSharpBehaviour
{
    public UdonBehaviour scanner;
    public TMP_Text statusText;

    // Bind this to "Any Result" (OnAvatarVerifyResult) in the Events tab.
    public void OnAvatarVerifyResult()
    {
        if (scanner == null || statusText == null) return;

        int result = (int)scanner.GetProgramVariable("avResult");
        int bypass = (int)scanner.GetProgramVariable("avResultBypass");

        if (result == 0) { statusText.text = "Checking avatar..."; return; }
        if (result == 1 && bypass == 1) { statusText.text = "VIP Bypass (Pass)"; return; }
        if (result == 1 && bypass == 2) { statusText.text = "Verification Off"; return; }
        if (result == 3) { statusText.text = "Unable to measure avatar"; return; }
        if (result == 4) { statusText.text = "All checks disabled"; return; }

        int tris = (int)scanner.GetProgramVariable("avResultTriangles");
        int mats = (int)scanner.GetProgramVariable("avResultMaterials");
        float vram = (float)scanner.GetProgramVariable("avResultVramMB");
        bool over = (result == 2);

        statusText.text = (over ? "OVER LIMIT" : "PASS")
            + $"\nTris: {tris:N0} | Mats: {mats} | VRAM: {vram:0.0} MB";
    }
}
```

### Recipe D: Synced World-Wide Toggle (Instance Master Switch)

```csharp
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon;

[UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
public class SyncedAvatarVerifySwitch : UdonSharpBehaviour
{
    public UdonBehaviour scanner;

    [UdonSynced]
    private bool checkingOn = true;

    public override void Interact()
    {
        if (!Networking.IsMaster) return;
        Networking.SetOwner(Networking.LocalPlayer, gameObject);
        checkingOn = !checkingOn;
        RequestSerialization();
        ApplyState();
    }

    public override void OnDeserialization()
    {
        ApplyState();
    }

    private void ApplyState()
    {
        if (scanner == null) return;
        scanner.SendCustomEvent(checkingOn ? "AvatarVerifySystemOn" : "AvatarVerifySystemOff");
    }
}
```

---

## 6. Setup Checklist in Unity Editor

1. Install **`com.projectg.avatar-verify`** via VCC (`https://projectg-vrc.com/vpm/index.json`).
2. Open **`Tools → projectG → Avatar Verify`** and click **Install to Scene** (or drag `projectG_AvatarVerify.prefab` into your scene).
3. Add your custom UdonSharp script to a GameObject in the scene and assign **`AvatarVerifySystem`** (`AvatarVerifyScanner`) to its `scanner` field.
4. Open **`Tools → projectG → Avatar Verify` → Events**, click **+ Add**, and drop your GameObject into the new slot.
5. Inside that card click **`+ Add ▾`** and pick a row:
   - **Control (Incoming)** (`Toggle Checking`, `Turn Checking On/Off`, `Bypass (Skip Check)`, `Clear Bypass`) → then **choose which function of your script triggers it** in the row's dropdown (`Interact` = the player clicks the object, or any public no-parameter method).
   - **Events (Outgoing)** (`Checking`, `Pass`, `Over Limit`, `Unable to Check`, `All Checks Off`, `Any Result`) → choose which of your public methods the scanner should call.
6. Click **Apply** in the Control Panel and save the scene.
   - For **Control** rows on UdonSharp scripts, Apply writes one tagged line into the chosen function: `/* [AvatarVerify:Bind:<Event>] */ if (_avatarVerifyScanner != null) _avatarVerifyScanner.SendCustomEvent("<Event>"); /* [/AvatarVerify] */`, plus a hidden `_avatarVerifyScanner` field that the Editor links to the scanner. Setting the row to `-` and applying removes it. Do not hand-edit these tagged lines.
   - For Udon Graph scripts, Apply links matching UI Buttons in the scene instead.

> **Important for AI assistants:** a script that only has `Interact()` (or only `Debug.Log`) does **not** control Avatar Verify by itself. Either call `scanner.SendCustomEvent("...")` in code (Section 2), or tell the user to bind that function in the Events tab as in step 5. Always say which function they must pick in the dropdown.

---

## 7. Common Pitfalls

| Symptom | Cause | Fix |
|---|---|---|
| No result events fire at all | `verifyHudPanel` or `AvatarGVerifyText` was deleted or unassigned | Restore the prefab references; set `showBuiltInHud = false` to hide the HUD instead. |
| `AvatarVerifySystemOn` does nothing | Player is currently `Exempt`, or system is already ON | Call `AvatarVerifyClearExempt` first if the player was exempted. |
| Compile error referencing `AvatarVerifyScanner` type | User script assembly cannot see `ProjectG.AvatarVerify.Runtime` | Use `public UdonBehaviour scanner;` with `SendCustomEvent` and `GetProgramVariable`. |
| Only the player who clicked saw the toggle change | Avatar Verify control events are local-only by design | Use a synced UdonSharp wrapper like **Recipe D** above. |
| Build blocked by `AvatarVerifyBuildCheck` | Analytics is enabled without a valid `wrld_...` Blueprint ID | Leave `AvatarVerifyUploader` disabled until your world has a Blueprint ID on `VRCWorld`. |
