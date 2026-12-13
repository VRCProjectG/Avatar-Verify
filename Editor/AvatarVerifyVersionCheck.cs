#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Networking;

namespace ProjectG.AvatarVerify
{
    // Set this when publishing a release. The initial value identifies a development build.
    internal static class AvatarVerifyVersion
    {
        public const string Current = "0.1.1";
    }

    [InitializeOnLoad]
    internal static class AvatarVerifyVersionPanel
    {
        private const string ManifestUrl = "https://projectg-vrc.com/api/avatar-verify/version";
        private const string VccPageUrl = "https://projectg-vrc.com/vcc/avatar-verify";
        private static UnityWebRequest request;
        private static bool hasCheckedThisDomain;
        private static bool hasUpdate;
        private static string latestVersion = "";
        private static string dismissedVersion = "";
        private static string status = "<color=#8E8E98>Auto-checking published version...</color>";

        [Serializable] private sealed class Manifest { public string version; }

        internal static bool HasUpdate => hasUpdate;
        internal static string LatestVersion => latestVersion;

        static AvatarVerifyVersionPanel()
        {
            EditorApplication.delayCall += () =>
            {
                if (!Application.isBatchMode && !EditorApplication.isPlayingOrWillChangePlaymode)
                    EnsureAutoChecked(force: false);
            };
        }

        internal static void EnsureAutoChecked(bool force = false)
        {
            if (request != null) return;
            if (!force && hasCheckedThisDomain) return;
            hasCheckedThisDomain = true;
            Check();
        }

        internal static void Draw()
        {
            EnsureAutoChecked(force: false);
            AvatarVerifyGui.BeginSubCard(enabled: true);
            using (new EditorGUI.DisabledScope(request != null))
            {
                if (AvatarVerifyGui.DrawActionRow("Avatar Verify " + AvatarVerifyVersion.Current,
                    "Auto-checked on reload & open", request != null ? "Checking..." : "Check"))
                {
                    hasCheckedThisDomain = true;
                    dismissedVersion = "";
                    Check();
                }
            }
            AvatarVerifyGui.DrawCardNote(status);
            if (hasUpdate)
            {
                GUILayout.Space(4f);
                EditorGUILayout.BeginHorizontal();
                GUILayout.FlexibleSpace();
                if (AvatarVerifyGui.RoundedButton("Update in VCC", 22f, primaryWhite: true, 120f))
                    Application.OpenURL(VccPageUrl);
                EditorGUILayout.EndHorizontal();
            }
            AvatarVerifyGui.EndSubCard();
        }

        internal static void DrawUpdateBannerIfNeeded()
        {
            EnsureAutoChecked(force: false);
            if (!hasUpdate || string.IsNullOrEmpty(latestVersion))
                return;
            if (string.Equals(dismissedVersion, latestVersion, StringComparison.Ordinal))
                return;

            AvatarVerifyGui.DrawSlimUpdateBanner(latestVersion, out bool updateClicked, out bool dismissClicked);
            if (updateClicked)
                Application.OpenURL(VccPageUrl);
            else if (dismissClicked)
            {
                dismissedVersion = latestVersion;
                UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
            }
            GUILayout.Space(8f);
        }

        private static void Check()
        {
            if (request != null) return;
            request = UnityWebRequest.Get(ManifestUrl);
            request.timeout = 15;
            request.redirectLimit = 0;
            request.SendWebRequest();
            status = "<color=#8E8E98>Checking published version...</color>";
            EditorApplication.update -= Poll;
            EditorApplication.update += Poll;
        }

