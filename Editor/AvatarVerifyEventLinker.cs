#if UDONSHARP
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UdonSharp;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEditor.Events;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using VRC.Udon;

namespace ProjectG.AvatarVerify.EditorTools
{
    /// <summary>
    /// Editor-only linker that wires a creator's UdonSharp method (or UI Button calling a Udon Graph event)
    /// directly to AvatarVerifyScanner inbound control events without requiring bool polling.
    ///
    /// Every injected line is tagged with // [AvatarVerify:Field] or // [AvatarVerify:Bind:<Event>]
    /// so bindings can be read back reliably and cleanly removed when unbound or changed.
    /// </summary>
    [InitializeOnLoad]
    public static class AvatarVerifyEventLinker
    {
        public const string ScannerEventToggle = "AvatarVerifySystemToggle";
        public const string ScannerEventSystemOn = "AvatarVerifySystemOn";
        public const string ScannerEventSystemOff = "AvatarVerifySystemOff";
        public const string ScannerEventExempt = "AvatarVerifyExempt";
        public const string ScannerEventClearExempt = "AvatarVerifyClearExempt";

        public static readonly string[] AllScannerControlEvents =
        {
            ScannerEventToggle,
            ScannerEventSystemOn,
            ScannerEventSystemOff,
            ScannerEventExempt,
            ScannerEventClearExempt
        };

        private const string FieldName = "_avatarVerifyScanner";
        private const string FieldMarker = "// [AvatarVerify:Field]";
        private const string InlineFieldStart = "/* [AvatarVerify:Field] */";
        private const string BindMarkerPrefix = "// [AvatarVerify:Bind:";
        private const string InlineBindStartPrefix = "/* [AvatarVerify:Bind:";
        private const string InlineBindEnd = "/* [/AvatarVerify] */";
        private const string PendingLinksKey = "ProjectG.AvatarVerify.PendingControlLinks.v1";
        private const string RecentEditedScriptsKey = "ProjectG.AvatarVerify.RecentEditedScripts.v1";
        private const string BackupRootRelative = "Library/AvatarVerifyBackups";

        private struct CachedScriptBindings
        {
            public DateTime lastWriteUtc;
            public Dictionary<string, string> bindings;
        }

        private static readonly Dictionary<string, CachedScriptBindings> scriptCache =
            new Dictionary<string, CachedScriptBindings>(StringComparer.OrdinalIgnoreCase);

        [Serializable]
        private class PendingLinkEntry
        {
            public string targetGlobalId;
            public string scannerGlobalId;
            public bool clear;
        }

        [Serializable]
        private class PendingLinkList
        {
            public List<PendingLinkEntry> items = new List<PendingLinkEntry>();
        }

        public struct ControlEventBindings
        {
            public string toggleEvent;
            public string systemOnEvent;
            public string systemOffEvent;
            public string exemptEvent;
            public string clearExemptEvent;

            public static ControlEventBindings Empty => new ControlEventBindings
            {
                toggleEvent = AvatarVerifyEventCatalog.None,
                systemOnEvent = AvatarVerifyEventCatalog.None,
                systemOffEvent = AvatarVerifyEventCatalog.None,
                exemptEvent = AvatarVerifyEventCatalog.None,
                clearExemptEvent = AvatarVerifyEventCatalog.None
            };

            public string GetForScannerEvent(string scannerEvent)
            {
                switch (scannerEvent)
                {
                    case ScannerEventToggle: return toggleEvent;
                    case ScannerEventSystemOn: return systemOnEvent;
                    case ScannerEventSystemOff: return systemOffEvent;
                    case ScannerEventExempt: return exemptEvent;
                    case ScannerEventClearExempt: return clearExemptEvent;
                    default: return AvatarVerifyEventCatalog.None;
                }
            }

            public void SetForScannerEvent(string scannerEvent, string userEvent)
            {
                string val = string.IsNullOrEmpty(userEvent) ? AvatarVerifyEventCatalog.None : userEvent.Trim();
                switch (scannerEvent)
                {
                    case ScannerEventToggle: toggleEvent = val; break;
                    case ScannerEventSystemOn: systemOnEvent = val; break;
                    case ScannerEventSystemOff: systemOffEvent = val; break;
                    case ScannerEventExempt: exemptEvent = val; break;
                    case ScannerEventClearExempt: clearExemptEvent = val; break;
                }
            }

            public bool HasAny()
            {
                return IsActive(toggleEvent)
                    || IsActive(systemOnEvent)
                    || IsActive(systemOffEvent)
                    || IsActive(exemptEvent)
                    || IsActive(clearExemptEvent);
            }

            public static bool IsActive(string value)
            {
                string s = (value ?? "").Trim();
                return !string.IsNullOrEmpty(s) && s != AvatarVerifyEventCatalog.None;
            }
        }

        public struct SyncResult
        {
            public int scriptsUpdated;
            public int buttonsUpdated;
            public List<string> warnings;
        }

        static AvatarVerifyEventLinker()
        {
            EditorApplication.delayCall += ProcessPendingLinks;
            CompilationPipeline.assemblyCompilationFinished += OnAssemblyCompilationFinished;
        }

        private static void OnAssemblyCompilationFinished(string assemblyPath, CompilerMessage[] messages)
        {
            if (messages == null || messages.Length == 0) return;
            string trackedRaw = SessionState.GetString(RecentEditedScriptsKey, "");
            if (string.IsNullOrEmpty(trackedRaw)) return;

            var tracked = new HashSet<string>(
                trackedRaw.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries),
                StringComparer.OrdinalIgnoreCase);
            if (tracked.Count == 0) return;

            var failedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < messages.Length; i++)
            {
                if (messages[i].type != CompilerMessageType.Error) continue;
                string file = (messages[i].file ?? "").Replace('\\', '/');
                foreach (string t in tracked)
                {
                    string norm = t.Replace('\\', '/');
                    if (file.EndsWith(norm, StringComparison.OrdinalIgnoreCase) || string.Equals(file, norm, StringComparison.OrdinalIgnoreCase))
                        failedPaths.Add(t);
                }
            }

            if (failedPaths.Count == 0)
            {
                SessionState.EraseString(RecentEditedScriptsKey);
                return;
            }

