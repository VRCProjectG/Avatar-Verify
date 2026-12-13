#if UNITY_EDITOR
using System;
using System.Globalization;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Networking;

namespace ProjectG.AvatarVerify
{
    internal static class AvatarVerifyWorldLimitsSync
    {
        private const string LimitsEndpointUrl = "https://projectg-vrc.com/api/v1/world-limits";
        private const string WorldTokenPrefPrefix = "ProjectG.AvatarVerify.WorldSyncToken.";
        private const float MaxVramLimitMb = 1000000000f;
        private static UnityWebRequest activeRequest;
        private static string lastStatus = "";

        public static string LastStatus => lastStatus;
        public static bool IsBusy => activeRequest != null;

        public static string GetStoredWorldToken(string blueprintId)
        {
            if (!ProjectGAvatarVerifySetup.IsValidBlueprintId(blueprintId)) return "";
            string key = WorldTokenPrefPrefix + blueprintId.Trim().ToLowerInvariant();
            return (EditorPrefs.GetString(key, "") ?? "").Trim();
        }

        public static bool HasStoredWorldToken(string blueprintId)
        {
            return !string.IsNullOrEmpty(GetStoredWorldToken(blueprintId));
        }

        public static string GetMaskedWorldToken(string blueprintId)
        {
            string tok = GetStoredWorldToken(blueprintId);
            if (string.IsNullOrEmpty(tok)) return "";
            if (tok.Length <= 8) return "••••••••";
            return tok.Substring(0, 8) + "••••";
        }

        public static void SetStoredWorldToken(string blueprintId, string token)
        {
            if (!ProjectGAvatarVerifySetup.IsValidBlueprintId(blueprintId)) return;
            string key = WorldTokenPrefPrefix + blueprintId.Trim().ToLowerInvariant();
            string trimmed = (token ?? "").Trim();
            if (string.IsNullOrEmpty(trimmed))
                EditorPrefs.DeleteKey(key);
            else
                EditorPrefs.SetString(key, trimmed);
        }

        public static void TrySyncAfterUpload(string blueprintId)
        {
            if (!ProjectGAvatarVerifySetup.IsValidBlueprintId(blueprintId)) return;
            var scanner = UnityEngine.Object.FindObjectOfType<AvatarVerifyScanner>();
            var uploader = UnityEngine.Object.FindObjectOfType<AvatarVerifyUploader>();
            if (scanner == null || uploader == null || !uploader.uploadEnabled) return;
            SyncLimitsToWeb(blueprintId, scanner, uploader, requireUploadEnabled: true);
        }

        public static void SyncLimitsToWeb(
            string blueprintId,
            AvatarVerifyScanner scanner,
            AvatarVerifyUploader uploader,
            bool requireUploadEnabled = true)
        {
            if (activeRequest != null) return;
            if (!ProjectGAvatarVerifySetup.IsValidBlueprintId(blueprintId))
            {
                lastStatus = "<color=#FBBF24>Invalid Blueprint ID — cannot sync world limits.</color>";
                RepaintPanels();
                return;
            }
            if (scanner == null)
            {
                lastStatus = "<color=#FBBF24>AvatarVerifyScanner not found in scene.</color>";
                RepaintPanels();
                return;
            }
            if (requireUploadEnabled && (uploader == null || !uploader.uploadEnabled))
            {
                lastStatus = "<color=#8E8E98>Analytics is Off — world limits not synced.</color>";
                RepaintPanels();
                return;
            }

            float rawVram = scanner.verifyVramLimitMB;
            float safeVram = (float.IsNaN(rawVram) || float.IsInfinity(rawVram) || rawVram <= 0f)
                ? 0f
                : Math.Min(rawVram, MaxVramLimitMb);
            string invVram = safeVram.ToString("0.###", CultureInfo.InvariantCulture);
            string pkgVer = EscapeJson(AvatarVerifyVersion.Current);
            string normalizedWid = blueprintId.Trim().ToLowerInvariant();
            string wid = EscapeJson(normalizedWid);

            string json = "{"
                + "\"world_id\":\"" + wid + "\","
                + "\"check_triangles\":" + (scanner.checkTriangles ? "true" : "false") + ","
                + "\"max_triangles\":" + Math.Max(0, scanner.limit) + ","
                + "\"check_materials\":" + (scanner.checkMaterials ? "true" : "false") + ","
                + "\"max_materials\":" + Math.Max(0, scanner.verifyMaterialLimit) + ","
                + "\"check_vram\":" + (scanner.checkVram ? "true" : "false") + ","
                + "\"max_vram_mb\":" + invVram + ","
                + "\"limit_includes_particles\":" + (scanner.limitIncludesParticles ? "true" : "false") + ","
                + "\"system_enabled\":" + (scanner.systemEnabled ? "true" : "false") + ","
                + "\"package_version\":\"" + pkgVer + "\""
                + "}";

            byte[] body = Encoding.UTF8.GetBytes(json);
            var req = new UnityWebRequest(LimitsEndpointUrl, UnityWebRequest.kHttpVerbPOST);
            req.uploadHandler = new UploadHandlerRaw(body);
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");
            string worldToken = GetStoredWorldToken(normalizedWid);
            if (!string.IsNullOrEmpty(worldToken))
            {
                req.SetRequestHeader("X-World-Token", worldToken);
            }
            req.timeout = 10;

            activeRequest = req;
            lastStatus = "<color=#8E8E98>Syncing world limits...</color>";
            req.SendWebRequest();
            EditorApplication.update += Poll;
            RepaintPanels();
        }