        private static void Poll()
        {
            if (request == null || !request.isDone) return;
            EditorApplication.update -= Poll;
            try
            {
                if (request.result != UnityWebRequest.Result.Success)
                {
                    hasUpdate = false;
                    latestVersion = "";
                    status = "<color=#FBBF24>Version check unavailable:</color> <color=#A1A1AA>" + request.error + "</color>";
                }
                else
                {
                    Manifest manifest = JsonUtility.FromJson<Manifest>(request.downloadHandler.text);
                    string rawLatest = manifest != null ? manifest.version : null;
                    string trimmed = rawLatest != null ? rawLatest.Trim() : "";
                    if (string.IsNullOrWhiteSpace(trimmed) || trimmed.Length > 80)
                    {
                        hasUpdate = false;
                        latestVersion = "";
                        status = "<color=#FBBF24>Invalid version manifest.</color>";
                    }
                    else
                    {
                        latestVersion = trimmed;
                        int cmp = CompareSemVer(trimmed, AvatarVerifyVersion.Current);
                        if (cmp > 0)
                        {
                            hasUpdate = true;
                            status = "<color=#FBBF24>● Update available</color> <color=#A1A1AA>— Installed: " + AvatarVerifyVersion.Current + " · Latest: " + trimmed + "</color>";
                        }
                        else if (cmp == 0)
                        {
                            hasUpdate = false;
                            status = "<color=#34D399>● Up to date</color> <color=#A1A1AA>(Latest: " + trimmed + ")</color>";
                        }
                        else
                        {
                            hasUpdate = false;
                            status = "<color=#34D399>● Newer local build</color> <color=#A1A1AA>(Installed: " + AvatarVerifyVersion.Current + " · Published: " + trimmed + ")</color>";
                        }
                    }
                }
            }
            catch (Exception)
            {
                hasUpdate = false;
                latestVersion = "";
                status = "<color=#FBBF24>Invalid version manifest.</color>";
            }
            finally { request.Dispose(); request = null; UnityEditorInternal.InternalEditorUtility.RepaintAllViews(); }
        }

        // Returns > 0 if versionA is newer than versionB, 0 if equal, < 0 if older.
        internal static int CompareSemVer(string versionA, string versionB)
        {
            string a = (versionA ?? "").Trim();
            string b = (versionB ?? "").Trim();
            if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase))
                return 0;

            ParseSemVer(a, out int aMaj, out int aMin, out int aPat, out string aPre, out bool aOk);
            ParseSemVer(b, out int bMaj, out int bMin, out int bPat, out string bPre, out bool bOk);
            if (!aOk || !bOk)
                return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);

            if (aMaj != bMaj) return aMaj.CompareTo(bMaj);
            if (aMin != bMin) return aMin.CompareTo(bMin);
            if (aPat != bPat) return aPat.CompareTo(bPat);

            bool aHasPre = !string.IsNullOrEmpty(aPre);
            bool bHasPre = !string.IsNullOrEmpty(bPre);
            if (!aHasPre && !bHasPre) return 0;
            if (!aHasPre && bHasPre) return 1;  // stable > pre-release (e.g. 0.1.0 > 0.1.0-dev)
            if (aHasPre && !bHasPre) return -1; // pre-release < stable

            string[] aParts = aPre.Split('.');
            string[] bParts = bPre.Split('.');
            int count = Math.Max(aParts.Length, bParts.Length);
            for (int i = 0; i < count; i++)
            {
                if (i >= aParts.Length) return -1;
                if (i >= bParts.Length) return 1;
                bool aNumOk = int.TryParse(aParts[i], out int aNum);
                bool bNumOk = int.TryParse(bParts[i], out int bNum);
                if (aNumOk && bNumOk)
                {
                    if (aNum != bNum) return aNum.CompareTo(bNum);
                }
                else if (aNumOk != bNumOk)
                {
                    return aNumOk ? -1 : 1; // SemVer: numeric identifiers have lower precedence than non-numeric
                }
                else
                {
                    int c = string.Compare(aParts[i], bParts[i], StringComparison.OrdinalIgnoreCase);
                    if (c != 0) return c;
                }
            }
            return 0;
        }

        private static void ParseSemVer(string input, out int major, out int minor, out int patch, out string prerelease, out bool ok)
        {
            major = minor = patch = 0;
            prerelease = "";
            ok = false;
            if (string.IsNullOrWhiteSpace(input)) return;

            string s = input.Trim();
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase))
                s = s.Substring(1);

            int plusIdx = s.IndexOf('+');
            if (plusIdx >= 0) s = s.Substring(0, plusIdx);

            int dashIdx = s.IndexOf('-');
            if (dashIdx >= 0)
            {
                prerelease = s.Substring(dashIdx + 1);
                s = s.Substring(0, dashIdx);
            }

            string[] nums = s.Split('.');
            if (nums.Length < 2 || nums.Length > 3) return;
            if (!int.TryParse(nums[0], out major)) return;
            if (!int.TryParse(nums[1], out minor)) return;
            if (nums.Length == 3 && !int.TryParse(nums[2], out patch)) return;
            ok = true;
        }
    }
}
#endif
