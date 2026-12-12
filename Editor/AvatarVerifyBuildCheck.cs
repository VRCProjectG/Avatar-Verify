#if UDONSHARP
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;
using VRC.SDKBase;
using VRC.SDKBase.Editor.BuildPipeline;

namespace ProjectG.AvatarVerify
{
    /// <summary>
    /// Standalone build guard for projectG / Avatar Verify.
    /// Ensures AvatarVerifyUploader URLs match the scene's World Blueprint ID (wrld_...) when uploading is enabled.
    /// Build is allowed when the uploader is absent or disabled (e.g., first upload of a brand-new world).
    /// </summary>
    public class AvatarVerifyBuildCheck : IVRCSDKBuildRequestedCallback
    {
        public int callbackOrder => 1;

        private static readonly Regex AnyWorldId = new Regex(
            "wrld_[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}",
            RegexOptions.Compiled);

        public bool OnBuildRequested(VRCSDKRequestedBuildType requestedBuildType)
        {
            if (requestedBuildType != VRCSDKRequestedBuildType.Scene) return true;

            // Last-line guard: never build a scene with Enable on Startup = Off when no Turn On / Toggle path exists.
            ProjectG.AvatarVerify.EditorTools.AvatarVerifyStartupGuard.EnsureAllSceneScannersSafe("VRChat SDK Build", recordUndo: false);

            AvatarVerifyUploader uploader = Object.FindObjectOfType<AvatarVerifyUploader>();
            if (uploader == null)
            {
                AvatarVerifyUploadTracker.RecordBuildSnapshot();
                return true;
            }

            string problem = Check(uploader, out bool sending);
            if (!sending)
            {
                Debug.LogWarning("[projectG/AvatarVerify] AvatarVerifyUploader is off in this build: no visits, scans, or " +
                                 "names will be sent. Once the world has a Blueprint ID, open Tools > projectG > Avatar Verify " +
                                 "(Analytics & Reporting -> Edit -> Connect & Enable Analytics) and build again.");
                AvatarVerifyUploadTracker.RecordBuildSnapshot();
                return true;
            }
            if (problem == null)
            {
                AvatarVerifyUploadTracker.RecordBuildSnapshot();
                return true;
            }

            AvatarVerifyUploadTracker.ClearPendingBuildSnapshot();
            Debug.LogError("[projectG/AvatarVerify] Build stopped: " + problem);
            EditorUtility.DisplayDialog(
                "projectG / Avatar Verify — build stopped",
                problem + "\n\nFix: Open Tools > projectG > Avatar Verify → Analytics & Reporting → Edit → Connect & Enable Analytics, then build again. " +
                "To upload without sending data (e.g. a brand-new world), disable AvatarVerifyUploader first.",
                "OK");
            return false;
        }

        public static string Check(AvatarVerifyUploader uploader, out bool sending)
        {
            var backing = UdonSharpEditorUtility.GetBackingUdonBehaviour(uploader);
            bool componentOn = backing != null ? backing.enabled : uploader.enabled;
            bool hasUrls = uploader.packedUrls != null && uploader.packedUrls.Length > 0;
            sending = componentOn && uploader.uploadEnabled && hasUrls;
            if (!sending) return null;

            string bp = ProjectGAvatarVerifySetup.DetectSceneBlueprintId();
            if (!ProjectGAvatarVerifySetup.IsValidBlueprintId(bp))
                return "the uploader is on, but this scene has no valid World Blueprint ID (wrld_…) on PipelineManager.";
            bp = bp.Trim().ToLowerInvariant();

            var labels = new List<string>();
            var urls = new List<string>();
            AddAll(labels, urls, "scan", uploader.packedUrls);
            if (uploader.reportErrors) AddAll(labels, urls, "error", uploader.errorUrls);
            if (uploader.sendPlayerName || uploader.sendExactStats)
            {
                Add(labels, urls, "channel claim", uploader.chClaimUrl);
                AddAll(labels, urls, "channel byte", uploader.chByteUrls);
                AddAll(labels, urls, "channel status", uploader.chStatusUrls);
                AddAll(labels, urls, "channel reset", uploader.chResetUrls);
                AddAll(labels, urls, "channel done-stat", uploader.chDoneStatUrls);
                AddAll(labels, urls, "channel done-name", uploader.chDoneNameUrls);
                string shape = CheckChannelShape(uploader);
                if (shape != null) return shape;
            }
            if (uploader.sendVisit) Add(labels, urls, "visit", uploader.visitUrl);

            return CheckUrls(bp, labels, urls);
        }

        private static string CheckUrls(string bp, List<string> labels, List<string> urls)
        {
            string segment = "/api/v1/" + bp + "/";
            for (int i = 0; i < urls.Count; i++)
            {
                string u = urls[i] ?? "";
                if (u.Length == 0)
                    return labels[i] + " URL is missing (scene URLs incomplete).";
                if (u.ToLowerInvariant().IndexOf(segment) < 0)
                    return labels[i] + " URL is not in the /api/v1/" + bp + "/… layout.";
                foreach (Match m in AnyWorldId.Matches(u))
                {
                    if (!string.Equals(m.Value, bp, System.StringComparison.OrdinalIgnoreCase))
                        return labels[i] + " URL also names another world (" + m.Value + ").";
                }
            }
            return null;
        }

        private static string CheckChannelShape(AvatarVerifyUploader u)
        {
            if (u.chByteUrls == null || u.chByteUrls.Length != 1024) return "channel byte URLs must be 1024 entries.";
            for (int ch = 0; ch < 4; ch++)
            {
                for (int b = 0; b < 256; b++)
                {
                    string s = UrlOf(u.chByteUrls[ch * 256 + b]);
                    if (!s.EndsWith("/s/" + ch + "/" + b.ToString("x2")))
                        return "channel byte URL #" + (ch * 256 + b) + " is not /s/" + ch + "/" + b.ToString("x2") + ".";
                }
                if (!EndsWithAt(u.chStatusUrls, ch, "/s/" + ch + "/status")) return "channel status URL " + ch + " is wrong.";
                if (!EndsWithAt(u.chResetUrls, ch, "/s/" + ch + "/reset")) return "channel reset URL " + ch + " is wrong.";
                if (!EndsWithAt(u.chDoneStatUrls, ch, "/s/" + ch + "/done-stat")) return "channel done-stat URL " + ch + " is wrong.";
                if (!EndsWithAt(u.chDoneNameUrls, ch, "/s/" + ch + "/done-name")) return "channel done-name URL " + ch + " is wrong.";
            }
            return null;
        }

        private static bool EndsWithAt(VRCUrl[] arr, int idx, string suffix)
        {
            return arr != null && arr.Length == 4 && UrlOf(arr[idx]).EndsWith(suffix);
        }

        private static string UrlOf(VRCUrl u) => u != null ? (u.Get() ?? "") : "";

        private static void Add(List<string> labels, List<string> urls, string label, VRCUrl u)
        {
            labels.Add(label);
            urls.Add(UrlOf(u));
        }

        private static void AddAll(List<string> labels, List<string> urls, string label, VRCUrl[] arr)
        {
            if (arr == null || arr.Length == 0)
            {
                labels.Add(label);
                urls.Add("");
                return;
            }
            for (int i = 0; i < arr.Length; i++)
                Add(labels, urls, label + "[" + i + "]", arr[i]);
        }
    }
}
#endif