            SessionState.EraseString(RecentEditedScriptsKey);
            EditorApplication.delayCall += () =>
            {
                bool anyUnlinked = false;
                foreach (string p in failedPaths)
                {
                    if (UnlinkScriptSafe(p))
                    {
                        anyUnlinked = true;
                        Debug.LogWarning($"[AvatarVerify] Auto-removed injected link from '{p}' after a compile error (user edits preserved).");
                        AssetDatabase.ImportAsset(p, ImportAssetOptions.ForceUpdate);
                    }
                }
                if (anyUnlinked)
                {
                    AvatarVerifyStartupGuard.InvalidateCache();
                    AvatarVerifyStartupGuard.EnsureAllSceneScannersSafe("Auto-unlink after compile error", recordUndo: false);
                }
            };
        }

        public static bool IsUdonSharpBehaviour(UdonBehaviour behaviour, out string scriptAssetPath)
        {
            scriptAssetPath = null;
            if (behaviour == null) return false;
            UdonSharpProgramAsset programAsset = UdonSharpEditorUtility.GetUdonSharpProgramAsset(behaviour);
            if (programAsset == null || programAsset.sourceCsScript == null) return false;
            string path = AssetDatabase.GetAssetPath(programAsset.sourceCsScript);
            if (string.IsNullOrEmpty(path) || !path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)) return false;
            scriptAssetPath = path;
            return true;
        }

        public static UdonBehaviour GetScannerUdon(AvatarVerifyScanner scanner)
        {
            if (scanner == null) return null;
            return UdonSharpEditorUtility.GetBackingUdonBehaviour(scanner);
        }

        /// <summary>
        /// Reads the currently wired control event bindings for a given listener + scanner pair.
        /// For UdonSharp scripts, inspects the [AvatarVerify:Bind:*] markers in the .cs file and
        /// verifies the listener's _avatarVerifyScanner field points to this scanner (or is pending).
        /// For Udon Graph, inspects scene UI Buttons calling this listener.
        /// </summary>
        public static ControlEventBindings ReadBindings(UdonBehaviour listener, AvatarVerifyScanner scanner)
        {
            ControlEventBindings result = ControlEventBindings.Empty;
            if (listener == null || scanner == null) return result;
            UdonBehaviour scannerUdon = GetScannerUdon(scanner);
            if (scannerUdon == null) return result;

            if (IsUdonSharpBehaviour(listener, out string scriptPath))
            {
                if (!IsScannerFieldLinkedOrPending(listener, scannerUdon))
                    return result;

                string fullPath = Path.GetFullPath(scriptPath);
                if (!File.Exists(fullPath)) return result;
                DateTime mtime = File.GetLastWriteTimeUtc(fullPath);
                Dictionary<string, string> map;
                if (scriptCache.TryGetValue(fullPath, out CachedScriptBindings cached) && cached.lastWriteUtc == mtime)
                {
                    map = cached.bindings;
                }
                else
                {
                    string source = File.ReadAllText(fullPath);
                    map = ParseBoundMethodsInSource(source);
                    scriptCache[fullPath] = new CachedScriptBindings { lastWriteUtc = mtime, bindings = map };
                }
                foreach (var kv in map)
                    result.SetForScannerEvent(kv.Key, kv.Value);
                return result;
            }

            // Udon Graph fallback: inspect scene Buttons calling listener.SendCustomEvent(userEvent) + scannerUdon.SendCustomEvent(scannerEvent)
            ReadButtonBindings(listener, scannerUdon, ref result);
            return result;
        }

        /// <summary>
        /// Synchronizes all desired control event bindings for the scanner's listeners.
        /// Injects or removes [AvatarVerify:*] lines in UdonSharp scripts, wires _avatarVerifyScanner
        /// immediately and after domain reload, and updates UI Buttons for Udon Graph listeners.
        /// </summary>
        public static SyncResult SyncAllBindings(
            AvatarVerifyScanner scanner,
            UdonBehaviour[] listeners,
            ControlEventBindings[] desiredBindings,
            UdonBehaviour[] previousListeners = null)
        {
            var syncResult = new SyncResult { warnings = new List<string>() };
            if (scanner == null) return syncResult;
            UdonBehaviour scannerUdon = GetScannerUdon(scanner);
            if (scannerUdon == null) return syncResult;

            int len = listeners != null ? listeners.Length : 0;

            // Collect all scripts that are involved (both current and previously attached listeners)
            // scriptPath -> (scannerEvent -> userEvent method desired)
            var desiredByScript = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            var classNameByScript = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var scriptListenerCount = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var touchedScripts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var activeListeners = new HashSet<UdonBehaviour>();

            for (int i = 0; i < len; i++)
            {
                UdonBehaviour listener = listeners[i];
                if (listener == null) continue;
                activeListeners.Add(listener);
                ControlEventBindings desired = (desiredBindings != null && i < desiredBindings.Length)
                    ? desiredBindings[i]
                    : ControlEventBindings.Empty;

                if (IsUdonSharpBehaviour(listener, out string scriptPath))
                {
                    touchedScripts.Add(scriptPath);
                    if (!classNameByScript.ContainsKey(scriptPath))
                    {
                        UdonSharpBehaviour proxy = UdonSharpEditorUtility.GetProxyBehaviour(listener);
                        if (proxy != null) classNameByScript[scriptPath] = proxy.GetType().Name;
                    }
                    if (desired.HasAny())
                    {
                        scriptListenerCount.TryGetValue(scriptPath, out int cnt);
                        scriptListenerCount[scriptPath] = cnt + 1;
                    }
                    if (!desiredByScript.TryGetValue(scriptPath, out var map))
                    {
                        map = new Dictionary<string, string>(StringComparer.Ordinal);
                        desiredByScript[scriptPath] = map;
                    }
                    foreach (string scEv in AllScannerControlEvents)
                    {
                        string userEv = desired.GetForScannerEvent(scEv);
                        if (ControlEventBindings.IsActive(userEv))
                        {
                            string trimmed = userEv.Trim();
                            if (map.TryGetValue(scEv, out string existing) && !string.Equals(existing, trimmed, StringComparison.Ordinal))
                            {
                                syncResult.warnings.Add($"{Path.GetFileName(scriptPath)}: multiple listeners bound {scEv} to different events ('{existing}' vs '{trimmed}'); using '{trimmed}'.");
                            }
                            map[scEv] = trimmed;
                        }
                    }
                }
                else
                {
                    // Udon Graph: sync via UI Buttons in the scene
                    int btnChanges = SyncButtonBindings(listener, scannerUdon, desired, syncResult.warnings);
                    syncResult.buttonsUpdated += btnChanges;
                }
            }

            foreach (var kv in scriptListenerCount)
            {
                if (kv.Value > 1)
                {
                    syncResult.warnings.Add($"{Path.GetFileName(kv.Key)} is bound on {kv.Value} objects in this scene; injected lines are shared across all bound objects using this script.");
                }
            }

            // Also include any previously-registered listeners that were removed or cleared so we clean their scripts/fields
            if (previousListeners != null)
            {
                for (int i = 0; i < previousListeners.Length; i++)
                {
                    UdonBehaviour prev = previousListeners[i];
                    if (prev == null || activeListeners.Contains(prev)) continue;
                    if (IsUdonSharpBehaviour(prev, out string prevPath))
                    {
                        touchedScripts.Add(prevPath);
                        ClearScannerField(prev, scannerUdon);
                    }
                    else
                    {
                        syncResult.buttonsUpdated += SyncButtonBindings(prev, scannerUdon, ControlEventBindings.Empty, syncResult.warnings);
                    }
                }
            }

            var modifiedPaths = new List<string>();
            foreach (string scriptPath in touchedScripts)
            {
                desiredByScript.TryGetValue(scriptPath, out var desiredMap);
                if (desiredMap == null) desiredMap = new Dictionary<string, string>(StringComparer.Ordinal);
                classNameByScript.TryGetValue(scriptPath, out string targetClassName);

                if (ApplyScriptEdits(scriptPath, targetClassName, desiredMap, out bool changed, out string warn))
                {
                    if (changed)
                    {
                        modifiedPaths.Add(scriptPath);
                        syncResult.scriptsUpdated++;
                    }
                }
                if (!string.IsNullOrEmpty(warn))
                    syncResult.warnings.Add(warn);
            }

            // Wire or clear _avatarVerifyScanner on each active UdonSharp listener
            var pendingEntries = new List<PendingLinkEntry>();
            for (int i = 0; i < len; i++)
            {
                UdonBehaviour listener = listeners[i];
                if (listener == null || !IsUdonSharpBehaviour(listener, out _)) continue;
                ControlEventBindings desired = (desiredBindings != null && i < desiredBindings.Length)
                    ? desiredBindings[i]
                    : ControlEventBindings.Empty;

                if (desired.HasAny())
                {
                    TryAssignScannerFieldImmediate(listener, scannerUdon);
                    pendingEntries.Add(new PendingLinkEntry
                    {
                        targetGlobalId = GlobalObjectId.GetGlobalObjectIdSlow(listener).ToString(),
                        scannerGlobalId = GlobalObjectId.GetGlobalObjectIdSlow(scannerUdon).ToString(),
                        clear = false
                    });
                }
                else
                {
                    ClearScannerField(listener, scannerUdon);
                }
            }

            if (pendingEntries.Count > 0)
                SavePendingLinks(pendingEntries);

            if (modifiedPaths.Count > 0)
            {
                SessionState.SetString(RecentEditedScriptsKey, string.Join("|", modifiedPaths));
                AssetDatabase.StartAssetEditing();
                try
                {
                    for (int i = 0; i < modifiedPaths.Count; i++)
                        AssetDatabase.ImportAsset(modifiedPaths[i], ImportAssetOptions.ForceUpdate);
                }
                finally
                {
                    AssetDatabase.StopAssetEditing();
                }
                AssetDatabase.Refresh();
            }
            else if (pendingEntries.Count > 0)
            {
                // No script recompile needed — process immediately
                ProcessPendingLinks();
            }

            return syncResult;
        }

        private static bool ApplyScriptEdits(
            string scriptAssetPath,
            string targetClassName,
            Dictionary<string, string> desiredScannerToMethod,
            out bool changed,
            out string warning)
        {
            changed = false;
            warning = null;

            if (string.IsNullOrEmpty(scriptAssetPath)
                || scriptAssetPath.StartsWith("Packages/", StringComparison.OrdinalIgnoreCase)
                || scriptAssetPath.StartsWith("Packages\\", StringComparison.OrdinalIgnoreCase))
            {
                warning = $"Skipped read-only package script: {scriptAssetPath}";
                return false;
            }

            string fullPath = Path.GetFullPath(scriptAssetPath);
            if (!File.Exists(fullPath))
            {
                warning = $"Script file not found: {scriptAssetPath}";
                return false;
            }

            if ((File.GetAttributes(fullPath) & FileAttributes.ReadOnly) != 0)
            {
                warning = $"Skipped read-only file: {Path.GetFileName(scriptAssetPath)}";
                return false;
            }

            byte[] rawBytes = File.ReadAllBytes(fullPath);
            bool hasBom = rawBytes.Length >= 3 && rawBytes[0] == 0xEF && rawBytes[1] == 0xBB && rawBytes[2] == 0xBF;
            string original = Encoding.UTF8.GetString(rawBytes, hasBom ? 3 : 0, rawBytes.Length - (hasBom ? 3 : 0));

            string updated = RewriteSource(original, targetClassName, desiredScannerToMethod, Path.GetFileName(scriptAssetPath), out bool ok, out warning);
            if (!ok) return false;

            if (!string.Equals(updated, original, StringComparison.Ordinal))
            {
                // Save timestamped emergency snapshot in Library/AvatarVerifyBackups/ before touching disk
                TrySaveEmergencySnapshot(scriptAssetPath, rawBytes);

                // Atomic write via temp file in same directory so partial writes cannot corrupt the script
                string tempPath = fullPath + ".avtmp";
                File.WriteAllText(tempPath, updated, new UTF8Encoding(hasBom));
                try
                {
                    File.Replace(tempPath, fullPath, null);
                }
                catch
                {
                    File.Copy(tempPath, fullPath, true);
                    File.Delete(tempPath);
                }
                scriptCache.Remove(fullPath);
                changed = true;
            }
            return true;
        }

        private static void TrySaveEmergencySnapshot(string scriptAssetPath, byte[] originalBytes)
        {
            try
            {
                string safeName = Regex.Replace(scriptAssetPath, @"[^A-Za-z0-9_.-]+", "_");
                string backupDir = Path.GetFullPath(BackupRootRelative);
                Directory.CreateDirectory(backupDir);
                string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss");
                string backupPath = Path.Combine(backupDir, $"{safeName}_{stamp}.bak");
                if (!File.Exists(backupPath))
                    File.WriteAllBytes(backupPath, originalBytes);
            }
            catch
            {
                // Backup is best-effort; never block normal operation if Library folder is inaccessible
            }
        }

        /// <summary>
        /// Safely unlinks AvatarVerify-managed lines from a script without overwriting any edits
        /// the user made after linking. Preserves UTF-8 BOM and original line endings.
        /// </summary>
        public static bool UnlinkScriptSafe(string scriptAssetPath)
        {
            try
            {
                string fullPath = Path.GetFullPath(scriptAssetPath);
                if (!File.Exists(fullPath)) return false;
                if ((File.GetAttributes(fullPath) & FileAttributes.ReadOnly) != 0) return false;
                byte[] rawBytes = File.ReadAllBytes(fullPath);
                bool hasBom = rawBytes.Length >= 3 && rawBytes[0] == 0xEF && rawBytes[1] == 0xBB && rawBytes[2] == 0xBF;
                string original = Encoding.UTF8.GetString(rawBytes, hasBom ? 3 : 0, rawBytes.Length - (hasBom ? 3 : 0));
                string newline = original.Contains("\r\n") ? "\r\n" : "\n";
                string stripped = StripManagedLines(original, newline);
                if (string.Equals(stripped, original, StringComparison.Ordinal)) return false;

                string tempPath = fullPath + ".avtmp";
                File.WriteAllText(tempPath, stripped, new UTF8Encoding(hasBom));
                try { File.Replace(tempPath, fullPath, null); }
                catch { File.Copy(tempPath, fullPath, true); File.Delete(tempPath); }
                scriptCache.Remove(fullPath);
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Pure source-rewriting entry point (safe to unit-test without Unity).
        /// Strips any previous AvatarVerify-managed lines/inline blocks, then injects the hidden
        /// scanner field and bound SendCustomEvent calls inside the target UdonSharpBehaviour class.
        /// Fail-closed: verifies brace/paren/bracket balance, round-trip strip equality, and parse
        /// readback before returning modified source; otherwise returns original unchanged.
        /// </summary>
        public static string RewriteSource(
            string original,
            string targetClassName,
            Dictionary<string, string> desiredScannerToMethod,
            string displayFileName,
            out bool ok,
            out string warning)
        {
            ok = true;
            warning = null;
            string newline = original.Contains("\r\n") ? "\r\n" : "\n";

            // Step 1: Strip all existing AvatarVerify injected lines & inline blocks cleanly
            string stripped = StripManagedLines(original, newline);

            bool needsAnyBind = desiredScannerToMethod != null && desiredScannerToMethod.Count > 0;
            if (!needsAnyBind)
                return stripped;

            // Step 2: Locate target class body [classOpenBrace, classCloseBrace]
            if (!TryFindClassBodyRange(stripped, targetClassName, out int classOpenBrace, out int classCloseBrace))
            {
                ok = false;
                warning = $"Could not locate UdonSharpBehaviour class body in {displayFileName}.";
                return original;
            }

            // Step 2b: Guard against user already owning a symbol named _avatarVerifyScanner
            if (HasUnmarkedIdentifierInRange(stripped, classOpenBrace + 1, classCloseBrace, FieldName))
            {
                ok = false;
                warning = $"{displayFileName}: script already defines '{FieldName}'; skipped to avoid conflict.";
                return original;
            }

            // Step 3: Inject each bound call inside the target class body (top-level depth == 1 only)
            string updated = stripped;
            int injectedCount = 0;
            var expectedInjected = new Dictionary<string, string>(StringComparer.Ordinal);
            var missingMethods = new List<string>();
            foreach (var kv in desiredScannerToMethod)
            {
                string scannerEvent = kv.Key;
                string userMethod = kv.Value;
                if (string.IsNullOrEmpty(userMethod) || userMethod == AvatarVerifyEventCatalog.None) continue;

                if (!TryFindClassBodyRange(updated, targetClassName, out classOpenBrace, out classCloseBrace))
                    break;

                updated = InjectMethodCall(updated, classOpenBrace, classCloseBrace, userMethod, scannerEvent, newline, out bool methodOk, out string rejectReason);
                if (methodOk)
                {
                    injectedCount++;
                    expectedInjected[scannerEvent] = userMethod;
                }
                else
                {
                    missingMethods.Add(!string.IsNullOrEmpty(rejectReason) ? $"{userMethod} ({rejectReason})" : userMethod);
                }
            }

            if (missingMethods.Count > 0)
                warning = $"{displayFileName}: could not link method(s) {string.Join(", ", missingMethods)}.";

            // Only inject the hidden field if at least one method was successfully linked
            if (injectedCount == 0)
            {
                ok = false;
                return original;
            }

            if (TryFindClassBodyRange(updated, targetClassName, out classOpenBrace, out _))
            {
                int nextChar = classOpenBrace + 1;
                while (nextChar < updated.Length && (updated[nextChar] == ' ' || updated[nextChar] == '\t'))
                    nextChar++;
                bool classHasInlineCode = nextChar < updated.Length && updated[nextChar] != '\r' && updated[nextChar] != '\n';

                string fieldInsertion = classHasInlineCode
                    ? $" {InlineFieldStart} [UnityEngine.HideInInspector] public VRC.Udon.UdonBehaviour {FieldName}; {InlineBindEnd}"
                    : $"{newline}{DetectChildIndent(updated, classOpenBrace)}[UnityEngine.HideInInspector] public VRC.Udon.UdonBehaviour {FieldName}; {FieldMarker}";

                updated = updated.Insert(classOpenBrace + 1, fieldInsertion);
            }

            // Step 4: Fail-closed safety gates before returning modified code
            // Gate A: Round-trip strip must match clean original 100% character-for-character
            string roundTrip = StripManagedLines(updated, newline);
            if (!string.Equals(roundTrip, stripped, StringComparison.Ordinal))
            {
                ok = false;
                warning = $"{displayFileName}: safety check failed (round-trip mismatch); file left untouched.";
                return original;
            }

            // Gate B: Delimiter balance ({}, (), []) ignoring comments/strings must remain unchanged
            if (!DelimiterBalanceMatches(stripped, updated))
            {
                ok = false;
                warning = $"{displayFileName}: safety check failed (brace/paren balance mismatch); file left untouched.";
                return original;
            }

            // Gate C: ParseBoundMethodsInSource must cleanly read back every injected binding
            var readBack = ParseBoundMethodsInSource(updated);
            foreach (var kv in expectedInjected)
            {
                if (!readBack.TryGetValue(kv.Key, out string foundMethod) || !string.Equals(foundMethod, kv.Value, StringComparison.Ordinal))
                {
                    ok = false;
                    warning = $"{displayFileName}: safety check failed (could not verify link for '{kv.Value}'); file left untouched.";
                    return original;
                }
            }

            return updated;
        }

        public static string StripManagedLines(string source, string newline)
        {
            string cleaned = source;

            // 1. Strip exact generated inline field & bind blocks (only when not inside a string/comment)
            cleaned = RemoveRegexMatchesOutsideStringsOrComments(
                cleaned,
                @" /\* \[AvatarVerify:Field\] \*/ \[UnityEngine\.HideInInspector\] public VRC\.Udon\.UdonBehaviour " + Regex.Escape(FieldName) + @"; /\* \[/AvatarVerify\] \*/");
            cleaned = RemoveRegexMatchesOutsideStringsOrComments(
                cleaned,
                @" /\* \[AvatarVerify:Bind:([A-Za-z0-9_]+)\] \*/ if \(" + Regex.Escape(FieldName) + @" != null\) " + Regex.Escape(FieldName) + @"\.SendCustomEvent\(""\1""\); /\* \[/AvatarVerify\] \*/");

            // 2. Strip exact generated full lines while preserving original line endings of untouched lines
            string fieldStmt = @"\[UnityEngine\.HideInInspector\] public VRC\.Udon\.UdonBehaviour " + Regex.Escape(FieldName) + @"; // \[AvatarVerify:Field\]";
            string bindStmt = @"if \(" + Regex.Escape(FieldName) + @" != null\) " + Regex.Escape(FieldName) + @"\.SendCustomEvent\(""([A-Za-z0-9_]+)""\); // \[AvatarVerify:Bind:\1\]";

            cleaned = RemoveRegexMatchesOutsideStringsOrComments(cleaned, @"(?:\r\n|\n)[ \t]*" + fieldStmt);
            cleaned = RemoveRegexMatchesOutsideStringsOrComments(cleaned, @"(?:\r\n|\n)[ \t]*" + bindStmt);
            cleaned = RemoveRegexMatchesOutsideStringsOrComments(cleaned, @"^[ \t]*" + fieldStmt + @"(?:\r\n|\n)?");
            cleaned = RemoveRegexMatchesOutsideStringsOrComments(cleaned, @"^[ \t]*" + bindStmt + @"(?:\r\n|\n)?");
            return cleaned;
        }

        private static string RemoveRegexMatchesOutsideStringsOrComments(string src, string pattern)
        {
            var rx = new Regex(pattern, RegexOptions.Multiline);
            MatchCollection matches = rx.Matches(src);
            if (matches.Count == 0) return src;
            var sb = new StringBuilder(src.Length);
            int last = 0;
            for (int i = 0; i < matches.Count; i++)
            {
                Match m = matches[i];
                // Check position of actual statement/marker token (skip leading newline/indent)
                int checkIdx = m.Index;
                while (checkIdx < m.Index + m.Length && (src[checkIdx] == '\r' || src[checkIdx] == '\n' || src[checkIdx] == ' ' || src[checkIdx] == '\t'))
                    checkIdx++;
                if (IsInsideCommentOrString(src, checkIdx))
                    continue;
                sb.Append(src, last, m.Index - last);
                last = m.Index + m.Length;
            }
            sb.Append(src, last, src.Length - last);
            return sb.ToString();
        }

        private static bool TryFindClassBodyRange(string source, string targetClassName, out int openBrace, out int closeBrace)
        {
            openBrace = -1;
            closeBrace = -1;

            Match match = null;
            if (!string.IsNullOrEmpty(targetClassName))
            {
                var exactPattern = new Regex(
                    @"\bclass\s+" + Regex.Escape(targetClassName) + @"\b[^{;]*\{",
                    RegexOptions.Multiline);
                Match m = exactPattern.Match(source);
                while (m.Success && (IsInsideCommentOrString(source, m.Index) || !IsActiveInUdonSharpBuild(source, m.Index)))
                    m = m.NextMatch();
                if (m.Success) match = m;
            }

            if (match == null)
            {
                var udonPattern = new Regex(
                    @"\bclass\s+[A-Za-z_][A-Za-z0-9_]*\s*:[^{;]*\bUdonSharpBehaviour\b[^{;]*\{",
                    RegexOptions.Multiline);
                Match m = udonPattern.Match(source);
                while (m.Success && (IsInsideCommentOrString(source, m.Index) || !IsActiveInUdonSharpBuild(source, m.Index)))
                    m = m.NextMatch();
                if (m.Success) match = m;
            }

            if (match == null)
            {
                var anyPattern = new Regex(@"\bclass\s+[A-Za-z_][A-Za-z0-9_]*[^{;]*\{", RegexOptions.Multiline);
                Match m = anyPattern.Match(source);
                while (m.Success && (IsInsideCommentOrString(source, m.Index) || !IsActiveInUdonSharpBuild(source, m.Index)))
                    m = m.NextMatch();
                if (m.Success) match = m;
            }

            if (match == null) return false;

            openBrace = match.Index + match.Length - 1;
            closeBrace = FindMatchingCloseBrace(source, openBrace);
            return closeBrace > openBrace;
        }

        private static int FindMatchingCloseBrace(string src, int openBraceIdx)
        {
            int depth = 0;
            bool inLineComment = false;
            bool inBlockComment = false;
            bool inString = false;
            bool inVerbatimString = false;
            bool inChar = false;

            for (int i = openBraceIdx; i < src.Length; i++)
            {
                char c = src[i];
                char next = i + 1 < src.Length ? src[i + 1] : '\0';

                if (inLineComment) { if (c == '\n') inLineComment = false; continue; }
                if (inBlockComment) { if (c == '*' && next == '/') { inBlockComment = false; i++; } continue; }
                if (inVerbatimString) { if (c == '"') { if (next == '"') i++; else inVerbatimString = false; } continue; }
                if (inString) { if (c == '\\') { i++; continue; } if (c == '"') inString = false; continue; }
                if (inChar) { if (c == '\\') { i++; continue; } if (c == '\'') inChar = false; continue; }

                if (c == '/' && next == '/') { inLineComment = true; i++; continue; }
                if (c == '/' && next == '*') { inBlockComment = true; i++; continue; }
                if (c == '@' && next == '$' && i + 2 < src.Length && src[i + 2] == '"') { inVerbatimString = true; i += 2; continue; }
                if (c == '@' && next == '"') { inVerbatimString = true; i++; continue; }
                if (c == '"') { inString = true; continue; }
                if (c == '\'') { inChar = true; continue; }

                if (c == '{') depth++;
                else if (c == '}')
                {
                    depth--;
                    if (depth == 0) return i;
                }
            }
            return -1;
        }

        private static string InjectMethodCall(
            string source,
            int classOpenBrace,
            int classCloseBrace,
            string methodName,
            string scannerEvent,
            string newline,
            out bool ok,
            out string rejectReason)
        {
            ok = false;
            rejectReason = null;
            string escapedMethod = Regex.Escape(methodName);
            // Match parameterless void methods with optional comments/whitespace between () and { or =>
            string gap = @"(?:\s|//[^\r\n]*|/\*[\s\S]*?\*/)*";
            var pattern = new Regex(
                @"(?<![A-Za-z0-9_])(?:(?:public|private|protected|internal)\s+)?(?:(?:static|abstract|extern|unsafe|override|virtual|new|sealed|async)\s+)*void\s+" + escapedMethod + @"\s*\(\s*\)" + gap + @"(\{|=>|;)",
                RegexOptions.Multiline);

            Match m = pattern.Match(source, classOpenBrace + 1, classCloseBrace - classOpenBrace - 1);
            while (m.Success)
            {
                if (IsInsideCommentOrString(source, m.Index) || GetBraceDepthAt(source, classOpenBrace, m.Index) != 1)
                {
                    m = m.NextMatch();
                    continue;
                }

                // Check preprocessor branch: must be active in UdonSharp runtime (UNITY_EDITOR off, COMPILER_UDONSHARP on)
                if (!IsActiveInUdonSharpBuild(source, m.Index))
                {
                    if (string.IsNullOrEmpty(rejectReason))
                        rejectReason = "inside inactive/Editor-only #if block";
                    m = m.NextMatch();
                    continue;
                }

                // Check for forbidden modifiers (static / abstract / extern / unsafe) either in match or immediately before it
                string declPrefix = ExtractDeclarationPrefix(source, classOpenBrace + 1, m.Index) + " " + m.Value;
                if (Regex.IsMatch(declPrefix, @"\b(?:static|abstract|extern|unsafe)\b"))
                {
                    if (string.IsNullOrEmpty(rejectReason))
                        rejectReason = "static/abstract/extern method cannot access instance scanner";
                    m = m.NextMatch();
                    continue;
                }

                string token = m.Groups[1].Value;
                if (token == "=>")
                {
                    if (string.IsNullOrEmpty(rejectReason))
                        rejectReason = "expression-bodied '=>', use '{ }' block";
                    m = m.NextMatch();
                    continue;
                }
                if (token == ";")
                {
                    m = m.NextMatch();
                    continue;
                }

                int bracePos = m.Index + m.Length - 1;
                int nextChar = bracePos + 1;
                while (nextChar < source.Length && (source[nextChar] == ' ' || source[nextChar] == '\t'))
                    nextChar++;
                bool hasInlineCode = nextChar < source.Length && source[nextChar] != '\r' && source[nextChar] != '\n';

                string insertion;
                if (hasInlineCode)
                {
                    // Keep single-line methods single-line with an inline block marker so round-trip is byte-exact!
                    insertion = $" {InlineBindStartPrefix}{scannerEvent}] */ if ({FieldName} != null) {FieldName}.SendCustomEvent(\"{scannerEvent}\"); {InlineBindEnd}";
                }
                else
                {
                    string indent = DetectChildIndent(source, bracePos);
                    insertion = $"{newline}{indent}if ({FieldName} != null) {FieldName}.SendCustomEvent(\"{scannerEvent}\"); {BindMarkerPrefix}{scannerEvent}]";
                }

                ok = true;
                rejectReason = null;
                return source.Insert(bracePos + 1, insertion);
            }

            return source;
        }

        private static string ExtractDeclarationPrefix(string src, int minIdx, int matchStart)
        {
            int i = matchStart - 1;
            while (i >= minIdx)
            {
                char c = src[i];
                if (c == ';' || c == '{' || c == '}' || c == ']')
                    break;
                i--;
            }
            int start = i + 1;
            return start < matchStart ? src.Substring(start, matchStart - start) : "";
        }

        /// <summary>
        /// Evaluates #if / #elif / #else / #endif directives up to targetIndex using UdonSharp runtime defines
        /// (COMPILER_UDONSHARP = true, UNITY_EDITOR = false). Unknown symbols fail closed (false) so we never
        /// silently inject into a branch that may be stripped from VRChat builds.
        /// </summary>
        private static bool IsActiveInUdonSharpBuild(string src, int targetIndex)
        {
            // Each stack frame: (parentActive, branchTaken, currentActive)
            var stack = new Stack<(bool parentActive, bool branchTaken, bool currentActive)>();
            bool currentActive = true;

            int pos = 0;
            while (pos < targetIndex && pos < src.Length)
            {
                int lineEnd = src.IndexOf('\n', pos);
                if (lineEnd < 0 || lineEnd > targetIndex) lineEnd = targetIndex;
                string line = src.Substring(pos, lineEnd - pos).Trim();
                pos = lineEnd + 1;

                if (line.Length == 0 || line[0] != '#') continue;

                // Strip trailing // comment on directive line
                int commentIdx = line.IndexOf("//", StringComparison.Ordinal);
                if (commentIdx >= 0) line = line.Substring(0, commentIdx).Trim();

                if (line.StartsWith("#if", StringComparison.Ordinal) && (line.Length == 3 || char.IsWhiteSpace(line[3])))
                {
                    string expr = line.Substring(3).Trim();
                    bool cond = EvaluateUdonSharpPreprocessorExpr(expr);
                    bool nextActive = currentActive && cond;
                    stack.Push((currentActive, cond, nextActive));
                    currentActive = nextActive;
                }
                else if (line.StartsWith("#elif", StringComparison.Ordinal) && (line.Length == 5 || char.IsWhiteSpace(line[5])))
                {
                    if (stack.Count == 0) continue;
                    var top = stack.Pop();
                    string expr = line.Substring(5).Trim();
                    bool cond = !top.branchTaken && EvaluateUdonSharpPreprocessorExpr(expr);
                    bool nextActive = top.parentActive && cond;
                    stack.Push((top.parentActive, top.branchTaken || cond, nextActive));
                    currentActive = nextActive;
                }
                else if (line.StartsWith("#else", StringComparison.Ordinal) && (line.Length == 5 || char.IsWhiteSpace(line[5])))
                {
                    if (stack.Count == 0) continue;
                    var top = stack.Pop();
                    bool nextActive = top.parentActive && !top.branchTaken;
                    stack.Push((top.parentActive, true, nextActive));
                    currentActive = nextActive;
                }
                else if (line.StartsWith("#endif", StringComparison.Ordinal) && (line.Length == 6 || char.IsWhiteSpace(line[6])))
                {
                    if (stack.Count == 0) continue;
                    var top = stack.Pop();
                    currentActive = top.parentActive;
                }
            }

            return currentActive;
        }

        private static bool EvaluateUdonSharpPreprocessorExpr(string expr)
        {
            if (string.IsNullOrWhiteSpace(expr)) return false;
            int idx = 0;
            bool val = ParsePreprocOr(expr, ref idx);
            return val;
        }

        private static bool ParsePreprocOr(string s, ref int i)
        {
            bool left = ParsePreprocAnd(s, ref i);
            while (true)
            {
                SkipWs(s, ref i);
                if (i + 1 < s.Length && s[i] == '|' && s[i + 1] == '|')
                {
                    i += 2;
                    bool right = ParsePreprocAnd(s, ref i);
                    left = left || right;
                }
                else break;
            }
            return left;
        }

        private static bool ParsePreprocAnd(string s, ref int i)
        {
            bool left = ParsePreprocUnary(s, ref i);
            while (true)
            {
                SkipWs(s, ref i);
                if (i + 1 < s.Length && s[i] == '&' && s[i + 1] == '&')
                {
                    i += 2;
                    bool right = ParsePreprocUnary(s, ref i);
                    left = left && right;
                }
                else break;
            }
            return left;
        }

        private static bool ParsePreprocUnary(string s, ref int i)
        {
            SkipWs(s, ref i);
            if (i < s.Length && s[i] == '!')
            {
                i++;
                return !ParsePreprocUnary(s, ref i);
            }
            if (i < s.Length && s[i] == '(')
            {
                i++;
                bool inner = ParsePreprocOr(s, ref i);
                SkipWs(s, ref i);
                if (i < s.Length && s[i] == ')') i++;
                return inner;
            }
            int start = i;
            while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '_')) i++;
            string sym = s.Substring(start, i - start);
            if (sym == "true" || sym == "COMPILER_UDONSHARP" || sym == "UDONSHARP" || sym == "UDON" || sym == "VRC_SDK_VRCSDK3")
                return true;
            // UNITY_EDITOR, false, or any unknown symbol -> false (fail-closed)
            return false;
        }

        private static void SkipWs(string s, ref int i)
        {
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        }

        private static string DetectChildIndent(string source, int bracePos)
        {
            // Find indentation of the line containing bracePos
            int lineStart = bracePos;
            while (lineStart > 0 && source[lineStart - 1] != '\n') lineStart--;
            int i = lineStart;
            while (i < source.Length && (source[i] == ' ' || source[i] == '\t')) i++;
            string baseIndent = source.Substring(lineStart, i - lineStart);
            return baseIndent + "    ";
        }

        private static bool IsInsideCommentOrString(string src, int targetIndex)
        {
            bool inLineComment = false;
            bool inBlockComment = false;
            bool inString = false;
            bool inVerbatimString = false;
            bool inChar = false;

            for (int i = 0; i < targetIndex && i < src.Length; i++)
            {
                char c = src[i];
                char next = i + 1 < src.Length ? src[i + 1] : '\0';

                if (inLineComment)
                {
                    if (c == '\n') inLineComment = false;
                    continue;
                }
                if (inBlockComment)
                {
                    if (c == '*' && next == '/') { inBlockComment = false; i++; }
                    continue;
                }
                if (inVerbatimString)
                {
                    if (c == '"')
                    {
                        if (next == '"') { i++; }
                        else inVerbatimString = false;
                    }
                    continue;
                }
                if (inString)
                {
                    if (c == '\\') { i++; continue; }
                    if (c == '"') inString = false;
                    continue;
                }
                if (inChar)
                {
                    if (c == '\\') { i++; continue; }
                    if (c == '\'') inChar = false;
                    continue;
                }

                if (c == '/' && next == '/') { inLineComment = true; i++; continue; }
                if (c == '/' && next == '*') { inBlockComment = true; i++; continue; }
                if (c == '@' && next == '$' && i + 2 < src.Length && src[i + 2] == '"') { inVerbatimString = true; i += 2; continue; }
                if (c == '@' && next == '"') { inVerbatimString = true; i++; continue; }
                if (c == '"') { inString = true; continue; }
                if (c == '\'') { inChar = true; continue; }
            }

            return inLineComment || inBlockComment || inString || inVerbatimString || inChar;
        }

        private static int GetBraceDepthAt(string src, int classOpenBrace, int targetIndex)
        {
            int depth = 0;
            bool inLineComment = false, inBlockComment = false, inString = false, inVerbatimString = false, inChar = false;
            for (int i = classOpenBrace; i < targetIndex && i < src.Length; i++)
            {
                char c = src[i];
                char next = i + 1 < src.Length ? src[i + 1] : '\0';
                if (inLineComment) { if (c == '\n') inLineComment = false; continue; }
                if (inBlockComment) { if (c == '*' && next == '/') { inBlockComment = false; i++; } continue; }
                if (inVerbatimString) { if (c == '"') { if (next == '"') i++; else inVerbatimString = false; } continue; }
                if (inString) { if (c == '\\') { i++; continue; } if (c == '"') inString = false; continue; }
                if (inChar) { if (c == '\\') { i++; continue; } if (c == '\'') inChar = false; continue; }

                if (c == '/' && next == '/') { inLineComment = true; i++; continue; }
                if (c == '/' && next == '*') { inBlockComment = true; i++; continue; }
                if (c == '@' && next == '$' && i + 2 < src.Length && src[i + 2] == '"') { inVerbatimString = true; i += 2; continue; }
                if (c == '@' && next == '"') { inVerbatimString = true; i++; continue; }
                if (c == '"') { inString = true; continue; }
                if (c == '\'') { inChar = true; continue; }

                if (c == '{') depth++;
                else if (c == '}') depth--;
            }
            return depth;
        }

        private static bool HasUnmarkedIdentifierInRange(string src, int start, int end, string identifier)
        {
            var rx = new Regex(@"\b" + Regex.Escape(identifier) + @"\b");
            Match m = rx.Match(src, start, Math.Max(0, end - start));
            while (m.Success)
            {
                if (!IsInsideCommentOrString(src, m.Index))
                    return true;
                m = m.NextMatch();
            }
            return false;
        }

        private static bool DelimiterBalanceMatches(string before, string after)
        {
            CountDelimiters(before, out int b1, out int p1, out int s1);
            CountDelimiters(after, out int b2, out int p2, out int s2);
            return b1 == b2 && p1 == p2 && s1 == s2;
        }

        private static void CountDelimiters(string src, out int braces, out int parens, out int brackets)
        {
            braces = 0; parens = 0; brackets = 0;
            bool inLineComment = false, inBlockComment = false, inString = false, inVerbatimString = false, inChar = false;
            for (int i = 0; i < src.Length; i++)
            {
                char c = src[i];
                char next = i + 1 < src.Length ? src[i + 1] : '\0';
                if (inLineComment) { if (c == '\n') inLineComment = false; continue; }
                if (inBlockComment) { if (c == '*' && next == '/') { inBlockComment = false; i++; } continue; }
                if (inVerbatimString) { if (c == '"') { if (next == '"') i++; else inVerbatimString = false; } continue; }
                if (inString) { if (c == '\\') { i++; continue; } if (c == '"') inString = false; continue; }
                if (inChar) { if (c == '\\') { i++; continue; } if (c == '\'') inChar = false; continue; }

                if (c == '/' && next == '/') { inLineComment = true; i++; continue; }
                if (c == '/' && next == '*') { inBlockComment = true; i++; continue; }
                if (c == '@' && next == '$' && i + 2 < src.Length && src[i + 2] == '"') { inVerbatimString = true; i += 2; continue; }
                if (c == '@' && next == '"') { inVerbatimString = true; i++; continue; }
                if (c == '"') { inString = true; continue; }
                if (c == '\'') { inChar = true; continue; }

                if (c == '{') braces++;
                else if (c == '}') braces--;
                else if (c == '(') parens++;
                else if (c == ')') parens--;
                else if (c == '[') brackets++;
                else if (c == ']') brackets--;
            }
        }

        public static Dictionary<string, string> ParseBoundMethodsInSource(string source)
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(source) || (!source.Contains(BindMarkerPrefix) && !source.Contains(InlineBindStartPrefix))) return map;

            // Find each exact generated bind statement + marker (ignoring markers inside strings or user comments)
            var markerRegex = new Regex(
                @"(?:/\* \[AvatarVerify:Bind:([A-Za-z0-9_]+)\] \*/ if \(" + Regex.Escape(FieldName) + @" != null\) " + Regex.Escape(FieldName) + @"\.SendCustomEvent\(""\1""\); /\* \[/AvatarVerify\] \*/|if \(" + Regex.Escape(FieldName) + @" != null\) " + Regex.Escape(FieldName) + @"\.SendCustomEvent\(""([A-Za-z0-9_]+)""\); // \[AvatarVerify:Bind:\2\])");
            string gap = @"(?:\s|//[^\r\n]*|/\*[\s\S]*?\*/)*";
            var methodRegex = new Regex(
                @"(?<![A-Za-z0-9_])(?:(?:public|private|protected|internal)\s+)?(?:(?:override|virtual|new|sealed)\s+)*void\s+([A-Za-z_][A-Za-z0-9_]*)\s*\(\s*\)" + gap + @"\{",
                RegexOptions.Multiline);

            MatchCollection methods = methodRegex.Matches(source);
            foreach (Match m in markerRegex.Matches(source))
            {
                if (IsInsideCommentOrString(source, m.Index)) continue;
                string scannerEv = !string.IsNullOrEmpty(m.Groups[1].Value) ? m.Groups[1].Value : m.Groups[2].Value;
                int markerIdx = m.Index;
                string enclosingMethod = null;
                int bestStart = -1;
                for (int i = 0; i < methods.Count; i++)
                {
                    Match mm = methods[i];
                    if (mm.Index < markerIdx && mm.Index > bestStart && !IsInsideCommentOrString(source, mm.Index))
                    {
                        bestStart = mm.Index;
                        enclosingMethod = mm.Groups[1].Value;
                    }
                }
                if (!string.IsNullOrEmpty(enclosingMethod))
                    map[scannerEv] = enclosingMethod;
            }
            return map;
        }

        private static bool IsScannerFieldLinkedOrPending(UdonBehaviour listener, UdonBehaviour scannerUdon)
        {
            if (listener == null || scannerUdon == null) return false;

            // Check Udon publicVariables directly
            if (listener.publicVariables != null && listener.publicVariables.TryGetVariableValue(FieldName, out object val))
            {
                if (ReferenceEquals(val, scannerUdon)) return true;
            }

            // Check proxy field via reflection
            UdonSharpBehaviour proxy = UdonSharpEditorUtility.GetProxyBehaviour(listener);
            if (proxy != null)
            {
                var fi = proxy.GetType().GetField(FieldName);
                if (fi != null && ReferenceEquals(fi.GetValue(proxy), scannerUdon))
                    return true;
            }

            // Check pending queue (e.g. while waiting for Unity domain reload)
            string targetId = GlobalObjectId.GetGlobalObjectIdSlow(listener).ToString();
            string scannerId = GlobalObjectId.GetGlobalObjectIdSlow(scannerUdon).ToString();
            PendingLinkList pending = LoadPendingLinks();
            if (pending != null && pending.items != null)
            {
                for (int i = 0; i < pending.items.Count; i++)
                {
                    var item = pending.items[i];
                    if (!item.clear && item.targetGlobalId == targetId && item.scannerGlobalId == scannerId)
                        return true;
                }
            }
            return false;
        }

        private static bool TryAssignScannerFieldImmediate(UdonBehaviour listener, UdonBehaviour scannerUdon)
        {
            if (listener == null || scannerUdon == null) return false;
            bool assigned = false;

            UdonSharpBehaviour proxy = UdonSharpEditorUtility.GetProxyBehaviour(listener);
            if (proxy != null)
            {
                var fi = proxy.GetType().GetField(FieldName);
                if (fi != null && fi.FieldType.IsAssignableFrom(typeof(UdonBehaviour)))
                {
                    Undo.RecordObject(proxy, "Link Avatar Verify Scanner");
                    fi.SetValue(proxy, scannerUdon);
                    EditorUtility.SetDirty(proxy);
                    UdonSharpEditorUtility.CopyProxyToUdon(proxy);
                    assigned = true;
                }
            }

            if (listener.publicVariables != null && listener.publicVariables.VariableSymbols != null)
            {
                foreach (string sym in listener.publicVariables.VariableSymbols)
                {
                    if (sym == FieldName)
                    {
                        Undo.RecordObject(listener, "Link Avatar Verify Scanner");
                        listener.publicVariables.TrySetVariableValue(FieldName, scannerUdon);
                        EditorUtility.SetDirty(listener);
                        assigned = true;
                        break;
                    }
                }
            }

            return assigned;
        }

        private static void ClearScannerField(UdonBehaviour listener, UdonBehaviour scannerUdon)
        {
            if (listener == null) return;

            UdonSharpBehaviour proxy = UdonSharpEditorUtility.GetProxyBehaviour(listener);
            if (proxy != null)
            {
                var fi = proxy.GetType().GetField(FieldName);
                if (fi != null && ReferenceEquals(fi.GetValue(proxy), scannerUdon))
                {
                    Undo.RecordObject(proxy, "Unlink Avatar Verify Scanner");
                    fi.SetValue(proxy, null);
                    EditorUtility.SetDirty(proxy);
                    UdonSharpEditorUtility.CopyProxyToUdon(proxy);
                }
            }

            if (listener.publicVariables != null && listener.publicVariables.TryGetVariableValue(FieldName, out object val)
                && ReferenceEquals(val, scannerUdon))
            {
                Undo.RecordObject(listener, "Unlink Avatar Verify Scanner");
                listener.publicVariables.TrySetVariableValue(FieldName, (UdonBehaviour)null);
                EditorUtility.SetDirty(listener);
            }
        }

        private static void SavePendingLinks(List<PendingLinkEntry> entries)
        {
            PendingLinkList list = LoadPendingLinks() ?? new PendingLinkList();
            if (list.items == null) list.items = new List<PendingLinkEntry>();
            foreach (var e in entries)
            {
                list.items.RemoveAll(x => x.targetGlobalId == e.targetGlobalId && x.scannerGlobalId == e.scannerGlobalId);
                list.items.Add(e);
            }
            SessionState.SetString(PendingLinksKey, JsonUtility.ToJson(list));
        }

        private static PendingLinkList LoadPendingLinks()
        {
            string json = SessionState.GetString(PendingLinksKey, "");
            if (string.IsNullOrEmpty(json)) return null;
            try { return JsonUtility.FromJson<PendingLinkList>(json); }
            catch { return null; }
        }

        private static void ProcessPendingLinks()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += ProcessPendingLinks;
                return;
            }

            PendingLinkList list = LoadPendingLinks();
            if (list == null || list.items == null || list.items.Count == 0) return;

            var remaining = new List<PendingLinkEntry>();
            for (int i = 0; i < list.items.Count; i++)
            {
                var item = list.items[i];
                if (!GlobalObjectId.TryParse(item.targetGlobalId, out GlobalObjectId tid)
                    || !GlobalObjectId.TryParse(item.scannerGlobalId, out GlobalObjectId sid))
                    continue;

                var targetObj = GlobalObjectId.GlobalObjectIdentifierToObjectSlow(tid) as UdonBehaviour;
                var scannerObj = GlobalObjectId.GlobalObjectIdentifierToObjectSlow(sid) as UdonBehaviour;
                if (targetObj == null || scannerObj == null) continue;

                if (item.clear)
                {
                    ClearScannerField(targetObj, scannerObj);
                }
                else
                {
                    TryAssignScannerFieldImmediate(targetObj, scannerObj);
                }
            }

            if (remaining.Count == 0)
                SessionState.EraseString(PendingLinksKey);
            else
                SessionState.SetString(PendingLinksKey, JsonUtility.ToJson(new PendingLinkList { items = remaining }));
        }

        // ---- Udon Graph fallback: UI Button onClick wiring ----

        private static void ReadButtonBindings(UdonBehaviour listener, UdonBehaviour scannerUdon, ref ControlEventBindings result)
        {
            Button[] buttons = Resources.FindObjectsOfTypeAll<Button>();
            for (int b = 0; b < buttons.Length; b++)
            {
                Button btn = buttons[b];
                if (btn == null || !btn.gameObject.scene.IsValid()) continue;

                var listenerEvents = new List<string>();
                var scannerEvents = new List<string>();
                int count = btn.onClick.GetPersistentEventCount();
                for (int k = 0; k < count; k++)
                {
                    UnityEngine.Object target = btn.onClick.GetPersistentTarget(k);
                    string method = btn.onClick.GetPersistentMethodName(k);
                    if (method != "SendCustomEvent") continue;
                    string arg = GetPersistentStringArg(btn, k);
                    if (string.IsNullOrEmpty(arg)) continue;
                    if (target == listener) listenerEvents.Add(arg);
                    else if (target == scannerUdon) scannerEvents.Add(arg);
                }

                if (listenerEvents.Count > 0 && scannerEvents.Count > 0)
                {
                    foreach (string scEv in scannerEvents)
                    {
                        if (Array.IndexOf(AllScannerControlEvents, scEv) >= 0)
                            result.SetForScannerEvent(scEv, listenerEvents[0]);
                    }
                }
            }
        }

        private static int SyncButtonBindings(
            UdonBehaviour listener,
            UdonBehaviour scannerUdon,
            ControlEventBindings desired,
            List<string> warnings)
        {
            int updated = 0;
            Button[] buttons = Resources.FindObjectsOfTypeAll<Button>();
            var matchedScannerEvents = new HashSet<string>(StringComparer.Ordinal);

            for (int b = 0; b < buttons.Length; b++)
            {
                Button btn = buttons[b];
                if (btn == null || !btn.gameObject.scene.IsValid()) continue;

                var listenerEvents = new HashSet<string>(StringComparer.Ordinal);
                int count = btn.onClick.GetPersistentEventCount();
                for (int k = 0; k < count; k++)
                {
                    if (btn.onClick.GetPersistentTarget(k) == listener
                        && btn.onClick.GetPersistentMethodName(k) == "SendCustomEvent")
                    {
                        string arg = GetPersistentStringArg(btn, k);
                        if (!string.IsNullOrEmpty(arg)) listenerEvents.Add(arg);
                    }
                }

                if (listenerEvents.Count == 0) continue;

                bool btnChanged = false;
                // Remove old AvatarVerify scanner control listeners on this button
                for (int k = btn.onClick.GetPersistentEventCount() - 1; k >= 0; k--)
                {
                    if (btn.onClick.GetPersistentTarget(k) == scannerUdon
                        && btn.onClick.GetPersistentMethodName(k) == "SendCustomEvent")
                    {
                        string arg = GetPersistentStringArg(btn, k);
                        if (Array.IndexOf(AllScannerControlEvents, arg) >= 0)
                        {
                            Undo.RecordObject(btn, "Update Avatar Verify Button Link");
                            UnityEventTools.RemovePersistentListener(btn.onClick, k);
                            btnChanged = true;
                        }
                    }
                }

                // Add desired scanner control listeners whose user event matches this button
                foreach (string scEv in AllScannerControlEvents)
                {
                    string userEv = desired.GetForScannerEvent(scEv);
                    if (ControlEventBindings.IsActive(userEv) && listenerEvents.Contains(userEv.Trim()))
                    {
                        Undo.RecordObject(btn, "Link Avatar Verify Button");
                        UnityAction<string> action = scannerUdon.SendCustomEvent;
                        UnityEventTools.AddStringPersistentListener(btn.onClick, action, scEv);
                        matchedScannerEvents.Add(scEv);
                        btnChanged = true;
                    }
                }

                if (btnChanged)
                {
                    EditorUtility.SetDirty(btn);
                    updated++;
                }
            }

            foreach (string scEv in AllScannerControlEvents)
            {
                string userEv = desired.GetForScannerEvent(scEv);
                if (ControlEventBindings.IsActive(userEv) && !matchedScannerEvents.Contains(scEv))
                {
                    warnings?.Add($"Udon Graph '{listener.gameObject.name}': no UI Button calls '{userEv}'. Add SendCustomEvent(\"{scEv}\") to Scanner in your Graph.");
                }
            }

            return updated;
        }

        private static string GetPersistentStringArg(Button btn, int index)
        {
            var so = new SerializedObject(btn);
            SerializedProperty calls = so.FindProperty("m_OnClick.m_PersistentCalls.m_Calls");
            if (calls == null || index < 0 || index >= calls.arraySize) return "";
            SerializedProperty argProp = calls.GetArrayElementAtIndex(index).FindPropertyRelative("m_Arguments.m_StringArgument");
            return argProp != null ? (argProp.stringValue ?? "") : "";
        }
    }

    /// <summary>
    /// Guards AvatarVerifyScanner.systemEnabled ("Enable on Startup") so a world cannot be left
    /// permanently paused with no way to turn checking back on.
    /// </summary>
    public static class AvatarVerifyStartupGuard
    {
        private const double ManualScanCacheTtlSeconds = 3.0d;
        private static double manualScanCacheUntil = -1d;
        private static bool cachedManualCallFound = false;
        private static string cachedManualCallScript = "";

        public static void InvalidateCache()
        {
            manualScanCacheUntil = -1d;
        }

        public static bool HasTurnOnPath(AvatarVerifyScanner scanner, out string sourceSummary, bool forceFreshScan = false)
        {
            sourceSummary = "";
            if (scanner == null) return false;

            // 1. Verified applied Linker bindings (Toggle Checking or Turn Checking On)
            //    and 2. Legacy bool Turn On variable on any non-null listener.
            UdonBehaviour[] listeners = scanner.eventListeners;
            if (listeners != null)
            {
                for (int i = 0; i < listeners.Length; i++)
                {
                    UdonBehaviour listener = listeners[i];
                    if (listener == null) continue;

                    var bindings = AvatarVerifyEventLinker.ReadBindings(listener, scanner);
                    if (AvatarVerifyEventLinker.ControlEventBindings.IsActive(bindings.toggleEvent))
                    {
                        sourceSummary = $"Toggle Checking ({listener.gameObject.name})";
                        return true;
                    }
                    if (AvatarVerifyEventLinker.ControlEventBindings.IsActive(bindings.systemOnEvent))
                    {
                        sourceSummary = $"Turn Checking On ({listener.gameObject.name})";
                        return true;
                    }

                    if (scanner.listenerSystemOnVar != null && i < scanner.listenerSystemOnVar.Length)
                    {
                        string legacyVar = (scanner.listenerSystemOnVar[i] ?? "").Trim();
                        if (!string.IsNullOrEmpty(legacyVar) && legacyVar != AvatarVerifyEventCatalog.None)
                        {
                            sourceSummary = $"Turn On (legacy on {listener.gameObject.name})";
                            return true;
                        }
                    }
                }
            }

            // 3. Direct manual script call under Assets/ (excluding AvatarVerify internal scripts and Editor folders)
            if (HasManualTurnOnScriptCall(forceFreshScan, out string scriptName))
            {
                sourceSummary = $"Manual script call ({scriptName})";
                return true;
            }

            return false;
        }

        public static bool EnsureStartupSafe(AvatarVerifyScanner scanner, string triggerLabel, out string message, bool recordUndo = true)
        {
            message = "";
            if (scanner == null || scanner.systemEnabled) return false;

            if (HasTurnOnPath(scanner, out _, forceFreshScan: true))
                return false;

            if (recordUndo)
                Undo.RecordObject(scanner, "Restore Avatar Verify Enable on Startup");

            scanner.systemEnabled = true;
            EditorUtility.SetDirty(scanner);
            UdonSharpEditorUtility.CopyProxyToUdon(scanner);

            message = "Enable on Startup was automatically turned back On because no Toggle or Turn On control is linked.";
            Debug.LogWarning($"[AvatarVerify] {message} ({triggerLabel})");
            return true;
        }

        public static int EnsureAllSceneScannersSafe(string triggerLabel, bool recordUndo = true)
        {
            var scanners = UnityEngine.Object.FindObjectsOfType<AvatarVerifyScanner>(true);
            int recovered = 0;
            for (int i = 0; i < scanners.Length; i++)
            {
                if (EnsureStartupSafe(scanners[i], triggerLabel, out _, recordUndo))
                    recovered++;
            }
            return recovered;
        }

        private static bool HasManualTurnOnScriptCall(bool forceFreshScan, out string scriptName)
        {
            double now = EditorApplication.timeSinceStartup;
            if (!forceFreshScan && now < manualScanCacheUntil)
            {
                scriptName = cachedManualCallScript;
                return cachedManualCallFound;
            }

            cachedManualCallFound = false;
            cachedManualCallScript = "";
            manualScanCacheUntil = now + ManualScanCacheTtlSeconds;

            try
            {
                string assetsRoot = Application.dataPath;
                if (string.IsNullOrEmpty(assetsRoot) || !Directory.Exists(assetsRoot))
                {
                    scriptName = "";
                    return false;
                }

                string[] csFiles = Directory.GetFiles(assetsRoot, "*.cs", SearchOption.AllDirectories);
                for (int i = 0; i < csFiles.Length; i++)
                {
                    string file = csFiles[i];
                    string norm = file.Replace('\\', '/');

                    // Skip AvatarVerify's own scripts and any Editor-only scripts
                    if (norm.IndexOf("/projectG/AvatarVerify/", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    if (norm.IndexOf("/Editor/", StringComparison.OrdinalIgnoreCase) >= 0) continue;

                    string content;
                    try { content = File.ReadAllText(file); }
                    catch { continue; }

                    if (content.IndexOf("AvatarVerifySystemOn", StringComparison.Ordinal) < 0 &&
                        content.IndexOf("AvatarVerifySystemToggle", StringComparison.Ordinal) < 0)
                    {
                        continue;
                    }

                    string[] lines = content.Split('\n');
                    for (int li = 0; li < lines.Length; li++)
                    {
                        string line = lines[li];
                        // Ignore linker-injected lines (already verified via ReadBindings)
                        if (line.IndexOf("[AvatarVerify:Bind:", StringComparison.Ordinal) >= 0) continue;
                        string trimmed = line.TrimStart();
                        if (trimmed.StartsWith("//")) continue;

                        if (line.IndexOf("\"AvatarVerifySystemOn\"", StringComparison.Ordinal) >= 0 ||
                            line.IndexOf("\"AvatarVerifySystemToggle\"", StringComparison.Ordinal) >= 0 ||
                            line.IndexOf(".AvatarVerifySystemOn(", StringComparison.Ordinal) >= 0 ||
                            line.IndexOf(".AvatarVerifySystemToggle(", StringComparison.Ordinal) >= 0)
                        {
                            cachedManualCallFound = true;
                            cachedManualCallScript = Path.GetFileName(file);
                            scriptName = cachedManualCallScript;
                            return true;
                        }
                    }
                }
            }
            catch
            {
                // Fail safe: if scan fails, treat as no manual call found
            }

            scriptName = "";
            return false;
        }
    }
}
#endif
