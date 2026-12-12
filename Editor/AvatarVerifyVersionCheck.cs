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
        public const string Current = "0.1.0-dev";
    }

    [InitializeOnLoad]
    internal static class AvatarVerifyVersionPanel
    {
        private const string ManifestUrl = "https://projectg-vrc.com/api/avatar-verify/version";
        private const string VccPageUrl = "https://projectg-vrc.com/vcc";
        private static UnityWebRequest request;
        private static bool hasCheckedThisDomain;
        private static bool versionDiffers;
        private static string status = "<color=#8E8E98>Auto-checking published version...</color>";

        [Serializable] private sealed class Manifest { public string version; }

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
                    Check();
                }
            }
            AvatarVerifyGui.DrawCardNote(status);
            if (versionDiffers)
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
                    status = "<color=#FBBF24>Version check unavailable:</color> <color=#A1A1AA>" + request.error + "</color>";
                else
                {
                    Manifest manifest = JsonUtility.FromJson<Manifest>(request.downloadHandler.text);
                    string latest = manifest != null ? manifest.version : null;
                    if (string.IsNullOrWhiteSpace(latest) || latest.Length > 80)
                    {
                        versionDiffers = false;
                        status = "<color=#FBBF24>Invalid version manifest.</color>";
                    }
                    else if (string.Equals(latest.Trim(), AvatarVerifyVersion.Current, StringComparison.Ordinal))
                    {
                        versionDiffers = false;
                        status = "<color=#34D399>● Up to date</color> <color=#A1A1AA>(Published: " + latest.Trim() + ")</color>";
                    }
                    else
                    {
                        versionDiffers = true;
                        status = "<color=#FBBF24>● Version differs</color> <color=#A1A1AA>— Installed: " + AvatarVerifyVersion.Current + " · Published: " + latest.Trim() + "</color>";
                    }
                }
            }
            catch (Exception) { status = "<color=#FBBF24>Invalid version manifest.</color>"; }
            finally { request.Dispose(); request = null; UnityEditorInternal.InternalEditorUtility.RepaintAllViews(); }
        }
    }
}
#endif