        private static void Poll()
        {
            if (activeRequest == null)
            {
                EditorApplication.update -= Poll;
                return;
            }
            if (!activeRequest.isDone) return;

            EditorApplication.update -= Poll;
            var req = activeRequest;
            activeRequest = null;

            try
            {
                if (req.result == UnityWebRequest.Result.Success)
                {
                    string stamp = DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
                    lastStatus = "<color=#34D399>● World limits synced</color> <color=#8E8E98>(" + stamp + ")</color>";
                }
                else
                {
                    string bodyText = req.downloadHandler != null ? req.downloadHandler.text : "";
                    string serverErr = ExtractJsonStringField(bodyText, "error");
                    string codeLabel = req.responseCode > 0 ? ("HTTP " + req.responseCode) : (req.error ?? "Network error");
                    string detail = !string.IsNullOrEmpty(serverErr)
                        ? (codeLabel + ": " + SanitizeRichText(serverErr))
                        : SanitizeRichText(req.error ?? codeLabel);
                    if (req.responseCode == 401 && (serverErr == "unauthorized_world_token" || serverErr == "world_auth_not_configured"))
                    {
                        detail += " — enter a valid World Sync Token";
                    }
                    lastStatus = "<color=#FBBF24>World limits sync failed:</color> <color=#A1A1AA>" + detail + "</color>";
                }
            }
            finally
            {
                req.Dispose();
                RepaintPanels();
            }
        }

        private static string EscapeJson(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }

        private static string SanitizeRichText(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("<", "(").Replace(">", ")");
        }

        private static string ExtractJsonStringField(string json, string fieldName)
        {
            if (string.IsNullOrEmpty(json) || string.IsNullOrEmpty(fieldName)) return "";
            string needle = "\"" + fieldName + "\"";
            int keyIdx = json.IndexOf(needle, StringComparison.Ordinal);
            if (keyIdx < 0) return "";
            int colonIdx = json.IndexOf(':', keyIdx + needle.Length);
            if (colonIdx < 0) return "";
            int startQuote = json.IndexOf('"', colonIdx + 1);
            if (startQuote < 0) return "";
            int endQuote = startQuote + 1;
            while (endQuote < json.Length)
            {
                if (json[endQuote] == '"' && json[endQuote - 1] != '\\') break;
                endQuote++;
            }
            if (endQuote >= json.Length) return "";
            string val = json.Substring(startQuote + 1, endQuote - startQuote - 1);
            return val.Length > 120 ? val.Substring(0, 120) : val;
        }

        private static void RepaintPanels()
        {
            foreach (var win in Resources.FindObjectsOfTypeAll<ProjectGAvatarVerifyControlPanel>())
                win.Repaint();
        }
    }
}
#endif
