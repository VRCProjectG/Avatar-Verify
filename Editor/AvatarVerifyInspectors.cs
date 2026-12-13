#if UDONSHARP
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using UdonSharp;
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;
using VRC.SDKBase.Editor;
using ProjectG.AvatarVerify.EditorTools;

namespace ProjectG.AvatarVerify
{
    /// <summary>
    /// Swiss Minimal Monochrome IMGUI helpers for Avatar Verify Custom Inspectors and Control Panel.
    /// Uses Unity's native GPU rounded-rect DrawTexture overload for smooth anti-aliased corners.
    /// </summary>
    internal static class AvatarVerifyGui
    {
        private static GUIStyle accTitleStyle;
        private static GUIStyle cardBodyStyle;
        private static GUIStyle eyebrowStyle;
        private static GUIStyle cardTitleStyle;
        private static GUIStyle bodyTextStyle;
        private static GUIStyle pillStyle;
        private static GUIStyle statKeyStyle;
        private static GUIStyle statValStyle;
        private static GUIStyle btnWhiteTextStyle;
        private static GUIStyle btnDarkTextStyle;
        private static GUIStyle accountLabelStyle;
        private static GUIStyle bannerTitleStyle;
        private static GUIStyle bannerSubStyle;

        // Swiss Monochrome Palette
        private static readonly Color ColSurface = new Color(0.07f, 0.07f, 0.08f, 1f);     // #121214
        private static readonly Color ColAccClosed = new Color(0.09f, 0.09f, 0.11f, 1f);   // #17171B
        private static readonly Color ColAccOpen = new Color(0.13f, 0.13f, 0.15f, 1f);     // #212126
        private static readonly Color ColBorder = new Color(0.19f, 0.19f, 0.22f, 1f);      // #303038
        private static readonly Color ColHairline = new Color(0.16f, 0.16f, 0.19f, 1f);    // #292930
        private static readonly Color ColWhite = new Color(0.98f, 0.98f, 0.99f, 1f);
        private static readonly Color ColWhiteHover = new Color(0.88f, 0.89f, 0.92f, 1f);
        private static readonly Color ColGhost = new Color(0.11f, 0.11f, 0.13f, 1f);
        private static readonly Color ColGhostHover = new Color(0.16f, 0.16f, 0.19f, 1f);
        private static readonly Color ColEmerald = new Color(0.20f, 0.83f, 0.60f, 1f);
        private static readonly Color ColAmber = new Color(0.98f, 0.75f, 0.14f, 1f);
        private static readonly Color ColRed = new Color(0.97f, 0.44f, 0.44f, 1f);
        private static readonly Color ColMuted = new Color(0.56f, 0.56f, 0.60f, 1f);

        private static void EnsureStyles()
        {
            if (accTitleStyle == null)
            {
                accTitleStyle = new GUIStyle(EditorStyles.boldLabel)
                {
                    fontSize = 11,
                    richText = true,
                    alignment = TextAnchor.MiddleLeft,
                    padding = new RectOffset(4, 4, 2, 2),
                    normal = { textColor = new Color(0.92f, 0.92f, 0.95f, 1f) },
                };
            }
            if (cardBodyStyle == null)
            {
                cardBodyStyle = new GUIStyle
                {
                    padding = new RectOffset(14, 14, 12, 14),
                    margin = new RectOffset(0, 0, 0, 6),
                };
            }
            if (eyebrowStyle == null)
            {
                eyebrowStyle = new GUIStyle(EditorStyles.miniBoldLabel)
                {
                    fontSize = 10,
                    normal = { textColor = ColMuted },
                };
            }
            if (cardTitleStyle == null)
            {
                cardTitleStyle = new GUIStyle(EditorStyles.boldLabel)
                {
                    fontSize = 14,
                    wordWrap = true,
                    normal = { textColor = Color.white },
                };
            }
            if (bodyTextStyle == null)
            {
                bodyTextStyle = new GUIStyle(EditorStyles.label)
                {
                    fontSize = 12,
                    wordWrap = true,
                    richText = true,
                    normal = { textColor = new Color(0.80f, 0.80f, 0.84f, 1f) },
                };
            }
            if (pillStyle == null)
            {
                pillStyle = new GUIStyle(EditorStyles.miniBoldLabel)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = 10,
                    richText = true,
                    padding = new RectOffset(8, 8, 2, 2),
                };
            }
            if (statKeyStyle == null)
            {
                statKeyStyle = new GUIStyle(EditorStyles.miniBoldLabel)
                {
                    fontSize = 9,
                    normal = { textColor = ColMuted },
                };
            }
            if (statValStyle == null)
            {
                statValStyle = new GUIStyle(EditorStyles.boldLabel)
                {
                    fontSize = 11,
                    richText = true,
                    normal = { textColor = Color.white },
                };
            }
            if (btnWhiteTextStyle == null)
            {
                btnWhiteTextStyle = new GUIStyle(EditorStyles.boldLabel)
                {
                    fontSize = 12,
                    alignment = TextAnchor.MiddleCenter,
                    normal = { textColor = Color.black },
                };
            }
            if (btnDarkTextStyle == null)
            {
                btnDarkTextStyle = new GUIStyle(EditorStyles.boldLabel)
                {
                    fontSize = 12,
                    alignment = TextAnchor.MiddleCenter,
                    normal = { textColor = new Color(0.90f, 0.90f, 0.93f, 1f) },
                };
            }
            if (accountLabelStyle == null)
            {
                accountLabelStyle = new GUIStyle(EditorStyles.miniBoldLabel)
                {
                    fontSize = 11,
                    richText = true,
                    alignment = TextAnchor.MiddleLeft,
                    normal = { textColor = new Color(0.82f, 0.82f, 0.86f, 1f) },
                };
            }
            if (bannerTitleStyle == null)
            {
                bannerTitleStyle = new GUIStyle(EditorStyles.boldLabel)
                {
                    fontSize = 24,
                    alignment = TextAnchor.MiddleLeft,
                    padding = new RectOffset(0, 0, 0, 0),
                    normal = { textColor = Color.white },
                };
            }
            if (bannerSubStyle == null)
            {
                bannerSubStyle = new GUIStyle(EditorStyles.label)
                {
                    fontSize = 11,
                    richText = true,
                    alignment = TextAnchor.MiddleLeft,
                    padding = new RectOffset(0, 0, 0, 0),
                    normal = { textColor = new Color(0.78f, 0.78f, 0.82f, 1f) },
                };
            }
        }

        // Toggles clicked during MouseDown are applied on the next Layout event, so the
        // controls drawn in this event match the cached layout (avoids "Getting control N's
        // position in a group with only N controls" / mismatched layout group errors).
        private static readonly HashSet<string> pendingToggles = new HashSet<string>();

        private static bool ApplyPendingToggle(string key, bool state)
        {
            if (Event.current.type == EventType.Layout && pendingToggles.Remove(key))
                return !state;
            return state;
        }

        private static void QueueToggle(string key)
        {
            pendingToggles.Add(key);
            GUI.changed = true;
            if (EditorWindow.focusedWindow != null) EditorWindow.focusedWindow.Repaint();
            if (EditorWindow.mouseOverWindow != null) EditorWindow.mouseOverWindow.Repaint();
        }

        public static void DrawRoundedRect(Rect r, Color bg, Color border, float radius = 8f)
        {
            if (Event.current.type != EventType.Repaint) return;
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, bg, 0f, radius);
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, border, 1f, radius);
        }

        public static void DrawHairline()
        {
            Rect r = GUILayoutUtility.GetRect(1f, 1f, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint)
                EditorGUI.DrawRect(r, ColHairline);
        }

        public static void DrawPosterBanner(Texture2D logo)
        {
            EnsureStyles();
            Rect rect = GUILayoutUtility.GetRect(1f, 108f, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint)
            {
                GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, Color.black, 0f, 10f);
                GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, ColBorder, 1f, 10f);
            }

            const string titleText = "AVATAR VERIFY";
            const string subPlain = "By projectG";
            const string subRich = "By projectG";

            bool compact = rect.width < 410f;
            var prevTitleSize = bannerTitleStyle.fontSize;
            var prevSubSize = bannerSubStyle.fontSize;
            bannerTitleStyle.fontSize = compact ? 19 : 24;
            bannerSubStyle.fontSize = compact ? 10 : 11;

            float titleW = bannerTitleStyle.CalcSize(new GUIContent(titleText)).x;
            float subW = bannerSubStyle.CalcSize(new GUIContent(subPlain)).x;
            float blockTextW = Mathf.Max(titleW, subW);

            float logoSize = logo != null ? (compact ? 52f : 74f) : 0f;
            float gapLeft = logo != null ? (compact ? 12f : 20f) : 0f;
            float divW = logo != null ? 1f : 0f;
            float gapRight = logo != null ? (compact ? 12f : 22f) : 0f;
            float totalW = logoSize + gapLeft + divW + gapRight + blockTextW;

            float left = Mathf.Max(rect.x + 12f, rect.x + (rect.width - totalW) * 0.5f);
            if (logo != null)
            {
                Rect logoRect = new Rect(left, rect.y + (rect.height - logoSize) * 0.5f, logoSize, logoSize);
                if (Event.current.type == EventType.Repaint)
                    GUI.DrawTexture(logoRect, logo, ScaleMode.ScaleToFit, true);

                float divX = logoRect.xMax + gapLeft;
                if (Event.current.type == EventType.Repaint)
                    EditorGUI.DrawRect(new Rect(divX, rect.y + 18f, 1f, rect.height - 36f), new Color(0.32f, 0.32f, 0.36f, 1f));

                left = divX + divW + gapRight;
            }

            float availW = Mathf.Max(80f, rect.xMax - left - 12f);
            GUI.Label(new Rect(left, rect.y + (compact ? 31f : 28f), availW, 30f), titleText, bannerTitleStyle);
            GUI.Label(new Rect(left, rect.y + (compact ? 62f : 64f), availW, 18f), subRich, bannerSubStyle);
            bannerTitleStyle.fontSize = prevTitleSize;
            bannerSubStyle.fontSize = prevSubSize;
        }

        public static bool DrawVRChatWorldCard(
            string accountName,
            Texture2D userAvatar,
            string worldName,
            string worldMeta,
            string worldRelease,
            string blueprintId,
            Texture2D worldThumb,
            string statusLabel,
            bool statusOk,
            bool showFullCard,
            out bool openSdkClicked)
        {
            EnsureStyles();
            openSdkClicked = false;

            if (!showFullCard)
            {
                Rect rect = GUILayoutUtility.GetRect(1f, 34f, GUILayout.ExpandWidth(true));
                DrawRoundedRect(rect, ColSurface, ColBorder, 8f);

                Rect refreshRect = new Rect(rect.xMax - 30f, rect.y + 6f, 24f, 22f);
                bool refreshHover = refreshRect.Contains(Event.current.mousePosition);
                DrawRoundedRect(refreshRect, refreshHover ? ColGhostHover : ColGhost, ColBorder, 6f);
                GUI.Label(refreshRect, "↻", btnDarkTextStyle);
                EditorGUIUtility.AddCursorRect(refreshRect, MouseCursor.Link);

                string dotHex = statusOk ? "#34D399" : "#FBBF24";
                string richPill = $"<color={dotHex}>●</color>  {statusLabel}";
                float pillW = Mathf.Clamp(pillStyle.CalcSize(new GUIContent("●  " + statusLabel)).x + 16f, 84f, 152f);
                Rect pillRect = new Rect(refreshRect.x - pillW - 6f, rect.y + 6f, pillW, 22f);
                DrawRoundedRect(pillRect, new Color(0.11f, 0.11f, 0.13f, 1f), statusOk ? new Color(0.55f, 0.55f, 0.60f, 1f) : ColBorder, 11f);
                var prevPill = pillStyle.normal.textColor;
                pillStyle.normal.textColor = statusOk ? Color.white : new Color(0.85f, 0.85f, 0.88f, 1f);
                GUI.Label(pillRect, richPill, pillStyle);
                pillStyle.normal.textColor = prevPill;

                float textLeft = rect.x + 12f;
                if (userAvatar != null && Event.current.type == EventType.Repaint)
                {
                    Rect avRect = new Rect(rect.x + 10f, rect.y + 8f, 18f, 18f);
                    GUI.DrawTexture(avRect, userAvatar, ScaleMode.ScaleAndCrop, true, 0f, Color.white, 0f, 9f);
                    GUI.DrawTexture(avRect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, ColBorder, 1f, 9f);
                    textLeft = avRect.xMax + 8f;
                }
                string compactText = $"<color=#71717A>Signed in:</color>  {accountName}";
                Rect accRect = new Rect(textLeft, rect.y + 5f, Mathf.Max(80f, pillRect.x - textLeft - 8f), 24f);
                GUI.Label(accRect, compactText, accountLabelStyle);

                Event ev = Event.current;
                if (ev.type == EventType.MouseDown && ev.button == 0 && refreshRect.Contains(ev.mousePosition))
                {
                    ev.Use();
                    return true;
                }
                return false;
            }

            // Full VRChat World + Account + Scene Install Card (104px)
            Rect fullRect = GUILayoutUtility.GetRect(1f, 104f, GUILayout.ExpandWidth(true));
            DrawRoundedRect(fullRect, ColSurface, ColBorder, 8f);

            // Top section: World thumbnail (78x52) + World title & Blueprint ID
            Rect thumbRect = new Rect(fullRect.x + 10f, fullRect.y + 10f, 78f, 52f);
            if (Event.current.type == EventType.Repaint)
            {
                GUI.DrawTexture(thumbRect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, new Color(0.05f, 0.05f, 0.06f, 1f), 0f, 6f);
                if (worldThumb != null)
                {
                    GUI.DrawTexture(thumbRect, worldThumb, ScaleMode.ScaleAndCrop, true, 0f, Color.white, 0f, 6f);
                }
                GUI.DrawTexture(thumbRect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, ColBorder, 1f, 6f);
            }
            if (worldThumb == null)
            {
                var prevAlign = eyebrowStyle.alignment;
                eyebrowStyle.alignment = TextAnchor.MiddleCenter;
                GUI.Label(thumbRect, "WORLD", eyebrowStyle);
                eyebrowStyle.alignment = prevAlign;
            }

            float infoLeft = thumbRect.xMax + 12f;
            float infoRight = fullRect.xMax - 10f;

            // Optional release status badge on top-right (PUBLIC / PRIVATE / HIDDEN)
            float nameRight = infoRight;
            if (!string.IsNullOrEmpty(worldRelease))
            {
                string relUpper = worldRelease.ToUpperInvariant();
                float relW = Mathf.Clamp(pillStyle.CalcSize(new GUIContent(relUpper)).x + 12f, 54f, 86f);
                Rect relRect = new Rect(infoRight - relW, fullRect.y + 13f, relW, 18f);
                bool isPub = relUpper == "PUBLIC";
                DrawRoundedRect(relRect, new Color(0.11f, 0.11f, 0.13f, 1f), isPub ? new Color(0.20f, 0.55f, 0.42f, 1f) : ColBorder, 9f);
                var prevRel = pillStyle.normal.textColor;
                pillStyle.normal.textColor = isPub ? ColEmerald : ColMuted;
                GUI.Label(relRect, relUpper, pillStyle);
                pillStyle.normal.textColor = prevRel;
                nameRight = relRect.x - 8f;
            }

            var prevTitleSize = cardTitleStyle.fontSize;
            var prevWrap = cardTitleStyle.wordWrap;
            cardTitleStyle.fontSize = 13;
            cardTitleStyle.wordWrap = false;
            Rect titleRect = new Rect(infoLeft, fullRect.y + 13f, Mathf.Max(60f, nameRight - infoLeft), 20f);
            GUI.Label(titleRect, string.IsNullOrEmpty(worldName) ? "VRChat World" : worldName, cardTitleStyle);
            cardTitleStyle.fontSize = prevTitleSize;
            cardTitleStyle.wordWrap = prevWrap;

            string subLine = string.IsNullOrEmpty(worldMeta)
                ? $"<color=#A1A1AA>{blueprintId}</color>"
                : $"<color=#A1A1AA>{worldMeta} · {blueprintId}</color>";
            Rect idRect = new Rect(infoLeft, fullRect.y + 36f, Mathf.Max(60f, infoRight - infoLeft), 18f);
            var prevAccSize = accountLabelStyle.fontSize;
            accountLabelStyle.fontSize = 10;
            GUI.Label(idRect, subLine, accountLabelStyle);
            accountLabelStyle.fontSize = prevAccSize;

            // Hairline divider between World section and Account/Scene footer
            if (Event.current.type == EventType.Repaint)
                EditorGUI.DrawRect(new Rect(fullRect.x + 10f, fullRect.y + 70f, fullRect.width - 20f, 1f), ColHairline);

            // Bottom strip (y + 71..104): Account avatar + Name (SDK & Refresh actions live in the bottom status bar)
            float footerY = fullRect.y + 76f;
            float fLeft = fullRect.x + 10f;
            if (userAvatar != null && Event.current.type == EventType.Repaint)
            {
                Rect avRect = new Rect(fLeft, footerY + 2f, 18f, 18f);
                GUI.DrawTexture(avRect, userAvatar, ScaleMode.ScaleAndCrop, true, 0f, Color.white, 0f, 9f);
                GUI.DrawTexture(avRect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, ColBorder, 1f, 9f);
                fLeft = avRect.xMax + 7f;
            }
            Rect signedRect = new Rect(fLeft, footerY, Mathf.Max(60f, fullRect.xMax - fLeft - 10f), 22f);
            GUI.Label(signedRect, new GUIContent(accountName, "Signed in as " + accountName), accountLabelStyle);
            return false;
        }

        public static void DrawLimitTiles(string k1, string v1, string k2, string v2, string k3, string v3)
        {
            EnsureStyles();
            Rect row = GUILayoutUtility.GetRect(1f, 56f, GUILayout.ExpandWidth(true));
            float gap = 8f;
            float w = (row.width - gap * 2f) / 3f;
            DrawLimitTile(new Rect(row.x, row.y, w, row.height), k1, v1);
            DrawLimitTile(new Rect(row.x + w + gap, row.y, w, row.height), k2, v2);
            DrawLimitTile(new Rect(row.x + (w + gap) * 2f, row.y, w, row.height), k3, v3);
        }

        public static void DrawMetricTiles2(string k1, string v1, string k2, string v2)
        {
            EnsureStyles();
            Rect row = GUILayoutUtility.GetRect(1f, 54f, GUILayout.ExpandWidth(true));
            float gap = 8f;
            float w = (row.width - gap) * 0.5f;
            DrawLimitTile(new Rect(row.x, row.y, w, row.height), k1, v1, 14);
            DrawLimitTile(new Rect(row.x + w + gap, row.y, w, row.height), k2, v2, 14);
        }

        private static void DrawLimitTile(Rect r, string label, string value, int valueFontSize = 16)
        {
            // Keep the metrics on the card surface to reduce nested visual boxes.
            var prevKeySize = statKeyStyle.fontSize;
            statKeyStyle.fontSize = 10;
            GUI.Label(new Rect(r.x + 12f, r.y + 8f, r.width - 16f, 16f), label, statKeyStyle);
            statKeyStyle.fontSize = prevKeySize;

            var prevValSize = statValStyle.fontSize;
            statValStyle.fontSize = valueFontSize;
            GUI.Label(new Rect(r.x + 12f, r.y + 25f, r.width - 16f, 24f), value, statValStyle);
            statValStyle.fontSize = prevValSize;
        }

        public static int DrawSegmentedTabs(int selected, params string[] labels)
        {
            return DrawSegmentedTabs(selected, null, false, out _, labels);
        }

        public static int DrawSegmentedTabs(int selected, bool[] dirtyFlags, params string[] labels)
        {
            return DrawSegmentedTabs(selected, dirtyFlags, false, out _, labels);
        }

        public static int DrawSegmentedTabs(int selected, bool[] dirtyFlags, bool lockInactiveTabs, out bool lockedClickAttempted, params string[] labels)
        {
            EnsureStyles();
            lockedClickAttempted = false;
            Rect track = GUILayoutUtility.GetRect(1f, 38f, GUILayout.ExpandWidth(true));
            DrawRoundedRect(track, new Color(0.06f, 0.06f, 0.07f, 1f), ColBorder, 9f);

            int count = labels.Length;
            float pad = 3f;
            float gap = 3f;
            float baseTabW = (track.width - pad * 2f - gap * (count - 1)) / (count + 0.5f);
            Event e = Event.current;
            int next = selected;

            for (int i = 0; i < count; i++)
            {
                float tabW = baseTabW * (i == 0 ? 1.5f : 1f);
                float offset = i == 0 ? 0f : baseTabW * (i + 0.5f) + i * gap;
                Rect r = new Rect(track.x + pad + offset, track.y + pad, tabW, track.height - pad * 2f);
                bool active = i == selected;
                bool isLocked = lockInactiveTabs && !active;
                bool hover = r.Contains(e.mousePosition);
                if (active)
                {
                    DrawRoundedRect(r, ColWhite, ColWhite, 6f);
                }
                else if (hover && !isLocked)
                {
                    DrawRoundedRect(r, new Color(0.14f, 0.14f, 0.17f, 1f), ColHairline, 6f);
                }

                GUIStyle st = active ? btnWhiteTextStyle : btnDarkTextStyle;
                var prevSize = st.fontSize;
                var prevCol = st.normal.textColor;
                st.fontSize = track.width < 410f ? 11 : 12;
                if (isLocked)
                    st.normal.textColor = new Color(0.42f, 0.42f, 0.47f, 1f);
                string tip = isLocked ? "Apply or Revert unsaved changes before switching tabs" : "";
                GUI.Label(r, new GUIContent(labels[i], tip), st);
                st.fontSize = prevSize;
                st.normal.textColor = prevCol;

                if (dirtyFlags != null && i < dirtyFlags.Length && dirtyFlags[i] && e.type == EventType.Repaint)
                {
                    Rect dot = new Rect(r.xMax - 10f, r.y + 5f, 6f, 6f);
                    GUI.DrawTexture(dot, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, ColAmber, 0f, 3f);
                }

                if (!isLocked)
                    EditorGUIUtility.AddCursorRect(r, MouseCursor.Link);

                if (e.type == EventType.MouseDown && e.button == 0 && r.Contains(e.mousePosition))
                {
                    if (isLocked)
                    {
                        lockedClickAttempted = true;
                        e.Use();
                    }
                    else
                    {
                        next = i;
                        e.Use();
                    }
                }
            }
            return next;
        }

        public static void DrawPendingChangesSummary(List<string> changes)
        {
            if (changes == null || changes.Count == 0)
                return;

            EnsureStyles();
            GUILayout.Space(8f);
            Rect boxRect = EditorGUILayout.BeginVertical(new GUIStyle { padding = new RectOffset(10, 10, 8, 8) });
            if (Event.current.type == EventType.Repaint)
            {
                Color bg = new Color(0.16f, 0.13f, 0.08f, 1f);
                Color border = new Color(0.98f, 0.75f, 0.14f, 0.55f);
                DrawRoundedRect(boxRect, bg, border, 7f);
            }

            string header = $"<color=#FBBF24>●</color>  <b>{changes.Count} UNSAVED {(changes.Count == 1 ? "CHANGE" : "CHANGES")}</b>";
            var prevRich = eyebrowStyle.richText;
            var prevCol = eyebrowStyle.normal.textColor;
            eyebrowStyle.richText = true;
            eyebrowStyle.normal.textColor = new Color(0.95f, 0.92f, 0.84f, 1f);
            EditorGUILayout.LabelField(header, eyebrowStyle);
            eyebrowStyle.richText = prevRich;
            eyebrowStyle.normal.textColor = prevCol;

            GUILayout.Space(4f);
            var prevBodySize = bodyTextStyle.fontSize;
            var prevBodyCol = bodyTextStyle.normal.textColor;
            bodyTextStyle.fontSize = 11;
            bodyTextStyle.normal.textColor = new Color(0.90f, 0.90f, 0.93f, 1f);
            for (int i = 0; i < changes.Count; i++)
                EditorGUILayout.LabelField("•  " + changes[i], bodyTextStyle);
            bodyTextStyle.fontSize = prevBodySize;
            bodyTextStyle.normal.textColor = prevBodyCol;

            EditorGUILayout.EndVertical();
        }

        public static int DrawPresetChips(int activeIndex, params string[] labels)
        {
            EnsureStyles();
            Rect row = GUILayoutUtility.GetRect(1f, 30f, GUILayout.ExpandWidth(true));
            int count = labels.Length;
            float gap = 6f;
            float chipW = (row.width - gap * (count - 1)) / count;
            Event e = Event.current;
            int clicked = -1;

            for (int i = 0; i < count; i++)
            {
                Rect r = new Rect(row.x + i * (chipW + gap), row.y, chipW, row.height);
                bool active = i == activeIndex;
                bool hover = r.Contains(e.mousePosition);
                Color bg = active
                    ? new Color(0.18f, 0.18f, 0.22f, 1f)
                    : (hover ? new Color(0.13f, 0.13f, 0.16f, 1f) : new Color(0.09f, 0.09f, 0.11f, 1f));
                Color border = active ? new Color(0.75f, 0.75f, 0.82f, 1f) : ColBorder;
                DrawRoundedRect(r, bg, border, 7f);

                var prevSize = btnDarkTextStyle.fontSize;
                var prevCol = btnDarkTextStyle.normal.textColor;
                btnDarkTextStyle.fontSize = 11;
                btnDarkTextStyle.normal.textColor = active ? Color.white : new Color(0.76f, 0.76f, 0.82f, 1f);
                GUI.Label(r, labels[i], btnDarkTextStyle);
                btnDarkTextStyle.fontSize = prevSize;
                btnDarkTextStyle.normal.textColor = prevCol;
                EditorGUIUtility.AddCursorRect(r, MouseCursor.Link);

                if (e.type == EventType.MouseDown && e.button == 0 && r.Contains(e.mousePosition))
                {
                    clicked = i;
                    e.Use();
                }
            }
            return clicked;
        }

        public static bool DrawToggleSwitch(string label, string subtitle, bool value)
        {
            EnsureStyles();
            bool hasSub = !string.IsNullOrEmpty(subtitle);
            float h = hasSub ? 42f : 30f;
            Rect r = GUILayoutUtility.GetRect(1f, h, GUILayout.ExpandWidth(true));
            bool hover = r.Contains(Event.current.mousePosition);
            if (hover && Event.current.type == EventType.Repaint)
                GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, new Color(1f, 1f, 1f, 0.03f), 0f, 6f);

            // Pill switch on the right (42x22)
            Rect sw = new Rect(r.xMax - 44f, r.y + (r.height - 22f) * 0.5f, 42f, 22f);
            Color trackBg = value ? ColEmerald : new Color(0.20f, 0.20f, 0.24f, 1f);
            Color trackBorder = value ? ColEmerald : new Color(0.32f, 0.32f, 0.38f, 1f);
            DrawRoundedRect(sw, trackBg, trackBorder, 11f);

            float knobX = value ? sw.xMax - 19f : sw.x + 3f;
            Rect knob = new Rect(knobX, sw.y + 3f, 16f, 16f);
            if (Event.current.type == EventType.Repaint)
                GUI.DrawTexture(knob, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, Color.white, 0f, 8f);

            float textW = Mathf.Max(80f, sw.x - r.x - 10f);
            var prevSize = accTitleStyle.fontSize;
            var prevRich = accTitleStyle.richText;
            var prevCol = accTitleStyle.normal.textColor;
            accTitleStyle.fontSize = 12;
            accTitleStyle.richText = true;
            accTitleStyle.normal.textColor = new Color(0.90f, 0.90f, 0.94f, 1f);
            if (hasSub)
            {
                var prevTPadLeft = accTitleStyle.padding.left;
                accTitleStyle.padding.left = 0;
                GUI.Label(new Rect(r.x + 2f, r.y + 3f, textW, 20f), label, accTitleStyle);
                accTitleStyle.padding.left = prevTPadLeft;

                var prevSub = accountLabelStyle.fontSize;
                var prevSubPadLeft = accountLabelStyle.padding.left;
                accountLabelStyle.fontSize = 11;
                accountLabelStyle.padding.left = 0;
                GUI.Label(new Rect(r.x + 2f, r.y + 22f, textW, 16f), $"<color=#8E8E98>{subtitle}</color>", accountLabelStyle);
                accountLabelStyle.fontSize = prevSub;
                accountLabelStyle.padding.left = prevSubPadLeft;
            }
            else
            {
                GUI.Label(new Rect(r.x + 2f, r.y + (r.height - 20f) * 0.5f, textW, 20f), label, accTitleStyle);
            }
            accTitleStyle.fontSize = prevSize;
            accTitleStyle.richText = prevRich;
            accTitleStyle.normal.textColor = prevCol;

            if (GUI.enabled)
            {
                EditorGUIUtility.AddCursorRect(r, MouseCursor.Link);
                Event e = Event.current;
                if (e.type == EventType.MouseDown && e.button == 0 && r.Contains(e.mousePosition))
                {
                    e.Use();
                    GUI.changed = true;
                    return !value;
                }
            }
            return value;
        }

        public static int DrawMetricLimitCardInt(string label, ref bool enabled, int value, int min, int max, string valueDisplay, bool sliderLocked)
        {
            bool unused = false;
            return DrawMetricLimitCardInt(label, ref enabled, value, min, max, valueDisplay, sliderLocked, false, ref unused, false);
        }

        public static int DrawMetricLimitCardInt(string label, ref bool enabled, int value, int min, int max, string valueDisplay, bool sliderLocked, bool showParticleCountMode, ref bool includeParticles, bool particleModeChanged = false)
        {
            EnsureStyles();
            Rect cardRect = EditorGUILayout.BeginVertical(new GUIStyle { padding = new RectOffset(10, 10, 8, enabled ? 9 : 8) });
            if (Event.current.type == EventType.Repaint)
            {
                Color bg = enabled ? new Color(0.11f, 0.11f, 0.14f, 1f) : new Color(0.08f, 0.08f, 0.10f, 1f);
                Color border = enabled ? new Color(0.24f, 0.24f, 0.29f, 1f) : new Color(0.16f, 0.16f, 0.20f, 1f);
                DrawRoundedRect(cardRect, bg, border, 7f);
            }

            DrawMetricCardHeader(label, ref enabled, valueDisplay);

            int next = value;
            if (enabled)
            {
                GUILayout.Space(6f);
                using (new EditorGUI.DisabledScope(sliderLocked))
                    next = EditorGUILayout.IntSlider(value, min, max);

                if (showParticleCountMode)
                {
                    GUILayout.Space(6f);
                    includeParticles = DrawBinaryOptionRow(
                        "Mesh + Particles",
                        "Count both avatar mesh and particle triangles toward this limit",
                        "Mesh Only",
                        "Count avatar mesh triangles only (ignore particles)",
                        includeParticles,
                        particleModeChanged);
                }
            }

            EditorGUILayout.EndVertical();
            GUILayout.Space(6f);
            return next;
        }

        public static float DrawMetricLimitCardFloat(string label, ref bool enabled, float value, float min, float max, string valueDisplay, bool sliderLocked)
        {
            EnsureStyles();
            Rect cardRect = EditorGUILayout.BeginVertical(new GUIStyle { padding = new RectOffset(10, 10, 8, enabled ? 9 : 8) });
            if (Event.current.type == EventType.Repaint)
            {
                Color bg = enabled ? new Color(0.11f, 0.11f, 0.14f, 1f) : new Color(0.08f, 0.08f, 0.10f, 1f);
                Color border = enabled ? new Color(0.24f, 0.24f, 0.29f, 1f) : new Color(0.16f, 0.16f, 0.20f, 1f);
                DrawRoundedRect(cardRect, bg, border, 7f);
            }

            DrawMetricCardHeader(label, ref enabled, valueDisplay);

            float next = value;
            if (enabled)
            {
                GUILayout.Space(6f);
                using (new EditorGUI.DisabledScope(sliderLocked))
                    next = EditorGUILayout.Slider(value, min, max);
            }

            EditorGUILayout.EndVertical();
            GUILayout.Space(6f);
            return next;
        }

        private static bool DrawBinaryOptionRow(string trueLabel, string trueTooltip, string falseLabel, string falseTooltip, bool value, bool highlightChanged = false)
        {
            EnsureStyles();
            Rect row = GUILayoutUtility.GetRect(1f, 22f, GUILayout.ExpandWidth(true));
            Event e = Event.current;

            float gap = 6f;
            float btnW = (row.width - gap) * 0.5f;
            Rect rTrue = new Rect(row.x, row.y, btnW, row.height);
            Rect rFalse = new Rect(rTrue.xMax + gap, row.y, btnW, row.height);

            bool next = value;
            if (DrawMiniChoiceChip(rTrue, trueLabel, trueTooltip, value, highlightChanged && value, e))
                next = true;
            if (DrawMiniChoiceChip(rFalse, falseLabel, falseTooltip, !value, highlightChanged && !value, e))
                next = false;

            if (next != value)
                GUI.changed = true;
            return next;
        }

        private static bool DrawMiniChoiceChip(Rect r, string text, string tooltip, bool active, bool pendingHighlight, Event e)
        {
            bool hover = r.Contains(e.mousePosition);
            Color bg = active
                ? (pendingHighlight ? new Color(0.20f, 0.16f, 0.09f, 1f) : new Color(0.18f, 0.18f, 0.22f, 1f))
                : (hover ? new Color(0.14f, 0.14f, 0.18f, 1f) : new Color(0.09f, 0.09f, 0.11f, 1f));
            Color border = active
                ? (pendingHighlight ? ColAmber : new Color(0.72f, 0.72f, 0.80f, 1f))
                : new Color(0.22f, 0.22f, 0.27f, 1f);
            DrawRoundedRect(r, bg, border, 5f);

            var prevSize = btnDarkTextStyle.fontSize;
            var prevCol = btnDarkTextStyle.normal.textColor;
            btnDarkTextStyle.fontSize = 10;
            btnDarkTextStyle.normal.textColor = active ? (pendingHighlight ? ColAmber : Color.white) : new Color(0.66f, 0.66f, 0.72f, 1f);
            GUI.Label(r, new GUIContent(text, tooltip), btnDarkTextStyle);
            btnDarkTextStyle.fontSize = prevSize;
            btnDarkTextStyle.normal.textColor = prevCol;

            EditorGUIUtility.AddCursorRect(r, MouseCursor.Link);
            if (e.type == EventType.MouseDown && e.button == 0 && r.Contains(e.mousePosition))
            {
                e.Use();
                return true;
            }
            return false;
        }

        public static void BeginSubCard(bool enabled = true)
        {
            EnsureStyles();
            Rect cardRect = EditorGUILayout.BeginVertical(new GUIStyle { padding = new RectOffset(12, 12, 10, enabled ? 11 : 10) });
            if (Event.current.type == EventType.Repaint)
            {
                Color bg = enabled ? new Color(0.11f, 0.11f, 0.14f, 1f) : new Color(0.08f, 0.08f, 0.10f, 1f);
                Color border = enabled ? new Color(0.24f, 0.24f, 0.29f, 1f) : new Color(0.16f, 0.16f, 0.20f, 1f);
                DrawRoundedRect(cardRect, bg, border, 7f);
            }
        }

        public static void EndSubCard()
        {
            EditorGUILayout.EndVertical();
            GUILayout.Space(8f);
        }

        public static bool DrawComponentStatusRow(string label, bool ok, string statusText, bool canSelect)
        {
            EnsureStyles();
            Rect row = GUILayoutUtility.GetRect(1f, 30f, GUILayout.ExpandWidth(true));
            Event e = Event.current;

            float btnW = 66f;
            float btnH = 24f;
            Rect btnRect = new Rect(row.xMax - btnW, row.y + (row.height - btnH) * 0.5f, btnW, btnH);

            float statusW = 86f;
            Rect statusRect = new Rect(btnRect.x - statusW - 10f, row.y, statusW, row.height);
            Rect labelRect = new Rect(row.x, row.y, Mathf.Max(80f, statusRect.x - row.x - 8f), row.height);

            string dot = ok ? "<color=#34D399>●</color>" : "<color=#FBBF24>●</color>";
            var prevLSize = accTitleStyle.fontSize;
            var prevLRich = accTitleStyle.richText;
            var prevLCol = accTitleStyle.normal.textColor;
            accTitleStyle.fontSize = 12;
            accTitleStyle.richText = true;
            accTitleStyle.normal.textColor = new Color(0.92f, 0.92f, 0.95f, 1f);
            GUI.Label(labelRect, $"{dot}  {label}", accTitleStyle);
            accTitleStyle.fontSize = prevLSize;
            accTitleStyle.richText = prevLRich;
            accTitleStyle.normal.textColor = prevLCol;

            var prevRSize = statValStyle.fontSize;
            var prevRAlign = statValStyle.alignment;
            var prevRCol = statValStyle.normal.textColor;
            var prevRRich = statValStyle.richText;
            statValStyle.fontSize = 11;
            statValStyle.alignment = TextAnchor.MiddleRight;
            statValStyle.richText = true;
            statValStyle.normal.textColor = ok ? ColEmerald : ColAmber;
            GUI.Label(statusRect, statusText, statValStyle);
            statValStyle.fontSize = prevRSize;
            statValStyle.alignment = prevRAlign;
            statValStyle.normal.textColor = prevRCol;
            statValStyle.richText = prevRRich;

            bool hoverBtn = canSelect && btnRect.Contains(e.mousePosition);
            Color btnBg = !canSelect
                ? new Color(0.09f, 0.09f, 0.11f, 1f)
                : (hoverBtn ? ColGhostHover : new Color(0.14f, 0.14f, 0.17f, 1f));
            Color btnBorder = !canSelect
                ? new Color(0.18f, 0.18f, 0.22f, 1f)
                : (hoverBtn ? new Color(0.42f, 0.42f, 0.48f, 1f) : ColBorder);
            DrawRoundedRect(btnRect, btnBg, btnBorder, 6f);

            var prevBSize = btnDarkTextStyle.fontSize;
            var prevBCol = btnDarkTextStyle.normal.textColor;
            btnDarkTextStyle.fontSize = 11;
            btnDarkTextStyle.normal.textColor = canSelect ? Color.white : new Color(0.45f, 0.45f, 0.50f, 1f);
            GUI.Label(btnRect, "Select", btnDarkTextStyle);
            btnDarkTextStyle.fontSize = prevBSize;
            btnDarkTextStyle.normal.textColor = prevBCol;

            if (canSelect)
            {
                EditorGUIUtility.AddCursorRect(btnRect, MouseCursor.Link);
                if (e.type == EventType.MouseDown && e.button == 0 && btnRect.Contains(e.mousePosition))
                {
                    e.Use();
                    return true;
                }
            }
            return false;
        }

        public static bool DrawActionRow(string title, string subtitle, string buttonLabel, bool primaryWhite = false)
        {
            EnsureStyles();
            Rect row = GUILayoutUtility.GetRect(1f, 38f, GUILayout.ExpandWidth(true));
            Event e = Event.current;

            float btnW = 78f;
            float btnH = 26f;
            Rect btnRect = new Rect(row.xMax - btnW, row.y + (row.height - btnH) * 0.5f, btnW, btnH);
            float textW = Mathf.Max(100f, btnRect.x - row.x - 12f);

            var prevTSize = accTitleStyle.fontSize;
            var prevTCol = accTitleStyle.normal.textColor;
            var prevTPadLeft = accTitleStyle.padding.left;
            accTitleStyle.fontSize = 12;
            accTitleStyle.normal.textColor = new Color(0.94f, 0.94f, 0.97f, 1f);
            accTitleStyle.padding.left = 0;
            GUI.Label(new Rect(row.x, row.y + 1f, textW, 18f), title, accTitleStyle);
            accTitleStyle.fontSize = prevTSize;
            accTitleStyle.normal.textColor = prevTCol;
            accTitleStyle.padding.left = prevTPadLeft;

            var prevSubSize = accountLabelStyle.fontSize;
            var prevSubPadLeft = accountLabelStyle.padding.left;
            accountLabelStyle.fontSize = 11;
            accountLabelStyle.padding.left = 0;
            GUI.Label(new Rect(row.x, row.y + 20f, textW, 16f), $"<color=#8E8E98>{subtitle}</color>", accountLabelStyle);
            accountLabelStyle.fontSize = prevSubSize;
            accountLabelStyle.padding.left = prevSubPadLeft;

            bool hoverBtn = btnRect.Contains(e.mousePosition);
            Color bg = primaryWhite
                ? (hoverBtn ? ColWhiteHover : ColWhite)
                : (hoverBtn ? ColGhostHover : new Color(0.14f, 0.14f, 0.17f, 1f));
            Color border = primaryWhite
                ? bg
                : (hoverBtn ? new Color(0.42f, 0.42f, 0.48f, 1f) : ColBorder);
            DrawRoundedRect(btnRect, bg, border, 6f);

            GUIStyle st = primaryWhite ? btnWhiteTextStyle : btnDarkTextStyle;
            var prevBSize = st.fontSize;
            var prevBCol = st.normal.textColor;
            st.fontSize = 11;
            if (!primaryWhite)
                st.normal.textColor = Color.white;
            GUI.Label(btnRect, buttonLabel, st);
            st.fontSize = prevBSize;
            st.normal.textColor = prevBCol;

            EditorGUIUtility.AddCursorRect(btnRect, MouseCursor.Link);
            if (e.type == EventType.MouseDown && e.button == 0 && btnRect.Contains(e.mousePosition))
            {
                e.Use();
                return true;
            }
            return false;
        }

        public static float DrawSettingSliderCardFloat(string label, float value, float min, float max, string valueDisplay)
        {
            BeginSubCard(enabled: true);
            Rect hdr = GUILayoutUtility.GetRect(1f, 20f, GUILayout.ExpandWidth(true));
            var prevL = accTitleStyle.fontSize;
            var prevLCol = accTitleStyle.normal.textColor;
            accTitleStyle.fontSize = 12;
            accTitleStyle.normal.textColor = new Color(0.90f, 0.90f, 0.94f, 1f);
            GUI.Label(new Rect(hdr.x, hdr.y, hdr.width * 0.55f, hdr.height), label, accTitleStyle);
            accTitleStyle.fontSize = prevL;
            accTitleStyle.normal.textColor = prevLCol;

            var prevR = statValStyle.fontSize;
            var prevAlign = statValStyle.alignment;
            var prevRCol = statValStyle.normal.textColor;
            var prevRich = statValStyle.richText;
            statValStyle.fontSize = 12;
            statValStyle.alignment = TextAnchor.MiddleRight;
            statValStyle.richText = true;
            statValStyle.normal.textColor = new Color(0.92f, 0.92f, 0.95f, 1f);
            GUI.Label(new Rect(hdr.x + hdr.width * 0.40f, hdr.y, hdr.width * 0.60f, hdr.height), valueDisplay, statValStyle);
            statValStyle.fontSize = prevR;
            statValStyle.alignment = prevAlign;
            statValStyle.normal.textColor = prevRCol;
            statValStyle.richText = prevRich;

            GUILayout.Space(4f);
            float next = EditorGUILayout.Slider(value, min, max);
            EndSubCard();
            return next;
        }

        public static string DrawEventNameRow(string label, string value, bool changed)
        {
            EnsureStyles();
            Rect row = GUILayoutUtility.GetRect(1f, 24f, GUILayout.ExpandWidth(true));
            float labelW = Mathf.Clamp(row.width * 0.36f, 102f, 136f);
            Rect labelRect = new Rect(row.x, row.y, labelW, row.height);
            Rect fieldRect = new Rect(labelRect.xMax + 6f, row.y + 2f, Mathf.Max(80f, row.width - labelW - 6f), 20f);

            var prevSize = accTitleStyle.fontSize;
            var prevRich = accTitleStyle.richText;
            var prevCol = accTitleStyle.normal.textColor;
            var prevPadLeft = accTitleStyle.padding.left;
            accTitleStyle.fontSize = 11;
            accTitleStyle.richText = true;
            accTitleStyle.padding.left = 0;
            accTitleStyle.normal.textColor = changed ? ColAmber : new Color(0.84f, 0.84f, 0.88f, 1f);
            string displayLabel = changed ? $"{label} <color=#FBBF24>●</color>" : label;
            GUI.Label(labelRect, displayLabel, accTitleStyle);
            accTitleStyle.fontSize = prevSize;
            accTitleStyle.richText = prevRich;
            accTitleStyle.normal.textColor = prevCol;
            accTitleStyle.padding.left = prevPadLeft;

            string next = EditorGUI.TextField(fieldRect, value ?? "");
            GUILayout.Space(3f);
            return next;
        }

        public static VRC.Udon.UdonBehaviour ResolveDroppedUdonBehaviour(UnityEngine.Object obj)
        {
            if (obj == null) return null;
            if (obj is VRC.Udon.UdonBehaviour ub) return ub;
            if (obj is UdonSharpBehaviour usb)
                return UdonSharpEditorUtility.GetBackingUdonBehaviour(usb);
            if (obj is GameObject go)
                return go.GetComponent<VRC.Udon.UdonBehaviour>();
            if (obj is Component comp)
                return comp.GetComponent<VRC.Udon.UdonBehaviour>();
            return null;
        }

        public static string GetListenerDisplayName(VRC.Udon.UdonBehaviour behaviour)
        {
            if (behaviour == null) return "Drop UdonBehaviour or GameObject";
            UdonSharpBehaviour proxy = UdonSharpEditorUtility.GetProxyBehaviour(behaviour);
            if (proxy != null) return proxy.GetType().Name;
            if (behaviour.programSource != null && !string.IsNullOrEmpty(behaviour.programSource.name))
                return behaviour.programSource.name;
            return behaviour.gameObject != null ? behaviour.gameObject.name : "UdonBehaviour";
        }

        public static string DrawEventPickerRow(
            string label,
            VRC.Udon.UdonBehaviour target,
            string currentValue,
            string fallbackDefault,
            List<string> catalogEvents,
            bool changed,
            out bool isMissing)
        {
            EnsureStyles();
            string raw = currentValue ?? "";
            string fb = (fallbackDefault ?? "").Trim();
            string effective = string.IsNullOrEmpty(raw)
                ? fb
                : (raw == AvatarVerifyEventCatalog.None ? "" : raw.Trim());

            bool hasEvents = catalogEvents != null && catalogEvents.Count > 0;
            bool inCatalog = !string.IsNullOrEmpty(effective) && hasEvents && catalogEvents.Contains(effective);
            isMissing = target != null && !string.IsNullOrEmpty(effective) && !inCatalog;

            var values = new List<string>();
            var labels = new List<string>();

            values.Add(AvatarVerifyEventCatalog.None);
            labels.Add("(Don't send)");

            if (string.IsNullOrEmpty(raw))
            {
                values.Add("");
                if (string.IsNullOrEmpty(fb))
                    labels.Add("(Default: none)");
                else
                    labels.Add(isMissing ? $"! Default: {fb} (Missing)" : $"(Default: {fb})");
            }
            else if (raw != AvatarVerifyEventCatalog.None && !inCatalog)
            {
                values.Add(raw);
                labels.Add($"! {raw} (Missing)");
            }

            if (hasEvents)
            {
                for (int i = 0; i < catalogEvents.Count; i++)
                {
                    string ev = catalogEvents[i];
                    if (string.IsNullOrEmpty(ev)) continue;
                    values.Add(ev);
                    labels.Add(ev);
                }
            }

            int selectedIdx = 0;
            for (int i = 0; i < values.Count; i++)
            {
                if (string.Equals(values[i], raw, StringComparison.Ordinal))
                {
                    selectedIdx = i;
                    break;
                }
            }

            Rect row = GUILayoutUtility.GetRect(1f, 22f, GUILayout.ExpandWidth(true));
            float rmW = 20f;
            float maxLabelW = Mathf.Max(56f, row.width - rmW - 86f);
            float labelW = Mathf.Clamp(row.width * 0.34f, Mathf.Min(78f, maxLabelW), Mathf.Min(138f, maxLabelW));
            Rect labelRect = new Rect(row.x + 6f, row.y, Mathf.Max(48f, labelW - 6f), row.height);
            Rect rmRect = new Rect(row.xMax - rmW, row.y + 1f, rmW, 20f);
            Rect fieldRect = new Rect(labelRect.xMax + 6f, row.y + 1f, Mathf.Max(44f, rmRect.x - labelRect.xMax - 10f), 20f);

            var prevSize = accTitleStyle.fontSize;
            var prevRich = accTitleStyle.richText;
            var prevCol = accTitleStyle.normal.textColor;
            var prevPadLeft = accTitleStyle.padding.left;
            accTitleStyle.fontSize = 11;
            accTitleStyle.richText = true;
            accTitleStyle.padding.left = 0;
            accTitleStyle.normal.textColor = isMissing
                ? ColRed
                : (changed ? ColAmber : new Color(0.76f, 0.76f, 0.82f, 1f));
            string displayLabel = changed ? $"{label} <color=#FBBF24>●</color>" : label;
            GUI.Label(labelRect, displayLabel, accTitleStyle);
            accTitleStyle.fontSize = prevSize;
            accTitleStyle.richText = prevRich;
            accTitleStyle.normal.textColor = prevCol;
            accTitleStyle.padding.left = prevPadLeft;

            Color prevBg = GUI.backgroundColor;
            if (isMissing) GUI.backgroundColor = new Color(1f, 0.62f, 0.62f, 1f);
            int nextIdx = EditorGUI.Popup(fieldRect, selectedIdx, labels.ToArray());
            GUI.backgroundColor = prevBg;

            bool rmClicked = DrawInlineRemoveButton(rmRect);

            GUILayout.Space(2f);
            if (rmClicked) return AvatarVerifyEventCatalog.None;
            if (nextIdx >= 0 && nextIdx < values.Count)
                return values[nextIdx];
            return raw;
        }

        public static bool IsOutgoingEventActive(string currentValue, string fallbackDefault)
        {
            string raw = currentValue ?? "";
            if (raw == AvatarVerifyEventCatalog.None) return false;
            if (string.IsNullOrEmpty(raw)) return !string.IsNullOrEmpty((fallbackDefault ?? "").Trim());
            return true;
        }

        public static bool IsControlBoolActive(string currentValue)
        {
            string raw = (currentValue ?? "").Trim();
            return !string.IsNullOrEmpty(raw) && raw != AvatarVerifyEventCatalog.None;
        }

        public static bool IsControlEventActive(string currentValue)
        {
            string raw = (currentValue ?? "").Trim();
            return !string.IsNullOrEmpty(raw) && raw != AvatarVerifyEventCatalog.None;
        }

        public static string PickInitialEventValue(VRC.Udon.UdonBehaviour target, string fallbackDefault, List<string> catalogEvents)
        {
            string suggested = AvatarVerifyEventCatalog.SuggestDefault(target, fallbackDefault);
            if (!string.IsNullOrEmpty(suggested) && suggested != AvatarVerifyEventCatalog.None) return suggested;
            if (catalogEvents != null && catalogEvents.Count > 0) return catalogEvents[0];
            return "";
        }

        public static string PickInitialBoolValue(List<string> boolVars)
        {
            return (boolVars != null && boolVars.Count > 0) ? boolVars[0] : AvatarVerifyEventCatalog.None;
        }

        public static string PickInitialControlEventValue(List<string> controlEvents)
        {
            return (controlEvents != null && controlEvents.Count > 0) ? controlEvents[0] : AvatarVerifyEventCatalog.None;
        }

        public static string DrawControlEventPickerRow(
            string label,
            VRC.Udon.UdonBehaviour target,
            string currentValue,
            List<string> controlEvents,
            bool changed,
            out bool isMissing)
        {
            EnsureStyles();
            string raw = (currentValue ?? "").Trim();
            bool isNone = string.IsNullOrEmpty(raw) || raw == AvatarVerifyEventCatalog.None;
            bool hasEvents = controlEvents != null && controlEvents.Count > 0;
            bool inCatalog = !isNone && hasEvents && controlEvents.Contains(raw);
            isMissing = target != null && !isNone && !inCatalog;

            var values = new List<string>();
            var labels = new List<string>();
            values.Add(AvatarVerifyEventCatalog.None);
            labels.Add("(Not bound)");

            if (!isNone && !inCatalog)
            {
                values.Add(raw);
                labels.Add($"! {raw} (Missing)");
            }

            if (hasEvents)
            {
                for (int i = 0; i < controlEvents.Count; i++)
                {
                    string ev = controlEvents[i];
                    if (string.IsNullOrEmpty(ev)) continue;
                    values.Add(ev);
                    labels.Add(ev);
                }
            }

            int selectedIdx = 0;
            if (!isNone)
            {
                for (int i = 1; i < values.Count; i++)
                {
                    if (string.Equals(values[i], raw, StringComparison.Ordinal))
                    {
                        selectedIdx = i;
                        break;
                    }
                }
            }

            Rect row = GUILayoutUtility.GetRect(1f, 22f, GUILayout.ExpandWidth(true));
            float rmW = 20f;
            float maxLabelW = Mathf.Max(56f, row.width - rmW - 86f);
            float labelW = Mathf.Clamp(row.width * 0.34f, Mathf.Min(78f, maxLabelW), Mathf.Min(138f, maxLabelW));
            Rect labelRect = new Rect(row.x + 6f, row.y, Mathf.Max(48f, labelW - 6f), row.height);
            Rect rmRect = new Rect(row.xMax - rmW, row.y + 1f, rmW, 20f);
            Rect fieldRect = new Rect(labelRect.xMax + 6f, row.y + 1f, Mathf.Max(44f, rmRect.x - labelRect.xMax - 10f), 20f);

            var prevSize = accTitleStyle.fontSize;
            var prevRich = accTitleStyle.richText;
            var prevCol = accTitleStyle.normal.textColor;
            var prevPadLeft = accTitleStyle.padding.left;
            accTitleStyle.fontSize = 11;
            accTitleStyle.richText = true;
            accTitleStyle.padding.left = 0;
            accTitleStyle.normal.textColor = isMissing
                ? ColRed
                : (changed ? ColAmber : new Color(0.76f, 0.76f, 0.82f, 1f));
            string displayLabel = changed ? $"{label} <color=#FBBF24>●</color>" : label;
            GUI.Label(labelRect, displayLabel, accTitleStyle);
            accTitleStyle.fontSize = prevSize;
            accTitleStyle.richText = prevRich;
            accTitleStyle.normal.textColor = prevCol;
            accTitleStyle.padding.left = prevPadLeft;

            Color prevBg = GUI.backgroundColor;
            if (isMissing) GUI.backgroundColor = new Color(1f, 0.62f, 0.62f, 1f);
            int nextIdx = EditorGUI.Popup(fieldRect, selectedIdx, labels.ToArray());
            GUI.backgroundColor = prevBg;

            bool rmClicked = DrawInlineRemoveButton(rmRect);

            GUILayout.Space(2f);
            if (rmClicked) return AvatarVerifyEventCatalog.None;
            if (nextIdx >= 0 && nextIdx < values.Count)
                return values[nextIdx];
            return AvatarVerifyEventCatalog.None;
        }

        private static bool DrawInlineRemoveButton(Rect rmRect)
        {
            Event e = Event.current;
            bool hover = rmRect.Contains(e.mousePosition);
            DrawRoundedRect(
                rmRect,
                hover ? new Color(0.28f, 0.12f, 0.14f, 1f) : new Color(0.13f, 0.13f, 0.16f, 1f),
                hover ? ColRed : ColBorder,
                5f);
            var prevBSize = btnDarkTextStyle.fontSize;
            var prevBCol = btnDarkTextStyle.normal.textColor;
            btnDarkTextStyle.fontSize = 11;
            btnDarkTextStyle.normal.textColor = hover ? ColRed : ColMuted;
            GUI.Label(rmRect, new GUIContent("×", "Remove this binding"), btnDarkTextStyle);
            btnDarkTextStyle.fontSize = prevBSize;
            btnDarkTextStyle.normal.textColor = prevBCol;
            EditorGUIUtility.AddCursorRect(rmRect, MouseCursor.Link);
            if (e.type == EventType.MouseDown && e.button == 0 && hover)
            {
                GUI.changed = true;
                e.Use();
                return true;
            }
            return false;
        }

        public static string DrawBoolPickerRow(
            string label,
            VRC.Udon.UdonBehaviour target,
            string currentValue,
            List<string> boolVars,
            bool changed,
            out bool isMissing,
            string trueLabel = "is On",
            string falseLabel = "is Off")
        {
            EnsureStyles();
            string raw = (currentValue ?? "").Trim();
            bool isNone = string.IsNullOrEmpty(raw) || raw == AvatarVerifyEventCatalog.None;
            bool inverted = !isNone && raw.StartsWith("!");
            string varName = isNone ? "" : (inverted ? raw.Substring(1).Trim() : raw);
            if (string.IsNullOrEmpty(varName))
            {
                isNone = true;
                inverted = false;
            }

            bool hasBools = boolVars != null && boolVars.Count > 0;
            bool inCatalog = !isNone && hasBools && boolVars.Contains(varName);
            isMissing = target != null && !isNone && !inCatalog;

            var values = new List<string>();
            var labels = new List<string>();
            values.Add(AvatarVerifyEventCatalog.None);
            labels.Add("(Not bound)");

            if (!isNone && !inCatalog)
            {
                values.Add(varName);
                labels.Add($"! {varName} (Missing)");
            }

            if (hasBools)
            {
                for (int i = 0; i < boolVars.Count; i++)
                {
                    string v = boolVars[i];
                    if (string.IsNullOrEmpty(v)) continue;
                    values.Add(v);
                    labels.Add(v);
                }
            }

            int selectedIdx = 0;
            if (!isNone)
            {
                for (int i = 1; i < values.Count; i++)
                {
                    if (string.Equals(values[i], varName, StringComparison.Ordinal))
                    {
                        selectedIdx = i;
                        break;
                    }
                }
            }

            Rect row = GUILayoutUtility.GetRect(1f, 22f, GUILayout.ExpandWidth(true));
            float rmW = 20f;
            float condW = inverted ? Mathf.Min(86f, Mathf.Max(58f, row.width * 0.24f)) : 0f;
            float maxLabelW = Mathf.Max(56f, row.width - rmW - condW - 86f);
            float labelW = Mathf.Clamp(row.width * 0.34f, Mathf.Min(78f, maxLabelW), Mathf.Min(138f, maxLabelW));
            Rect labelRect = new Rect(row.x + 6f, row.y, Mathf.Max(48f, labelW - 6f), row.height);
            Rect rmRect = new Rect(row.xMax - rmW, row.y + 1f, rmW, 20f);
            Rect condRect = new Rect(rmRect.x - condW - (condW > 0f ? 4f : 0f), row.y + 1f, condW, 20f);
            float fieldRight = condW > 0f ? condRect.x - 4f : rmRect.x - 4f;
            Rect fieldRect = new Rect(labelRect.xMax + 6f, row.y + 1f, Mathf.Max(44f, fieldRight - (labelRect.xMax + 6f)), 20f);

            var prevSize = accTitleStyle.fontSize;
            var prevRich = accTitleStyle.richText;
            var prevCol = accTitleStyle.normal.textColor;
            var prevPadLeft = accTitleStyle.padding.left;
            accTitleStyle.fontSize = 11;
            accTitleStyle.richText = true;
            accTitleStyle.padding.left = 0;
            accTitleStyle.normal.textColor = isMissing
                ? ColRed
                : (changed ? ColAmber : new Color(0.76f, 0.76f, 0.82f, 1f));
            string displayLabel = changed ? $"{label} <color=#FBBF24>●</color>" : label;
            GUI.Label(labelRect, displayLabel, accTitleStyle);
            accTitleStyle.fontSize = prevSize;
            accTitleStyle.richText = prevRich;
            accTitleStyle.normal.textColor = prevCol;
            accTitleStyle.padding.left = prevPadLeft;

            Color prevBg = GUI.backgroundColor;
            if (isMissing) GUI.backgroundColor = new Color(1f, 0.62f, 0.62f, 1f);
            int nextIdx = EditorGUI.Popup(fieldRect, selectedIdx, labels.ToArray());
            GUI.backgroundColor = prevBg;

            string nextVar = (nextIdx >= 0 && nextIdx < values.Count) ? values[nextIdx] : AvatarVerifyEventCatalog.None;
            bool nextIsNone = string.IsNullOrEmpty(nextVar) || nextVar == AvatarVerifyEventCatalog.None;
            // Keep existing inverted bindings intact, but new selections always use On.
            bool nextInverted = !nextIsNone && inverted && nextVar == varName;
            if (nextInverted) GUI.Label(condRect, falseLabel + " (legacy)", EditorStyles.miniLabel);

            bool rmClicked = DrawInlineRemoveButton(rmRect);

            GUILayout.Space(2f);
            if (rmClicked || nextIsNone) return AvatarVerifyEventCatalog.None;
            return nextInverted ? ("!" + nextVar) : nextVar;
        }

        public static bool DrawLockedListenerHeader(string title, bool isOn, bool expanded)
        {
            EnsureStyles();
            Rect row = GUILayoutUtility.GetRect(1f, 24f, GUILayout.ExpandWidth(true));
            Event e = Event.current;
            bool hover = row.Contains(e.mousePosition);

            float chevW = 16f;
            float dotW = 14f;
            float lockW = 52f;
            float stateW = 34f;
            Rect chevRect = new Rect(row.x, row.y, chevW, row.height);
            Rect dotRect = new Rect(chevRect.xMax, row.y, dotW, row.height);
            Rect lockRect = new Rect(row.xMax - lockW, row.y + 2f, lockW, 20f);
            Rect stateRect = new Rect(lockRect.x - stateW - 6f, row.y, stateW, row.height);
            Rect titleRect = new Rect(dotRect.xMax + 2f, row.y, Mathf.Max(60f, stateRect.x - dotRect.xMax - 6f), row.height);

            var prevSize = accTitleStyle.fontSize;
            var prevCol = accTitleStyle.normal.textColor;
            var prevPadLeft = accTitleStyle.padding.left;
            var prevAlign = accTitleStyle.alignment;

            accTitleStyle.fontSize = 11;
            accTitleStyle.padding.left = 0;
            accTitleStyle.alignment = TextAnchor.MiddleLeft;
            accTitleStyle.normal.textColor = hover ? ColWhite : ColMuted;
            GUI.Label(chevRect, expanded ? "▾" : "▸", accTitleStyle);

            accTitleStyle.normal.textColor = isOn ? ColEmerald : ColMuted;
            GUI.Label(dotRect, "●", accTitleStyle);

            accTitleStyle.normal.textColor = hover ? ColWhite : new Color(0.90f, 0.90f, 0.94f, 1f);
            GUI.Label(titleRect, title, accTitleStyle);

            accTitleStyle.fontSize = 10;
            accTitleStyle.alignment = TextAnchor.MiddleRight;
            accTitleStyle.normal.textColor = isOn ? ColEmerald : ColAmber;
            GUI.Label(stateRect, isOn ? "On" : "Off", accTitleStyle);

            accTitleStyle.fontSize = prevSize;
            accTitleStyle.normal.textColor = prevCol;
            accTitleStyle.padding.left = prevPadLeft;
            accTitleStyle.alignment = prevAlign;

            DrawRoundedRect(lockRect, new Color(0.11f, 0.11f, 0.14f, 1f), ColBorder, 5f);
            var prevBSize = btnDarkTextStyle.fontSize;
            var prevBCol = btnDarkTextStyle.normal.textColor;
            btnDarkTextStyle.fontSize = 10;
            btnDarkTextStyle.normal.textColor = ColMuted;
            GUI.Label(lockRect, "Locked", btnDarkTextStyle);
            btnDarkTextStyle.fontSize = prevBSize;
            btnDarkTextStyle.normal.textColor = prevBCol;

            EditorGUIUtility.AddCursorRect(row, MouseCursor.Link);
            if (e.type == EventType.MouseDown && e.button == 0 && hover)
            {
                e.Use();
                return !expanded;
            }
            return expanded;
        }

        public static void DrawControlEventRow(string eventName, string description, bool justCopied, out bool copyClicked)
        {
            EnsureStyles();
            copyClicked = false;
            Rect row = GUILayoutUtility.GetRect(1f, 34f, GUILayout.ExpandWidth(true));
            Event e = Event.current;

            float btnW = 54f;
            Rect btnRect = new Rect(row.xMax - btnW, row.y + 7f, btnW, 20f);
            Rect nameRect = new Rect(row.x + 8f, row.y + 1f, Mathf.Max(80f, btnRect.x - row.x - 14f), 16f);
            Rect descRect = new Rect(row.x + 8f, row.y + 17f, Mathf.Max(80f, btnRect.x - row.x - 14f), 15f);

            var prevSize = accTitleStyle.fontSize;
            var prevCol = accTitleStyle.normal.textColor;
            var prevPadLeft = accTitleStyle.padding.left;
            accTitleStyle.fontSize = 11;
            accTitleStyle.padding.left = 0;
            accTitleStyle.normal.textColor = new Color(0.92f, 0.92f, 0.96f, 1f);
            GUI.Label(nameRect, eventName, accTitleStyle);
            accTitleStyle.fontSize = prevSize;
            accTitleStyle.normal.textColor = prevCol;
            accTitleStyle.padding.left = prevPadLeft;

            var prevLSize = accountLabelStyle.fontSize;
            var prevLCol = accountLabelStyle.normal.textColor;
            var prevLPad = accountLabelStyle.padding.left;
            accountLabelStyle.fontSize = 10;
            accountLabelStyle.padding.left = 0;
            accountLabelStyle.normal.textColor = ColMuted;
            GUI.Label(descRect, description, accountLabelStyle);
            accountLabelStyle.fontSize = prevLSize;
            accountLabelStyle.normal.textColor = prevLCol;
            accountLabelStyle.padding.left = prevLPad;

            bool hover = btnRect.Contains(e.mousePosition);
            DrawRoundedRect(
                btnRect,
                hover ? ColGhostHover : new Color(0.13f, 0.13f, 0.16f, 1f),
                justCopied ? ColEmerald : (hover ? new Color(0.45f, 0.45f, 0.52f, 1f) : ColBorder),
                5f);
            var prevBSize = btnDarkTextStyle.fontSize;
            var prevBCol = btnDarkTextStyle.normal.textColor;
            btnDarkTextStyle.fontSize = 10;
            btnDarkTextStyle.normal.textColor = justCopied ? ColEmerald : (hover ? Color.white : new Color(0.80f, 0.80f, 0.85f, 1f));
            GUI.Label(btnRect, justCopied ? "Copied" : "Copy", btnDarkTextStyle);
            btnDarkTextStyle.fontSize = prevBSize;
            btnDarkTextStyle.normal.textColor = prevBCol;

            EditorGUIUtility.AddCursorRect(btnRect, MouseCursor.Link);
            if (e.type == EventType.MouseDown && e.button == 0 && hover)
            {
                e.Use();
                copyClicked = true;
            }
            GUILayout.Space(2f);
        }

        public static void DrawLockedEventRow(string label, string value)
        {
            EnsureStyles();
            Rect row = GUILayoutUtility.GetRect(1f, 22f, GUILayout.ExpandWidth(true));
            float maxLabelW = Mathf.Max(56f, row.width - 86f);
            float labelW = Mathf.Clamp(row.width * 0.34f, Mathf.Min(78f, maxLabelW), Mathf.Min(128f, maxLabelW));
            Rect labelRect = new Rect(row.x + 6f, row.y, Mathf.Max(48f, labelW - 6f), row.height);
            Rect fieldRect = new Rect(labelRect.xMax + 6f, row.y + 1f, Mathf.Max(44f, row.width - labelW - 6f), 20f);

            var prevSize = accTitleStyle.fontSize;
            var prevCol = accTitleStyle.normal.textColor;
            var prevPadLeft = accTitleStyle.padding.left;
            accTitleStyle.fontSize = 11;
            accTitleStyle.padding.left = 0;
            accTitleStyle.normal.textColor = ColMuted;
            GUI.Label(labelRect, label, accTitleStyle);
            accTitleStyle.fontSize = prevSize;
            accTitleStyle.normal.textColor = prevCol;
            accTitleStyle.padding.left = prevPadLeft;

            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUI.Popup(fieldRect, 0, new[] { value });
            }
            GUILayout.Space(2f);
        }

        public static VRC.Udon.UdonBehaviour DrawListenerRow(int index, VRC.Udon.UdonBehaviour current, bool changed, out bool removeClicked)
        {
            return DrawListenerRowInternal(index, current, changed, showFoldout: false, expanded: true, out _, out removeClicked);
        }

        public static VRC.Udon.UdonBehaviour DrawListenerRow(int index, VRC.Udon.UdonBehaviour current, bool changed, bool expanded, out bool toggleExpanded, out bool removeClicked)
        {
            return DrawListenerRowInternal(index, current, changed, showFoldout: true, expanded: expanded, out toggleExpanded, out removeClicked);
        }

        private static VRC.Udon.UdonBehaviour DrawListenerRowInternal(int index, VRC.Udon.UdonBehaviour current, bool changed, bool showFoldout, bool expanded, out bool toggleExpanded, out bool removeClicked)
        {
            EnsureStyles();
            toggleExpanded = false;
            removeClicked = false;
            Rect row = GUILayoutUtility.GetRect(1f, 24f, GUILayout.ExpandWidth(true));
            Event e = Event.current;

            float chevW = showFoldout ? 16f : 0f;
            float idxW = 26f;
            float rmW = 24f;
            Rect toggleRect = new Rect(row.x, row.y, chevW + idxW, row.height);
            Rect chevRect = new Rect(row.x, row.y, chevW, row.height);
            Rect idxRect = new Rect(row.x + chevW, row.y, idxW, row.height);
            Rect rmRect = new Rect(row.xMax - rmW, row.y + 2f, rmW, 20f);
            Rect fieldRect = new Rect(idxRect.xMax + 4f, row.y + 2f, Mathf.Max(48f, rmRect.x - idxRect.xMax - 10f), 20f);

            var prevSize = accTitleStyle.fontSize;
            var prevCol = accTitleStyle.normal.textColor;
            var prevPadLeft = accTitleStyle.padding.left;
            accTitleStyle.fontSize = 11;
            accTitleStyle.padding.left = 0;

            bool hoverToggle = showFoldout && toggleRect.Contains(e.mousePosition);
            if (showFoldout)
            {
                accTitleStyle.normal.textColor = hoverToggle ? ColWhite : ColMuted;
                GUI.Label(chevRect, expanded ? "▾" : "▸", accTitleStyle);
                EditorGUIUtility.AddCursorRect(toggleRect, MouseCursor.Link);
                if (e.type == EventType.MouseDown && e.button == 0 && hoverToggle)
                {
                    e.Use();
                    toggleExpanded = true;
                }
            }

            accTitleStyle.normal.textColor = changed ? ColAmber : (hoverToggle ? ColWhite : ColMuted);
            GUI.Label(idxRect, $"#{index + 1}", accTitleStyle);
            accTitleStyle.fontSize = prevSize;
            accTitleStyle.normal.textColor = prevCol;
            accTitleStyle.padding.left = prevPadLeft;

            VRC.Udon.UdonBehaviour next = current;
            bool dragHandled = false;
            if ((e.type == EventType.DragUpdated || e.type == EventType.DragPerform) && fieldRect.Contains(e.mousePosition))
            {
                VRC.Udon.UdonBehaviour dragged = null;
                if (DragAndDrop.objectReferences != null)
                {
                    for (int i = 0; i < DragAndDrop.objectReferences.Length; i++)
                    {
                        dragged = ResolveDroppedUdonBehaviour(DragAndDrop.objectReferences[i]);
                        if (dragged != null) break;
                    }
                }
                if (dragged != null)
                {
                    DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                    if (e.type == EventType.DragPerform)
                    {
                        DragAndDrop.AcceptDrag();
                        next = dragged;
                        GUI.changed = true;
                        dragHandled = true;
                    }
                    e.Use();
                }
            }

            if (!dragHandled)
                next = (VRC.Udon.UdonBehaviour)EditorGUI.ObjectField(fieldRect, current, typeof(VRC.Udon.UdonBehaviour), true);

            bool hoverRm = rmRect.Contains(e.mousePosition);
            DrawRoundedRect(rmRect, hoverRm ? ColGhostHover : new Color(0.13f, 0.13f, 0.16f, 1f), hoverRm ? new Color(0.45f, 0.45f, 0.52f, 1f) : ColBorder, 5f);
            var prevBSize = btnDarkTextStyle.fontSize;
            var prevBCol = btnDarkTextStyle.normal.textColor;
            btnDarkTextStyle.fontSize = 11;
            btnDarkTextStyle.normal.textColor = hoverRm ? Color.white : new Color(0.75f, 0.75f, 0.80f, 1f);
            GUI.Label(rmRect, "×", btnDarkTextStyle);
            btnDarkTextStyle.fontSize = prevBSize;
            btnDarkTextStyle.normal.textColor = prevBCol;

            EditorGUIUtility.AddCursorRect(rmRect, MouseCursor.Link);
            if (e.type == EventType.MouseDown && e.button == 0 && rmRect.Contains(e.mousePosition))
            {
                e.Use();
                removeClicked = true;
            }

            GUILayout.Space(3f);
            return next;
        }

        public static AudioClip DrawClipFieldRow(string label, AudioClip clip, bool changed)
        {
            EnsureStyles();
            Rect row = GUILayoutUtility.GetRect(1f, 22f, GUILayout.ExpandWidth(true));
            float labelW = Mathf.Clamp(row.width * 0.38f, 96f, 140f);
            Rect labelRect = new Rect(row.x, row.y, labelW, row.height);
            Rect fieldRect = new Rect(labelRect.xMax + 6f, row.y + 1f, Mathf.Max(80f, row.width - labelW - 6f), 18f);

            var prevSize = accTitleStyle.fontSize;
            var prevRich = accTitleStyle.richText;
            var prevCol = accTitleStyle.normal.textColor;
            accTitleStyle.fontSize = 11;
            accTitleStyle.richText = true;
            accTitleStyle.normal.textColor = changed ? ColAmber : new Color(0.82f, 0.82f, 0.86f, 1f);
            string displayLabel = changed ? $"{label} <color=#FBBF24>●</color>" : label;
            GUI.Label(labelRect, displayLabel, accTitleStyle);
            accTitleStyle.fontSize = prevSize;
            accTitleStyle.richText = prevRich;
            accTitleStyle.normal.textColor = prevCol;

            AudioClip next = (AudioClip)EditorGUI.ObjectField(fieldRect, clip, typeof(AudioClip), false);
            GUILayout.Space(3f);
            return next;
        }

        public static void DrawMetricCardHeader(string label, ref bool enabled, string valueDisplay)
        {
            Rect hdr = GUILayoutUtility.GetRect(1f, 22f, GUILayout.ExpandWidth(true));
            Event e = Event.current;

            // Left-aligned pill switch (32x18)
            Rect sw = new Rect(hdr.x, hdr.y + (hdr.height - 18f) * 0.5f, 32f, 18f);
            Color trackBg = enabled ? ColEmerald : new Color(0.20f, 0.20f, 0.24f, 1f);
            Color trackBorder = enabled ? ColEmerald : new Color(0.32f, 0.32f, 0.38f, 1f);
            DrawRoundedRect(sw, trackBg, trackBorder, 9f);

            float knobX = enabled ? sw.xMax - 15f : sw.x + 3f;
            Rect knob = new Rect(knobX, sw.y + 3f, 12f, 12f);
            if (e.type == EventType.Repaint)
                GUI.DrawTexture(knob, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, Color.white, 0f, 6f);

            // Title next to switch on the left
            var prevL = accTitleStyle.fontSize;
            var prevLCol = accTitleStyle.normal.textColor;
            accTitleStyle.fontSize = 12;
            accTitleStyle.normal.textColor = enabled ? new Color(0.90f, 0.90f, 0.94f, 1f) : new Color(0.55f, 0.55f, 0.60f, 1f);
            GUI.Label(new Rect(sw.xMax + 8f, hdr.y, hdr.width * 0.45f, hdr.height), label, accTitleStyle);
            accTitleStyle.fontSize = prevL;
            accTitleStyle.normal.textColor = prevLCol;

            // Value aligned to the right (supports richText inline diff e.g. "300K → 150K")
            var prevR = statValStyle.fontSize;
            var prevAlign = statValStyle.alignment;
            var prevRCol = statValStyle.normal.textColor;
            var prevRich = statValStyle.richText;
            statValStyle.fontSize = 12;
            statValStyle.alignment = TextAnchor.MiddleRight;
            statValStyle.richText = true;
            statValStyle.normal.textColor = enabled ? new Color(0.92f, 0.92f, 0.95f, 1f) : new Color(0.48f, 0.48f, 0.53f, 1f);
            GUI.Label(new Rect(hdr.x + hdr.width * 0.40f, hdr.y, hdr.width * 0.60f, hdr.height), valueDisplay, statValStyle);
            statValStyle.fontSize = prevR;
            statValStyle.alignment = prevAlign;
            statValStyle.normal.textColor = prevRCol;
            statValStyle.richText = prevRich;

            // Clicking the header toggles the metric
            EditorGUIUtility.AddCursorRect(hdr, MouseCursor.Link);
            if (e.type == EventType.MouseDown && e.button == 0 && hdr.Contains(e.mousePosition))
            {
                enabled = !enabled;
                GUI.changed = true;
                e.Use();
            }
        }

        public static bool DrawFoldoutHeader(string label, bool expanded, bool hasPendingChanges)
        {
            EnsureStyles();
            Rect r = GUILayoutUtility.GetRect(1f, 24f, GUILayout.ExpandWidth(true));
            Event e = Event.current;
            if (r.Contains(e.mousePosition) && e.type == EventType.Repaint)
                GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, new Color(1f, 1f, 1f, 0.03f), 0f, 5f);

            string arrow = expanded ? "▼" : "▶";
            string dot = hasPendingChanges ? "  <color=#FBBF24>●</color>" : "";
            var prevSize = accTitleStyle.fontSize;
            var prevRich = accTitleStyle.richText;
            var prevCol = accTitleStyle.normal.textColor;
            accTitleStyle.fontSize = 13;
            accTitleStyle.richText = true;
            accTitleStyle.normal.textColor = Color.white;
            GUI.Label(new Rect(r.x + 2f, r.y, r.width - 4f, r.height), $"<color=#71717A>{arrow}</color>  {label}{dot}", accTitleStyle);
            accTitleStyle.fontSize = prevSize;
            accTitleStyle.richText = prevRich;
            accTitleStyle.normal.textColor = prevCol;

            EditorGUIUtility.AddCursorRect(r, MouseCursor.Link);
            if (e.type == EventType.MouseDown && e.button == 0 && r.Contains(e.mousePosition))
            {
                e.Use();
                return !expanded;
            }
            return expanded;
        }

        public static int DrawIntSliderRow(string label, int value, int min, int max, string valueDisplay)
        {
            EnsureStyles();
            Rect hdr = GUILayoutUtility.GetRect(1f, 20f, GUILayout.ExpandWidth(true));
            var prevL = accTitleStyle.fontSize;
            var prevLCol = accTitleStyle.normal.textColor;
            accTitleStyle.fontSize = 12;
            accTitleStyle.normal.textColor = new Color(0.88f, 0.88f, 0.92f, 1f);
            GUI.Label(new Rect(hdr.x, hdr.y, hdr.width * 0.6f, hdr.height), label, accTitleStyle);
            accTitleStyle.fontSize = prevL;
            accTitleStyle.normal.textColor = prevLCol;

            var prevR = statValStyle.fontSize;
            var prevAlign = statValStyle.alignment;
            statValStyle.fontSize = 12;
            statValStyle.alignment = TextAnchor.MiddleRight;
            GUI.Label(new Rect(hdr.x + hdr.width * 0.5f, hdr.y, hdr.width * 0.5f, hdr.height), valueDisplay, statValStyle);
            statValStyle.fontSize = prevR;
            statValStyle.alignment = prevAlign;

            int next = EditorGUILayout.IntSlider(value, min, max);
            GUILayout.Space(6f);
            return next;
        }

        public static float DrawFloatSliderRow(string label, float value, float min, float max, string valueDisplay)
        {
            EnsureStyles();
            Rect hdr = GUILayoutUtility.GetRect(1f, 20f, GUILayout.ExpandWidth(true));
            var prevL = accTitleStyle.fontSize;
            var prevLCol = accTitleStyle.normal.textColor;
            accTitleStyle.fontSize = 12;
            accTitleStyle.normal.textColor = new Color(0.88f, 0.88f, 0.92f, 1f);
            GUI.Label(new Rect(hdr.x, hdr.y, hdr.width * 0.6f, hdr.height), label, accTitleStyle);
            accTitleStyle.fontSize = prevL;
            accTitleStyle.normal.textColor = prevLCol;

            var prevR = statValStyle.fontSize;
            var prevAlign = statValStyle.alignment;
            var prevRich = statValStyle.richText;
            statValStyle.fontSize = 12;
            statValStyle.alignment = TextAnchor.MiddleRight;
            statValStyle.richText = true;
            GUI.Label(new Rect(hdr.x + hdr.width * 0.40f, hdr.y, hdr.width * 0.60f, hdr.height), valueDisplay, statValStyle);
            statValStyle.fontSize = prevR;
            statValStyle.alignment = prevAlign;
            statValStyle.richText = prevRich;

            float next = EditorGUILayout.Slider(value, min, max);
            GUILayout.Space(6f);
            return next;
        }

        public static void DrawSlimUpdateBanner(string latestVersion, out bool updateClicked, out bool dismissClicked)
        {
            EnsureStyles();
            updateClicked = false;
            dismissClicked = false;
            Rect bar = GUILayoutUtility.GetRect(1f, 36f, GUILayout.ExpandWidth(true));
            Color bg = new Color(0.11f, 0.11f, 0.13f, 1f);
            Color border = new Color(0.98f, 0.75f, 0.14f, 0.45f);
            if (Event.current.type == EventType.Repaint)
                DrawRoundedRect(bar, bg, border, 8f);

            const string btnLabel = "Update in VCC";
            var prevWhiteSize = btnWhiteTextStyle.fontSize;
            btnWhiteTextStyle.fontSize = 11;
            float btnW = Mathf.Max(98f, btnWhiteTextStyle.CalcSize(new GUIContent(btnLabel)).x + 18f);
            btnWhiteTextStyle.fontSize = prevWhiteSize;

            float closeW = 22f;
            float rightPad = 8f;
            Rect closeRect = new Rect(bar.xMax - rightPad - closeW, bar.y + 7f, closeW, 22f);
            Rect btnRect = new Rect(closeRect.x - 6f - btnW, bar.y + 6f, btnW, 24f);

            float textLeft = bar.x + 12f;
            float textW = Mathf.Max(0f, btnRect.x - textLeft - 8f);

            var prevTitleSize = cardTitleStyle.fontSize;
            var prevRich = cardTitleStyle.richText;
            var prevWrap = cardTitleStyle.wordWrap;
            var prevAlign = cardTitleStyle.alignment;
            cardTitleStyle.fontSize = 12;
            cardTitleStyle.richText = true;
            cardTitleStyle.wordWrap = false;
            cardTitleStyle.alignment = TextAnchor.MiddleLeft;
            GUI.Label(new Rect(textLeft, bar.y, textW, bar.height),
                "<color=#FBBF24>●</color>  Update <b>" + latestVersion + "</b> available", cardTitleStyle);
            cardTitleStyle.fontSize = prevTitleSize;
            cardTitleStyle.richText = prevRich;
            cardTitleStyle.wordWrap = prevWrap;
            cardTitleStyle.alignment = prevAlign;

            Event e = Event.current;
            bool btnHover = btnRect.Contains(e.mousePosition);
            DrawRoundedRect(btnRect, btnHover ? ColWhiteHover : ColWhite, ColWhite, 6f);
            btnWhiteTextStyle.fontSize = 11;
            GUI.Label(btnRect, btnLabel, btnWhiteTextStyle);
            btnWhiteTextStyle.fontSize = prevWhiteSize;
            EditorGUIUtility.AddCursorRect(btnRect, MouseCursor.Link);

            var prevDarkSize = btnDarkTextStyle.fontSize;
            var prevBtnColor = btnDarkTextStyle.normal.textColor;
            bool closeHover = closeRect.Contains(e.mousePosition);
            if (closeHover && e.type == EventType.Repaint)
                DrawRoundedRect(closeRect, new Color(0.20f, 0.20f, 0.24f, 1f), new Color(0.34f, 0.34f, 0.40f, 1f), 5f);
            btnDarkTextStyle.fontSize = 12;
            btnDarkTextStyle.normal.textColor = closeHover ? ColWhite : new Color(0.62f, 0.62f, 0.68f, 1f);
            GUI.Label(closeRect, "×", btnDarkTextStyle);
            btnDarkTextStyle.normal.textColor = prevBtnColor;
            btnDarkTextStyle.fontSize = prevDarkSize;
            EditorGUIUtility.AddCursorRect(closeRect, MouseCursor.Link);

            if (e.type == EventType.MouseDown && e.button == 0)
            {
                if (btnRect.Contains(e.mousePosition))
                {
                    e.Use();
                    updateClicked = true;
                }
                else if (closeRect.Contains(e.mousePosition))
                {
                    e.Use();
                    dismissClicked = true;
                }
            }
        }

        public static void DrawBottomPendingBar(string detailText, string applyLabel, bool canApply, out bool applyClicked, out bool revertClicked)
        {
            EnsureStyles();
            applyClicked = false;
            revertClicked = false;
            Rect bar = GUILayoutUtility.GetRect(1f, 70f, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(bar, new Color(0.11f, 0.10f, 0.08f, 1f));
                EditorGUI.DrawRect(new Rect(bar.x, bar.y, bar.width, 2f), ColAmber);
            }

            string finalApply = string.IsNullOrEmpty(applyLabel) ? "Apply" : applyLabel;
            var prevBtnSize = btnWhiteTextStyle.fontSize;
            btnWhiteTextStyle.fontSize = 12;
            float applyW = Mathf.Max(108f, btnWhiteTextStyle.CalcSize(new GUIContent(finalApply)).x + 24f);
            btnWhiteTextStyle.fontSize = prevBtnSize;
            float revertW = 74f;

            float rightCursor = bar.xMax - 14f;
            Rect applyRect = new Rect(rightCursor - applyW, bar.y + 17f, applyW, 36f);
            Rect revertRect = new Rect(applyRect.x - 8f - revertW, bar.y + 17f, revertW, 36f);

            float textLeft = bar.x + 14f;
            float textW = Mathf.Max(0f, revertRect.x - textLeft - 12f);

            var prevTitleSize = cardTitleStyle.fontSize;
            var prevRich = cardTitleStyle.richText;
            var prevWrap = cardTitleStyle.wordWrap;
            cardTitleStyle.fontSize = 14;
            cardTitleStyle.richText = true;
            cardTitleStyle.wordWrap = false;
            GUI.Label(new Rect(textLeft, bar.y + 13f, textW, 24f), "<color=#FBBF24>●</color>  Unsaved Changes", cardTitleStyle);
            cardTitleStyle.fontSize = prevTitleSize;
            cardTitleStyle.richText = prevRich;
            cardTitleStyle.wordWrap = prevWrap;

            var prevAccSize = accountLabelStyle.fontSize;
            accountLabelStyle.fontSize = 11;
            GUI.Label(new Rect(textLeft, bar.y + 39f, textW, 18f), $"<color=#A1A1AA>{detailText}</color>", accountLabelStyle);
            accountLabelStyle.fontSize = prevAccSize;

            Event e = Event.current;

            bool revHover = revertRect.Contains(e.mousePosition);
            Color revBg = revHover ? new Color(0.22f, 0.22f, 0.26f, 1f) : new Color(0.15f, 0.15f, 0.19f, 1f);
            DrawRoundedRect(revertRect, revBg, new Color(0.38f, 0.38f, 0.45f, 1f), 7f);
            var prevDarkSize = btnDarkTextStyle.fontSize;
            btnDarkTextStyle.fontSize = 12;
            GUI.Label(revertRect, "Revert", btnDarkTextStyle);
            btnDarkTextStyle.fontSize = prevDarkSize;
            EditorGUIUtility.AddCursorRect(revertRect, MouseCursor.Link);

            bool appHover = canApply && applyRect.Contains(e.mousePosition);
            Color appBg = canApply
                ? (appHover ? ColWhiteHover : ColWhite)
                : new Color(0.22f, 0.22f, 0.25f, 1f);
            Color appBorder = canApply ? ColWhite : new Color(0.30f, 0.30f, 0.35f, 1f);
            DrawRoundedRect(applyRect, appBg, appBorder, 7f);
            if (canApply)
            {
                btnWhiteTextStyle.fontSize = 12;
                GUI.Label(applyRect, finalApply, btnWhiteTextStyle);
                btnWhiteTextStyle.fontSize = prevBtnSize;
                EditorGUIUtility.AddCursorRect(applyRect, MouseCursor.Link);
            }
            else
            {
                var prevCol = btnDarkTextStyle.normal.textColor;
                btnDarkTextStyle.fontSize = 12;
                btnDarkTextStyle.normal.textColor = new Color(0.55f, 0.55f, 0.60f, 1f);
                GUI.Label(applyRect, finalApply, btnDarkTextStyle);
                btnDarkTextStyle.fontSize = prevDarkSize;
                btnDarkTextStyle.normal.textColor = prevCol;
            }

            if (e.type == EventType.MouseDown && e.button == 0)
            {
                if (revertRect.Contains(e.mousePosition))
                {
                    e.Use();
                    revertClicked = true;
                }
                else if (canApply && applyRect.Contains(e.mousePosition))
                {
                    e.Use();
                    applyClicked = true;
                }
            }
        }

        public static bool DrawBottomStatusBar(string statusLabel, string detailText, bool statusOk, string actionLabel, bool primaryAction)
        {
            return DrawBottomStatusBar(statusLabel, detailText, statusOk, actionLabel, primaryAction, showRefreshIcon: false, out _);
        }

        public static bool DrawBottomStatusBar(string statusLabel, string detailText, bool statusOk, string actionLabel, bool primaryAction, bool showRefreshIcon, out bool refreshClicked)
        {
            EnsureStyles();
            refreshClicked = false;
            Rect bar = GUILayoutUtility.GetRect(1f, 70f, GUILayout.ExpandWidth(true));
            Color accentCol = statusOk ? ColEmerald : ColAmber;
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(bar, new Color(0.09f, 0.09f, 0.11f, 1f));
                EditorGUI.DrawRect(new Rect(bar.x, bar.y, bar.width, 2f), accentCol);
            }

            string dotHex = statusOk ? "#34D399" : "#FBBF24";
            GUIStyle btnStyle = primaryAction ? btnWhiteTextStyle : btnDarkTextStyle;
            var prevBtnSize = btnStyle.fontSize;
            btnStyle.fontSize = 12;
            float btnW = Mathf.Max(140f, btnStyle.CalcSize(new GUIContent(actionLabel ?? "")).x + 26f);
            btnStyle.fontSize = prevBtnSize;

            float rightCursor = bar.xMax - 14f;
            Rect btnRect = new Rect(rightCursor - btnW, bar.y + 17f, btnW, 36f);
            Rect refreshRect = Rect.zero;
            if (showRefreshIcon)
            {
                float rSize = 36f;
                refreshRect = new Rect(btnRect.x - 8f - rSize, bar.y + 17f, rSize, rSize);
            }
            float textLeft = bar.x + 14f;
            float controlsLeft = showRefreshIcon ? refreshRect.x : btnRect.x;
            float textW = Mathf.Max(0f, controlsLeft - textLeft - 12f);

            var prevTitleSize = cardTitleStyle.fontSize;
            var prevRich = cardTitleStyle.richText;
            var prevWrap = cardTitleStyle.wordWrap;
            cardTitleStyle.fontSize = 15;
            cardTitleStyle.richText = true;
            cardTitleStyle.wordWrap = false;
            GUI.Label(new Rect(textLeft, bar.y + 13f, textW, 24f), $"<color={dotHex}>●</color>  {statusLabel}", cardTitleStyle);
            cardTitleStyle.fontSize = prevTitleSize;
            cardTitleStyle.richText = prevRich;
            cardTitleStyle.wordWrap = prevWrap;

            var prevAccSize = accountLabelStyle.fontSize;
            accountLabelStyle.fontSize = 11;
            GUI.Label(new Rect(textLeft, bar.y + 39f, textW, 18f), $"<color=#A1A1AA>{detailText}</color>", accountLabelStyle);
            accountLabelStyle.fontSize = prevAccSize;

            bool hover = btnRect.Contains(Event.current.mousePosition);
            Color bg = primaryAction
                ? (hover ? ColWhiteHover : ColWhite)
                : (hover ? new Color(0.22f, 0.22f, 0.26f, 1f) : new Color(0.15f, 0.15f, 0.19f, 1f));
            Color border = primaryAction ? ColWhite : new Color(0.38f, 0.38f, 0.45f, 1f);
            DrawRoundedRect(btnRect, bg, border, 7f);

            btnStyle.fontSize = 12;
            GUI.Label(btnRect, actionLabel, btnStyle);
            btnStyle.fontSize = prevBtnSize;
            EditorGUIUtility.AddCursorRect(btnRect, MouseCursor.Link);

            if (showRefreshIcon)
            {
                bool rHover = refreshRect.Contains(Event.current.mousePosition);
                Color rBg = rHover ? new Color(0.22f, 0.22f, 0.26f, 1f) : new Color(0.15f, 0.15f, 0.19f, 1f);
                Color rBorder = new Color(0.38f, 0.38f, 0.45f, 1f);
                DrawRoundedRect(refreshRect, rBg, rBorder, 7f);
                var prevIconSize = btnDarkTextStyle.fontSize;
                btnDarkTextStyle.fontSize = 15;
                GUI.Label(refreshRect, new GUIContent("↻", "Refresh Status"), btnDarkTextStyle);
                btnDarkTextStyle.fontSize = prevIconSize;
                EditorGUIUtility.AddCursorRect(refreshRect, MouseCursor.Link);
            }

            Event e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 0)
            {
                if (showRefreshIcon && refreshRect.Contains(e.mousePosition))
                {
                    e.Use();
                    refreshClicked = true;
                    return false;
                }
                if (btnRect.Contains(e.mousePosition))
                {
                    e.Use();
                    return true;
                }
            }
            return false;
        }

        public static void DrawSwissGateCard(string eyebrow, string title, string step1, string step2, Action drawButtons)
        {
            EnsureStyles();
            Rect r = EditorGUILayout.BeginVertical(cardBodyStyle);
            DrawRoundedRect(r, ColSurface, ColBorder, 10f);

            GUILayout.Label(eyebrow, eyebrowStyle);
            GUILayout.Space(2f);
            GUILayout.Label(title, cardTitleStyle);
            GUILayout.Space(8f);
            DrawHairline();
            GUILayout.Space(8f);

            GUILayout.Label(step1, bodyTextStyle);
            if (!string.IsNullOrEmpty(step2))
            {
                GUILayout.Space(6f);
                GUILayout.Label(step2, bodyTextStyle);
            }
            if (drawButtons != null)
            {
                GUILayout.Space(14f);
                drawButtons.Invoke();
            }
            EditorGUILayout.EndVertical();
        }

        public static bool RoundedButton(string label, float height = 30f, bool primaryWhite = false, float fixedWidth = 0f)
        {
            EnsureStyles();
            Rect rect = fixedWidth > 0f
                ? GUILayoutUtility.GetRect(fixedWidth, height, GUILayout.Width(fixedWidth))
                : GUILayoutUtility.GetRect(1f, height, GUILayout.ExpandWidth(true));

            bool hover = rect.Contains(Event.current.mousePosition);
            Color bg = primaryWhite
                ? (hover ? ColWhiteHover : ColWhite)
                : (hover ? ColGhostHover : ColGhost);
            Color border = primaryWhite ? ColWhite : new Color(0.28f, 0.28f, 0.33f, 1f);

            DrawRoundedRect(rect, bg, border, 7f);
            GUI.Label(rect, label, primaryWhite ? btnWhiteTextStyle : btnDarkTextStyle);
            EditorGUIUtility.AddCursorRect(rect, MouseCursor.Link);

            Event e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 0 && rect.Contains(e.mousePosition))
            {
                e.Use();
                return true;
            }
            return false;
        }

        public static bool DrawAccordionHeader(string indexNum, string title, string meta, bool expanded)
        {
            EnsureStyles();
            string toggleKey = "acc:" + title;
            expanded = ApplyPendingToggle(toggleKey, expanded);

            bool hasMeta = !string.IsNullOrEmpty(meta);
            float height = hasMeta ? 58f : 46f;
            Rect rect = GUILayoutUtility.GetRect(1f, height, GUILayout.ExpandWidth(true));
            bool hover = rect.Contains(Event.current.mousePosition);
            Color bg = expanded
                ? (hover ? new Color(0.16f, 0.16f, 0.19f, 1f) : ColAccOpen)
                : (hover ? new Color(0.12f, 0.12f, 0.15f, 1f) : ColAccClosed);
            Color border = expanded ? new Color(0.38f, 0.38f, 0.45f, 1f) : ColBorder;
            DrawRoundedRect(rect, bg, border, 10f);

            // Right-side chevron badge (28x28)
            Rect chevRect = new Rect(rect.xMax - 42f, rect.y + (rect.height - 28f) * 0.5f, 28f, 28f);
            DrawRoundedRect(chevRect, new Color(0.08f, 0.08f, 0.10f, 1f), expanded ? new Color(0.32f, 0.32f, 0.38f, 1f) : ColHairline, 7f);
            string arrow = expanded ? "▾" : "▸";
            var prevBtnSize = btnDarkTextStyle.fontSize;
            btnDarkTextStyle.fontSize = 14;
            GUI.Label(chevRect, arrow, btnDarkTextStyle);
            btnDarkTextStyle.fontSize = prevBtnSize;

            float textLeft = rect.x + 14f;
            float textW = Mathf.Max(100f, chevRect.x - textLeft - 10f);

            var prevTitleSize = accTitleStyle.fontSize;
            accTitleStyle.fontSize = 15;
            if (hasMeta)
            {
                GUI.Label(new Rect(textLeft, rect.y + 8f, textW, 22f), title, accTitleStyle);

                var prevAccSize = accountLabelStyle.fontSize;
                accountLabelStyle.fontSize = 12;
                GUI.Label(new Rect(textLeft, rect.y + 31f, textW, 20f), $"<color=#A1A1AA>{meta}</color>", accountLabelStyle);
                accountLabelStyle.fontSize = prevAccSize;
            }
            else
            {
                GUI.Label(new Rect(textLeft, rect.y + (rect.height - 24f) * 0.5f, textW, 24f), title, accTitleStyle);
            }
            accTitleStyle.fontSize = prevTitleSize;

            EditorGUIUtility.AddCursorRect(rect, MouseCursor.Link);
            Event e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 0 && rect.Contains(e.mousePosition))
            {
                QueueToggle(toggleKey);
                e.Use();
            }

            return expanded;
        }

        public static bool DrawEditableCard(
            string title,
            bool isEditing,
            string closedActionLabel,
            string openActionLabel,
            Action drawPreview,
            Action drawEditor)
        {
            EnsureStyles();
            string toggleKey = "card:" + title;
            isEditing = ApplyPendingToggle(toggleKey, isEditing);
            Rect cardRect = EditorGUILayout.BeginVertical(cardBodyStyle);
            DrawRoundedRect(cardRect, ColSurface, isEditing ? new Color(0.36f, 0.36f, 0.43f, 1f) : ColBorder, 10f);

            // Header row: Bold Title (left) + Edit / Done button (right)
            Rect headerRow = GUILayoutUtility.GetRect(1f, 28f, GUILayout.ExpandWidth(true));
            Rect btnRect = new Rect(headerRow.xMax - 68f, headerRow.y + 1f, 68f, 26f);

            var prevTitleSize = accTitleStyle.fontSize;
            accTitleStyle.fontSize = 15;
            GUI.Label(new Rect(headerRow.x, headerRow.y, Mathf.Max(100f, btnRect.x - headerRow.x - 10f), 28f), title, accTitleStyle);
            accTitleStyle.fontSize = prevTitleSize;

            bool btnHover = btnRect.Contains(Event.current.mousePosition);
            Color btnBg = isEditing
                ? (btnHover ? ColWhiteHover : ColWhite)
                : (btnHover ? new Color(0.20f, 0.20f, 0.24f, 1f) : new Color(0.14f, 0.14f, 0.17f, 1f));
            Color btnBorder = isEditing ? ColWhite : new Color(0.32f, 0.32f, 0.38f, 1f);
            DrawRoundedRect(btnRect, btnBg, btnBorder, 6f);
            GUI.Label(btnRect, isEditing ? openActionLabel : closedActionLabel, isEditing ? btnWhiteTextStyle : btnDarkTextStyle);
            EditorGUIUtility.AddCursorRect(btnRect, MouseCursor.Link);

            Event e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 0 && btnRect.Contains(e.mousePosition))
            {
                QueueToggle(toggleKey);
                e.Use();
            }

            GUILayout.Space(8f);
            drawPreview?.Invoke();

            if (isEditing && drawEditor != null)
            {
                GUILayout.Space(10f);
                DrawHairline();
                GUILayout.Space(6f);
                drawEditor.Invoke();
            }

            EditorGUILayout.EndVertical();
            GUILayout.Space(6f);
            return isEditing;
        }

        public static void DrawCardNote(string richText)
        {
            EnsureStyles();
            var prevSize = bodyTextStyle.fontSize;
            var prevCol = bodyTextStyle.normal.textColor;
            bodyTextStyle.fontSize = 11;
            bodyTextStyle.normal.textColor = new Color(0.82f, 0.82f, 0.86f, 1f);
            GUILayout.Label(richText, bodyTextStyle, GUILayout.MinWidth(0f), GUILayout.ExpandWidth(true));
            bodyTextStyle.fontSize = prevSize;
            bodyTextStyle.normal.textColor = prevCol;
        }

        public static void DrawSubHeader(string label)
        {
            EnsureStyles();
            GUILayout.Space(4f);
            var prevSize = cardTitleStyle.fontSize;
            var prevCol = cardTitleStyle.normal.textColor;
            cardTitleStyle.fontSize = 14;
            cardTitleStyle.normal.textColor = Color.white;
            GUILayout.Label(label, cardTitleStyle);
            cardTitleStyle.fontSize = prevSize;
            cardTitleStyle.normal.textColor = prevCol;
            GUILayout.Space(6f);
        }

        public static void BeginCardBody()
        {
            EnsureStyles();
            Rect r = EditorGUILayout.BeginVertical(cardBodyStyle);
            DrawRoundedRect(r, ColSurface, ColBorder, 8f);
        }

        public static void EndCardBody()
        {
            EditorGUILayout.EndVertical();
            GUILayout.Space(4f);
        }

        public static void DrawProp(SerializedObject so, string propName, string customLabel = null)
        {
            SerializedProperty prop = so.FindProperty(propName);
            if (prop == null) return;
            if (string.IsNullOrEmpty(customLabel))
                EditorGUILayout.PropertyField(prop, true);
            else
                EditorGUILayout.PropertyField(prop, new GUIContent(customLabel, prop.tooltip), true);
        }

        public static bool HasVRChatSdk()
        {
            try
            {
                Type apiUserType = Type.GetType("VRC.Core.APIUser, VRCCore-Editor");
                if (apiUserType != null) return true;
                foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    if (asm.GetType("VRC.Core.APIUser") != null) return true;
                }
            }
            catch { }
            return false;
        }

        public static bool TryGetVRChatLogin(out string displayName, out string avatarThumbUrl)
        {
            displayName = "";
            avatarThumbUrl = "";
            try
            {
                Type apiUserType = Type.GetType("VRC.Core.APIUser, VRCCore-Editor");
                if (apiUserType == null)
                {
                    foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                    {
                        apiUserType = asm.GetType("VRC.Core.APIUser");
                        if (apiUserType != null) break;
                    }
                }
                if (apiUserType == null) return false;

                PropertyInfo isLoggedInProp = apiUserType.GetProperty("IsLoggedIn", BindingFlags.Public | BindingFlags.Static);
                bool loggedIn = isLoggedInProp != null && (bool)isLoggedInProp.GetValue(null, null);
                if (!loggedIn) return false;

                PropertyInfo curUserProp = apiUserType.GetProperty("CurrentUser", BindingFlags.Public | BindingFlags.Static);
                object curUser = curUserProp != null ? curUserProp.GetValue(null, null) : null;
                if (curUser != null)
                {
                    PropertyInfo dnProp = apiUserType.GetProperty("displayName");
                    PropertyInfo unProp = apiUserType.GetProperty("username");
                    displayName = (dnProp?.GetValue(curUser, null) as string) ?? (unProp?.GetValue(curUser, null) as string) ?? "";

                    string icon = apiUserType.GetProperty("userIcon")?.GetValue(curUser, null) as string;
                    string picOverride = apiUserType.GetProperty("profilePicOverride")?.GetValue(curUser, null) as string;
                    string avThumb = apiUserType.GetProperty("currentAvatarThumbnailImageUrl")?.GetValue(curUser, null) as string;
                    avatarThumbUrl = !string.IsNullOrEmpty(icon) ? icon : (!string.IsNullOrEmpty(picOverride) ? picOverride : (avThumb ?? ""));
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static Type FindVrcApiType()
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("VRC.SDKBase.Editor.Api.VRCApi");
                if (t != null) return t;
            }
            return null;
        }

        public static async Task<Texture2D> FetchVrcImageAsync(string url)
        {
            if (string.IsNullOrEmpty(url)) return null;
            try
            {
                Type vrcApiType = FindVrcApiType();
                if (vrcApiType == null) return null;
                MethodInfo getImg = vrcApiType.GetMethod("GetImage", BindingFlags.Public | BindingFlags.Static);
                if (getImg == null) return null;
                var taskObj = getImg.Invoke(null, new object[] { url, false, CancellationToken.None }) as Task;
                if (taskObj == null) return null;
                await taskObj;
                PropertyInfo resProp = taskObj.GetType().GetProperty("Result");
                return resProp?.GetValue(taskObj, null) as Texture2D;
            }
            catch
            {
                return null;
            }
        }
    }

    [CustomEditor(typeof(AvatarVerifyScanner))]
    public class AvatarVerifyScannerInspector : Editor
    {
        private bool showLimits = true;
        private bool showHud = false;
        private bool showSound = false;
        private bool showEvents = false;
        private bool showDefaultEventNames = false;
        private bool showScan = false;
        private bool showRefs = false;

        public override void OnInspectorGUI()
        {
            if (UdonSharpGUI.DrawDefaultUdonSharpBehaviourHeader(target))
                return;

            var scanner = (AvatarVerifyScanner)target;
            serializedObject.Update();
            EditorGUILayout.Space(4f);

            AvatarVerifyGui.DrawSubHeader("Avatar Verify");
            if (AvatarVerifyGui.DrawActionRow("Control Panel", "Configure verification, HUD, sound and events", "Open", true))
                ProjectGAvatarVerifyControlPanel.ShowWindow();
            EditorGUILayout.Space(6f);
            AvatarVerifyGui.DrawSubHeader("Scanner settings");

            string limitsBadge = scanner.systemEnabled
                ? $"{scanner.limit:N0} tris · {scanner.verifyMaterialLimit} mats · {scanner.verifyVramLimitMB:0} MB"
                : "STARTS OFF (Pass all)";
            showLimits = AvatarVerifyGui.DrawAccordionHeader("01", "Avatar Limits", limitsBadge, showLimits);
            if (showLimits)
            {
                AvatarVerifyGui.BeginCardBody();
                AvatarVerifyGui.DrawProp(serializedObject, "systemEnabled", "Enable on Startup");
                AvatarVerifyGui.DrawProp(serializedObject, "checkTriangles", "Check Triangles");
                AvatarVerifyGui.DrawProp(serializedObject, "checkMaterials", "Check Materials");
                AvatarVerifyGui.DrawProp(serializedObject, "checkVram", "Check VRAM");
                AvatarVerifyGui.DrawProp(serializedObject, "limit", "Triangle Limit");
                AvatarVerifyGui.DrawProp(serializedObject, "limitIncludesParticles", "Include Particles");
                AvatarVerifyGui.DrawProp(serializedObject, "verifyMaterialLimit", "Material Slot Limit");
                AvatarVerifyGui.DrawProp(serializedObject, "verifyVramLimitMB", "VRAM Limit (MB)");
                AvatarVerifyGui.DrawProp(serializedObject, "meshBytesPerTriangle", "Mesh VRAM (B/tri)");
                AvatarVerifyGui.DrawProp(serializedObject, "meshRamBytesPerTriangle", "Mesh RAM (B/tri)");
                AvatarVerifyGui.EndCardBody();
            }

            string hudBadge = scanner.showBuiltInHud
                ? $"ON · {scanner.verifyHudDistance:0.00}m · Pass {scanner.verifyPassDisplaySeconds:0.#}s"
                : "OFF (Events only)";
            showHud = AvatarVerifyGui.DrawAccordionHeader("02", "Verify HUD", hudBadge, showHud);
            if (showHud)
            {
                AvatarVerifyGui.BeginCardBody();
                AvatarVerifyGui.DrawProp(serializedObject, "showBuiltInHud", "Show Built-in HUD");
                AvatarVerifyGui.DrawProp(serializedObject, "verifyHudDistance", "HUD Distance (m)");
                AvatarVerifyGui.DrawProp(serializedObject, "verifyHudVerticalOffset", "Vertical Offset (m)");
                AvatarVerifyGui.DrawProp(serializedObject, "verifyPassDisplaySeconds", "Pass Display Time (s)");
                AvatarVerifyGui.EndCardBody();
            }

            string soundBadge = scanner.verifySoundEnabled
                ? $"ON · {Mathf.RoundToInt(scanner.verifySoundVolume * 100f)}% · {scanner.verifySoundRepeatSeconds:0}s"
                : "OFF";
            showSound = AvatarVerifyGui.DrawAccordionHeader("03", "Verify Sound", soundBadge, showSound);
            if (showSound)
            {
                AvatarVerifyGui.BeginCardBody();
                AvatarVerifyGui.DrawProp(serializedObject, "verifySoundEnabled", "Enable Sound");
                AvatarVerifyGui.DrawProp(serializedObject, "verifySoundVolume", "Volume");
                AvatarVerifyGui.DrawProp(serializedObject, "verifySoundRepeatSeconds", "Repeat Cooldown (s)");
                EditorGUILayout.Space(4f);
                AvatarVerifyGui.DrawProp(serializedObject, "verifySoundSource", "AudioSource (2D)");
                AvatarVerifyGui.DrawProp(serializedObject, "verifyPassSound", "Pass Clip");
                AvatarVerifyGui.DrawProp(serializedObject, "verifyLimitSound", "Limit Exceeded Clip");
                AvatarVerifyGui.DrawProp(serializedObject, "verifyUnavailableSound", "Unable to Check Clip");
                AvatarVerifyGui.EndCardBody();
            }

            int listenerCount = 0;
            if (scanner.eventListeners != null)
            {
                for (int i = 0; i < scanner.eventListeners.Length; i++)
                    if (scanner.eventListeners[i] != null) listenerCount++;
            }
            string eventsBadge = listenerCount > 0 ? $"{listenerCount} listener{(listenerCount == 1 ? "" : "s")}" : "None";
            showEvents = AvatarVerifyGui.DrawAccordionHeader("04", "Events (External)", eventsBadge, showEvents);
            if (showEvents)
            {
                AvatarVerifyGui.BeginCardBody();
                DrawInspectorEvents(scanner);
                AvatarVerifyGui.EndCardBody();
            }

            string scanBadge = $"Scan {scanner.interval:0.#}s · Timeout {scanner.unavailableAfter:0}s";
            showScan = AvatarVerifyGui.DrawAccordionHeader("05", "Scan & Stability", scanBadge, showScan);
            if (showScan)
            {
                AvatarVerifyGui.BeginCardBody();
                AvatarVerifyGui.DrawProp(serializedObject, "interval", "Settle Scan Interval (s)");
                AvatarVerifyGui.DrawProp(serializedObject, "selfCheckInterval", "Settled Recheck (s)");
                AvatarVerifyGui.DrawProp(serializedObject, "textureRescan", "Texture Rescan (s)");
                AvatarVerifyGui.DrawProp(serializedObject, "stableReadings", "Stable Readings");
                AvatarVerifyGui.DrawProp(serializedObject, "measureTimeout", "Measure Timeout (s)");
                AvatarVerifyGui.DrawProp(serializedObject, "particleWindow", "Particle Window (s)");
                AvatarVerifyGui.DrawProp(serializedObject, "unavailableAfter", "Unavailable After (s)");
                AvatarVerifyGui.DrawProp(serializedObject, "includeLocalPlayer", "Include Local Player");
                AvatarVerifyGui.EndCardBody();
            }

            bool refsOk = scanner.scanCamera != null && scanner.counterShader != null && scanner.textureShader != null &&
                          scanner.resultTexture != null && scanner.verifyHudText != null && scanner.verifyHudPanel != null &&
                          scanner.verifyCardRoot != null;
            showRefs = AvatarVerifyGui.DrawAccordionHeader("06", "Internal References", refsOk ? "OK" : "Missing", showRefs);
            if (showRefs)
            {
                AvatarVerifyGui.BeginCardBody();
                AvatarVerifyGui.DrawProp(serializedObject, "scanCamera");
                AvatarVerifyGui.DrawProp(serializedObject, "counterShader");
                AvatarVerifyGui.DrawProp(serializedObject, "textureShader");
                AvatarVerifyGui.DrawProp(serializedObject, "resultTexture");
                EditorGUILayout.Space(4f);
                AvatarVerifyGui.DrawProp(serializedObject, "verifyHudText");
                AvatarVerifyGui.DrawProp(serializedObject, "verifyHudPanel");
                AvatarVerifyGui.DrawProp(serializedObject, "verifyCardRoot");
                AvatarVerifyGui.DrawProp(serializedObject, "verifyCardHeaderText");
                AvatarVerifyGui.DrawProp(serializedObject, "verifyCardOverBadgeText");
                AvatarVerifyGui.DrawProp(serializedObject, "verifyCardRowLeft");
                AvatarVerifyGui.DrawProp(serializedObject, "verifyCardRowRight");
                AvatarVerifyGui.DrawProp(serializedObject, "verifyCardTryBadgeText");
                AvatarVerifyGui.DrawProp(serializedObject, "verifyCardTryBodyText");
                AvatarVerifyGui.DrawProp(serializedObject, "verifyCardTrySubText");
                AvatarVerifyGui.DrawProp(serializedObject, "verifyCardOptBadgeText");
                AvatarVerifyGui.DrawProp(serializedObject, "verifyCardOptBodyText");
                AvatarVerifyGui.EndCardBody();
            }

            if (serializedObject.ApplyModifiedProperties())
                UdonSharpEditorUtility.CopyProxyToUdon(scanner);
        }

        private static string GetStringPropAt(SerializedProperty arrProp, int idx)
        {
            if (arrProp == null || idx < 0 || idx >= arrProp.arraySize) return "";
            return arrProp.GetArrayElementAtIndex(idx).stringValue ?? "";
        }

        private static void SetStringPropAt(SerializedProperty arrProp, int idx, int targetLen, string value)
        {
            if (arrProp == null) return;
            if (arrProp.arraySize < targetLen)
            {
                int prev = arrProp.arraySize;
                arrProp.arraySize = targetLen;
                for (int i = prev; i < targetLen; i++)
                    arrProp.GetArrayElementAtIndex(i).stringValue = "";
            }
            arrProp.GetArrayElementAtIndex(idx).stringValue = value ?? "";
        }

        private static void RemoveArrayElemIfPresent(SerializedProperty arrProp, int idx)
        {
            if (arrProp != null && idx >= 0 && idx < arrProp.arraySize)
                arrProp.DeleteArrayElementAtIndex(idx);
        }

        private void DrawInspectorEvents(AvatarVerifyScanner scanner)
        {
            SerializedProperty listenersProp = serializedObject.FindProperty("eventListeners");
            SerializedProperty pChecking = serializedObject.FindProperty("listenerOnChecking");
            SerializedProperty pPass = serializedObject.FindProperty("listenerOnPass");
            SerializedProperty pOver = serializedObject.FindProperty("listenerOnOverLimit");
            SerializedProperty pUnable = serializedObject.FindProperty("listenerOnUnable");
            SerializedProperty pOff = serializedObject.FindProperty("listenerOnChecksOff");
            SerializedProperty pRes = serializedObject.FindProperty("listenerOnResult");
            SerializedProperty pExemptVar = serializedObject.FindProperty("listenerExemptVar");
            SerializedProperty pSystemOnVar = serializedObject.FindProperty("listenerSystemOnVar");
            SerializedProperty pSystemOffVar = serializedObject.FindProperty("listenerSystemOffVar");
            if (listenersProp == null) return;

            int len = listenersProp.arraySize;
            EditorGUILayout.BeginHorizontal();
            AvatarVerifyGui.DrawCardNote("<b>Listeners</b>");
            GUILayout.FlexibleSpace();
            if (AvatarVerifyGui.RoundedButton("+ Add", 20f, primaryWhite: false, 56f))
            {
                int nextLen = len + 1;
                listenersProp.arraySize = nextLen;
                listenersProp.GetArrayElementAtIndex(len).objectReferenceValue = null;
                SetStringPropAt(pChecking, len, nextLen, AvatarVerifyEventCatalog.None);
                SetStringPropAt(pPass, len, nextLen, AvatarVerifyEventCatalog.None);
                SetStringPropAt(pOver, len, nextLen, AvatarVerifyEventCatalog.None);
                SetStringPropAt(pUnable, len, nextLen, AvatarVerifyEventCatalog.None);
                SetStringPropAt(pOff, len, nextLen, AvatarVerifyEventCatalog.None);
                SetStringPropAt(pRes, len, nextLen, AvatarVerifyEventCatalog.None);
                SetStringPropAt(pExemptVar, len, nextLen, AvatarVerifyEventCatalog.None);
                SetStringPropAt(pSystemOnVar, len, nextLen, AvatarVerifyEventCatalog.None);
                SetStringPropAt(pSystemOffVar, len, nextLen, AvatarVerifyEventCatalog.None);
                return;
            }
            EditorGUILayout.EndHorizontal();
            GUILayout.Space(4f);

            int removeIdx = -1;
            for (int i = 0; i < len; i++)
            {
                SerializedProperty elem = listenersProp.GetArrayElementAtIndex(i);
                var cur = elem.objectReferenceValue as VRC.Udon.UdonBehaviour;

                AvatarVerifyGui.BeginSubCard(enabled: cur != null);
                EditorGUI.BeginChangeCheck();
                VRC.Udon.UdonBehaviour nextTarget = AvatarVerifyGui.DrawListenerRow(i, cur, false, out bool rm);
                if (EditorGUI.EndChangeCheck() && nextTarget != cur)
                {
                    elem.objectReferenceValue = nextTarget;
                    if (nextTarget != null)
                    {
                        SetStringPropAt(pChecking, i, len, AvatarVerifyEventCatalog.SuggestDefault(nextTarget, scanner.eventOnChecking));
                        SetStringPropAt(pPass, i, len, AvatarVerifyEventCatalog.SuggestDefault(nextTarget, scanner.eventOnPass));
                        SetStringPropAt(pOver, i, len, AvatarVerifyEventCatalog.SuggestDefault(nextTarget, scanner.eventOnOverLimit));
                        SetStringPropAt(pUnable, i, len, AvatarVerifyEventCatalog.SuggestDefault(nextTarget, scanner.eventOnUnable));
                        SetStringPropAt(pOff, i, len, AvatarVerifyEventCatalog.SuggestDefault(nextTarget, scanner.eventOnChecksOff));
                        SetStringPropAt(pRes, i, len, AvatarVerifyEventCatalog.SuggestDefault(nextTarget, scanner.eventOnResultChanged));
                        SetStringPropAt(pExemptVar, i, len, AvatarVerifyEventCatalog.None);
                        SetStringPropAt(pSystemOnVar, i, len, AvatarVerifyEventCatalog.None);
                        SetStringPropAt(pSystemOffVar, i, len, AvatarVerifyEventCatalog.None);
                    }
                    else
                    {
                        SetStringPropAt(pChecking, i, len, AvatarVerifyEventCatalog.None);
                        SetStringPropAt(pPass, i, len, AvatarVerifyEventCatalog.None);
                        SetStringPropAt(pOver, i, len, AvatarVerifyEventCatalog.None);
                        SetStringPropAt(pUnable, i, len, AvatarVerifyEventCatalog.None);
                        SetStringPropAt(pOff, i, len, AvatarVerifyEventCatalog.None);
                        SetStringPropAt(pRes, i, len, AvatarVerifyEventCatalog.None);
                        SetStringPropAt(pExemptVar, i, len, AvatarVerifyEventCatalog.None);
                        SetStringPropAt(pSystemOnVar, i, len, AvatarVerifyEventCatalog.None);
                        SetStringPropAt(pSystemOffVar, i, len, AvatarVerifyEventCatalog.None);
                    }
                    cur = nextTarget;
                }
                if (rm) removeIdx = i;

                if (cur != null)
                {
                    List<string> catalogEvents = AvatarVerifyEventCatalog.GetCustomEvents(cur);
                    List<string> boolVars = AvatarVerifyEventCatalog.GetBoolVariables(cur);
                    string curChecking = GetStringPropAt(pChecking, i);
                    string curPass = GetStringPropAt(pPass, i);
                    string curOver = GetStringPropAt(pOver, i);
                    string curUnable = GetStringPropAt(pUnable, i);
                    string curOff = GetStringPropAt(pOff, i);
                    string curRes = GetStringPropAt(pRes, i);
                    string curExempt = GetStringPropAt(pExemptVar, i);
                    string curSystemOn = GetStringPropAt(pSystemOnVar, i);
                    string curSystemOff = GetStringPropAt(pSystemOffVar, i);

                    bool showChecking = AvatarVerifyGui.IsOutgoingEventActive(curChecking, scanner.eventOnChecking);
                    bool showPass = AvatarVerifyGui.IsOutgoingEventActive(curPass, scanner.eventOnPass);
                    bool showOver = AvatarVerifyGui.IsOutgoingEventActive(curOver, scanner.eventOnOverLimit);
                    bool showUnable = AvatarVerifyGui.IsOutgoingEventActive(curUnable, scanner.eventOnUnable);
                    bool showOff = AvatarVerifyGui.IsOutgoingEventActive(curOff, scanner.eventOnChecksOff);
                    bool showRes = AvatarVerifyGui.IsOutgoingEventActive(curRes, scanner.eventOnResultChanged);
                    bool showSysOn = AvatarVerifyGui.IsControlBoolActive(curSystemOn);
                    bool showSysOff = AvatarVerifyGui.IsControlBoolActive(curSystemOff);
                    bool showExempt = AvatarVerifyGui.IsControlBoolActive(curExempt);
                    var linkedCtrl = AvatarVerifyEventLinker.ReadBindings(cur, scanner);

                    bool anyOut = showChecking || showPass || showOver || showUnable || showOff || showRes;
                    bool anyLegacyBool = showSysOn || showSysOff || showExempt;
                    bool anyIn = anyLegacyBool || linkedCtrl.HasAny();

                    string nextChecking = curChecking, nextPass = curPass, nextOver = curOver, nextUnable = curUnable, nextOff = curOff, nextRes = curRes;
                    string nextSystemOn = curSystemOn, nextSystemOff = curSystemOff, nextExempt = curExempt;
                    bool missChecking = false, missPass = false, missOver = false, missUnable = false, missOff = false, missRes = false;
                    bool missSysOn = false, missSysOff = false, missExempt = false;

                    if (anyOut)
                    {
                        if (anyIn) AvatarVerifyGui.DrawCardNote("<b>Events (Outgoing)</b>");
                        if (showChecking) nextChecking = AvatarVerifyGui.DrawEventPickerRow("Checking", cur, curChecking, scanner.eventOnChecking, catalogEvents, false, out missChecking);
                        if (showPass) nextPass = AvatarVerifyGui.DrawEventPickerRow("Pass", cur, curPass, scanner.eventOnPass, catalogEvents, false, out missPass);
                        if (showOver) nextOver = AvatarVerifyGui.DrawEventPickerRow("Over Limit", cur, curOver, scanner.eventOnOverLimit, catalogEvents, false, out missOver);
                        if (showUnable) nextUnable = AvatarVerifyGui.DrawEventPickerRow("Unable to Check", cur, curUnable, scanner.eventOnUnable, catalogEvents, false, out missUnable);
                        if (showOff) nextOff = AvatarVerifyGui.DrawEventPickerRow("All Checks Off", cur, curOff, scanner.eventOnChecksOff, catalogEvents, false, out missOff);
                        if (showRes) nextRes = AvatarVerifyGui.DrawEventPickerRow("Any Result", cur, curRes, scanner.eventOnResultChanged, catalogEvents, false, out missRes);
                    }

                    if (anyOut && anyIn)
                    {
                        GUILayout.Space(4f);
                        AvatarVerifyGui.DrawHairline();
                        GUILayout.Space(4f);
                    }

                    if (anyIn)
                    {
                        if (anyOut) AvatarVerifyGui.DrawCardNote("<b>Control (Incoming)</b>");
                        if (AvatarVerifyEventLinker.ControlEventBindings.IsActive(linkedCtrl.toggleEvent))
                            AvatarVerifyGui.DrawLockedEventRow("Toggle Checking", linkedCtrl.toggleEvent + " (Linked)");
                        if (AvatarVerifyEventLinker.ControlEventBindings.IsActive(linkedCtrl.systemOnEvent))
                            AvatarVerifyGui.DrawLockedEventRow("Turn Checking On", linkedCtrl.systemOnEvent + " (Linked)");
                        if (AvatarVerifyEventLinker.ControlEventBindings.IsActive(linkedCtrl.systemOffEvent))
                            AvatarVerifyGui.DrawLockedEventRow("Turn Checking Off", linkedCtrl.systemOffEvent + " (Linked)");
                        if (AvatarVerifyEventLinker.ControlEventBindings.IsActive(linkedCtrl.exemptEvent))
                            AvatarVerifyGui.DrawLockedEventRow("Bypass (Skip Check)", linkedCtrl.exemptEvent + " (Linked)");
                        if (AvatarVerifyEventLinker.ControlEventBindings.IsActive(linkedCtrl.clearExemptEvent))
                            AvatarVerifyGui.DrawLockedEventRow("Clear Bypass", linkedCtrl.clearExemptEvent + " (Linked)");
                        if (showSysOn) nextSystemOn = AvatarVerifyGui.DrawBoolPickerRow("Turn On (legacy)", cur, curSystemOn, boolVars, false, out missSysOn, "becomes On", "becomes Off");
                        if (showSysOff) nextSystemOff = AvatarVerifyGui.DrawBoolPickerRow("Turn Off (legacy)", cur, curSystemOff, boolVars, false, out missSysOff, "becomes On", "becomes Off");
                        if (showExempt) nextExempt = AvatarVerifyGui.DrawBoolPickerRow("Bypass (legacy)", cur, curExempt, boolVars, false, out missExempt, "is On", "is Off");
                    }

                    if (!anyOut && !anyIn)
                        AvatarVerifyGui.DrawCardNote("<color=#8E8E98>No bindings yet — click <b>+ Add</b> for outgoing events, or open the Avatar Verify Window to link Control Events.</color>");

                    bool hasUnbound = !(showChecking && showPass && showOver && showUnable && showOff && showRes);
                    if (hasUnbound)
                    {
                        GUILayout.Space(2f);
                        EditorGUILayout.BeginHorizontal();
                        GUILayout.FlexibleSpace();
                        if (AvatarVerifyGui.RoundedButton("+ Add ▾", 20f, primaryWhite: false, 70f))
                        {
                            int slotIdx = i;
                            int totalLen = len;
                            var targetBehaviour = cur;
                            var evList = catalogEvents;
                            var menu = new GenericMenu();
                            Action<string, string, string> addOutItem = (menuLabel, propName, fb) =>
                            {
                                if (evList.Count > 0)
                                {
                                    menu.AddItem(new GUIContent("Events (Outgoing)/" + menuLabel), false, () =>
                                    {
                                        serializedObject.Update();
                                        SerializedProperty p = serializedObject.FindProperty(propName);
                                        SetStringPropAt(p, slotIdx, totalLen, AvatarVerifyGui.PickInitialEventValue(targetBehaviour, fb, evList));
                                        serializedObject.ApplyModifiedProperties();
                                    });
                                }
                                else
                                {
                                    menu.AddDisabledItem(new GUIContent("Events (Outgoing)/" + menuLabel + " (no custom events)"));
                                }
                            };
                            if (!showChecking) addOutItem("Checking", "listenerOnChecking", scanner.eventOnChecking);
                            if (!showPass) addOutItem("Pass", "listenerOnPass", scanner.eventOnPass);
                            if (!showOver) addOutItem("Over Limit", "listenerOnOverLimit", scanner.eventOnOverLimit);
                            if (!showUnable) addOutItem("Unable to Check", "listenerOnUnable", scanner.eventOnUnable);
                            if (!showOff) addOutItem("All Checks Off", "listenerOnChecksOff", scanner.eventOnChecksOff);
                            if (!showRes) addOutItem("Any Result", "listenerOnResult", scanner.eventOnResultChanged);
                            menu.ShowAsContext();
                        }
                        EditorGUILayout.EndHorizontal();
                    }

                    if (!string.Equals(nextChecking, curChecking, StringComparison.Ordinal)) SetStringPropAt(pChecking, i, len, nextChecking);
                    if (!string.Equals(nextPass, curPass, StringComparison.Ordinal)) SetStringPropAt(pPass, i, len, nextPass);
                    if (!string.Equals(nextOver, curOver, StringComparison.Ordinal)) SetStringPropAt(pOver, i, len, nextOver);
                    if (!string.Equals(nextUnable, curUnable, StringComparison.Ordinal)) SetStringPropAt(pUnable, i, len, nextUnable);
                    if (!string.Equals(nextOff, curOff, StringComparison.Ordinal)) SetStringPropAt(pOff, i, len, nextOff);
                    if (!string.Equals(nextRes, curRes, StringComparison.Ordinal)) SetStringPropAt(pRes, i, len, nextRes);
                    if (!string.Equals(nextExempt, curExempt, StringComparison.Ordinal)) SetStringPropAt(pExemptVar, i, len, nextExempt);
                    if (!string.Equals(nextSystemOn, curSystemOn, StringComparison.Ordinal)) SetStringPropAt(pSystemOnVar, i, len, nextSystemOn);
                    if (!string.Equals(nextSystemOff, curSystemOff, StringComparison.Ordinal)) SetStringPropAt(pSystemOffVar, i, len, nextSystemOff);

                    if (missChecking || missPass || missOver || missUnable || missOff || missRes || missExempt || missSysOn || missSysOff)
                        AvatarVerifyGui.DrawCardNote("<color=#F87171>Some selected events or bool variables were not found on this script.</color>");
                }
                AvatarVerifyGui.EndSubCard();
            }

            if (removeIdx >= 0)
            {
                if (listenersProp.GetArrayElementAtIndex(removeIdx).objectReferenceValue != null)
                    listenersProp.GetArrayElementAtIndex(removeIdx).objectReferenceValue = null;
                listenersProp.DeleteArrayElementAtIndex(removeIdx);
                RemoveArrayElemIfPresent(pChecking, removeIdx);
                RemoveArrayElemIfPresent(pPass, removeIdx);
                RemoveArrayElemIfPresent(pOver, removeIdx);
                RemoveArrayElemIfPresent(pUnable, removeIdx);
                RemoveArrayElemIfPresent(pOff, removeIdx);
                RemoveArrayElemIfPresent(pRes, removeIdx);
                RemoveArrayElemIfPresent(pExemptVar, removeIdx);
                RemoveArrayElemIfPresent(pSystemOnVar, removeIdx);
                RemoveArrayElemIfPresent(pSystemOffVar, removeIdx);
            }
        }
    }

    [CustomEditor(typeof(AvatarVerifyUploader))]
    public class AvatarVerifyUploaderInspector : Editor
    {
        private bool showSettings = true;
        private bool showFiltering = false;
        private bool showUrls = false;

        public override void OnInspectorGUI()
        {
            if (UdonSharpGUI.DrawDefaultUdonSharpBehaviourHeader(target))
                return;

            var uploader = (AvatarVerifyUploader)target;
            serializedObject.Update();

            int scanCount = uploader.packedUrls != null ? uploader.packedUrls.Length : 0;
            int chCount = uploader.chByteUrls != null ? uploader.chByteUrls.Length : 0;

            EditorGUILayout.Space(4f);
            if (AvatarVerifyGui.RoundedButton("Open Avatar Verify Window", 28f, primaryWhite: true))
                ProjectGAvatarVerifyControlPanel.ShowWindow();
            EditorGUILayout.Space(6f);

            showSettings = AvatarVerifyGui.DrawAccordionHeader("01", "UPLOAD SETTINGS", uploader.uploadEnabled ? "ON" : "OFF", showSettings);
            if (showSettings)
            {
                AvatarVerifyGui.BeginCardBody();
                AvatarVerifyGui.DrawProp(serializedObject, "uploadEnabled", "Upload Enabled");
                AvatarVerifyGui.DrawProp(serializedObject, "sendVisit", "Send World Visit");
                AvatarVerifyGui.DrawProp(serializedObject, "sendPlayerName", "Send Player Name");
                AvatarVerifyGui.DrawProp(serializedObject, "sendExactStats", "Send Exact Stats");
                AvatarVerifyGui.DrawProp(serializedObject, "reportErrors", "Report Scanner Errors");
                AvatarVerifyGui.DrawProp(serializedObject, "includeApprox", "Include Approx Readings");
                AvatarVerifyGui.DrawProp(serializedObject, "checkInterval", "Check Interval (s)");
                AvatarVerifyGui.DrawProp(serializedObject, "minSendCooldown", "Min Send Cooldown (s)");
                AvatarVerifyGui.DrawProp(serializedObject, "debugLog", "Debug Log");
                AvatarVerifyGui.EndCardBody();
            }

            string filterBadge = $"Peak {(uploader.trackAvatarPeak ? "ON" : "OFF")} · Epoch {uploader.dataEpoch}";
            showFiltering = AvatarVerifyGui.DrawAccordionHeader("02", "AVATAR FILTER & PERSISTENCE", filterBadge, showFiltering);
            if (showFiltering)
            {
                AvatarVerifyGui.BeginCardBody();
                AvatarVerifyGui.DrawProp(serializedObject, "minTriangles", "Min Triangles");
                AvatarVerifyGui.DrawProp(serializedObject, "minMaterials", "Min Materials");
                AvatarVerifyGui.DrawProp(serializedObject, "meshBytesPerTriangle", "Mesh VRAM (B/tri)");
                AvatarVerifyGui.DrawProp(serializedObject, "trackAvatarPeak", "Track Avatar Peak");
                AvatarVerifyGui.DrawProp(serializedObject, "rememberAvatarBodies", "Remember Avatar Bodies");
                AvatarVerifyGui.DrawProp(serializedObject, "persistSentBuckets", "Persist Sent Buckets");
                AvatarVerifyGui.DrawProp(serializedObject, "dataEpoch", "Data Epoch");
                AvatarVerifyGui.EndCardBody();
            }

            int totalBaked = scanCount + (uploader.errorUrls != null ? uploader.errorUrls.Length : 0) + chCount +
                             (uploader.visitUrl != null ? 1 : 0) + (uploader.chClaimUrl != null ? 1 : 0) +
                             (uploader.chStatusUrls != null ? uploader.chStatusUrls.Length : 0) +
                             (uploader.chResetUrls != null ? uploader.chResetUrls.Length : 0) +
                             (uploader.chDoneStatUrls != null ? uploader.chDoneStatUrls.Length : 0) +
                             (uploader.chDoneNameUrls != null ? uploader.chDoneNameUrls.Length : 0);
            showUrls = AvatarVerifyGui.DrawAccordionHeader("03", "PRE-BAKED VRCURLS", $"{totalBaked} URLs", showUrls);
            if (showUrls)
            {
                AvatarVerifyGui.BeginCardBody();
                AvatarVerifyGui.DrawProp(serializedObject, "visitUrl");
                AvatarVerifyGui.DrawProp(serializedObject, "chClaimUrl");
                AvatarVerifyGui.DrawProp(serializedObject, "packedUrls");
                AvatarVerifyGui.DrawProp(serializedObject, "errorUrls");
                AvatarVerifyGui.DrawProp(serializedObject, "chByteUrls");
                AvatarVerifyGui.DrawProp(serializedObject, "chStatusUrls");
                AvatarVerifyGui.DrawProp(serializedObject, "chResetUrls");
                AvatarVerifyGui.DrawProp(serializedObject, "chDoneStatUrls");
                AvatarVerifyGui.DrawProp(serializedObject, "chDoneNameUrls");
                AvatarVerifyGui.EndCardBody();
            }

            if (serializedObject.ApplyModifiedProperties())
                UdonSharpEditorUtility.CopyProxyToUdon(uploader);
        }
    }

    [CustomEditor(typeof(AvatarVerifyPlayerSync))]
    public class AvatarVerifyPlayerSyncInspector : Editor
    {
        private bool showDetails = false;

        public override void OnInspectorGUI()
        {
            if (UdonSharpGUI.DrawDefaultUdonSharpBehaviourHeader(target))
                return;

            var sync = (AvatarVerifyPlayerSync)target;
            EditorGUILayout.Space(4f);
            showDetails = AvatarVerifyGui.DrawAccordionHeader(
                "01",
                "PLAYER SYNC STATUS",
                sync.avHas ? $"Gen {sync.avGen} · {sync.avTris:N0} tris" : "VRCPlayerObject",
                showDetails);

            if (showDetails)
            {
                AvatarVerifyGui.BeginCardBody();
                EditorGUILayout.HelpBox(
                    "VRCPlayerObject automatically clones this component per player so AvatarVerifyScanner can write stats and AvatarVerifyUploader can read the same data.",
                    MessageType.Info);
                using (new EditorGUI.DisabledScope(true))
                {
                    EditorGUILayout.Toggle("Has Data", sync.avHas);
                    EditorGUILayout.IntField("Status (0=Meas,1=Settled,2=Approx)", sync.avStatus);
                    EditorGUILayout.IntField("Generation", sync.avGen);
                    EditorGUILayout.IntField("Triangles", sync.avTris);
                    EditorGUILayout.IntField("Materials", sync.avMats);
                    EditorGUILayout.FloatField("Texture MB", sync.avTexMB);
                }
                AvatarVerifyGui.EndCardBody();
            }
        }
    }

    internal enum AvatarVerifyInstallState
    {
        NotInScene,
        Partial,
        NotUploaded,
        Unverified,
        Installed,
        Modified,
    }

    /// <summary>
    /// Tracks VRChat SDK world builds (via AvatarVerifyBuildCheck.OnBuildRequested) and upload success
    /// (IVRCSdkBuilderApi.OnSdkUploadSuccess). Marks Installed only when an upload consumes a matching
    /// build-time snapshot from the same session and scene; otherwise stays conservative (Modified / Unverified).
    /// </summary>
    [InitializeOnLoad]
    internal static class AvatarVerifyUploadTracker
    {
        private const string PrefHashPrefix = "ProjectG_AV_UploadedHash_v2_";
        private const string PrefScenePrefix = "ProjectG_AV_UploadedScene_v2_";
        private const string PrefUnverifiedPrefix = "ProjectG_AV_Unverified_v2_";

        private const string SessPendingHash = "ProjectG_AV_PendingBuildHash";
        private const string SessPendingBp = "ProjectG_AV_PendingBuildBp";
        private const string SessPendingScene = "ProjectG_AV_PendingBuildScene";
        private const string SessPendingTicks = "ProjectG_AV_PendingBuildTicks";
        private const string SessPendingComplete = "ProjectG_AV_PendingBuildComplete";

        private static readonly TimeSpan MaxBuildToUploadWindow = TimeSpan.FromMinutes(30);
        private static IVRCSdkBuilderApi hookedBuilder;

        static AvatarVerifyUploadTracker()
        {
            VRCSdkControlPanel.OnSdkPanelEnable -= HandleSdkPanelEnable;
            VRCSdkControlPanel.OnSdkPanelEnable += HandleSdkPanelEnable;
            TryHookBuilder();
        }

        private static void HandleSdkPanelEnable(object sender, EventArgs e)
        {
            TryHookBuilder();
        }

        public static void TryHookBuilder()
        {
            if (VRCSdkControlPanel.window == null) return;
            try
            {
                if (VRCSdkControlPanel.TryGetBuilder<IVRCSdkBuilderApi>(out var builder) && builder != null)
                {
                    if (hookedBuilder == builder) return;
                    if (hookedBuilder != null)
                        hookedBuilder.OnSdkUploadSuccess -= HandleUploadSuccess;
                    hookedBuilder = builder;
                    hookedBuilder.OnSdkUploadSuccess += HandleUploadSuccess;
                }
            }
            catch { }
        }

        /// <summary>
        /// Captures the Avatar Verify scene snapshot at build-request time so edits made during
        /// build/upload or older "Last Build" uploads cannot falsely mark the scene as Installed.
        /// </summary>
        public static void RecordBuildSnapshot()
        {
            var scanner = UnityEngine.Object.FindObjectOfType<AvatarVerifyScanner>(true);
            var uploader = UnityEngine.Object.FindObjectOfType<AvatarVerifyUploader>(true);
            var sync = UnityEngine.Object.FindObjectOfType<AvatarVerifyPlayerSync>(true);
            bool complete = scanner != null && uploader != null && sync != null;

            string hash = complete ? ComputeConfigHash(scanner, uploader, sync) : "";
            string bpId = ProjectGAvatarVerifySetup.DetectSceneBlueprintId() ?? "";
            string scenePath = UnityEngine.SceneManagement.SceneManager.GetActiveScene().path ?? "";

            SessionState.SetString(SessPendingHash, hash);
            SessionState.SetString(SessPendingBp, bpId);
            SessionState.SetString(SessPendingScene, scenePath);
            SessionState.SetString(SessPendingTicks, DateTime.UtcNow.Ticks.ToString());
            SessionState.SetBool(SessPendingComplete, complete);
        }

        public static void ClearPendingBuildSnapshot()
        {
            SessionState.EraseString(SessPendingHash);
            SessionState.EraseString(SessPendingBp);
            SessionState.EraseString(SessPendingScene);
            SessionState.EraseString(SessPendingTicks);
            SessionState.EraseBool(SessPendingComplete);
        }

        private static void HandleUploadSuccess(object sender, string uploadedBlueprintId)
        {
            string bpId = ProjectGAvatarVerifySetup.IsValidBlueprintId(uploadedBlueprintId)
                ? uploadedBlueprintId
                : ProjectGAvatarVerifySetup.DetectSceneBlueprintId();

            string pendingHash = SessionState.GetString(SessPendingHash, "");
            string pendingBp = SessionState.GetString(SessPendingBp, "");
            string pendingScene = SessionState.GetString(SessPendingScene, "");
            string pendingTicksRaw = SessionState.GetString(SessPendingTicks, "");
            bool pendingComplete = SessionState.GetBool(SessPendingComplete, false);

            // Always consume pending snapshot so a subsequent "Upload Last Build" cannot reuse it.
            ClearPendingBuildSnapshot();

            if (!ProjectGAvatarVerifySetup.IsValidBlueprintId(bpId)) return;

            bool freshWindow = long.TryParse(pendingTicksRaw, out long ticks)
                && ticks > 0
                && (DateTime.UtcNow - new DateTime(ticks, DateTimeKind.Utc)) <= MaxBuildToUploadWindow;

            bool bpMatches = string.IsNullOrEmpty(pendingBp)
                || string.Equals(pendingBp, bpId, StringComparison.OrdinalIgnoreCase);

            if (pendingComplete && !string.IsNullOrEmpty(pendingHash) && freshWindow && bpMatches)
            {
                EditorPrefs.SetString(PrefHashPrefix + bpId, pendingHash);
                EditorPrefs.SetString(PrefScenePrefix + bpId, pendingScene);
                EditorPrefs.DeleteKey(PrefUnverifiedPrefix + bpId);
            }
            else
            {
                // Conservative: upload could not be bound to a fresh matching build snapshot
                // (e.g. Upload Last Build, stale build, or incomplete components).
                EditorPrefs.DeleteKey(PrefHashPrefix + bpId);
                EditorPrefs.DeleteKey(PrefScenePrefix + bpId);
                EditorPrefs.SetBool(PrefUnverifiedPrefix + bpId, true);
            }

            EditorApplication.delayCall += () =>
            {
                AvatarVerifyWorldLimitsSync.TrySyncAfterUpload(bpId);
                foreach (var win in Resources.FindObjectsOfTypeAll<ProjectGAvatarVerifyControlPanel>())
                    win.RefreshState(forceApiRefresh: true);
            };
        }

        private static bool IsComponentEnabled(UdonSharpBehaviour usb)
        {
            if (usb == null) return false;
            var backing = UdonSharpEditorUtility.GetBackingUdonBehaviour(usb);
            return backing != null ? backing.enabled : usb.enabled;
        }

        private static string AssetGuidOf(UnityEngine.Object obj)
        {
            if (obj == null) return "";
            string path = AssetDatabase.GetAssetPath(obj);
            if (string.IsNullOrEmpty(path)) return obj.name ?? "";
            string guid = AssetDatabase.AssetPathToGUID(path);
            return !string.IsNullOrEmpty(guid) ? guid : path;
        }

        private static string HashUrls(VRC.SDKBase.VRCUrl[] arr)
        {
            if (arr == null || arr.Length == 0) return "0";
            var sb = new System.Text.StringBuilder();
            sb.Append(arr.Length);
            for (int i = 0; i < arr.Length; i++)
            {
                sb.Append('|');
                sb.Append(arr[i] != null ? (arr[i].Get() ?? "") : "");
            }
            return Hash128.Compute(sb.ToString()).ToString();
        }

        public static string ComputeConfigHash(AvatarVerifyScanner s, AvatarVerifyUploader u, AvatarVerifyPlayerSync p)
        {
            if (s == null || u == null || p == null) return "";
            bool hasPlayerObj = p.GetComponent<VRC.SDK3.Components.VRCPlayerObject>() != null;

            string passClipGuid = AssetGuidOf(s.verifyPassSound);
            string limClipGuid = AssetGuidOf(s.verifyLimitSound);
            string unavClipGuid = AssetGuidOf(s.verifyUnavailableSound);

            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var audioSrc = s.GetComponent<AudioSource>();
            string audioSrcState = audioSrc != null
                ? $"{audioSrc.enabled}:{audioSrc.mute}:{audioSrc.volume.ToString("0.###", inv)}"
                : "none";

            string visitUrlStr = u.visitUrl != null ? (u.visitUrl.Get() ?? "") : "";
            string claimUrlStr = u.chClaimUrl != null ? (u.chClaimUrl.Get() ?? "") : "";

            string raw = string.Join("|", new object[]
            {
                "v3",
                s.gameObject.activeInHierarchy, IsComponentEnabled(s),
                s.systemEnabled, s.showBuiltInHud,
                string.Join(",", s.listenerExemptVar ?? new string[0]),
                string.Join(",", s.listenerSystemVar ?? new string[0]),
                string.Join(",", s.listenerSystemOnVar ?? new string[0]),
                string.Join(",", s.listenerSystemOffVar ?? new string[0]),
                s.checkTriangles, s.checkMaterials, s.checkVram, s.limit, s.limitIncludesParticles, s.verifyMaterialLimit, s.verifyVramLimitMB.ToString("0.###", inv),
                s.interval.ToString("0.###", inv), s.unavailableAfter.ToString("0.###", inv),
                s.selfCheckInterval.ToString("0.###", inv), s.textureRescan.ToString("0.###", inv),
                s.stableReadings, s.measureTimeout.ToString("0.###", inv), s.particleWindow.ToString("0.###", inv),
                s.includeLocalPlayer, s.meshBytesPerTriangle.ToString("0.###", inv), s.meshRamBytesPerTriangle.ToString("0.###", inv),
                s.verifyHudDistance.ToString("0.###", inv), s.verifyHudVerticalOffset.ToString("0.###", inv),
                s.verifyPassDisplaySeconds.ToString("0.###", inv),
                s.verifySoundEnabled, s.verifySoundVolume.ToString("0.###", inv), s.verifySoundRepeatSeconds.ToString("0.###", inv),
                passClipGuid, limClipGuid, unavClipGuid, audioSrcState,
                u.gameObject.activeInHierarchy, IsComponentEnabled(u),
                u.uploadEnabled, u.sendVisit, u.sendPlayerName, u.sendExactStats, u.reportErrors, u.debugLog,
                u.includeApprox, u.checkInterval.ToString("0.###", inv), u.minSendCooldown.ToString("0.###", inv),
                u.meshBytesPerTriangle.ToString("0.###", inv), u.minTriangles, u.minMaterials,
                u.trackAvatarPeak, u.rememberAvatarBodies, u.persistSentBuckets, u.dataEpoch,
                visitUrlStr, claimUrlStr,
                HashUrls(u.packedUrls), HashUrls(u.errorUrls), HashUrls(u.chByteUrls),
                HashUrls(u.chStatusUrls), HashUrls(u.chResetUrls), HashUrls(u.chDoneStatUrls), HashUrls(u.chDoneNameUrls),
                p.gameObject.activeInHierarchy, IsComponentEnabled(p), hasPlayerObj
            });
            return Hash128.Compute(raw).ToString();
        }

        public static AvatarVerifyInstallState GetInstallState(string blueprintId, AvatarVerifyScanner s, AvatarVerifyUploader u, AvatarVerifyPlayerSync p, out int installedCount)
        {
            installedCount = (s != null ? 1 : 0) + (u != null ? 1 : 0) + (p != null ? 1 : 0);
            if (installedCount == 0) return AvatarVerifyInstallState.NotInScene;
            if (installedCount < 3) return AvatarVerifyInstallState.Partial;
            if (!ProjectGAvatarVerifySetup.IsValidBlueprintId(blueprintId)) return AvatarVerifyInstallState.NotUploaded;

            if (EditorPrefs.GetBool(PrefUnverifiedPrefix + blueprintId, false))
                return AvatarVerifyInstallState.Unverified;

            string savedHash = EditorPrefs.GetString(PrefHashPrefix + blueprintId, "");
            if (string.IsNullOrEmpty(savedHash))
                return AvatarVerifyInstallState.NotUploaded;

            string savedScene = EditorPrefs.GetString(PrefScenePrefix + blueprintId, "");
            string currentScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().path ?? "";
            if (!string.IsNullOrEmpty(savedScene) && !string.Equals(savedScene, currentScene, StringComparison.OrdinalIgnoreCase))
                return AvatarVerifyInstallState.Unverified;

            string currentHash = ComputeConfigHash(s, u, p);
            return string.Equals(savedHash, currentHash, StringComparison.Ordinal)
                ? AvatarVerifyInstallState.Installed
                : AvatarVerifyInstallState.Modified;
        }
    }

    /// <summary>
    /// Single-entry Avatar Verify Editor Window (Tools > projectG > Avatar Verify).
    /// Swiss Minimal Monochrome layout built around native crisp typography + original ProjectGEditorLogo.png.
    /// </summary>
    public class ProjectGAvatarVerifyControlPanel : EditorWindow
    {
        private static string LogoPath => AssetDatabase.IsValidFolder("Packages/com.projectg.avatar-verify")
            ? "Packages/com.projectg.avatar-verify/Editor/ProjectGEditorLogo.png"
            : "Assets/projectG/AvatarVerify/Editor/ProjectGEditorLogo.png";

        private Vector2 scrollPos;
        [SerializeField] private int selectedTab = 0;
        [SerializeField] private bool customLimitsMode = false;
        [SerializeField] private bool showLimitsAdvanced = false;
        [SerializeField] private bool showHudAudioClips = false;
        [SerializeField] private bool showDefaultEventNames = false;
        [SerializeField] private bool showBuiltInHudEvents = false;
        [SerializeField] private bool showEventExamples = false;
        [SerializeField] private bool showEventTest = true;
        private readonly List<string> eventTestLog = new List<string>();
        [SerializeField] private int eventGuideMode = 0; // 0 = Visual Guide, 1 = Full Script
        [SerializeField] private int eventVisualIndex = 0; // 0..6
        [SerializeField] private int eventExampleTab = 0; // 0 = Receive Results, 1 = Control Button
        private double eventExampleCopiedUntil = 0d;
        [SerializeField] private List<bool> customListenerExpanded = new List<bool>();
        [SerializeField] private bool showAnalyticsDiag = false;
        private string worldSyncTokenInput = "";
        private string worldSyncTokenNotice = "";
        private double copiedExampleUntil = 0d;

        private enum AnalyticsConnectionAction
        {
            None = 0,
            ConnectOrReconnect = 1,
            TurnOff = 2
        }

        [Serializable]
        private struct RulesSnapshot
        {
            public bool systemEnabled;
            public bool checkTriangles;
            public int limit;
            public bool limitIncludesParticles;
            public bool checkMaterials;
            public int verifyMaterialLimit;
            public bool checkVram;
            public float verifyVramLimitMB;
            public float interval;
            public float unavailableAfter;

            public static RulesSnapshot From(AvatarVerifyScanner s)
            {
                return new RulesSnapshot
                {
                    systemEnabled = s.systemEnabled,
                    checkTriangles = s.checkTriangles,
                    limit = s.limit,
                    limitIncludesParticles = s.limitIncludesParticles,
                    checkMaterials = s.checkMaterials,
                    verifyMaterialLimit = s.verifyMaterialLimit,
                    checkVram = s.checkVram,
                    verifyVramLimitMB = s.verifyVramLimitMB,
                    interval = s.interval,
                    unavailableAfter = s.unavailableAfter
                };
            }

            public bool EqualsValues(RulesSnapshot o)
            {
                return systemEnabled == o.systemEnabled
                    && checkTriangles == o.checkTriangles
                    && limit == o.limit
                    && limitIncludesParticles == o.limitIncludesParticles
                    && checkMaterials == o.checkMaterials
                    && verifyMaterialLimit == o.verifyMaterialLimit
                    && checkVram == o.checkVram
                    && Mathf.Approximately(verifyVramLimitMB, o.verifyVramLimitMB)
                    && Mathf.Approximately(interval, o.interval)
                    && Mathf.Approximately(unavailableAfter, o.unavailableAfter);
            }
        }

        [Serializable]
        private struct HudSoundSnapshot
        {
            public bool verifySoundEnabled;
            public float verifySoundVolume;
            public float verifySoundRepeatSeconds;
            public AudioClip verifyPassSound;
            public AudioClip verifyLimitSound;
            public AudioClip verifyUnavailableSound;
            public bool showBuiltInHud;
            public float verifyHudDistance;
            public float verifyHudVerticalOffset;
            public float verifyPassDisplaySeconds;

            public static HudSoundSnapshot From(AvatarVerifyScanner s)
            {
                return new HudSoundSnapshot
                {
                    verifySoundEnabled = s.verifySoundEnabled,
                    verifySoundVolume = s.verifySoundVolume,
                    verifySoundRepeatSeconds = s.verifySoundRepeatSeconds,
                    verifyPassSound = s.verifyPassSound,
                    verifyLimitSound = s.verifyLimitSound,
                    verifyUnavailableSound = s.verifyUnavailableSound,
                    showBuiltInHud = s.showBuiltInHud,
                    verifyHudDistance = s.verifyHudDistance,
                    verifyHudVerticalOffset = s.verifyHudVerticalOffset,
                    verifyPassDisplaySeconds = s.verifyPassDisplaySeconds
                };
            }

            public bool EqualsValues(HudSoundSnapshot o)
            {
                return verifySoundEnabled == o.verifySoundEnabled
                    && Mathf.Approximately(verifySoundVolume, o.verifySoundVolume)
                    && Mathf.Approximately(verifySoundRepeatSeconds, o.verifySoundRepeatSeconds)
                    && verifyPassSound == o.verifyPassSound
                    && verifyLimitSound == o.verifyLimitSound
                    && verifyUnavailableSound == o.verifyUnavailableSound
                    && showBuiltInHud == o.showBuiltInHud
                    && Mathf.Approximately(verifyHudDistance, o.verifyHudDistance)
                    && Mathf.Approximately(verifyHudVerticalOffset, o.verifyHudVerticalOffset)
                    && Mathf.Approximately(verifyPassDisplaySeconds, o.verifyPassDisplaySeconds);
            }
        }

        [Serializable]
        private struct AnalyticsSnapshot
        {
            public string endpointUrl;
            public AnalyticsConnectionAction pendingAction;
            public bool sendVisit;
            public bool sendPlayerName;
            public bool sendExactStats;
            public bool reportErrors;
            public bool debugLog;

            public static AnalyticsSnapshot From(AvatarVerifyUploader u, string currentBaseUrl)
            {
                return new AnalyticsSnapshot
                {
                    endpointUrl = currentBaseUrl ?? ProjectGAvatarVerifySetup.DefaultWorkerBaseUrl,
                    pendingAction = AnalyticsConnectionAction.None,
                    sendVisit = u.sendVisit,
                    sendPlayerName = u.sendPlayerName,
                    sendExactStats = u.sendExactStats,
                    reportErrors = u.reportErrors,
                    debugLog = u.debugLog
                };
            }

            public bool EqualsValues(AnalyticsSnapshot o)
            {
                return string.Equals((endpointUrl ?? "").Trim(), (o.endpointUrl ?? "").Trim(), StringComparison.Ordinal)
                    && pendingAction == o.pendingAction
                    && sendVisit == o.sendVisit
                    && sendPlayerName == o.sendPlayerName
                    && sendExactStats == o.sendExactStats
                    && reportErrors == o.reportErrors
                    && debugLog == o.debugLog;
            }
        }

        [Serializable]
        private struct EventsSnapshot
        {
            public VRC.Udon.UdonBehaviour[] eventListeners;
            public string[] listenerOnChecking;
            public string[] listenerOnPass;
            public string[] listenerOnOverLimit;
            public string[] listenerOnUnable;
            public string[] listenerOnChecksOff;
            public string[] listenerOnResult;
            public string[] listenerExemptVar;
            public string[] listenerSystemOnVar;
            public string[] listenerSystemOffVar;
            public string[] controlToggleEvent;
            public string[] controlSystemOnEvent;
            public string[] controlSystemOffEvent;
            public string[] controlExemptEvent;
            public string[] controlClearExemptEvent;
            public string eventOnChecking;
            public string eventOnPass;
            public string eventOnOverLimit;
            public string eventOnUnable;
            public string eventOnChecksOff;
            public string eventOnResultChanged;

            public static string[] NormalizeStringArray(string[] src, int len)
            {
                var arr = new string[len];
                for (int i = 0; i < len; i++)
                    arr[i] = (src != null && i < src.Length && src[i] != null) ? src[i] : "";
                return arr;
            }

            public static string GetAt(string[] arr, int index)
            {
                return (arr != null && index >= 0 && index < arr.Length && arr[index] != null) ? arr[index] : "";
            }

            public static EventsSnapshot From(AvatarVerifyScanner s)
            {
                VRC.Udon.UdonBehaviour[] copy = s.eventListeners != null
                    ? (VRC.Udon.UdonBehaviour[])s.eventListeners.Clone()
                    : new VRC.Udon.UdonBehaviour[0];
                int len = copy.Length;
                var ctrlToggle = new string[len];
                var ctrlSysOn = new string[len];
                var ctrlSysOff = new string[len];
                var ctrlExempt = new string[len];
                var ctrlClearExempt = new string[len];
                for (int i = 0; i < len; i++)
                {
                    var b = AvatarVerifyEventLinker.ReadBindings(copy[i], s);
                    ctrlToggle[i] = b.toggleEvent;
                    ctrlSysOn[i] = b.systemOnEvent;
                    ctrlSysOff[i] = b.systemOffEvent;
                    ctrlExempt[i] = b.exemptEvent;
                    ctrlClearExempt[i] = b.clearExemptEvent;
                }
                return new EventsSnapshot
                {
                    eventListeners = copy,
                    listenerOnChecking = NormalizeStringArray(s.listenerOnChecking, len),
                    listenerOnPass = NormalizeStringArray(s.listenerOnPass, len),
                    listenerOnOverLimit = NormalizeStringArray(s.listenerOnOverLimit, len),
                    listenerOnUnable = NormalizeStringArray(s.listenerOnUnable, len),
                    listenerOnChecksOff = NormalizeStringArray(s.listenerOnChecksOff, len),
                    listenerOnResult = NormalizeStringArray(s.listenerOnResult, len),
                    listenerExemptVar = NormalizeStringArray(s.listenerExemptVar, len),
                    listenerSystemOnVar = NormalizeStringArray(s.listenerSystemOnVar, len),
                    listenerSystemOffVar = NormalizeStringArray(s.listenerSystemOffVar, len),
                    controlToggleEvent = ctrlToggle,
                    controlSystemOnEvent = ctrlSysOn,
                    controlSystemOffEvent = ctrlSysOff,
                    controlExemptEvent = ctrlExempt,
                    controlClearExemptEvent = ctrlClearExempt,
                    eventOnChecking = s.eventOnChecking ?? "",
                    eventOnPass = s.eventOnPass ?? "",
                    eventOnOverLimit = s.eventOnOverLimit ?? "",
                    eventOnUnable = s.eventOnUnable ?? "",
                    eventOnChecksOff = s.eventOnChecksOff ?? "",
                    eventOnResultChanged = s.eventOnResultChanged ?? ""
                };
            }

            public EventsSnapshot Clone()
            {
                VRC.Udon.UdonBehaviour[] copy = eventListeners != null
                    ? (VRC.Udon.UdonBehaviour[])eventListeners.Clone()
                    : new VRC.Udon.UdonBehaviour[0];
                int len = copy.Length;
                return new EventsSnapshot
                {
                    eventListeners = copy,
                    listenerOnChecking = NormalizeStringArray(listenerOnChecking, len),
                    listenerOnPass = NormalizeStringArray(listenerOnPass, len),
                    listenerOnOverLimit = NormalizeStringArray(listenerOnOverLimit, len),
                    listenerOnUnable = NormalizeStringArray(listenerOnUnable, len),
                    listenerOnChecksOff = NormalizeStringArray(listenerOnChecksOff, len),
                    listenerOnResult = NormalizeStringArray(listenerOnResult, len),
                    listenerExemptVar = NormalizeStringArray(listenerExemptVar, len),
                    listenerSystemOnVar = NormalizeStringArray(listenerSystemOnVar, len),
                    listenerSystemOffVar = NormalizeStringArray(listenerSystemOffVar, len),
                    controlToggleEvent = NormalizeStringArray(controlToggleEvent, len),
                    controlSystemOnEvent = NormalizeStringArray(controlSystemOnEvent, len),
                    controlSystemOffEvent = NormalizeStringArray(controlSystemOffEvent, len),
                    controlExemptEvent = NormalizeStringArray(controlExemptEvent, len),
                    controlClearExemptEvent = NormalizeStringArray(controlClearExemptEvent, len),
                    eventOnChecking = eventOnChecking ?? "",
                    eventOnPass = eventOnPass ?? "",
                    eventOnOverLimit = eventOnOverLimit ?? "",
                    eventOnUnable = eventOnUnable ?? "",
                    eventOnChecksOff = eventOnChecksOff ?? "",
                    eventOnResultChanged = eventOnResultChanged ?? ""
                };
            }

            public bool EqualsValues(EventsSnapshot o)
            {
                if (!ListenersEqual(eventListeners, o.eventListeners)) return false;
                int len = eventListeners != null ? eventListeners.Length : 0;
                if (!StringArraysEqual(listenerOnChecking, o.listenerOnChecking, len)) return false;
                if (!StringArraysEqual(listenerOnPass, o.listenerOnPass, len)) return false;
                if (!StringArraysEqual(listenerOnOverLimit, o.listenerOnOverLimit, len)) return false;
                if (!StringArraysEqual(listenerOnUnable, o.listenerOnUnable, len)) return false;
                if (!StringArraysEqual(listenerOnChecksOff, o.listenerOnChecksOff, len)) return false;
                if (!StringArraysEqual(listenerOnResult, o.listenerOnResult, len)) return false;
                if (!StringArraysEqual(listenerExemptVar, o.listenerExemptVar, len)) return false;
                if (!StringArraysEqual(listenerSystemOnVar, o.listenerSystemOnVar, len)) return false;
                if (!StringArraysEqual(listenerSystemOffVar, o.listenerSystemOffVar, len)) return false;
                if (!StringArraysEqual(controlToggleEvent, o.controlToggleEvent, len)) return false;
                if (!StringArraysEqual(controlSystemOnEvent, o.controlSystemOnEvent, len)) return false;
                if (!StringArraysEqual(controlSystemOffEvent, o.controlSystemOffEvent, len)) return false;
                if (!StringArraysEqual(controlExemptEvent, o.controlExemptEvent, len)) return false;
                if (!StringArraysEqual(controlClearExemptEvent, o.controlClearExemptEvent, len)) return false;
                return string.Equals(eventOnChecking ?? "", o.eventOnChecking ?? "", StringComparison.Ordinal)
                    && string.Equals(eventOnPass ?? "", o.eventOnPass ?? "", StringComparison.Ordinal)
                    && string.Equals(eventOnOverLimit ?? "", o.eventOnOverLimit ?? "", StringComparison.Ordinal)
                    && string.Equals(eventOnUnable ?? "", o.eventOnUnable ?? "", StringComparison.Ordinal)
                    && string.Equals(eventOnChecksOff ?? "", o.eventOnChecksOff ?? "", StringComparison.Ordinal)
                    && string.Equals(eventOnResultChanged ?? "", o.eventOnResultChanged ?? "", StringComparison.Ordinal);
            }

            public static bool StringArraysEqual(string[] a, string[] b, int len)
            {
                for (int i = 0; i < len; i++)
                {
                    if (!string.Equals(GetAt(a, i), GetAt(b, i), StringComparison.Ordinal))
                        return false;
                }
                return true;
            }

            public static bool ListenersEqual(VRC.Udon.UdonBehaviour[] a, VRC.Udon.UdonBehaviour[] b)
            {
                int lenA = a != null ? a.Length : 0;
                int lenB = b != null ? b.Length : 0;
                if (lenA != lenB) return false;
                for (int i = 0; i < lenA; i++)
                {
                    if (a[i] != b[i]) return false;
                }
                return true;
            }
        }

        [SerializeField] private bool rulesDraftInit = false;
        [SerializeField] private AvatarVerifyScanner rulesTarget;
        [SerializeField] private string rulesSceneKey = "";
        [SerializeField] private RulesSnapshot rulesBaseline;
        [SerializeField] private RulesSnapshot rulesDraft;

        [SerializeField] private bool hudDraftInit = false;
        [SerializeField] private AvatarVerifyScanner hudTarget;
        [SerializeField] private string hudSceneKey = "";
        [SerializeField] private HudSoundSnapshot hudBaseline;
        [SerializeField] private HudSoundSnapshot hudDraft;

        [SerializeField] private bool eventsDraftInit = false;
        [SerializeField] private AvatarVerifyScanner eventsTarget;
        [SerializeField] private string eventsSceneKey = "";
        [SerializeField] private EventsSnapshot eventsBaseline;
        [SerializeField] private EventsSnapshot eventsDraft;
        [NonSerialized] private string eventsLinkerNotice = "";

        [SerializeField] private bool analyticsDraftInit = false;
        [SerializeField] private AvatarVerifyUploader analyticsTarget;
        [SerializeField] private string analyticsSceneKey = "";
        [SerializeField] private AnalyticsSnapshot analyticsBaseline;
        [SerializeField] private AnalyticsSnapshot analyticsDraft;

        private string detectedBlueprintId = "";
        private bool hasVrcSdk = false;
        private bool vrcLoggedIn = false;
        private string vrcDisplayName = "";
        private string vrcAvatarUrl = "";
        private Texture2D cachedLogo;

        // Cached VRC API World + User Avatar state
        private string cachedWorldBp = "";
        private bool worldFetchInFlight = false;
        private bool worldFetchFailed = false;
        private string worldName = "";
        private string worldAuthor = "";
        private string worldReleaseStatus = "";
        private int worldCapacity = 0;
        private int worldVersion = 0;
        private string worldPlatforms = "";
        private Texture2D worldThumb;
        private string cachedUserAvatarUrl = "";
        private Texture2D userAvatarThumb;

        private const float WindowMinWidth = 460f;
        private const float WindowMaxWidth = 620f;
        private const float WindowMinHeight = 460f;
        private const float WindowMaxHeight = 1400f;

        [MenuItem("Tools/projectG/Avatar Verify", false, 10)]
        public static void ShowWindow()
        {
            var win = GetWindow<ProjectGAvatarVerifyControlPanel>("Avatar Verify");
            win.minSize = new Vector2(WindowMinWidth, WindowMinHeight);
            win.maxSize = new Vector2(WindowMaxWidth, WindowMaxHeight);
            win.RefreshState();
            AvatarVerifyVersionPanel.EnsureAutoChecked(force: false);
        }

        private void OnEnable()
        {
            titleContent = new GUIContent("Avatar Verify");
            minSize = new Vector2(WindowMinWidth, WindowMinHeight);
            maxSize = new Vector2(WindowMaxWidth, WindowMaxHeight);
            cachedLogo = AssetDatabase.LoadAssetAtPath<Texture2D>(LogoPath);
            Undo.undoRedoPerformed -= OnUndoRedoPerformed;
            Undo.undoRedoPerformed += OnUndoRedoPerformed;
            UnityEditor.SceneManagement.EditorSceneManager.sceneClosing -= OnSceneClosing;
            UnityEditor.SceneManagement.EditorSceneManager.sceneClosing += OnSceneClosing;
            UnityEditor.SceneManagement.EditorSceneManager.activeSceneChangedInEditMode -= OnActiveSceneChanged;
            UnityEditor.SceneManagement.EditorSceneManager.activeSceneChangedInEditMode += OnActiveSceneChanged;
            RefreshState();
            AvatarVerifyVersionPanel.EnsureAutoChecked(force: false);
            EditorApplication.delayCall += () =>
            {
                if (this != null)
                {
                    SyncUnsavedChangesFlag();
                    Repaint();
                }
            };
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= OnUndoRedoPerformed;
            UnityEditor.SceneManagement.EditorSceneManager.sceneClosing -= OnSceneClosing;
            UnityEditor.SceneManagement.EditorSceneManager.activeSceneChangedInEditMode -= OnActiveSceneChanged;
        }

        public override void SaveChanges()
        {
            TryApplyAllPendingDrafts(out string skippedReason);
            if (!string.IsNullOrEmpty(skippedReason))
                Debug.LogWarning("[AvatarVerify] " + skippedReason);
            base.SaveChanges();
            Repaint();
        }

        public override void DiscardChanges()
        {
            RevertAllPendingDrafts();
            base.DiscardChanges();
            Repaint();
        }

        private void OnUndoRedoPerformed()
        {
            SyncDraftsWithLiveScene();
            SyncUnsavedChangesFlag();
            Repaint();
        }

        private void OnSceneClosing(UnityEngine.SceneManagement.Scene scene, bool removingScene)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                return;

            string closingKey = (scene.path ?? "") + "|" + (scene.name ?? "");
            bool matchesDraftScene = (rulesDraftInit && string.Equals(rulesSceneKey, closingKey, StringComparison.Ordinal))
                || (hudDraftInit && string.Equals(hudSceneKey, closingKey, StringComparison.Ordinal))
                || (eventsDraftInit && string.Equals(eventsSceneKey, closingKey, StringComparison.Ordinal));
            if (!matchesDraftScene)
                return;

            if (!HasAnyPendingChanges(out _))
                return;

            bool hasScenePath = !string.IsNullOrEmpty(scene.path);
            string msg = hasScenePath
                ? "You have unsaved Avatar Verify changes in this scene.\n\nApply and save this scene before closing it, or discard the unsaved draft?"
                : "You have unsaved Avatar Verify changes in an unsaved scene.\n\nApply them to the scene objects in memory before closing, or discard the unsaved draft?";
            string okBtn = hasScenePath ? "Apply & Save Scene" : "Apply in Memory";
            bool apply = EditorUtility.DisplayDialog("Unsaved Avatar Verify Changes", msg, okBtn, "Discard Draft");
            if (apply)
            {
                TryApplyAllPendingDrafts(out string skippedReason);
                if (!string.IsNullOrEmpty(skippedReason))
                    Debug.LogWarning("[AvatarVerify] " + skippedReason);
                if (hasScenePath)
                    UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
            }
            else
            {
                RevertAllPendingDrafts();
            }

            InvalidateAllDrafts();
            hasUnsavedChanges = false;
        }

        private void OnActiveSceneChanged(UnityEngine.SceneManagement.Scene previous, UnityEngine.SceneManagement.Scene next)
        {
            InvalidateAllDrafts();
            hasUnsavedChanges = false;
            RefreshState();
        }

        private void InvalidateAllDrafts()
        {
            rulesDraftInit = false;
            rulesTarget = null;
            hudDraftInit = false;
            hudTarget = null;
            eventsDraftInit = false;
            eventsTarget = null;
            analyticsDraftInit = false;
            analyticsTarget = null;
            customLimitsMode = false;
            GUI.FocusControl(null);
        }

        private void SyncDraftsWithLiveScene()
        {
            string sceneKey = GetActiveSceneKey();
            var scanner = UnityEngine.Object.FindObjectOfType<AvatarVerifyScanner>(true);
            EnsureRulesDraftSynced(scanner, sceneKey);
            EnsureHudDraftSynced(scanner, sceneKey);
            EnsureEventsDraftSynced(scanner, sceneKey);
        }

        private bool HasAnyPendingChanges(out AvatarVerifyScanner scanner)
        {
            scanner = UnityEngine.Object.FindObjectOfType<AvatarVerifyScanner>(true);
            string sceneKey = GetActiveSceneKey();
            EnsureRulesDraftSynced(scanner, sceneKey);
            EnsureHudDraftSynced(scanner, sceneKey);
            EnsureEventsDraftSynced(scanner, sceneKey);

            bool rulesDirty = scanner != null && BuildRulesChanges(scanner).Count > 0;
            bool hudDirty = scanner != null && BuildHudSoundChanges(scanner).Count > 0;
            bool eventsDirty = scanner != null && BuildEventsChanges(scanner).Count > 0;
            return rulesDirty || hudDirty || eventsDirty;
        }

        private void SyncUnsavedChangesFlag()
        {
            bool anyPending = HasAnyPendingChanges(out _);
            UpdateUnsavedWindowState(anyPending);
        }

        private void UpdateUnsavedWindowState(bool hasAnyPending)
        {
            hasUnsavedChanges = hasAnyPending;
            saveChangesMessage = hasAnyPending
                ? "You have unsaved Avatar Verify changes. Save (Apply) or Discard (Revert) before closing this window."
                : "";
        }

        private void TryApplyAllPendingDrafts(out string skippedReason)
        {
            skippedReason = null;
            var scanner = UnityEngine.Object.FindObjectOfType<AvatarVerifyScanner>(true);
            string sceneKey = GetActiveSceneKey();
            EnsureRulesDraftSynced(scanner, sceneKey);
            EnsureHudDraftSynced(scanner, sceneKey);
            EnsureEventsDraftSynced(scanner, sceneKey);

            if (scanner != null && BuildRulesChanges(scanner).Count > 0)
                ApplyRules(scanner);
            if (scanner != null && BuildHudSoundChanges(scanner).Count > 0)
                ApplyHudSound(scanner);
            if (scanner != null && BuildEventsChanges(scanner).Count > 0)
                ApplyEvents(scanner);
        }

        private void RevertAllPendingDrafts()
        {
            var scanner = UnityEngine.Object.FindObjectOfType<AvatarVerifyScanner>(true);
            if (scanner != null)
            {
                RevertRules(scanner);
                RevertHudSound(scanner);
                RevertEvents(scanner);
            }
        }

        private static string GetActiveSceneKey()
        {
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            return (scene.path ?? "") + "|" + (scene.name ?? "");
        }

        private static string ExtractUploaderBaseUrl(AvatarVerifyUploader uploader)
        {
            if (uploader != null)
            {
                string sample = uploader.visitUrl != null ? uploader.visitUrl.Get() : "";
                if (string.IsNullOrEmpty(sample) && uploader.packedUrls != null && uploader.packedUrls.Length > 0 && uploader.packedUrls[0] != null)
                    sample = uploader.packedUrls[0].Get();
                if (!string.IsNullOrEmpty(sample) && Uri.TryCreate(sample, UriKind.Absolute, out Uri uri))
                    return uri.GetLeftPart(UriPartial.Authority);
            }
            return ProjectGAvatarVerifySetup.DefaultWorkerBaseUrl;
        }

        private void EnsureRulesDraftSynced(AvatarVerifyScanner scanner, string sceneKey)
        {
            if (scanner == null)
            {
                rulesDraftInit = false;
                rulesTarget = null;
                return;
            }

            RulesSnapshot live = RulesSnapshot.From(scanner);
            if (!rulesDraftInit || rulesTarget != scanner || !string.Equals(rulesSceneKey, sceneKey, StringComparison.Ordinal))
            {
                rulesTarget = scanner;
                rulesSceneKey = sceneKey;
                rulesBaseline = live;
                rulesDraft = live;
                rulesDraftInit = true;
                customLimitsMode = false;
                return;
            }

            if (rulesDraft.EqualsValues(rulesBaseline))
            {
                rulesBaseline = live;
                rulesDraft = live;
            }
            else if (rulesDraft.EqualsValues(live))
            {
                rulesBaseline = live;
            }
        }

        private void EnsureHudDraftSynced(AvatarVerifyScanner scanner, string sceneKey)
        {
            if (scanner == null)
            {
                hudDraftInit = false;
                hudTarget = null;
                return;
            }

            HudSoundSnapshot live = HudSoundSnapshot.From(scanner);
            if (!hudDraftInit || hudTarget != scanner || !string.Equals(hudSceneKey, sceneKey, StringComparison.Ordinal))
            {
                hudTarget = scanner;
                hudSceneKey = sceneKey;
                hudBaseline = live;
                hudDraft = live;
                hudDraftInit = true;
                return;
            }

            if (hudDraft.EqualsValues(hudBaseline))
            {
                hudBaseline = live;
                hudDraft = live;
            }
            else if (hudDraft.EqualsValues(live))
            {
                hudBaseline = live;
            }
        }

        private void EnsureEventsDraftSynced(AvatarVerifyScanner scanner, string sceneKey)
        {
            if (scanner == null)
            {
                eventsDraftInit = false;
                eventsTarget = null;
                return;
            }

            EventsSnapshot live = EventsSnapshot.From(scanner);
            if (!eventsDraftInit || eventsTarget != scanner || !string.Equals(eventsSceneKey, sceneKey, StringComparison.Ordinal))
            {
                eventsTarget = scanner;
                eventsSceneKey = sceneKey;
                eventsBaseline = live.Clone();
                eventsDraft = live.Clone();
                eventsDraftInit = true;
                return;
            }

            if (eventsDraft.EqualsValues(eventsBaseline))
            {
                eventsBaseline = live.Clone();
                eventsDraft = live.Clone();
            }
            else if (eventsDraft.EqualsValues(live))
            {
                eventsBaseline = live.Clone();
            }
        }

        private List<string> BuildEventsChanges(AvatarVerifyScanner scanner)
        {
            var changes = new List<string>();
            if (scanner == null || !eventsDraftInit) return changes;

            if (!EventsSnapshot.ListenersEqual(scanner.eventListeners, eventsDraft.eventListeners))
                changes.Add("Event Listeners updated");
            int len = eventsDraft.eventListeners != null ? eventsDraft.eventListeners.Length : 0;
            bool listenerEventsChanged =
                !EventsSnapshot.StringArraysEqual(scanner.listenerOnChecking, eventsDraft.listenerOnChecking, len)
                || !EventsSnapshot.StringArraysEqual(scanner.listenerOnPass, eventsDraft.listenerOnPass, len)
                || !EventsSnapshot.StringArraysEqual(scanner.listenerOnOverLimit, eventsDraft.listenerOnOverLimit, len)
                || !EventsSnapshot.StringArraysEqual(scanner.listenerOnUnable, eventsDraft.listenerOnUnable, len)
                || !EventsSnapshot.StringArraysEqual(scanner.listenerOnChecksOff, eventsDraft.listenerOnChecksOff, len)
                || !EventsSnapshot.StringArraysEqual(scanner.listenerOnResult, eventsDraft.listenerOnResult, len);
            if (listenerEventsChanged)
                changes.Add("Listener event picks updated");
            bool controlBindingsChanged =
                !EventsSnapshot.StringArraysEqual(scanner.listenerExemptVar, eventsDraft.listenerExemptVar, len)
                || !EventsSnapshot.StringArraysEqual(scanner.listenerSystemOnVar, eventsDraft.listenerSystemOnVar, len)
                || !EventsSnapshot.StringArraysEqual(scanner.listenerSystemOffVar, eventsDraft.listenerSystemOffVar, len);
            if (controlBindingsChanged)
                changes.Add("Legacy bool bindings updated");
            bool controlEventsChanged =
                !EventsSnapshot.StringArraysEqual(eventsBaseline.controlToggleEvent, eventsDraft.controlToggleEvent, len)
                || !EventsSnapshot.StringArraysEqual(eventsBaseline.controlSystemOnEvent, eventsDraft.controlSystemOnEvent, len)
                || !EventsSnapshot.StringArraysEqual(eventsBaseline.controlSystemOffEvent, eventsDraft.controlSystemOffEvent, len)
                || !EventsSnapshot.StringArraysEqual(eventsBaseline.controlExemptEvent, eventsDraft.controlExemptEvent, len)
                || !EventsSnapshot.StringArraysEqual(eventsBaseline.controlClearExemptEvent, eventsDraft.controlClearExemptEvent, len);
            if (controlEventsChanged)
                changes.Add("Control event links updated");
            if (!string.Equals(scanner.eventOnPass ?? "", eventsDraft.eventOnPass ?? "", StringComparison.Ordinal))
                changes.Add("Pass event name updated");
            if (!string.Equals(scanner.eventOnOverLimit ?? "", eventsDraft.eventOnOverLimit ?? "", StringComparison.Ordinal))
                changes.Add("Over Limit event name updated");
            if (!string.Equals(scanner.eventOnUnable ?? "", eventsDraft.eventOnUnable ?? "", StringComparison.Ordinal))
                changes.Add("Unable to Check event name updated");
            if (!string.Equals(scanner.eventOnChecksOff ?? "", eventsDraft.eventOnChecksOff ?? "", StringComparison.Ordinal))
                changes.Add("All Checks Off event name updated");
            if (!string.Equals(scanner.eventOnResultChanged ?? "", eventsDraft.eventOnResultChanged ?? "", StringComparison.Ordinal))
                changes.Add("Any Result event name updated");

            return changes;
        }

        private void EnsureAnalyticsDraftSynced(AvatarVerifyUploader uploader, string sceneKey)
        {
            if (uploader == null)
            {
                analyticsDraftInit = false;
                analyticsTarget = null;
                return;
            }

            string baseUrl = ExtractUploaderBaseUrl(uploader);
            AnalyticsSnapshot live = AnalyticsSnapshot.From(uploader, baseUrl);
            if (!analyticsDraftInit || analyticsTarget != uploader || !string.Equals(analyticsSceneKey, sceneKey, StringComparison.Ordinal))
            {
                analyticsTarget = uploader;
                analyticsSceneKey = sceneKey;
                analyticsBaseline = live;
                analyticsDraft = live;
                analyticsDraftInit = true;
                return;
            }

            if (analyticsDraft.EqualsValues(analyticsBaseline))
            {
                analyticsBaseline = live;
                analyticsDraft = live;
            }
            else if (analyticsDraft.EqualsValues(live))
            {
                analyticsBaseline = live;
            }
        }

        private List<string> BuildRulesChanges(AvatarVerifyScanner scanner)
        {
            var changes = new List<string>();
            if (scanner == null || !rulesDraftInit) return changes;

            if (scanner.systemEnabled != rulesDraft.systemEnabled)
                changes.Add(rulesDraft.systemEnabled ? "Startup: Off → On" : "Startup: On → Off");

            int oldK = Mathf.Max(1, Mathf.RoundToInt(scanner.limit / 1000f));
            int newK = Mathf.Max(1, Mathf.RoundToInt(rulesDraft.limit / 1000f));
            if (scanner.checkTriangles != rulesDraft.checkTriangles)
            {
                changes.Add(rulesDraft.checkTriangles
                    ? $"Triangles: Off → On ({newK}K)"
                    : $"Triangles: On ({oldK}K) → Off");
            }
            else if (scanner.limit != rulesDraft.limit)
            {
                changes.Add($"Triangles: {oldK}K → {newK}K");
            }

            if (scanner.limitIncludesParticles != rulesDraft.limitIncludesParticles)
            {
                string oldMode = scanner.limitIncludesParticles ? "Mesh + Particles" : "Mesh Only";
                string newMode = rulesDraft.limitIncludesParticles ? "Mesh + Particles" : "Mesh Only";
                changes.Add($"Triangles Mode: {oldMode} → {newMode}");
            }

            if (scanner.checkMaterials != rulesDraft.checkMaterials)
            {
                changes.Add(rulesDraft.checkMaterials
                    ? $"Materials: Off → On ({rulesDraft.verifyMaterialLimit} mats)"
                    : $"Materials: On ({scanner.verifyMaterialLimit} mats) → Off");
            }
            else if (scanner.verifyMaterialLimit != rulesDraft.verifyMaterialLimit)
            {
                changes.Add($"Materials: {scanner.verifyMaterialLimit} mats → {rulesDraft.verifyMaterialLimit} mats");
            }

            if (scanner.checkVram != rulesDraft.checkVram)
            {
                changes.Add(rulesDraft.checkVram
                    ? $"VRAM: Off → On ({rulesDraft.verifyVramLimitMB:0} MB)"
                    : $"VRAM: On ({scanner.verifyVramLimitMB:0} MB) → Off");
            }
            else if (!Mathf.Approximately(scanner.verifyVramLimitMB, rulesDraft.verifyVramLimitMB))
            {
                changes.Add($"VRAM: {scanner.verifyVramLimitMB:0} MB → {rulesDraft.verifyVramLimitMB:0} MB");
            }

            float clampedInterval = Mathf.Max(0.1f, rulesDraft.interval);
            if (!Mathf.Approximately(scanner.interval, clampedInterval))
                changes.Add($"Scan Interval: {scanner.interval:0.##} s → {clampedInterval:0.##} s");

            float clampedTimeout = Mathf.Max(5f, rulesDraft.unavailableAfter);
            if (!Mathf.Approximately(scanner.unavailableAfter, clampedTimeout))
                changes.Add($"Unavailable Timeout: {scanner.unavailableAfter:0.##} s → {clampedTimeout:0.##} s");

            return changes;
        }

        private List<string> BuildHudSoundChanges(AvatarVerifyScanner scanner)
        {
            var changes = new List<string>();
            if (scanner == null || !hudDraftInit) return changes;

            if (scanner.verifySoundEnabled != hudDraft.verifySoundEnabled)
                changes.Add($"Verification Sound: {(scanner.verifySoundEnabled ? "On" : "Off")} → {(hudDraft.verifySoundEnabled ? "On" : "Off")}");

            float clampedVol = Mathf.Clamp01(hudDraft.verifySoundVolume);
            if (!Mathf.Approximately(scanner.verifySoundVolume, clampedVol))
                changes.Add($"Sound Volume: {Mathf.RoundToInt(scanner.verifySoundVolume * 100f)}% → {Mathf.RoundToInt(clampedVol * 100f)}%");

            float clampedCd = Mathf.Max(0f, hudDraft.verifySoundRepeatSeconds);
            if (!Mathf.Approximately(scanner.verifySoundRepeatSeconds, clampedCd))
                changes.Add($"Repeat Cooldown: {scanner.verifySoundRepeatSeconds:0.##} s → {clampedCd:0.##} s");

            if (scanner.verifyPassSound != hudDraft.verifyPassSound)
                changes.Add($"Pass Clip: {(scanner.verifyPassSound != null ? scanner.verifyPassSound.name : "None")} → {(hudDraft.verifyPassSound != null ? hudDraft.verifyPassSound.name : "None")}");
            if (scanner.verifyLimitSound != hudDraft.verifyLimitSound)
                changes.Add($"Limit Clip: {(scanner.verifyLimitSound != null ? scanner.verifyLimitSound.name : "None")} → {(hudDraft.verifyLimitSound != null ? hudDraft.verifyLimitSound.name : "None")}");
            if (scanner.verifyUnavailableSound != hudDraft.verifyUnavailableSound)
                changes.Add($"Unavailable Clip: {(scanner.verifyUnavailableSound != null ? scanner.verifyUnavailableSound.name : "None")} → {(hudDraft.verifyUnavailableSound != null ? hudDraft.verifyUnavailableSound.name : "None")}");

            if (!Mathf.Approximately(scanner.verifyHudDistance, hudDraft.verifyHudDistance))
                changes.Add($"HUD Distance: {scanner.verifyHudDistance:0.00} m → {hudDraft.verifyHudDistance:0.00} m");
            if (!Mathf.Approximately(scanner.verifyHudVerticalOffset, hudDraft.verifyHudVerticalOffset))
                changes.Add($"Vertical Offset: {scanner.verifyHudVerticalOffset:+0.00;-0.00;0.00} m → {hudDraft.verifyHudVerticalOffset:+0.00;-0.00;0.00} m");
            if (!Mathf.Approximately(scanner.verifyPassDisplaySeconds, hudDraft.verifyPassDisplaySeconds))
                changes.Add($"Pass Display Time: {scanner.verifyPassDisplaySeconds:0.#} s → {hudDraft.verifyPassDisplaySeconds:0.#} s");

            return changes;
        }

        private List<string> BuildAnalyticsChanges(AvatarVerifyUploader uploader, bool uploaderReady, string problem, out bool hasApplicableChange, out bool endpointOnlyChange)
        {
            var changes = new List<string>();
            hasApplicableChange = false;
            endpointOnlyChange = false;
            if (uploader == null || !analyticsDraftInit) return changes;

            string liveUrl = ExtractUploaderBaseUrl(uploader);
            string draftUrl = (analyticsDraft.endpointUrl ?? "").Trim();

            if (analyticsDraft.pendingAction == AnalyticsConnectionAction.ConnectOrReconnect)
            {
                string verb = (uploaderReady && problem == null) ? "Reconnect Routes" : "Connect & Enable";
                changes.Add($"Connection: {verb} ({draftUrl})");
                hasApplicableChange = true;
            }
            else if (analyticsDraft.pendingAction == AnalyticsConnectionAction.TurnOff)
            {
                changes.Add("Connection: Connected → Turn Off (local verification only)");
                hasApplicableChange = true;
            }
            else if (!string.Equals(liveUrl, draftUrl, StringComparison.Ordinal))
            {
                changes.Add($"Endpoint URL: {liveUrl} → {draftUrl} (click Connect / Reconnect to bake routes)");
            }

            if (uploader.sendVisit != analyticsDraft.sendVisit)
            {
                changes.Add($"World Visits: {(uploader.sendVisit ? "On" : "Off")} → {(analyticsDraft.sendVisit ? "On" : "Off")}");
                hasApplicableChange = true;
            }
            if (uploader.sendPlayerName != analyticsDraft.sendPlayerName)
            {
                changes.Add($"Player Names: {(uploader.sendPlayerName ? "On" : "Off")} → {(analyticsDraft.sendPlayerName ? "On" : "Off")}");
                hasApplicableChange = true;
            }
            if (uploader.sendExactStats != analyticsDraft.sendExactStats)
            {
                changes.Add($"Exact Avatar Stats: {(uploader.sendExactStats ? "On" : "Off")} → {(analyticsDraft.sendExactStats ? "On" : "Off")}");
                hasApplicableChange = true;
            }
            if (uploader.reportErrors != analyticsDraft.reportErrors)
            {
                changes.Add($"Report Errors: {(uploader.reportErrors ? "On" : "Off")} → {(analyticsDraft.reportErrors ? "On" : "Off")}");
                hasApplicableChange = true;
            }
            if (uploader.debugLog != analyticsDraft.debugLog)
            {
                changes.Add($"Debug Log: {(uploader.debugLog ? "On" : "Off")} → {(analyticsDraft.debugLog ? "On" : "Off")}");
                hasApplicableChange = true;
            }

            endpointOnlyChange = changes.Count > 0 && !hasApplicableChange;
            return changes;
        }

        private void OnFocus()
        {
            RefreshState();
        }

        public void RefreshState(bool forceApiRefresh = false)
        {
            if (cachedLogo == null)
                cachedLogo = AssetDatabase.LoadAssetAtPath<Texture2D>(LogoPath);
            if (forceApiRefresh)
                AvatarVerifyVersionPanel.EnsureAutoChecked(force: true);
            hasVrcSdk = AvatarVerifyGui.HasVRChatSdk();
            vrcLoggedIn = hasVrcSdk && AvatarVerifyGui.TryGetVRChatLogin(out vrcDisplayName, out vrcAvatarUrl);
            detectedBlueprintId = ProjectGAvatarVerifySetup.DetectSceneBlueprintId();

            if (vrcLoggedIn && !string.IsNullOrEmpty(vrcAvatarUrl) && (forceApiRefresh || vrcAvatarUrl != cachedUserAvatarUrl || userAvatarThumb == null))
            {
                cachedUserAvatarUrl = vrcAvatarUrl;
                _ = FetchUserAvatarAsync(vrcAvatarUrl);
            }
            else if (!vrcLoggedIn)
            {
                cachedUserAvatarUrl = "";
                userAvatarThumb = null;
            }

            bool hasValidBp = ProjectGAvatarVerifySetup.IsValidBlueprintId(detectedBlueprintId);
            if (hasVrcSdk && vrcLoggedIn && hasValidBp)
            {
                if (forceApiRefresh || detectedBlueprintId != cachedWorldBp)
                {
                    cachedWorldBp = detectedBlueprintId;
                    _ = FetchWorldInfoAsync(detectedBlueprintId, forceApiRefresh);
                }
            }
            else
            {
                cachedWorldBp = "";
                worldName = "";
                worldAuthor = "";
                worldReleaseStatus = "";
                worldCapacity = 0;
                worldVersion = 0;
                worldPlatforms = "";
                worldThumb = null;
                worldFetchFailed = false;
            }

            Repaint();
        }

        private async Task FetchUserAvatarAsync(string url)
        {
            Texture2D tex = await AvatarVerifyGui.FetchVrcImageAsync(url);
            if (this == null || url != cachedUserAvatarUrl) return;
            userAvatarThumb = tex;
            EditorApplication.delayCall += () => { if (this != null) Repaint(); };
        }

        private async Task FetchWorldInfoAsync(string bpId, bool forceRefresh)
        {
            worldFetchInFlight = true;
            worldFetchFailed = false;
            try
            {
                Type vrcApiType = AvatarVerifyGui.FindVrcApiType();
                if (vrcApiType == null)
                {
                    worldFetchFailed = true;
                    return;
                }
                MethodInfo getWorld = vrcApiType.GetMethod("GetWorld", BindingFlags.Public | BindingFlags.Static);
                if (getWorld == null)
                {
                    worldFetchFailed = true;
                    return;
                }

                var taskObj = getWorld.Invoke(null, new object[] { bpId, forceRefresh, CancellationToken.None }) as Task;
                if (taskObj == null)
                {
                    worldFetchFailed = true;
                    return;
                }
                await taskObj;
                if (this == null || bpId != cachedWorldBp) return;

                object worldObj = taskObj.GetType().GetProperty("Result")?.GetValue(taskObj, null);
                if (worldObj == null)
                {
                    worldFetchFailed = true;
                    return;
                }

                Type wt = worldObj.GetType();
                worldName = wt.GetProperty("Name")?.GetValue(worldObj, null) as string ?? "";
                worldAuthor = wt.GetProperty("AuthorName")?.GetValue(worldObj, null) as string ?? "";
                worldReleaseStatus = wt.GetProperty("ReleaseStatus")?.GetValue(worldObj, null) as string ?? "";
                object capObj = wt.GetProperty("Capacity")?.GetValue(worldObj, null);
                worldCapacity = capObj is int ci ? ci : 0;
                object verObj = wt.GetProperty("Version")?.GetValue(worldObj, null);
                worldVersion = verObj is int vi ? vi : 0;

                var plats = new List<string>();
                if (wt.GetProperty("UnityPackages")?.GetValue(worldObj, null) is IEnumerable pkgs)
                {
                    foreach (object pkg in pkgs)
                    {
                        if (pkg == null) continue;
                        string p = pkg.GetType().GetProperty("Platform")?.GetValue(pkg, null) as string ?? "";
                        string label = p.IndexOf("windows", StringComparison.OrdinalIgnoreCase) >= 0 ? "PC"
                            : (p.IndexOf("android", StringComparison.OrdinalIgnoreCase) >= 0 ? "Quest"
                            : (p.IndexOf("ios", StringComparison.OrdinalIgnoreCase) >= 0 ? "iOS" : ""));
                        if (!string.IsNullOrEmpty(label) && !plats.Contains(label))
                            plats.Add(label);
                    }
                }
                worldPlatforms = string.Join(" / ", plats);

                string thumbUrl = wt.GetProperty("ThumbnailImageUrl")?.GetValue(worldObj, null) as string
                                  ?? wt.GetProperty("ImageUrl")?.GetValue(worldObj, null) as string ?? "";
                EditorApplication.delayCall += () => { if (this != null) Repaint(); };

                if (!string.IsNullOrEmpty(thumbUrl))
                {
                    Texture2D tex = await AvatarVerifyGui.FetchVrcImageAsync(thumbUrl);
                    if (this != null && bpId == cachedWorldBp && tex != null)
                    {
                        worldThumb = tex;
                        EditorApplication.delayCall += () => { if (this != null) Repaint(); };
                    }
                }
            }
            catch
            {
                if (this != null && bpId == cachedWorldBp)
                    worldFetchFailed = true;
            }
            finally
            {
                if (this != null && bpId == cachedWorldBp)
                {
                    worldFetchInFlight = false;
                    EditorApplication.delayCall += () => { if (this != null) Repaint(); };
                }
            }
        }

        private void OnGUI()
        {
            wantsMouseMove = true;
            if (Event.current.type == EventType.MouseMove)
                Repaint();

            scrollPos = EditorGUILayout.BeginScrollView(scrollPos, GUIStyle.none, GUI.skin.verticalScrollbar);
            EditorGUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            EditorGUILayout.BeginVertical(new GUIStyle { padding = new RectOffset(12, 12, 12, 16) }, GUILayout.ExpandWidth(true), GUILayout.MaxWidth(WindowMaxWidth));

            bool hasValidBp = ProjectGAvatarVerifySetup.IsValidBlueprintId(detectedBlueprintId);

            // 1. Swiss Poster Landscape Banner (original logo + crisp native AVATAR VERIFY typography)
            AvatarVerifyGui.DrawPosterBanner(cachedLogo);
            GUILayout.Space(8f);

            var scanner = UnityEngine.Object.FindObjectOfType<AvatarVerifyScanner>(true);
            var uploader = UnityEngine.Object.FindObjectOfType<AvatarVerifyUploader>(true);
            var sync = UnityEngine.Object.FindObjectOfType<AvatarVerifyPlayerSync>(true);
            var installState = AvatarVerifyUploadTracker.GetInstallState(detectedBlueprintId, scanner, uploader, sync, out int installedCount);
            bool hasInScene = installedCount > 0;

            bool isReady = hasVrcSdk && vrcLoggedIn && hasValidBp;

            // 2. Unified VRChat World + Account Card (shown once SDK, login, and Blueprint ID are ready)
            if (isReady)
            {
                string accountName = !string.IsNullOrEmpty(vrcDisplayName) ? vrcDisplayName : "VRChat Account";
                bool statusOk = installState == AvatarVerifyInstallState.Installed;

                string displayWorldName = !string.IsNullOrEmpty(worldName)
                    ? worldName
                    : (worldFetchInFlight ? "Loading VRChat world..." : "VRChat World");

                string displayWorldMeta = (!string.IsNullOrEmpty(worldAuthor) && !string.Equals(worldAuthor, vrcDisplayName, StringComparison.OrdinalIgnoreCase))
                    ? "by " + worldAuthor
                    : "";

                if (AvatarVerifyGui.DrawVRChatWorldCard(
                    accountName,
                    userAvatarThumb,
                    displayWorldName,
                    displayWorldMeta,
                    worldReleaseStatus,
                    detectedBlueprintId,
                    worldThumb,
                    "READY",
                    statusOk,
                    showFullCard: true,
                    out bool openSdkClicked))
                {
                    RefreshState(forceApiRefresh: true);
                }
                if (openSdkClicked)
                    EditorApplication.ExecuteMenuItem("VRChat SDK/Show Control Panel");
                GUILayout.Space(10f);
            }

            AvatarVerifyVersionPanel.DrawUpdateBannerIfNeeded();

            // Gate 1: VRChat Worlds SDK required (hide tools until installed)
            if (!hasVrcSdk)
            {
                hasUnsavedChanges = false;
                AvatarVerifyGui.DrawSwissGateCard(
                    "VRCHAT WORLDS SDK",
                    "Install VRChat Worlds SDK first",
                    "Install <b>VRChat Worlds SDK</b> (with UdonSharp) via <b>VRChat Creator Companion (VCC)</b>.",
                    "Once Unity finishes importing, click <b>↻</b> below to continue.",
                    null);
            }
            // Gate 2: VRChat Login required (hide tools until signed in)
            else if (!vrcLoggedIn)
            {
                hasUnsavedChanges = false;
                AvatarVerifyGui.DrawSwissGateCard(
                    "VRCHAT SDK LOGIN",
                    "Sign in to your VRChat account",
                    "Open the <b>VRChat SDK Control Panel</b> and sign in with your VRChat account.",
                    "Return here and click <b>↻</b> below to continue.",
                    null);
            }
            // Gate 3: World Blueprint ID required (hide tools until world has wrld_...)
            else if (!hasValidBp)
            {
                hasUnsavedChanges = false;
                AvatarVerifyGui.DrawSwissGateCard(
                    "WORLD BLUEPRINT ID",
                    "Upload world once to unlock tools",
                    "Open <b>VRChat SDK Control Panel</b> and upload your world once so VRChat assigns a <b>wrld_...</b> ID to PipelineManager.",
                    "Return here and click <b>↻</b> below to unlock the full Avatar Verify workspace.",
                    null);
            }
            else if (!hasInScene)
            {
                hasUnsavedChanges = false;
                AvatarVerifyGui.DrawSwissGateCard(
                    "SCENE SETUP",
                    "Install Avatar Verify in this scene",
                    "Click <b>Add to Current Scene</b> to place the single Avatar Verify prefab and auto-bind this Blueprint ID.",
                    "Or click <b>Create New Scene</b> to generate a clean verify-only scene.",
                    () =>
                    {
                        EditorGUILayout.BeginHorizontal();
                        if (AvatarVerifyGui.RoundedButton("Add to Current Scene", 30f, primaryWhite: true))
                            ProjectGAvatarVerifySetup.AddToCurrentScene();
                        GUILayout.Space(8f);
                        if (AvatarVerifyGui.RoundedButton("Create New Scene", 30f, primaryWhite: false))
                            ProjectGAvatarVerifySetup.CreateNewVerifyScene();
                        EditorGUILayout.EndHorizontal();
                    });
                GUILayout.Space(8f);
            }
            else
            {
                string sceneKey = GetActiveSceneKey();
                EnsureRulesDraftSynced(scanner, sceneKey);
                EnsureHudDraftSynced(scanner, sceneKey);
                EnsureEventsDraftSynced(scanner, sceneKey);

                selectedTab = Mathf.Clamp(selectedTab, 0, 3);
                bool rulesDirty = BuildRulesChanges(scanner).Count > 0;
                bool hudDirty = BuildHudSoundChanges(scanner).Count > 0;
                bool eventsDirty = BuildEventsChanges(scanner).Count > 0;
                bool hasAnyPending = rulesDirty || hudDirty || eventsDirty;
                UpdateUnsavedWindowState(hasAnyPending);

                int nextTab = AvatarVerifyGui.DrawSegmentedTabs(
                    selectedTab,
                    new[] { rulesDirty, eventsDirty, hudDirty, false },
                    lockInactiveTabs: hasAnyPending,
                    out bool lockedTabClicked,
                    "Verification Rules", "Events", "HUD & Sound", "Tools");
                if (lockedTabClicked)
                {
                    ShowNotification(new GUIContent("Apply or Revert unsaved changes first"), 1.6f);
                    Repaint();
                }
                else if (!hasAnyPending && nextTab != selectedTab)
                {
                    selectedTab = nextTab;
                    GUI.FocusControl(null);
                    Repaint();
                    GUIUtility.ExitGUI();
                }
                GUILayout.Space(10f);

                if (selectedTab == 0)
                {
                    DrawLimitsTab(scanner);
                }
                else if (selectedTab == 1)
                {
                    DrawEventsTab(scanner);
                }
                else if (selectedTab == 2)
                {
                    DrawHudSoundTab(scanner);
                }
                else
                {
                    DrawToolsTab(scanner, uploader, sync, hasInScene);
                }
            }

            EditorGUILayout.EndVertical();
            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndScrollView();

            // Sticky bottom bar: fixed 70px height showing Revert / Apply when the active tab has unsaved changes; otherwise shows Status bar
            bool drewPendingBottomBar = false;
            if (isReady && hasInScene)
            {
                if (selectedTab == 0 && scanner != null)
                {
                    var rulesChanges = BuildRulesChanges(scanner);
                    if (rulesChanges.Count > 0)
                    {
                        drewPendingBottomBar = true;
                        AvatarVerifyGui.DrawBottomPendingBar("Verification Rules · Apply to save or Revert", "Apply Rules", canApply: true, out bool applyRules, out bool revertRules);
                        if (revertRules)
                        {
                            RevertRules(scanner);
                            GUIUtility.ExitGUI();
                        }
                        if (applyRules)
                        {
                            ApplyRules(scanner);
                            GUIUtility.ExitGUI();
                        }
                    }
                }
                else if (selectedTab == 1 && scanner != null)
                {
                    var eventsChanges = BuildEventsChanges(scanner);
                    if (eventsChanges.Count > 0)
                    {
                        drewPendingBottomBar = true;
                        AvatarVerifyGui.DrawBottomPendingBar("Events · Apply to save or Revert", "Apply Events", canApply: true, out bool applyEvents, out bool revertEvents);
                        if (revertEvents)
                        {
                            RevertEvents(scanner);
                            GUIUtility.ExitGUI();
                        }
                        if (applyEvents)
                        {
                            ApplyEvents(scanner);
                            GUIUtility.ExitGUI();
                        }
                    }
                }
                else if (selectedTab == 2 && scanner != null)
                {
                    var hudChanges = BuildHudSoundChanges(scanner);
                    if (hudChanges.Count > 0)
                    {
                        drewPendingBottomBar = true;
                        AvatarVerifyGui.DrawBottomPendingBar("HUD & Sound · Apply to save or Revert", "Apply HUD & Sound", canApply: true, out bool applyHud, out bool revertHud);
                        if (revertHud)
                        {
                            RevertHudSound(scanner);
                            GUIUtility.ExitGUI();
                        }
                        if (applyHud)
                        {
                            ApplyHudSound(scanner);
                            GUIUtility.ExitGUI();
                        }
                    }
                }
            }

            if (drewPendingBottomBar)
                return;

            // Sleek sticky bottom Status bar (shown across all gates and main tabs when no pending edits)
            string barTitle;
            string barDetail;
            string barAction;
            bool barOk = false;
            bool barPrimary = false;
            bool actionOpensSdk = false;

            if (!hasVrcSdk)
            {
                barTitle = "SDK Required";
                barDetail = "Install VRChat Worlds SDK to continue";
                barAction = "Get Creator Companion";
                barPrimary = true;
            }
            else if (!vrcLoggedIn)
            {
                barTitle = "Sign In Required";
                barDetail = "Sign in via VRChat SDK to unlock tools";
                barAction = "Open VRChat SDK";
                barPrimary = true;
                actionOpensSdk = true;
            }
            else if (!hasValidBp)
            {
                barTitle = "Blueprint ID Required";
                barDetail = "Upload world once to assign a wrld_... ID";
                barAction = "Open VRChat SDK";
                barPrimary = true;
                actionOpensSdk = true;
            }
            else
            {
                switch (installState)
                {
                    case AvatarVerifyInstallState.Installed:
                        barTitle = "Installed";
                        barDetail = "Matches last verified VRChat SDK upload";
                        barAction = "Open VRChat SDK";
                        barOk = true;
                        actionOpensSdk = true;
                        break;
                    case AvatarVerifyInstallState.Modified:
                        barTitle = "Modified";
                        barDetail = "Changes not yet uploaded to VRChat";
                        barAction = "Open VRChat SDK";
                        barPrimary = true;
                        actionOpensSdk = true;
                        break;
                    case AvatarVerifyInstallState.Unverified:
                        barTitle = "Status Unverified";
                        barDetail = "Rebuild & upload to confirm live state";
                        barAction = "Open VRChat SDK";
                        barPrimary = true;
                        actionOpensSdk = true;
                        break;
                    case AvatarVerifyInstallState.NotUploaded:
                        barTitle = "Not Uploaded";
                        barDetail = $"Ready in scene ({installedCount}/3) · Upload in VRChat SDK";
                        barAction = "Open VRChat SDK";
                        barPrimary = true;
                        actionOpensSdk = true;
                        break;
                    case AvatarVerifyInstallState.Partial:
                        var missing = new List<string>();
                        if (scanner == null) missing.Add("Scanner");
                        if (uploader == null) missing.Add("Uploader");
                        if (sync == null) missing.Add("Player Sync");
                        barTitle = $"Partial ({installedCount}/3)";
                        barDetail = "Missing: " + string.Join(", ", missing);
                        barAction = "Select Existing";
                        barPrimary = true;
                        break;
                    default:
                        barTitle = "Not Installed";
                        barDetail = "Add Avatar Verify to this scene";
                        barAction = "Install to Scene";
                        barPrimary = true;
                        break;
                }
            }

            bool barClicked = AvatarVerifyGui.DrawBottomStatusBar(
                barTitle, barDetail, barOk, barAction, barPrimary,
                showRefreshIcon: true,
                out bool barRefreshClicked);
            if (barRefreshClicked)
            {
                RefreshState(forceApiRefresh: true);
                GUIUtility.ExitGUI();
            }
            if (barClicked)
            {
                if (!hasVrcSdk)
                {
                    Application.OpenURL("https://vcc.docs.vrchat.com/");
                }
                else if (actionOpensSdk)
                {
                    EditorApplication.ExecuteMenuItem("VRChat SDK/Show Control Panel");
                }
                else if (installedCount == 0)
                {
                    ProjectGAvatarVerifySetup.AddToCurrentScene();
                    RefreshState();
                }
                else
                {
                    Component any = scanner != null ? (Component)scanner : (uploader != null ? (Component)uploader : sync);
                    GameObject root = PrefabUtility.GetOutermostPrefabInstanceRoot(any.gameObject);
                    Selection.activeGameObject = root != null ? root : any.gameObject;
                    EditorGUIUtility.PingObject(Selection.activeGameObject);
                }
                GUIUtility.ExitGUI();
            }
        }

        private static string FormatInlineDiff(string liveText, string draftText, bool changed)
        {
            return changed
                ? $"<color=#8E8E98>{liveText}</color> <color=#FBBF24>→ {draftText}</color>"
                : draftText;
        }

        private static string FormatToggleLabel(string label, bool liveVal, bool draftVal)
        {
            if (liveVal == draftVal) return label;
            return $"{label}  <color=#FBBF24>({(liveVal ? "On" : "Off")} → {(draftVal ? "On" : "Off")})</color>";
        }

        private void DrawLimitsTab(AvatarVerifyScanner scanner)
        {
            if (scanner == null)
            {
                AvatarVerifyGui.BeginCardBody();
                EditorGUILayout.HelpBox("AvatarVerifyScanner is missing in this scene.", MessageType.Warning);
                AvatarVerifyGui.EndCardBody();
                return;
            }

            EnsureRulesDraftSynced(scanner, GetActiveSceneKey());

            AvatarVerifyGui.BeginCardBody();

            bool hasTurnOnPath = AvatarVerifyStartupGuard.HasTurnOnPath(scanner, out _);
            bool newSystemEnabled = rulesDraft.systemEnabled;
            bool lockStartupOn = !hasTurnOnPath && newSystemEnabled;
            bool sysChanged = scanner.systemEnabled != newSystemEnabled;
            string sysStateDisp = lockStartupOn
                ? "On  <color=#8E8E98>(Locked)</color>"
                : FormatInlineDiff(
                    scanner.systemEnabled ? "On" : "Off",
                    newSystemEnabled ? "On" : "Off",
                    sysChanged);

            EditorGUI.BeginChangeCheck();
            AvatarVerifyGui.BeginSubCard(enabled: newSystemEnabled);
            using (new EditorGUI.DisabledScope(lockStartupOn))
            {
                AvatarVerifyGui.DrawMetricCardHeader("Enable on Startup", ref newSystemEnabled, sysStateDisp);
            }
            if (lockStartupOn)
            {
                GUILayout.Space(4f);
                AvatarVerifyGui.DrawCardNote("<color=#8E8E98>To start paused, add a <b>Toggle Checking</b> or <b>Turn Checking On</b> control in the <b>Events</b> tab first.</color>");
                if (!hasUnsavedChanges)
                {
                    GUILayout.Space(4f);
                    EditorGUILayout.BeginHorizontal();
                    GUILayout.FlexibleSpace();
                    if (AvatarVerifyGui.RoundedButton("Open Events", 20f, primaryWhite: false, 96f))
                    {
                        selectedTab = 1;
                        GUI.FocusControl(null);
                        Repaint();
                        GUIUtility.ExitGUI();
                    }
                    EditorGUILayout.EndHorizontal();
                }
            }
            else if (!newSystemEnabled && !hasTurnOnPath)
            {
                GUILayout.Space(4f);
                AvatarVerifyGui.DrawCardNote("<color=#FBBF24>No Toggle or Turn On control is linked. Enable on Startup will be turned back On when you Apply or Build.</color>");
            }
            else if (!newSystemEnabled)
            {
                GUILayout.Space(4f);
                AvatarVerifyGui.DrawCardNote("<color=#FBBF24>Checking starts paused when players join. No HUD or sound will appear, and everyone passes automatically until you turn it on (for example, with a button in the Events tab).</color>");
            }
            AvatarVerifyGui.EndSubCard();
            if (EditorGUI.EndChangeCheck())
            {
                rulesDraft.systemEnabled = (!hasTurnOnPath && !newSystemEnabled) ? true : newSystemEnabled;
                SyncUnsavedChangesFlag();
                Repaint();
            }

            GUILayout.Space(4f);
            AvatarVerifyGui.DrawSubHeader("Quick Presets");
            int matchedPreset = -1;
            if (rulesDraft.limit == 70000 && rulesDraft.verifyMaterialLimit == 16 && Mathf.Approximately(rulesDraft.verifyVramLimitMB, 100f)) matchedPreset = 0;
            else if (rulesDraft.limit == 150000 && rulesDraft.verifyMaterialLimit == 30 && Mathf.Approximately(rulesDraft.verifyVramLimitMB, 200f)) matchedPreset = 1;
            else if (rulesDraft.limit == 300000 && rulesDraft.verifyMaterialLimit == 40 && Mathf.Approximately(rulesDraft.verifyVramLimitMB, 200f)) matchedPreset = 2;

            bool isCustom = customLimitsMode || matchedPreset < 0;
            int activePreset = isCustom ? 3 : matchedPreset;

            int clickedPreset = AvatarVerifyGui.DrawPresetChips(activePreset, "Strict", "Balanced", "Relaxed", "Custom");
            if (clickedPreset >= 0)
            {
                if (clickedPreset == 3)
                {
                    customLimitsMode = true;
                    Repaint();
                }
                else
                {
                    customLimitsMode = false;
                    rulesDraft.checkTriangles = rulesDraft.checkMaterials = rulesDraft.checkVram = true;
                    if (clickedPreset == 0) { rulesDraft.limit = 70000; rulesDraft.verifyMaterialLimit = 16; rulesDraft.verifyVramLimitMB = 100f; }
                    else if (clickedPreset == 1) { rulesDraft.limit = 150000; rulesDraft.verifyMaterialLimit = 30; rulesDraft.verifyVramLimitMB = 200f; }
                    else { rulesDraft.limit = 300000; rulesDraft.verifyMaterialLimit = 40; rulesDraft.verifyVramLimitMB = 200f; }
                    SyncUnsavedChangesFlag();
                    Repaint();
                }
            }

            GUILayout.Space(8f);
            AvatarVerifyGui.DrawHairline();
            AvatarVerifyGui.DrawSubHeader("Verification Rules");

            int liveLimitK = Mathf.Max(1, Mathf.RoundToInt(scanner.limit / 1000f));
            int currentLimitK = Mathf.Max(1, Mathf.RoundToInt(rulesDraft.limit / 1000f));
            bool newTriangles = rulesDraft.checkTriangles;
            bool newMaterials = rulesDraft.checkMaterials;
            bool newVramCheck = rulesDraft.checkVram;
            int newLimitK = currentLimitK;
            int newMats = rulesDraft.verifyMaterialLimit;
            float newVram = rulesDraft.verifyVramLimitMB;
            bool newParticles = rulesDraft.limitIncludesParticles;

            string liveTriText = scanner.checkTriangles ? $"{liveLimitK}K" : "Off";
            string draftTriText = newTriangles ? $"{currentLimitK}K" : "Off";
            bool triChanged = scanner.checkTriangles != newTriangles || (newTriangles && scanner.limit != rulesDraft.limit);

            string liveMatText = scanner.checkMaterials ? $"{scanner.verifyMaterialLimit} mats" : "Off";
            string draftMatText = newMaterials ? $"{rulesDraft.verifyMaterialLimit} mats" : "Off";
            bool matChanged = scanner.checkMaterials != newMaterials || (newMaterials && scanner.verifyMaterialLimit != rulesDraft.verifyMaterialLimit);

            string liveVramText = scanner.checkVram ? $"{scanner.verifyVramLimitMB:0} MB" : "Off";
            string draftVramText = newVramCheck ? $"{rulesDraft.verifyVramLimitMB:0} MB" : "Off";
            bool vramChanged = scanner.checkVram != newVramCheck || (newVramCheck && !Mathf.Approximately(scanner.verifyVramLimitMB, rulesDraft.verifyVramLimitMB));

            bool particleChanged = scanner.limitIncludesParticles != newParticles;

            EditorGUI.BeginChangeCheck();
            newLimitK = AvatarVerifyGui.DrawMetricLimitCardInt(
                "Triangles", ref newTriangles, currentLimitK, 10, 500,
                FormatInlineDiff(liveTriText, draftTriText, triChanged),
                sliderLocked: false, showParticleCountMode: true, ref newParticles, particleChanged);
            newMats = AvatarVerifyGui.DrawMetricLimitCardInt(
                "Materials", ref newMaterials, rulesDraft.verifyMaterialLimit, 5, 100,
                FormatInlineDiff(liveMatText, draftMatText, matChanged),
                sliderLocked: false);
            newVram = AvatarVerifyGui.DrawMetricLimitCardFloat(
                "VRAM", ref newVramCheck, rulesDraft.verifyVramLimitMB, 50f, 500f,
                FormatInlineDiff(liveVramText, draftVramText, vramChanged),
                sliderLocked: false);

            if (!newTriangles && !newMaterials && !newVramCheck)
            {
                EditorGUILayout.HelpBox("No checks are enabled. The verification HUD will not appear.", MessageType.Warning);
                GUILayout.Space(4f);
            }

            GUILayout.Space(2f);
            AvatarVerifyGui.DrawHairline();
            GUILayout.Space(4f);
            float newInterval = rulesDraft.interval;
            float newTimeout = rulesDraft.unavailableAfter;
            float clampedLiveInterval = Mathf.Max(0.1f, scanner.interval);
            float clampedDraftInterval = Mathf.Max(0.1f, rulesDraft.interval);
            float clampedLiveTimeout = Mathf.Max(5f, scanner.unavailableAfter);
            float clampedDraftTimeout = Mathf.Max(5f, rulesDraft.unavailableAfter);
            bool intervalChanged = !Mathf.Approximately(clampedLiveInterval, clampedDraftInterval);
            bool timeoutChanged = !Mathf.Approximately(clampedLiveTimeout, clampedDraftTimeout);
            bool advChanged = intervalChanged || timeoutChanged;

            showLimitsAdvanced = AvatarVerifyGui.DrawFoldoutHeader("Advanced", showLimitsAdvanced, advChanged);
            if (showLimitsAdvanced)
            {
                GUILayout.Space(6f);
                string intervalDisp = FormatInlineDiff($"{clampedLiveInterval:0.##} s", $"{clampedDraftInterval:0.##} s", intervalChanged);
                string timeoutDisp = FormatInlineDiff($"{clampedLiveTimeout:0.##} s", $"{clampedDraftTimeout:0.##} s", timeoutChanged);
                float nextInterval = AvatarVerifyGui.DrawFloatSliderRow("Scan Interval", rulesDraft.interval, 0.1f, 5.0f, intervalDisp);
                float nextTimeout = AvatarVerifyGui.DrawFloatSliderRow("Unavailable Timeout", rulesDraft.unavailableAfter, 5f, 60f, timeoutDisp);
                if (!Mathf.Approximately(nextInterval, rulesDraft.interval))
                    newInterval = Mathf.Round(nextInterval * 10f) / 10f;
                if (!Mathf.Approximately(nextTimeout, rulesDraft.unavailableAfter))
                    newTimeout = Mathf.Round(nextTimeout);
            }

            if (EditorGUI.EndChangeCheck())
            {
                int nextLimit = Mathf.Max(1, newLimitK) * 1000;
                int nextMats = Mathf.Max(1, newMats);
                float nextVram = Mathf.Max(10f, Mathf.Round(newVram));
                bool limitsEdited = nextLimit != rulesDraft.limit
                    || nextMats != rulesDraft.verifyMaterialLimit
                    || !Mathf.Approximately(nextVram, rulesDraft.verifyVramLimitMB);
                rulesDraft.limit = nextLimit;
                rulesDraft.verifyMaterialLimit = nextMats;
                rulesDraft.verifyVramLimitMB = nextVram;
                if (limitsEdited)
                    customLimitsMode = false;
                rulesDraft.checkTriangles = newTriangles;
                rulesDraft.checkMaterials = newMaterials;
                rulesDraft.checkVram = newVramCheck;
                rulesDraft.limitIncludesParticles = newParticles;
                rulesDraft.interval = newInterval;
                rulesDraft.unavailableAfter = newTimeout;
                SyncUnsavedChangesFlag();
                Repaint();
            }

            AvatarVerifyGui.EndCardBody();
        }

        private void RevertRules(AvatarVerifyScanner scanner)
        {
            rulesDraft = RulesSnapshot.From(scanner);
            rulesBaseline = rulesDraft;
            customLimitsMode = false;
            GUI.FocusControl(null);
            SyncUnsavedChangesFlag();
            Repaint();
        }

        private void ApplyRules(AvatarVerifyScanner scanner)
        {
            Undo.RecordObject(scanner, "Apply Avatar Verify Rules");
            bool finalSystemEnabled = rulesDraft.systemEnabled;
            bool forcedStartupOn = false;
            if (!finalSystemEnabled && !AvatarVerifyStartupGuard.HasTurnOnPath(scanner, out _, forceFreshScan: true))
            {
                finalSystemEnabled = true;
                forcedStartupOn = true;
            }
            scanner.systemEnabled = finalSystemEnabled;
            scanner.limit = Mathf.Max(1000, rulesDraft.limit);
            scanner.verifyMaterialLimit = Mathf.Max(1, rulesDraft.verifyMaterialLimit);
            scanner.verifyVramLimitMB = Mathf.Max(10f, Mathf.Round(rulesDraft.verifyVramLimitMB));
            scanner.checkTriangles = rulesDraft.checkTriangles;
            scanner.checkMaterials = rulesDraft.checkMaterials;
            scanner.checkVram = rulesDraft.checkVram;
            scanner.limitIncludesParticles = rulesDraft.limitIncludesParticles;
            scanner.interval = Mathf.Max(0.1f, rulesDraft.interval);
            scanner.unavailableAfter = Mathf.Max(5f, rulesDraft.unavailableAfter);
            EditorUtility.SetDirty(scanner);
            UdonSharpEditorUtility.CopyProxyToUdon(scanner);
            rulesDraft = RulesSnapshot.From(scanner);
            rulesBaseline = rulesDraft;
            if (forcedStartupOn)
                ShowNotification(new GUIContent("Enable on Startup kept On (add a Toggle or Turn On control first)"), 3.2f);
            GUI.FocusControl(null);
            SyncUnsavedChangesFlag();
            Repaint();
        }

        private void DrawHudSoundTab(AvatarVerifyScanner scanner)
        {
            if (scanner == null)
            {
                AvatarVerifyGui.BeginCardBody();
                EditorGUILayout.HelpBox("AvatarVerifyScanner is missing in this scene.", MessageType.Warning);
                AvatarVerifyGui.EndCardBody();
                return;
            }

            EnsureHudDraftSynced(scanner, GetActiveSceneKey());

            AvatarVerifyGui.BeginCardBody();
            AvatarVerifyGui.DrawSubHeader("Verification Sound");

            bool newSoundOn = hudDraft.verifySoundEnabled;
            float newVol = hudDraft.verifySoundVolume;
            float newCooldown = hudDraft.verifySoundRepeatSeconds;
            AudioClip newPassClip = hudDraft.verifyPassSound;
            AudioClip newLimitClip = hudDraft.verifyLimitSound;
            AudioClip newUnavClip = hudDraft.verifyUnavailableSound;

            bool soundToggleChanged = scanner.verifySoundEnabled != newSoundOn;
            string soundStateDisp = FormatInlineDiff(
                scanner.verifySoundEnabled ? "On" : "Off",
                newSoundOn ? "On" : "Off",
                soundToggleChanged);

            EditorGUI.BeginChangeCheck();
            AvatarVerifyGui.BeginSubCard(enabled: newSoundOn);
            AvatarVerifyGui.DrawMetricCardHeader("Enable Sound", ref newSoundOn, soundStateDisp);

            if (newSoundOn)
            {
                GUILayout.Space(8f);
                AvatarVerifyGui.DrawHairline();
                GUILayout.Space(6f);

                bool volChanged = !Mathf.Approximately(scanner.verifySoundVolume, Mathf.Clamp01(hudDraft.verifySoundVolume));
                string volDisp = FormatInlineDiff(
                    $"{Mathf.RoundToInt(scanner.verifySoundVolume * 100f)}%",
                    $"{Mathf.RoundToInt(hudDraft.verifySoundVolume * 100f)}%",
                    volChanged);
                newVol = AvatarVerifyGui.DrawFloatSliderRow("Sound Volume", hudDraft.verifySoundVolume, 0f, 1f, volDisp);

                float liveCd = Mathf.Max(0f, scanner.verifySoundRepeatSeconds);
                float draftCd = Mathf.Max(0f, hudDraft.verifySoundRepeatSeconds);
                bool cdChanged = !Mathf.Approximately(liveCd, draftCd);
                string cdDisp = FormatInlineDiff($"{liveCd:0.#} s", $"{draftCd:0.#} s", cdChanged);
                float nextCd = AvatarVerifyGui.DrawFloatSliderRow("Repeat Cooldown", Mathf.Clamp(draftCd, 0f, 15f), 0f, 15f, cdDisp);
                if (!Mathf.Approximately(nextCd, Mathf.Clamp(draftCd, 0f, 15f)))
                    newCooldown = Mathf.Round(nextCd * 2f) / 2f;

                bool passClipChanged = scanner.verifyPassSound != hudDraft.verifyPassSound;
                bool limitClipChanged = scanner.verifyLimitSound != hudDraft.verifyLimitSound;
                bool unavClipChanged = scanner.verifyUnavailableSound != hudDraft.verifyUnavailableSound;
                bool anyClipChanged = passClipChanged || limitClipChanged || unavClipChanged;

                GUILayout.Space(2f);
                AvatarVerifyGui.DrawHairline();
                GUILayout.Space(2f);
                showHudAudioClips = AvatarVerifyGui.DrawFoldoutHeader("Audio Clips", showHudAudioClips, anyClipChanged);
                if (showHudAudioClips)
                {
                    GUILayout.Space(4f);
                    newPassClip = AvatarVerifyGui.DrawClipFieldRow("Pass Clip", hudDraft.verifyPassSound, passClipChanged);
                    newLimitClip = AvatarVerifyGui.DrawClipFieldRow("Limit Clip", hudDraft.verifyLimitSound, limitClipChanged);
                    newUnavClip = AvatarVerifyGui.DrawClipFieldRow("Unavailable Clip", hudDraft.verifyUnavailableSound, unavClipChanged);
                }
            }
            AvatarVerifyGui.EndSubCard();

            GUILayout.Space(4f);
            AvatarVerifyGui.DrawHairline();
            AvatarVerifyGui.DrawSubHeader("HUD Display");

            bool newShowHud = hudDraft.showBuiltInHud;
            bool hudToggleChanged = scanner.showBuiltInHud != newShowHud;
            string hudStateDisp = FormatInlineDiff(
                scanner.showBuiltInHud ? "On" : "Off",
                newShowHud ? "On" : "Off",
                hudToggleChanged);

            float newDist = hudDraft.verifyHudDistance;
            float newOff = hudDraft.verifyHudVerticalOffset;
            float newPassSec = hudDraft.verifyPassDisplaySeconds;

            AvatarVerifyGui.BeginSubCard(enabled: newShowHud);
            AvatarVerifyGui.DrawMetricCardHeader("Show Built-in HUD", ref newShowHud, hudStateDisp);
            if (!newShowHud)
            {
                GUILayout.Space(4f);
                AvatarVerifyGui.DrawCardNote("<color=#8E8E98>Built-in capsule and card are hidden. Verification, sound, and Events still run normally.</color>");
            }
            AvatarVerifyGui.EndSubCard();

            if (newShowHud)
            {
                bool distChanged = !Mathf.Approximately(scanner.verifyHudDistance, hudDraft.verifyHudDistance);
                bool offChanged = !Mathf.Approximately(scanner.verifyHudVerticalOffset, hudDraft.verifyHudVerticalOffset);
                bool passSecChanged = !Mathf.Approximately(scanner.verifyPassDisplaySeconds, hudDraft.verifyPassDisplaySeconds);
                newDist = AvatarVerifyGui.DrawSettingSliderCardFloat(
                    "HUD Distance", hudDraft.verifyHudDistance, 0.5f, 3.0f,
                    FormatInlineDiff($"{scanner.verifyHudDistance:0.00} m", $"{hudDraft.verifyHudDistance:0.00} m", distChanged));
                newOff = AvatarVerifyGui.DrawSettingSliderCardFloat(
                    "Vertical Offset", hudDraft.verifyHudVerticalOffset, -0.5f, 0.5f,
                    FormatInlineDiff($"{scanner.verifyHudVerticalOffset:+0.00;-0.00;0.00} m", $"{hudDraft.verifyHudVerticalOffset:+0.00;-0.00;0.00} m", offChanged));
                newPassSec = AvatarVerifyGui.DrawSettingSliderCardFloat(
                    "Pass Display Time", hudDraft.verifyPassDisplaySeconds, 1f, 10f,
                    FormatInlineDiff($"{scanner.verifyPassDisplaySeconds:0.#} s", $"{hudDraft.verifyPassDisplaySeconds:0.#} s", passSecChanged));
            }

            if (EditorGUI.EndChangeCheck())
            {
                hudDraft.verifySoundEnabled = newSoundOn;
                hudDraft.verifySoundVolume = Mathf.Clamp01(newVol);
                hudDraft.verifySoundRepeatSeconds = Mathf.Max(0f, newCooldown);
                hudDraft.verifyPassSound = newPassClip;
                hudDraft.verifyLimitSound = newLimitClip;
                hudDraft.verifyUnavailableSound = newUnavClip;
                hudDraft.showBuiltInHud = newShowHud;
                if (!Mathf.Approximately(newDist, hudDraft.verifyHudDistance))
                    hudDraft.verifyHudDistance = Mathf.Round(newDist * 100f) / 100f;
                if (!Mathf.Approximately(newOff, hudDraft.verifyHudVerticalOffset))
                    hudDraft.verifyHudVerticalOffset = Mathf.Round(newOff * 100f) / 100f;
                if (!Mathf.Approximately(newPassSec, hudDraft.verifyPassDisplaySeconds))
                    hudDraft.verifyPassDisplaySeconds = Mathf.Round(newPassSec * 10f) / 10f;
                SyncUnsavedChangesFlag();
                Repaint();
            }

            AvatarVerifyGui.EndCardBody();
        }

        private void RevertHudSound(AvatarVerifyScanner scanner)
        {
            hudDraft = HudSoundSnapshot.From(scanner);
            hudBaseline = hudDraft;
            GUI.FocusControl(null);
            SyncUnsavedChangesFlag();
            Repaint();
        }

        private void ApplyHudSound(AvatarVerifyScanner scanner)
        {
            Undo.RecordObject(scanner, "Apply Avatar Verify HUD & Sound");
            scanner.verifySoundEnabled = hudDraft.verifySoundEnabled;
            scanner.verifySoundVolume = Mathf.Clamp01(hudDraft.verifySoundVolume);
            scanner.verifySoundRepeatSeconds = Mathf.Max(0f, hudDraft.verifySoundRepeatSeconds);
            scanner.verifyPassSound = hudDraft.verifyPassSound;
            scanner.verifyLimitSound = hudDraft.verifyLimitSound;
            scanner.verifyUnavailableSound = hudDraft.verifyUnavailableSound;
            scanner.showBuiltInHud = hudDraft.showBuiltInHud;
            scanner.verifyHudDistance = hudDraft.verifyHudDistance;
            scanner.verifyHudVerticalOffset = hudDraft.verifyHudVerticalOffset;
            scanner.verifyPassDisplaySeconds = hudDraft.verifyPassDisplaySeconds;
            EditorUtility.SetDirty(scanner);
            UdonSharpEditorUtility.CopyProxyToUdon(scanner);
            hudDraft = HudSoundSnapshot.From(scanner);
            hudBaseline = hudDraft;
            GUI.FocusControl(null);
            SyncUnsavedChangesFlag();
            Repaint();
        }

        private static string[] AppendStringSlot(string[] src, int newLen, string value)
        {
            var arr = new string[newLen];
            for (int i = 0; i < newLen - 1; i++)
                arr[i] = (src != null && i < src.Length && src[i] != null) ? src[i] : "";
            arr[newLen - 1] = value ?? "";
            return arr;
        }

        private static string[] RemoveStringSlot(string[] src, int oldLen, int removeIdx)
        {
            var arr = new string[Mathf.Max(0, oldLen - 1)];
            int dst = 0;
            for (int i = 0; i < oldLen; i++)
            {
                if (i == removeIdx) continue;
                arr[dst++] = (src != null && i < src.Length && src[i] != null) ? src[i] : "";
            }
            return arr;
        }

        private const string ExampleEventListenerScript =
@"using UdonSharp;
using UnityEngine;

public class MyAvatarVerifyListener : UdonSharpBehaviour
{
    public AvatarVerifyScanner scanner;

    public void OnAvatarVerifyChecking()  { /* scan started */ }
    public void OnAvatarVerifyPass()      { /* pass (avResultBypass: 1=Bypass, 2=Off) */ }
    public void OnAvatarVerifyOverLimit() { /* over limit: scanner.avResultTriangles / Materials / VramMB */ }
    public void OnAvatarVerifyUnable()    { /* timed out */ }
    public void OnAvatarVerifyChecksOff() { /* all rules disabled */ }
    public void OnAvatarVerifyResult()    { /* called after any result above */ }
}";

        private const string ExampleControlEventScript =
@"using UdonSharp;
using UnityEngine;

// 1) Put this on a button in your scene.
// 2) Click + Add above and drop this object.
// 3) Pick Control (Incoming) -> Toggle Checking / Bypass -> Apply.
public class MyAvatarVerifyButton : UdonSharpBehaviour
{
    public override void Interact()
    {
        OnToggleChecking();
    }

    public void OnToggleChecking()
    {
        Debug.Log(""[MyWorld] Toggle Avatar Verify"");
    }
}";

        private void DrawEventsTab(AvatarVerifyScanner scanner)
        {
            if (scanner == null)
            {
                AvatarVerifyGui.BeginCardBody();
                EditorGUILayout.HelpBox("AvatarVerifyScanner is missing in this scene.", MessageType.Warning);
                AvatarVerifyGui.EndCardBody();
                return;
            }

            EnsureEventsDraftSynced(scanner, GetActiveSceneKey());

            VRC.Udon.UdonBehaviour[] list = eventsDraft.eventListeners ?? new VRC.Udon.UdonBehaviour[0];
            int len = list.Length;
            eventsDraft.listenerOnChecking = EventsSnapshot.NormalizeStringArray(eventsDraft.listenerOnChecking, len);
            eventsDraft.listenerOnPass = EventsSnapshot.NormalizeStringArray(eventsDraft.listenerOnPass, len);
            eventsDraft.listenerOnOverLimit = EventsSnapshot.NormalizeStringArray(eventsDraft.listenerOnOverLimit, len);
            eventsDraft.listenerOnUnable = EventsSnapshot.NormalizeStringArray(eventsDraft.listenerOnUnable, len);
            eventsDraft.listenerOnChecksOff = EventsSnapshot.NormalizeStringArray(eventsDraft.listenerOnChecksOff, len);
            eventsDraft.listenerOnResult = EventsSnapshot.NormalizeStringArray(eventsDraft.listenerOnResult, len);
            eventsDraft.listenerExemptVar = EventsSnapshot.NormalizeStringArray(eventsDraft.listenerExemptVar, len);
            eventsDraft.listenerSystemOnVar = EventsSnapshot.NormalizeStringArray(eventsDraft.listenerSystemOnVar, len);
            eventsDraft.listenerSystemOffVar = EventsSnapshot.NormalizeStringArray(eventsDraft.listenerSystemOffVar, len);
            eventsDraft.controlToggleEvent = EventsSnapshot.NormalizeStringArray(eventsDraft.controlToggleEvent, len);
            eventsDraft.controlSystemOnEvent = EventsSnapshot.NormalizeStringArray(eventsDraft.controlSystemOnEvent, len);
            eventsDraft.controlSystemOffEvent = EventsSnapshot.NormalizeStringArray(eventsDraft.controlSystemOffEvent, len);
            eventsDraft.controlExemptEvent = EventsSnapshot.NormalizeStringArray(eventsDraft.controlExemptEvent, len);
            eventsDraft.controlClearExemptEvent = EventsSnapshot.NormalizeStringArray(eventsDraft.controlClearExemptEvent, len);

            int validCount = 0;
            for (int i = 0; i < len; i++)
                if (list[i] != null) validCount++;

            AvatarVerifyGui.BeginCardBody();

            bool hudOn = scanner.showBuiltInHud;
            bool sysOn = scanner.systemEnabled;
            EditorGUILayout.BeginHorizontal();
            string countText = validCount == 0
                ? "<color=#8E8E98>Built-in</color>"
                : $"<color=#34D399>Built-in + {validCount} custom</color>";
            AvatarVerifyGui.DrawCardNote($"<b>Event Listeners</b>  ·  {countText}");
            if (AvatarVerifyGui.RoundedButton("+ Add", 22f, primaryWhite: false, 60f))
            {
                int nextLen = len + 1;
                var nextArr = new VRC.Udon.UdonBehaviour[nextLen];
                Array.Copy(list, nextArr, len);
                eventsDraft.eventListeners = nextArr;
                eventsDraft.listenerOnChecking = AppendStringSlot(eventsDraft.listenerOnChecking, nextLen, AvatarVerifyEventCatalog.None);
                eventsDraft.listenerOnPass = AppendStringSlot(eventsDraft.listenerOnPass, nextLen, AvatarVerifyEventCatalog.None);
                eventsDraft.listenerOnOverLimit = AppendStringSlot(eventsDraft.listenerOnOverLimit, nextLen, AvatarVerifyEventCatalog.None);
                eventsDraft.listenerOnUnable = AppendStringSlot(eventsDraft.listenerOnUnable, nextLen, AvatarVerifyEventCatalog.None);
                eventsDraft.listenerOnChecksOff = AppendStringSlot(eventsDraft.listenerOnChecksOff, nextLen, AvatarVerifyEventCatalog.None);
                eventsDraft.listenerOnResult = AppendStringSlot(eventsDraft.listenerOnResult, nextLen, AvatarVerifyEventCatalog.None);
                eventsDraft.listenerExemptVar = AppendStringSlot(eventsDraft.listenerExemptVar, nextLen, AvatarVerifyEventCatalog.None);
                eventsDraft.listenerSystemOnVar = AppendStringSlot(eventsDraft.listenerSystemOnVar, nextLen, AvatarVerifyEventCatalog.None);
                eventsDraft.listenerSystemOffVar = AppendStringSlot(eventsDraft.listenerSystemOffVar, nextLen, AvatarVerifyEventCatalog.None);
                eventsDraft.controlToggleEvent = AppendStringSlot(eventsDraft.controlToggleEvent, nextLen, AvatarVerifyEventCatalog.None);
                eventsDraft.controlSystemOnEvent = AppendStringSlot(eventsDraft.controlSystemOnEvent, nextLen, AvatarVerifyEventCatalog.None);
                eventsDraft.controlSystemOffEvent = AppendStringSlot(eventsDraft.controlSystemOffEvent, nextLen, AvatarVerifyEventCatalog.None);
                eventsDraft.controlExemptEvent = AppendStringSlot(eventsDraft.controlExemptEvent, nextLen, AvatarVerifyEventCatalog.None);
                eventsDraft.controlClearExemptEvent = AppendStringSlot(eventsDraft.controlClearExemptEvent, nextLen, AvatarVerifyEventCatalog.None);
                SyncUnsavedChangesFlag();
                Repaint();
                GUIUtility.ExitGUI();
            }
            EditorGUILayout.EndHorizontal();

            GUILayout.Space(6f);
            AvatarVerifyGui.DrawSubHeader("Custom Listeners");

            if (len > 0)
            {
                if (customListenerExpanded == null) customListenerExpanded = new List<bool>();
                while (customListenerExpanded.Count < len) customListenerExpanded.Add(true);
                while (customListenerExpanded.Count > len) customListenerExpanded.RemoveAt(customListenerExpanded.Count - 1);

                int removeIdx = -1;
                bool anyDraftChanged = false;
                bool twoCol = position.width >= 820f && len > 1;
                float colW = twoCol ? Mathf.Max(340f, (position.width - 78f) * 0.5f) : 0f;

                for (int i = 0; i < len; i++)
                {
                    if (twoCol)
                    {
                        if (i % 2 == 0) EditorGUILayout.BeginHorizontal();
                        EditorGUILayout.BeginVertical(GUILayout.Width(colW));
                    }
                    VRC.Udon.UdonBehaviour cur = list[i];
                    VRC.Udon.UdonBehaviour liveAt = (scanner.eventListeners != null && i < scanner.eventListeners.Length)
                        ? scanner.eventListeners[i]
                        : null;
                    bool slotChanged = scanner.eventListeners == null || i >= scanner.eventListeners.Length || liveAt != cur;
                    bool expanded = customListenerExpanded[i];

                    AvatarVerifyGui.BeginSubCard(enabled: cur != null);

                    EditorGUI.BeginChangeCheck();
                    VRC.Udon.UdonBehaviour nextTarget = AvatarVerifyGui.DrawListenerRow(i, cur, slotChanged, expanded, out bool toggleExp, out bool rm);
                    if (toggleExp)
                    {
                        customListenerExpanded[i] = !expanded;
                        Repaint();
                        GUIUtility.ExitGUI();
                    }
                    if (EditorGUI.EndChangeCheck() && nextTarget != cur)
                    {
                        list[i] = nextTarget;
                        if (nextTarget != null)
                        {
                            eventsDraft.listenerOnChecking[i] = AvatarVerifyEventCatalog.SuggestDefault(nextTarget, eventsDraft.eventOnChecking);
                            eventsDraft.listenerOnPass[i] = AvatarVerifyEventCatalog.SuggestDefault(nextTarget, eventsDraft.eventOnPass);
                            eventsDraft.listenerOnOverLimit[i] = AvatarVerifyEventCatalog.SuggestDefault(nextTarget, eventsDraft.eventOnOverLimit);
                            eventsDraft.listenerOnUnable[i] = AvatarVerifyEventCatalog.SuggestDefault(nextTarget, eventsDraft.eventOnUnable);
                            eventsDraft.listenerOnChecksOff[i] = AvatarVerifyEventCatalog.SuggestDefault(nextTarget, eventsDraft.eventOnChecksOff);
                            eventsDraft.listenerOnResult[i] = AvatarVerifyEventCatalog.SuggestDefault(nextTarget, eventsDraft.eventOnResultChanged);
                            eventsDraft.listenerExemptVar[i] = AvatarVerifyEventCatalog.None;
                            eventsDraft.listenerSystemOnVar[i] = AvatarVerifyEventCatalog.None;
                            eventsDraft.listenerSystemOffVar[i] = AvatarVerifyEventCatalog.None;
                            var existingCtrl = AvatarVerifyEventLinker.ReadBindings(nextTarget, scanner);
                            eventsDraft.controlToggleEvent[i] = existingCtrl.toggleEvent;
                            eventsDraft.controlSystemOnEvent[i] = existingCtrl.systemOnEvent;
                            eventsDraft.controlSystemOffEvent[i] = existingCtrl.systemOffEvent;
                            eventsDraft.controlExemptEvent[i] = existingCtrl.exemptEvent;
                            eventsDraft.controlClearExemptEvent[i] = existingCtrl.clearExemptEvent;
                            customListenerExpanded[i] = true;
                        }
                        else
                        {
                            eventsDraft.listenerOnChecking[i] = AvatarVerifyEventCatalog.None;
                            eventsDraft.listenerOnPass[i] = AvatarVerifyEventCatalog.None;
                            eventsDraft.listenerOnOverLimit[i] = AvatarVerifyEventCatalog.None;
                            eventsDraft.listenerOnUnable[i] = AvatarVerifyEventCatalog.None;
                            eventsDraft.listenerOnChecksOff[i] = AvatarVerifyEventCatalog.None;
                            eventsDraft.listenerOnResult[i] = AvatarVerifyEventCatalog.None;
                            eventsDraft.listenerExemptVar[i] = AvatarVerifyEventCatalog.None;
                            eventsDraft.listenerSystemOnVar[i] = AvatarVerifyEventCatalog.None;
                            eventsDraft.listenerSystemOffVar[i] = AvatarVerifyEventCatalog.None;
                            eventsDraft.controlToggleEvent[i] = AvatarVerifyEventCatalog.None;
                            eventsDraft.controlSystemOnEvent[i] = AvatarVerifyEventCatalog.None;
                            eventsDraft.controlSystemOffEvent[i] = AvatarVerifyEventCatalog.None;
                            eventsDraft.controlExemptEvent[i] = AvatarVerifyEventCatalog.None;
                            eventsDraft.controlClearExemptEvent[i] = AvatarVerifyEventCatalog.None;
                        }
                        cur = nextTarget;
                        anyDraftChanged = true;
                    }
                    if (rm) removeIdx = i;

                    if (expanded)
                    {
                        if (cur != null)
                        {
                            List<string> catalogEvents = AvatarVerifyEventCatalog.GetCustomEvents(cur);
                            List<string> controlEvents = AvatarVerifyEventCatalog.GetControlEvents(cur);
                            List<string> boolVars = AvatarVerifyEventCatalog.GetBoolVariables(cur);
                            bool isUSharp = AvatarVerifyEventLinker.IsUdonSharpBehaviour(cur, out _);
                            string scriptName = AvatarVerifyGui.GetListenerDisplayName(cur);
                            string scriptKind = isUSharp ? "UdonSharp" : "Udon Graph";
                            string metaNote = controlEvents.Count > 0
                                ? $"<color=#A1A1AA>{scriptName}  ·  {scriptKind}  ·  {controlEvents.Count} event{(controlEvents.Count == 1 ? "" : "s")}</color>"
                                : $"<color=#FBBF24>{scriptName}  ·  {scriptKind}  ·  No events found yet (compile Udon)</color>";
                            AvatarVerifyGui.DrawCardNote(metaNote);
                            GUILayout.Space(4f);
                            AvatarVerifyGui.DrawHairline();
                            GUILayout.Space(4f);

                            bool checkingDirty = !string.Equals(EventsSnapshot.GetAt(scanner.listenerOnChecking, i), eventsDraft.listenerOnChecking[i], StringComparison.Ordinal);
                            bool passDirty = !string.Equals(EventsSnapshot.GetAt(scanner.listenerOnPass, i), eventsDraft.listenerOnPass[i], StringComparison.Ordinal);
                            bool overDirty = !string.Equals(EventsSnapshot.GetAt(scanner.listenerOnOverLimit, i), eventsDraft.listenerOnOverLimit[i], StringComparison.Ordinal);
                            bool unableDirty = !string.Equals(EventsSnapshot.GetAt(scanner.listenerOnUnable, i), eventsDraft.listenerOnUnable[i], StringComparison.Ordinal);
                            bool offDirty = !string.Equals(EventsSnapshot.GetAt(scanner.listenerOnChecksOff, i), eventsDraft.listenerOnChecksOff[i], StringComparison.Ordinal);
                            bool resDirty = !string.Equals(EventsSnapshot.GetAt(scanner.listenerOnResult, i), eventsDraft.listenerOnResult[i], StringComparison.Ordinal);
                            bool exemptDirty = !string.Equals(EventsSnapshot.GetAt(scanner.listenerExemptVar, i), eventsDraft.listenerExemptVar[i], StringComparison.Ordinal);
                            bool sysOnDirty = !string.Equals(EventsSnapshot.GetAt(scanner.listenerSystemOnVar, i), eventsDraft.listenerSystemOnVar[i], StringComparison.Ordinal);
                            bool sysOffDirty = !string.Equals(EventsSnapshot.GetAt(scanner.listenerSystemOffVar, i), eventsDraft.listenerSystemOffVar[i], StringComparison.Ordinal);
                            bool ctrlToggleDirty = !string.Equals(EventsSnapshot.GetAt(eventsBaseline.controlToggleEvent, i), eventsDraft.controlToggleEvent[i], StringComparison.Ordinal);
                            bool ctrlSysOnDirty = !string.Equals(EventsSnapshot.GetAt(eventsBaseline.controlSystemOnEvent, i), eventsDraft.controlSystemOnEvent[i], StringComparison.Ordinal);
                            bool ctrlSysOffDirty = !string.Equals(EventsSnapshot.GetAt(eventsBaseline.controlSystemOffEvent, i), eventsDraft.controlSystemOffEvent[i], StringComparison.Ordinal);
                            bool ctrlExemptDirty = !string.Equals(EventsSnapshot.GetAt(eventsBaseline.controlExemptEvent, i), eventsDraft.controlExemptEvent[i], StringComparison.Ordinal);
                            bool ctrlClearExemptDirty = !string.Equals(EventsSnapshot.GetAt(eventsBaseline.controlClearExemptEvent, i), eventsDraft.controlClearExemptEvent[i], StringComparison.Ordinal);

                            bool showChecking = AvatarVerifyGui.IsOutgoingEventActive(eventsDraft.listenerOnChecking[i], eventsDraft.eventOnChecking);
                            bool showPass = AvatarVerifyGui.IsOutgoingEventActive(eventsDraft.listenerOnPass[i], eventsDraft.eventOnPass);
                            bool showOver = AvatarVerifyGui.IsOutgoingEventActive(eventsDraft.listenerOnOverLimit[i], eventsDraft.eventOnOverLimit);
                            bool showUnable = AvatarVerifyGui.IsOutgoingEventActive(eventsDraft.listenerOnUnable[i], eventsDraft.eventOnUnable);
                            bool showOff = AvatarVerifyGui.IsOutgoingEventActive(eventsDraft.listenerOnChecksOff[i], eventsDraft.eventOnChecksOff);
                            bool showRes = AvatarVerifyGui.IsOutgoingEventActive(eventsDraft.listenerOnResult[i], eventsDraft.eventOnResultChanged);
                            bool showCtrlToggle = AvatarVerifyGui.IsControlEventActive(eventsDraft.controlToggleEvent[i]);
                            bool showCtrlSysOn = AvatarVerifyGui.IsControlEventActive(eventsDraft.controlSystemOnEvent[i]);
                            bool showCtrlSysOff = AvatarVerifyGui.IsControlEventActive(eventsDraft.controlSystemOffEvent[i]);
                            bool showCtrlExempt = AvatarVerifyGui.IsControlEventActive(eventsDraft.controlExemptEvent[i]);
                            bool showCtrlClearExempt = AvatarVerifyGui.IsControlEventActive(eventsDraft.controlClearExemptEvent[i]);
                            bool showSysOn = AvatarVerifyGui.IsControlBoolActive(eventsDraft.listenerSystemOnVar[i]);
                            bool showSysOff = AvatarVerifyGui.IsControlBoolActive(eventsDraft.listenerSystemOffVar[i]);
                            bool showExempt = AvatarVerifyGui.IsControlBoolActive(eventsDraft.listenerExemptVar[i]);

                            bool anyOut = showChecking || showPass || showOver || showUnable || showOff || showRes;
                            bool anyCtrlEvents = showCtrlToggle || showCtrlSysOn || showCtrlSysOff || showCtrlExempt || showCtrlClearExempt;
                            bool anyLegacyBools = showSysOn || showSysOff || showExempt;
                            bool anyIn = anyCtrlEvents || anyLegacyBools;

                            string nextChecking = eventsDraft.listenerOnChecking[i];
                            string nextPass = eventsDraft.listenerOnPass[i];
                            string nextOver = eventsDraft.listenerOnOverLimit[i];
                            string nextUnable = eventsDraft.listenerOnUnable[i];
                            string nextOff = eventsDraft.listenerOnChecksOff[i];
                            string nextRes = eventsDraft.listenerOnResult[i];
                            string nextSystemOn = eventsDraft.listenerSystemOnVar[i];
                            string nextSystemOff = eventsDraft.listenerSystemOffVar[i];
                            string nextExempt = eventsDraft.listenerExemptVar[i];
                            string nextCtrlToggle = eventsDraft.controlToggleEvent[i];
                            string nextCtrlSysOn = eventsDraft.controlSystemOnEvent[i];
                            string nextCtrlSysOff = eventsDraft.controlSystemOffEvent[i];
                            string nextCtrlExempt = eventsDraft.controlExemptEvent[i];
                            string nextCtrlClearExempt = eventsDraft.controlClearExemptEvent[i];
                            bool missChecking = false, missPass = false, missOver = false, missUnable = false, missOff = false, missRes = false;
                            bool missSysOn = false, missSysOff = false, missExempt = false;
                            bool missCtrlToggle = false, missCtrlSysOn = false, missCtrlSysOff = false, missCtrlExempt = false, missCtrlClearExempt = false;

                            EditorGUI.BeginChangeCheck();
                            if (anyOut)
                            {
                                if (anyIn) AvatarVerifyGui.DrawCardNote("<b>Events (Outgoing)</b>");
                                if (showChecking) nextChecking = AvatarVerifyGui.DrawEventPickerRow("Checking", cur, eventsDraft.listenerOnChecking[i], eventsDraft.eventOnChecking, catalogEvents, checkingDirty, out missChecking);
                                if (showPass) nextPass = AvatarVerifyGui.DrawEventPickerRow("Pass", cur, eventsDraft.listenerOnPass[i], eventsDraft.eventOnPass, catalogEvents, passDirty, out missPass);
                                if (showOver) nextOver = AvatarVerifyGui.DrawEventPickerRow("Over Limit", cur, eventsDraft.listenerOnOverLimit[i], eventsDraft.eventOnOverLimit, catalogEvents, overDirty, out missOver);
                                if (showUnable) nextUnable = AvatarVerifyGui.DrawEventPickerRow("Unable to Check", cur, eventsDraft.listenerOnUnable[i], eventsDraft.eventOnUnable, catalogEvents, unableDirty, out missUnable);
                                if (showOff) nextOff = AvatarVerifyGui.DrawEventPickerRow("All Checks Off", cur, eventsDraft.listenerOnChecksOff[i], eventsDraft.eventOnChecksOff, catalogEvents, offDirty, out missOff);
                                if (showRes) nextRes = AvatarVerifyGui.DrawEventPickerRow("Any Result", cur, eventsDraft.listenerOnResult[i], eventsDraft.eventOnResultChanged, catalogEvents, resDirty, out missRes);
                            }

                            if (anyOut && anyIn)
                            {
                                GUILayout.Space(4f);
                                AvatarVerifyGui.DrawHairline();
                                GUILayout.Space(4f);
                            }

                            if (anyIn)
                            {
                                if (anyOut) AvatarVerifyGui.DrawCardNote("<b>Control (Incoming)</b>");
                                if (showCtrlToggle) nextCtrlToggle = AvatarVerifyGui.DrawControlEventPickerRow("Toggle Checking", cur, eventsDraft.controlToggleEvent[i], controlEvents, ctrlToggleDirty, out missCtrlToggle);
                                if (showCtrlSysOn) nextCtrlSysOn = AvatarVerifyGui.DrawControlEventPickerRow("Turn Checking On", cur, eventsDraft.controlSystemOnEvent[i], controlEvents, ctrlSysOnDirty, out missCtrlSysOn);
                                if (showCtrlSysOff) nextCtrlSysOff = AvatarVerifyGui.DrawControlEventPickerRow("Turn Checking Off", cur, eventsDraft.controlSystemOffEvent[i], controlEvents, ctrlSysOffDirty, out missCtrlSysOff);
                                if (showCtrlExempt) nextCtrlExempt = AvatarVerifyGui.DrawControlEventPickerRow("Bypass (Skip Check)", cur, eventsDraft.controlExemptEvent[i], controlEvents, ctrlExemptDirty, out missCtrlExempt);
                                if (showCtrlClearExempt) nextCtrlClearExempt = AvatarVerifyGui.DrawControlEventPickerRow("Clear Bypass", cur, eventsDraft.controlClearExemptEvent[i], controlEvents, ctrlClearExemptDirty, out missCtrlClearExempt);
                                if (showSysOn) nextSystemOn = AvatarVerifyGui.DrawBoolPickerRow("Turn On (legacy)", cur, eventsDraft.listenerSystemOnVar[i], boolVars, sysOnDirty, out missSysOn, "becomes On", "becomes Off");
                                if (showSysOff) nextSystemOff = AvatarVerifyGui.DrawBoolPickerRow("Turn Off (legacy)", cur, eventsDraft.listenerSystemOffVar[i], boolVars, sysOffDirty, out missSysOff, "becomes On", "becomes Off");
                                if (showExempt) nextExempt = AvatarVerifyGui.DrawBoolPickerRow("Bypass (legacy)", cur, eventsDraft.listenerExemptVar[i], boolVars, exemptDirty, out missExempt, "is On", "is Off");
                            }
                            if (EditorGUI.EndChangeCheck())
                            {
                                eventsDraft.listenerOnChecking[i] = nextChecking;
                                eventsDraft.listenerOnPass[i] = nextPass;
                                eventsDraft.listenerOnOverLimit[i] = nextOver;
                                eventsDraft.listenerOnUnable[i] = nextUnable;
                                eventsDraft.listenerOnChecksOff[i] = nextOff;
                                eventsDraft.listenerOnResult[i] = nextRes;
                                eventsDraft.listenerExemptVar[i] = nextExempt;
                                eventsDraft.listenerSystemOnVar[i] = nextSystemOn;
                                eventsDraft.listenerSystemOffVar[i] = nextSystemOff;
                                eventsDraft.controlToggleEvent[i] = nextCtrlToggle;
                                eventsDraft.controlSystemOnEvent[i] = nextCtrlSysOn;
                                eventsDraft.controlSystemOffEvent[i] = nextCtrlSysOff;
                                eventsDraft.controlExemptEvent[i] = nextCtrlExempt;
                                eventsDraft.controlClearExemptEvent[i] = nextCtrlClearExempt;
                                anyDraftChanged = true;
                            }

                            if (!anyOut && !anyIn)
                                AvatarVerifyGui.DrawCardNote("<color=#8E8E98>No bindings yet — click <b>+ Add</b> to pick only what you use.</color>");
                            else if (anyCtrlEvents)
                                AvatarVerifyGui.DrawCardNote(isUSharp
                                    ? "<color=#8E8E98>On Apply, Editor adds a tagged call inside the chosen event (auto-removed when unbound).</color>"
                                    : "<color=#8E8E98>Udon Graph: on Apply, Editor links matching UI Buttons in the scene.</color>");

                            bool hasUnbound = !(showChecking && showPass && showOver && showUnable && showOff && showRes
                                && showCtrlToggle && showCtrlSysOn && showCtrlSysOff && showCtrlExempt && showCtrlClearExempt);
                            if (hasUnbound)
                            {
                                GUILayout.Space(2f);
                                EditorGUILayout.BeginHorizontal();
                                GUILayout.FlexibleSpace();
                                if (AvatarVerifyGui.RoundedButton("+ Add ▾", 20f, primaryWhite: false, 70f))
                                {
                                    int slotIdx = i;
                                    var targetBehaviour = cur;
                                    var evList = catalogEvents;
                                    var ctrlList = controlEvents;
                                    var menu = new GenericMenu();
                                    Action<string, Action<string>, string> addOutItem = (menuLabel, setter, fb) =>
                                    {
                                        if (evList.Count > 0)
                                        {
                                            menu.AddItem(new GUIContent("Events (Outgoing)/" + menuLabel), false, () =>
                                            {
                                                if (eventsDraft.eventListeners == null || slotIdx >= eventsDraft.eventListeners.Length) return;
                                                setter(AvatarVerifyGui.PickInitialEventValue(targetBehaviour, fb, evList));
                                                SyncUnsavedChangesFlag();
                                                Repaint();
                                            });
                                        }
                                        else
                                        {
                                            menu.AddDisabledItem(new GUIContent("Events (Outgoing)/" + menuLabel + " (no custom events)"));
                                        }
                                    };
                                    Action<string, Action<string>> addCtrlItem = (menuLabel, setter) =>
                                    {
                                        if (ctrlList.Count > 0)
                                        {
                                            menu.AddItem(new GUIContent("Control (Incoming)/" + menuLabel), false, () =>
                                            {
                                                if (eventsDraft.eventListeners == null || slotIdx >= eventsDraft.eventListeners.Length) return;
                                                setter(AvatarVerifyGui.PickInitialControlEventValue(ctrlList));
                                                SyncUnsavedChangesFlag();
                                                Repaint();
                                            });
                                        }
                                        else
                                        {
                                            menu.AddDisabledItem(new GUIContent("Control (Incoming)/" + menuLabel + " (no events)"));
                                        }
                                    };
                                    if (!showChecking) addOutItem("Checking", v => eventsDraft.listenerOnChecking[slotIdx] = v, eventsDraft.eventOnChecking);
                                    if (!showPass) addOutItem("Pass", v => eventsDraft.listenerOnPass[slotIdx] = v, eventsDraft.eventOnPass);
                                    if (!showOver) addOutItem("Over Limit", v => eventsDraft.listenerOnOverLimit[slotIdx] = v, eventsDraft.eventOnOverLimit);
                                    if (!showUnable) addOutItem("Unable to Check", v => eventsDraft.listenerOnUnable[slotIdx] = v, eventsDraft.eventOnUnable);
                                    if (!showOff) addOutItem("All Checks Off", v => eventsDraft.listenerOnChecksOff[slotIdx] = v, eventsDraft.eventOnChecksOff);
                                    if (!showRes) addOutItem("Any Result", v => eventsDraft.listenerOnResult[slotIdx] = v, eventsDraft.eventOnResultChanged);
                                    if (!showCtrlToggle) addCtrlItem("Toggle Checking", v => eventsDraft.controlToggleEvent[slotIdx] = v);
                                    if (!showCtrlSysOn) addCtrlItem("Turn Checking On", v => eventsDraft.controlSystemOnEvent[slotIdx] = v);
                                    if (!showCtrlSysOff) addCtrlItem("Turn Checking Off", v => eventsDraft.controlSystemOffEvent[slotIdx] = v);
                                    if (!showCtrlExempt) addCtrlItem("Bypass (Skip Check)", v => eventsDraft.controlExemptEvent[slotIdx] = v);
                                    if (!showCtrlClearExempt) addCtrlItem("Clear Bypass", v => eventsDraft.controlClearExemptEvent[slotIdx] = v);
                                    menu.ShowAsContext();
                                }
                                EditorGUILayout.EndHorizontal();
                            }

                            if (missChecking || missPass || missOver || missUnable || missOff || missRes || missExempt || missSysOn || missSysOff
                                || missCtrlToggle || missCtrlSysOn || missCtrlSysOff || missCtrlExempt || missCtrlClearExempt)
                            {
                                GUILayout.Space(4f);
                                AvatarVerifyGui.DrawCardNote("<color=#F87171>Some selected events were not found on this script. Compile Udon or pick another.</color>");
                            }
                        }
                        else
                        {
                            AvatarVerifyGui.DrawCardNote("<color=#8E8E98>Drop a UdonBehaviour, UdonSharp script, or GameObject to pick its events.</color>");
                        }
                    }

                    AvatarVerifyGui.EndSubCard();
                    if (twoCol)
                    {
                        EditorGUILayout.EndVertical();
                        if (i % 2 == 0)
                        {
                            if (i + 1 < len)
                            {
                                GUILayout.Space(8f);
                            }
                            else
                            {
                                GUILayout.Space(8f);
                                EditorGUILayout.BeginVertical(GUILayout.Width(colW));
                                EditorGUILayout.EndVertical();
                                EditorGUILayout.EndHorizontal();
                            }
                        }
                        else
                        {
                            EditorGUILayout.EndHorizontal();
                        }
                    }
                }

                if (anyDraftChanged)
                {
                    eventsDraft.eventListeners = list;
                    SyncUnsavedChangesFlag();
                    Repaint();
                }

                if (removeIdx >= 0)
                {
                    var nextArr = new VRC.Udon.UdonBehaviour[len - 1];
                    int dst = 0;
                    for (int i = 0; i < len; i++)
                        if (i != removeIdx) nextArr[dst++] = list[i];
                    eventsDraft.eventListeners = nextArr;
                    eventsDraft.listenerOnChecking = RemoveStringSlot(eventsDraft.listenerOnChecking, len, removeIdx);
                    eventsDraft.listenerOnPass = RemoveStringSlot(eventsDraft.listenerOnPass, len, removeIdx);
                    eventsDraft.listenerOnOverLimit = RemoveStringSlot(eventsDraft.listenerOnOverLimit, len, removeIdx);
                    eventsDraft.listenerOnUnable = RemoveStringSlot(eventsDraft.listenerOnUnable, len, removeIdx);
                    eventsDraft.listenerOnChecksOff = RemoveStringSlot(eventsDraft.listenerOnChecksOff, len, removeIdx);
                    eventsDraft.listenerOnResult = RemoveStringSlot(eventsDraft.listenerOnResult, len, removeIdx);
                    eventsDraft.listenerExemptVar = RemoveStringSlot(eventsDraft.listenerExemptVar, len, removeIdx);
                    eventsDraft.listenerSystemOnVar = RemoveStringSlot(eventsDraft.listenerSystemOnVar, len, removeIdx);
                    eventsDraft.listenerSystemOffVar = RemoveStringSlot(eventsDraft.listenerSystemOffVar, len, removeIdx);
                    eventsDraft.controlToggleEvent = RemoveStringSlot(eventsDraft.controlToggleEvent, len, removeIdx);
                    eventsDraft.controlSystemOnEvent = RemoveStringSlot(eventsDraft.controlSystemOnEvent, len, removeIdx);
                    eventsDraft.controlSystemOffEvent = RemoveStringSlot(eventsDraft.controlSystemOffEvent, len, removeIdx);
                    eventsDraft.controlExemptEvent = RemoveStringSlot(eventsDraft.controlExemptEvent, len, removeIdx);
                    eventsDraft.controlClearExemptEvent = RemoveStringSlot(eventsDraft.controlClearExemptEvent, len, removeIdx);
                    if (removeIdx < customListenerExpanded.Count)
                        customListenerExpanded.RemoveAt(removeIdx);
                    SyncUnsavedChangesFlag();
                    Repaint();
                    GUIUtility.ExitGUI();
                }
            }
            else
            {
                AvatarVerifyGui.BeginSubCard(enabled: false);
                AvatarVerifyGui.DrawCardNote("<color=#8E8E98>Click <b>+ Add</b> and drop your UdonBehaviour or GameObject to pick outgoing events or link a creator event to <b>Toggle Checking</b>, <b>Turn On / Off</b>, or <b>Bypass</b>.</color>");
                AvatarVerifyGui.EndSubCard();
            }

            if (!string.IsNullOrEmpty(eventsLinkerNotice))
            {
                GUILayout.Space(6f);
                AvatarVerifyGui.DrawCardNote($"<color=#FBBF24>{eventsLinkerNotice}</color>");
            }

            GUILayout.Space(6f);
            DrawEventTestCard(scanner);

            GUILayout.Space(6f);
            DrawEventExamplesCard(hudOn, sysOn);

            AvatarVerifyGui.EndCardBody();
        }

        private void DrawEventTestCard(AvatarVerifyScanner scanner)
        {
            bool isPlaying = Application.isPlaying;
            AvatarVerifyGui.BeginSubCard(enabled: showEventTest);

            Rect hdr = GUILayoutUtility.GetRect(1f, 22f, GUILayout.ExpandWidth(true));
            Event e = Event.current;
            bool hover = hdr.Contains(e.mousePosition);
            var hdrStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                fontSize = 12,
                richText = true,
                alignment = TextAnchor.MiddleLeft,
                normal = { textColor = hover ? Color.white : new Color(0.88f, 0.88f, 0.92f, 1f) }
            };
            string chev = showEventTest ? "▾" : "▸";
            string modeBadge = isPlaying
                ? "<color=#34D399>● Play Mode (Live)</color>"
                : "<color=#FBBF24>Dry-Run (Edit Mode)</color>";
            GUI.Label(hdr, $"{chev}  Event Test  <color=#8E8E98>(</color>{modeBadge}<color=#8E8E98>)</color>", hdrStyle);
            EditorGUIUtility.AddCursorRect(hdr, MouseCursor.Link);
            if (e.type == EventType.MouseDown && e.button == 0 && hover)
            {
                showEventTest = !showEventTest;
                e.Use();
                Repaint();
                GUIUtility.ExitGUI();
            }

            if (showEventTest)
            {
                GUILayout.Space(6f);
                AvatarVerifyGui.DrawHairline();
                GUILayout.Space(6f);


                if (isPlaying)
                {
                    var udon = UdonSharpEditorUtility.GetBackingUdonBehaviour(scanner);
                    string sysText = scanner.systemEnabled ? "<color=#34D399>ON</color>" : "<color=#FBBF24>OFF</color>";
                    string bypassText = "<color=#8E8E98>—</color>";
                    string resText = "<color=#8E8E98>—</color>";
                    string serialText = "0";
                    if (udon != null)
                    {
                        object exObj = udon.GetProgramVariable("avExempt");
                        if (exObj is bool exVal) bypassText = exVal ? "<color=#FBBF24>ON</color>" : "<color=#8E8E98>OFF</color>";
                        object resObj = udon.GetProgramVariable("avResult");
                        if (resObj is int rVal) resText = FormatTestResultCode(rVal);
                        object serObj = udon.GetProgramVariable("avResultSerial");
                        if (serObj is int sVal) serialText = sVal.ToString();
                    }
                    AvatarVerifyGui.DrawCardNote(
                        $"Live State  ·  System: {sysText}  ·  Bypass: {bypassText}  ·  Result: <b>{resText}</b>  ·  Serial: #{serialText}");
                }
                else
                {
                    AvatarVerifyGui.DrawCardNote(
                        "<color=#8E8E98>Edit Mode only previews configured event names; it does not run your script. In Play Mode, result tests send simulated events directly to listeners. Confirm your script ran using its own visible output or log.</color>");
                }

                GUILayout.Space(6f);
                AvatarVerifyGui.DrawSubHeader("Simulated Result Events → Listeners");
                EditorGUILayout.BeginHorizontal();
                if (AvatarVerifyGui.RoundedButton("Checking", 24f, primaryWhite: false))
                    TriggerResultEventTest(scanner, 0, "Checking", onlyAnyResult: false);
                GUILayout.Space(4f);
                if (AvatarVerifyGui.RoundedButton("Pass", 24f, primaryWhite: false))
                    TriggerResultEventTest(scanner, 1, "Pass", onlyAnyResult: false);
                GUILayout.Space(4f);
                if (AvatarVerifyGui.RoundedButton("Over Limit", 24f, primaryWhite: false))
                    TriggerResultEventTest(scanner, 2, "Over Limit", onlyAnyResult: false);
                EditorGUILayout.EndHorizontal();

                GUILayout.Space(4f);
                EditorGUILayout.BeginHorizontal();
                if (AvatarVerifyGui.RoundedButton("Unable", 24f, primaryWhite: false))
                    TriggerResultEventTest(scanner, 3, "Unable to Check", onlyAnyResult: false);
                GUILayout.Space(4f);
                if (AvatarVerifyGui.RoundedButton("Checks Off", 24f, primaryWhite: false))
                    TriggerResultEventTest(scanner, 4, "Checks Off", onlyAnyResult: false);
                GUILayout.Space(4f);
                if (AvatarVerifyGui.RoundedButton("Any Result", 24f, primaryWhite: false))
                    TriggerResultEventTest(scanner, 1, "Any Result", onlyAnyResult: true);
                EditorGUILayout.EndHorizontal();

                GUILayout.Space(8f);
                AvatarVerifyGui.DrawSubHeader("Direct Control Events → Scanner");
                AvatarVerifyGui.DrawCardNote("These buttons send directly to the Scanner. They do not run your linked control script.");
                EditorGUILayout.BeginHorizontal();
                if (AvatarVerifyGui.RoundedButton("Toggle", 24f, primaryWhite: false))
                    TriggerControlEventTest(scanner, "AvatarVerifySystemToggle", "Toggle Checking", eventsDraft.controlToggleEvent);
                GUILayout.Space(4f);
                if (AvatarVerifyGui.RoundedButton("Turn On", 24f, primaryWhite: false))
                    TriggerControlEventTest(scanner, "AvatarVerifySystemOn", "Turn On", eventsDraft.controlSystemOnEvent);
                GUILayout.Space(4f);
                if (AvatarVerifyGui.RoundedButton("Turn Off", 24f, primaryWhite: false))
                    TriggerControlEventTest(scanner, "AvatarVerifySystemOff", "Turn Off", eventsDraft.controlSystemOffEvent);
                EditorGUILayout.EndHorizontal();

                GUILayout.Space(4f);
                EditorGUILayout.BeginHorizontal();
                if (AvatarVerifyGui.RoundedButton("Bypass", 24f, primaryWhite: false))
                    TriggerControlEventTest(scanner, "AvatarVerifyExempt", "Bypass", eventsDraft.controlExemptEvent);
                GUILayout.Space(4f);
                if (AvatarVerifyGui.RoundedButton("Clear Bypass", 24f, primaryWhite: false))
                    TriggerControlEventTest(scanner, "AvatarVerifyClearExempt", "Clear Bypass", eventsDraft.controlClearExemptEvent);
                EditorGUILayout.EndHorizontal();

                if (eventTestLog.Count > 0)
                {
                    GUILayout.Space(8f);
                    AvatarVerifyGui.DrawHairline();
                    GUILayout.Space(4f);
                    EditorGUILayout.BeginHorizontal();
                    AvatarVerifyGui.DrawSubHeader("Test Log");
                    if (AvatarVerifyGui.RoundedButton("Clear", 20f, primaryWhite: false, 52f))
                    {
                        eventTestLog.Clear();
                        Repaint();
                    }
                    EditorGUILayout.EndHorizontal();

                    GUILayout.Space(2f);
                    for (int i = 0; i < eventTestLog.Count; i++)
                    {
                        AvatarVerifyGui.DrawCardNote(eventTestLog[i]);
                    }
                }
            }

            AvatarVerifyGui.EndSubCard();
        }

        private static string FormatTestResultCode(int code)
        {
            switch (code)
            {
                case 0: return "Checking";
                case 1: return "Pass";
                case 2: return "Over Limit";
                case 3: return "Unable";
                case 4: return "Checks Off";
                default: return code.ToString();
            }
        }

        private static string ResolveTestListenerEventName(string[] perListener, int index, string fallback)
        {
            string n = (perListener != null && index >= 0 && index < perListener.Length) ? perListener[index] : null;
            if (string.IsNullOrEmpty(n)) n = fallback;
            if (string.IsNullOrEmpty(n) || n == "-" || n == AvatarVerifyEventCatalog.None) return "";
            return n.Trim();
        }

        private void AppendEventTestLog(string line)
        {
            string stamp = DateTime.Now.ToString("HH:mm:ss");
            eventTestLog.Insert(0, $"<color=#71717A>[{stamp}]</color> {line}");
            while (eventTestLog.Count > 8) eventTestLog.RemoveAt(eventTestLog.Count - 1);
            Repaint();
        }

        private void TriggerResultEventTest(AvatarVerifyScanner scanner, int resultCode, string label, bool onlyAnyResult)
        {
            bool isPlaying = Application.isPlaying;
            VRC.Udon.UdonBehaviour[] targets = isPlaying
                ? (scanner.eventListeners ?? new VRC.Udon.UdonBehaviour[0])
                : (eventsDraft.eventListeners ?? new VRC.Udon.UdonBehaviour[0]);

            string defaultSpecific = resultCode == 0 ? (isPlaying ? scanner.eventOnChecking : eventsDraft.eventOnChecking)
                : resultCode == 1 ? (isPlaying ? scanner.eventOnPass : eventsDraft.eventOnPass)
                : resultCode == 2 ? (isPlaying ? scanner.eventOnOverLimit : eventsDraft.eventOnOverLimit)
                : resultCode == 3 ? (isPlaying ? scanner.eventOnUnable : eventsDraft.eventOnUnable)
                : (isPlaying ? scanner.eventOnChecksOff : eventsDraft.eventOnChecksOff);

            string[] perListener = resultCode == 0 ? (isPlaying ? scanner.listenerOnChecking : eventsDraft.listenerOnChecking)
                : resultCode == 1 ? (isPlaying ? scanner.listenerOnPass : eventsDraft.listenerOnPass)
                : resultCode == 2 ? (isPlaying ? scanner.listenerOnOverLimit : eventsDraft.listenerOnOverLimit)
                : resultCode == 3 ? (isPlaying ? scanner.listenerOnUnable : eventsDraft.listenerOnUnable)
                : (isPlaying ? scanner.listenerOnChecksOff : eventsDraft.listenerOnChecksOff);

            string defaultAny = isPlaying ? scanner.eventOnResultChanged : eventsDraft.eventOnResultChanged;
            string[] perListenerAny = isPlaying ? scanner.listenerOnResult : eventsDraft.listenerOnResult;

            if (isPlaying)
            {
                var scannerUdon = UdonSharpEditorUtility.GetBackingUdonBehaviour(scanner);
                if (scannerUdon != null)
                {
                    int mockTri = resultCode == 2 ? Math.Max(scanner.limit + 50000, 350000) : (resultCode == 1 ? Math.Max(1000, Math.Min(50000, scanner.limit)) : 0);
                    int mockMat = resultCode == 2 ? Math.Max(scanner.verifyMaterialLimit + 10, 50) : (resultCode == 1 ? Math.Max(1, Math.Min(12, scanner.verifyMaterialLimit)) : 0);
                    float mockVram = resultCode == 2 ? Math.Max(scanner.verifyVramLimitMB + 50f, 250f) : (resultCode == 1 ? Math.Max(1f, Math.Min(60f, scanner.verifyVramLimitMB)) : 0f);
                    bool triOver = resultCode == 2 && scanner.checkTriangles && scanner.limit > 0;
                    bool matOver = resultCode == 2 && scanner.checkMaterials && scanner.verifyMaterialLimit > 0;
                    bool vramOver = resultCode == 2 && scanner.checkVram && scanner.verifyVramLimitMB > 0f;
                    int nextSerial = 1;
                    object curSerial = scannerUdon.GetProgramVariable("avResultSerial");
                    if (curSerial is int cs) nextSerial = cs + 1;

                    scannerUdon.SetProgramVariable("avResult", resultCode);
                    scannerUdon.SetProgramVariable("avResultBypass", 0);
                    scannerUdon.SetProgramVariable("avResultTriangles", mockTri);
                    scannerUdon.SetProgramVariable("avResultMaterials", mockMat);
                    scannerUdon.SetProgramVariable("avResultVramMB", mockVram);
                    scannerUdon.SetProgramVariable("avResultTriOver", triOver);
                    scannerUdon.SetProgramVariable("avResultMatOver", matOver);
                    scannerUdon.SetProgramVariable("avResultVramOver", vramOver);
                    scannerUdon.SetProgramVariable("avResultApproximate", false);
                    scannerUdon.SetProgramVariable("avResultSerial", nextSerial);
                }
            }

            var fired = new List<string>();
            for (int i = 0; i < targets.Length; i++)
            {
                var target = targets[i];
                if (target == null) continue;
                string specificEvt = onlyAnyResult ? "" : ResolveTestListenerEventName(perListener, i, defaultSpecific);
                string anyEvt = ResolveTestListenerEventName(perListenerAny, i, defaultAny);
                if (!string.IsNullOrEmpty(specificEvt))
                {
                    if (isPlaying) target.SendCustomEvent(specificEvt);
                    fired.Add($"{target.gameObject.name}.{specificEvt}");
                }
                if (!string.IsNullOrEmpty(anyEvt) && anyEvt != specificEvt)
                {
                    if (isPlaying) target.SendCustomEvent(anyEvt);
                    fired.Add($"{target.gameObject.name}.{anyEvt}");
                }
            }

            string tag = isPlaying ? "<color=#FBBF24>SENT (not verified)</color>" : "<color=#FBBF24>PREVIEW ONLY</color>";
            if (fired.Count == 0)
            {
                AppendEventTestLog($"{tag} <b>{label}</b> → <color=#A1A1AA>No linked listener events configured.</color>");
                Debug.Log($"[AvatarVerify EventTest] {(isPlaying ? "LIVE" : "DRY-RUN")} {label}: 0 linked listeners.");
            }
            else
            {
                string summary = string.Join(", ", fired);
                AppendEventTestLog($"{tag} <b>{label}</b> → {summary}. Check the listener output or log to confirm execution.");
                Debug.Log($"[AvatarVerify EventTest] {(isPlaying ? "LIVE" : "DRY-RUN")} {label} -> {summary}");
            }
        }

        private void TriggerControlEventTest(AvatarVerifyScanner scanner, string scannerEventName, string label, string[] linkedControlEvents)
        {
            bool isPlaying = Application.isPlaying;
            if (isPlaying)
            {
                var scannerUdon = UdonSharpEditorUtility.GetBackingUdonBehaviour(scanner);
                if (scannerUdon == null)
                {
                    AppendEventTestLog($"<color=#F87171>LIVE</color> <b>{label}</b> → Backing UdonBehaviour not found.");
                    return;
                }
                scannerUdon.SendCustomEvent(scannerEventName);
                string sysState = scanner.systemEnabled ? "ON" : "OFF";
                object exObj = scannerUdon.GetProgramVariable("avExempt");
                string exState = (exObj is bool b && b) ? "ON" : "OFF";
                AppendEventTestLog($"<color=#34D399>LIVE</color> <b>{label}</b> ({scannerEventName}) → System: {sysState}, Bypass: {exState}");
                Debug.Log($"[AvatarVerify EventTest] LIVE Control {label} ({scannerEventName}) -> System={sysState}, Bypass={exState}");
                return;
            }

            var targets = eventsDraft.eventListeners ?? new VRC.Udon.UdonBehaviour[0];
            var wired = new List<string>();
            for (int i = 0; i < targets.Length; i++)
            {
                if (targets[i] == null) continue;
                string evt = (linkedControlEvents != null && i < linkedControlEvents.Length) ? linkedControlEvents[i] : "";
                if (!string.IsNullOrEmpty(evt) && evt != "-" && evt != AvatarVerifyEventCatalog.None)
                    wired.Add($"{targets[i].gameObject.name}.{evt}");
            }
            string wiredText = wired.Count > 0 ? ("Linked: " + string.Join(", ", wired)) : "No creator control linked (Play Mode still invokes Scanner directly).";
            AppendEventTestLog($"<color=#FBBF24>DRY-RUN</color> <b>{label}</b> ({scannerEventName}) · <color=#A1A1AA>{wiredText}</color>");
        }

        private void DrawEventExamplesCard(bool hudOn, bool sysOn)
        {
            AvatarVerifyGui.BeginSubCard(enabled: showEventExamples);

            Rect hdr = GUILayoutUtility.GetRect(1f, 22f, GUILayout.ExpandWidth(true));
            Event e = Event.current;
            bool hover = hdr.Contains(e.mousePosition);
            var hdrStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                fontSize = 12,
                richText = true,
                alignment = TextAnchor.MiddleLeft,
                normal = { textColor = hover ? Color.white : new Color(0.88f, 0.88f, 0.92f, 1f) }
            };
            string chev = showEventExamples ? "▾" : "▸";
            string hudHint = hudOn ? "<color=#34D399>HUD: On</color>" : "<color=#FBBF24>HUD: Off</color>";
            GUI.Label(hdr, $"{chev}  Event Guide & Examples  <color=#8E8E98>(</color>{hudHint}<color=#8E8E98>)</color>", hdrStyle);
            EditorGUIUtility.AddCursorRect(hdr, MouseCursor.Link);
            if (e.type == EventType.MouseDown && e.button == 0 && hover)
            {
                showEventExamples = !showEventExamples;
                e.Use();
                Repaint();
                GUIUtility.ExitGUI();
            }

            if (showEventExamples)
            {
                GUILayout.Space(6f);
                AvatarVerifyGui.DrawHairline();
                GUILayout.Space(6f);

                // Mode switcher: Visual Guide | Built-in | Full Script
                eventGuideMode = Mathf.Clamp(eventGuideMode, 0, 2);
                EditorGUILayout.BeginHorizontal();
                if (AvatarVerifyGui.RoundedButton("Visual Guide", 22f, primaryWhite: eventGuideMode == 0))
                {
                    eventGuideMode = 0;
                    Repaint();
                }
                GUILayout.Space(6f);
                if (AvatarVerifyGui.RoundedButton("Built-in", 22f, primaryWhite: eventGuideMode == 1))
                {
                    eventGuideMode = 1;
                    Repaint();
                }
                GUILayout.Space(6f);
                if (AvatarVerifyGui.RoundedButton("Full Script", 22f, primaryWhite: eventGuideMode == 2))
                {
                    eventGuideMode = 2;
                    Repaint();
                }
                EditorGUILayout.EndHorizontal();

                GUILayout.Space(8f);

                if (eventGuideMode == 0)
                {
                    DrawEventVisualGuide();
                }
                else if (eventGuideMode == 1)
                {
                    DrawEventBuiltInGuide(hudOn, sysOn);
                }
                else
                {
                    DrawEventFullScriptExamples();
                }
            }

            AvatarVerifyGui.EndSubCard();
        }

        private void DrawEventBuiltInGuide(bool hudOn, bool sysOn)
        {
            AvatarVerifyGui.DrawSubHeader("Built-in HUD (Outgoing)");
            string hudMeta = hudOn
                ? "<color=#34D399>●</color> <color=#A1A1AA>Built-in HUD is On — toggle in the <b>HUD & Sound</b> tab.</color>"
                : "<color=#FBBF24>●</color> <color=#FBBF24>Built-in HUD is Off — toggle in the <b>HUD & Sound</b> tab.</color>";
            AvatarVerifyGui.DrawCardNote(hudMeta);
            GUILayout.Space(4f);
            AvatarVerifyGui.DrawHairline();
            GUILayout.Space(4f);
            AvatarVerifyGui.DrawLockedEventRow("Checking", hudOn ? "Show Checking HUD (Internal)" : "(Off)");
            AvatarVerifyGui.DrawLockedEventRow("Pass", hudOn ? "Show Pass HUD (Internal)" : "(Off)");
            AvatarVerifyGui.DrawLockedEventRow("Over Limit", hudOn ? "Show Limit Card (Internal)" : "(Off)");
            AvatarVerifyGui.DrawLockedEventRow("Unable to Check", hudOn ? "Show Unable HUD (Internal)" : "(Off)");
            AvatarVerifyGui.DrawLockedEventRow("All Checks Off", hudOn ? "Hide HUD (Internal)" : "(Off)");
            AvatarVerifyGui.DrawLockedEventRow("Any Result", "(Internal)");

            GUILayout.Space(6f);
            AvatarVerifyGui.DrawHairline();
            GUILayout.Space(4f);
            string startupState = sysOn ? "On" : "Off";
            AvatarVerifyGui.DrawCardNote($"<color=#8E8E98><b>Control</b> (Startup: {startupState} · Priority: Bypass > System Off > Normal): add your button or script under <b>Custom Listeners</b> above, pick a <b>Control (Incoming)</b> action, and click <b>Apply</b> — or call <b>SendCustomEvent</b> directly (AvatarVerifySystemToggle, AvatarVerifySystemOn, AvatarVerifySystemOff, AvatarVerifyExempt, AvatarVerifyClearExempt).</color>");
        }

        private void DrawEventVisualGuide()
        {
            eventVisualIndex = Mathf.Clamp(eventVisualIndex, 0, 6);

            eventVisualIndex = EditorGUILayout.Popup(eventVisualIndex, new[]
            {
                "Checking", "Pass", "Over Limit", "Unable", "Checks Off", "Any Result", "Control"
            });

            GUILayout.Space(8f);

            Color accent;
            string badgeText;
            string hudHeadline;
            string hudSubline;
            string hudDetail;
            float progressRatio; // < 0 means no bar
            string whenText;
            string exampleUse;
            string metaText;
            string snippet;

            switch (eventVisualIndex)
            {
                case 0: // Checking
                    accent = new Color(0.22f, 0.74f, 0.97f, 1f); // Cyan #38BDF8
                    badgeText = "●  CHECKING AVATAR";
                    hudHeadline = "Scanning local avatar...";
                    hudSubline = "Measuring Triangles · Materials · VRAM";
                    hudDetail = "HUD shows loading state until measurement stabilizes";
                    progressRatio = 0.58f;
                    whenText = "Fires <b>once</b> when a player joins or switches avatars while the scanner is measuring.";
                    exampleUse = "Lock a door/portal, dim a stage light, or show a \"Please wait...\" sign until verification finishes.";
                    metaText = "Default event: <b>OnAvatarVerifyChecking</b>  ·  avResult = <b>0</b>";
                    snippet =
                        "public void OnAvatarVerifyChecking()\n" +
                        "{\n" +
                        "    doorCollider.enabled = true; // hold until result\n" +
                        "}";
                    break;

                case 1: // Pass
                    accent = new Color(0.20f, 0.83f, 0.60f, 1f); // Emerald #34D399
                    badgeText = "✓  AVATAR VERIFIED (PASS)";
                    hudHeadline = "Within World Limits";
                    hudSubline = "42K / 70K Tris  ·  8 / 16 Mats  ·  64 / 150 MB";
                    hudDetail = "Also fires on Bypass (avResultBypass = 1) or System Off (avResultBypass = 2)";
                    progressRatio = 1.0f;
                    whenText = "Fires when the avatar passes all enabled rules, or when the player is <b>Bypassed</b> or the system is <b>Turned Off</b>.";
                    exampleUse = "Unlock VIP doors, enable props, or hide warning barriers. Check <b>avResultBypass</b> if you need to tell normal Pass apart from Bypass/Off.";
                    metaText = "Default event: <b>OnAvatarVerifyPass</b>  ·  avResult = <b>1</b>  ·  avResultBypass = <b>0 / 1 / 2</b>";
                    snippet =
                        "public void OnAvatarVerifyPass()\n" +
                        "{\n" +
                        "    doorCollider.enabled = false; // allow entry\n" +
                        "    // Optional: scanner.avResultBypass (0=normal, 1=bypass, 2=off)\n" +
                        "}";
                    break;

                case 2: // Over Limit
                    accent = new Color(0.97f, 0.44f, 0.44f, 1f); // Red #F87171
                    badgeText = "✕  OVER LIMIT";
                    hudHeadline = "Avatar Exceeds World Rules";
                    hudSubline = "128K / 70K Tris (Over)  ·  18 / 16 Mats (Over)";
                    hudDetail = "HUD stays visible until player switches to a lighter avatar";
                    progressRatio = -1f;
                    whenText = "Fires when the avatar exceeds any enabled limit (Triangles, Materials, or VRAM).";
                    exampleUse = "Keep a gate locked, teleport the player to an avatar-change booth, or turn on a warning sign.";
                    metaText = "Default event: <b>OnAvatarVerifyOverLimit</b>  ·  avResult = <b>2</b>";
                    snippet =
                        "public void OnAvatarVerifyOverLimit()\n" +
                        "{\n" +
                        "    doorCollider.enabled = true;\n" +
                        "    warningBoard.SetActive(true);\n" +
                        "}";
                    break;

                case 3: // Unable to Check
                    accent = new Color(0.98f, 0.75f, 0.14f, 1f); // Amber #FBBF24
                    badgeText = "!  UNABLE TO CHECK";
                    hudHeadline = "No Avatar Data Received";
                    hudSubline = "Timed out after 25s (cause unknown)";
                    hudDetail = "Shown when avatar data never arrives before the timeout";
                    progressRatio = -1f;
                    whenText = "Fires when no avatar measurement arrives within the timeout (default 25s).";
                    exampleUse = "Show a \"Try switching avatars\" hint, or decide whether your world allows or holds unverified avatars.";
                    metaText = "Default event: <b>OnAvatarVerifyUnable</b>  ·  avResult = <b>3</b>";
                    snippet =
                        "public void OnAvatarVerifyUnable()\n" +
                        "{\n" +
                        "    retryHintObject.SetActive(true);\n" +
                        "}";
                    break;

                case 4: // All Checks Off
                    accent = new Color(0.58f, 0.64f, 0.72f, 1f); // Slate #94A3B8
                    badgeText = "○  ALL CHECKS OFF";
                    hudHeadline = "No Verification Rules Active";
                    hudSubline = "Triangles: Off  ·  Materials: Off  ·  VRAM: Off";
                    hudDetail = "Built-in HUD hides automatically (all 3 rules disabled)";
                    progressRatio = -1f;
                    whenText = "Fires <b>only</b> when all 3 check rules are disabled in Verification Rules. <i>(Turning the system Off via Control fires Pass with avResultBypass = 2 instead.)</i>";
                    exampleUse = "Hide custom verification UI panels or keep all world gates open.";
                    metaText = "Default event: <b>OnAvatarVerifyChecksOff</b>  ·  avResult = <b>4</b>";
                    snippet =
                        "public void OnAvatarVerifyChecksOff()\n" +
                        "{\n" +
                        "    customHudRoot.SetActive(false);\n" +
                        "}";
                    break;

                case 5: // Any Result
                    accent = new Color(0.65f, 0.55f, 0.98f, 1f); // Violet #A78BFA
                    badgeText = "◈  ANY RESULT (CATCH-ALL)";
                    hudHeadline = "Checking / Pass / Over / Unable / Off  →  Any Result";
                    hudSubline = "Fires right after every specific result event";
                    hudDetail = "Read scanner.avResult (0..4) in a single handler method";
                    progressRatio = -1f;
                    whenText = "Fires on <b>every</b> state change, immediately after the specific event above (you receive both if both are bound).";
                    exampleUse = "Update a single status screen or LED indicator in one method by reading <b>scanner.avResult</b> instead of writing 6 separate methods.";
                    metaText = "Default event: <b>OnAvatarVerifyResult</b>  ·  avResult = <b>0..4</b>";
                    snippet =
                        "public void OnAvatarVerifyResult()\n" +
                        "{\n" +
                        "    // 0=Checking, 1=Pass, 2=Over, 3=Unable, 4=ChecksOff\n" +
                        "    int state = scanner.avResult;\n" +
                        "}";
                    break;

                default: // Control (Incoming)
                    accent = new Color(0.98f, 0.75f, 0.14f, 1f); // Amber #FBBF24
                    badgeText = "⇄  CONTROL (INCOMING)";
                    hudHeadline = "[Your Button / Script]  →  Auto-Link  →  [Scanner]";
                    hudSubline = "Toggle · Turn On · Turn Off · Bypass · Clear Bypass";
                    hudDetail = "Priority: Bypass > System Off > Normal (no bool needed)";
                    progressRatio = -1f;
                    whenText = "Drop your button/script under <b>Custom Listeners</b>, click <b>+ Add → Control (Incoming)</b>, pick your button event, and click <b>Apply</b>.";
                    exampleUse = "Build a Staff/VIP Bypass button or a world On/Off switch. Bypass overrides System Off and stays active until Clear Bypass is triggered.";
                    metaText = "Direct events: <b>Toggle Checking</b> · <b>Turn On/Off</b> · <b>Bypass / Clear Bypass</b>";
                    snippet =
                        "public void OnStaffBypassPressed()\n" +
                        "{\n" +
                        "    // Bind this event under Control (Incoming) -> Bypass\n" +
                        "}";
                    break;
            }

            // Visual Mockup Card
            float mockupH = progressRatio >= 0f ? 84f : 74f;
            Rect box = GUILayoutUtility.GetRect(1f, mockupH, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint)
            {
                Color bg = new Color(0.06f, 0.06f, 0.08f, 1f);
                Color border = new Color(accent.r, accent.g, accent.b, 0.45f);
                AvatarVerifyGui.DrawRoundedRect(box, bg, border, 7f);

                // Left accent stripe
                Rect stripe = new Rect(box.x + 1f, box.y + 8f, 3f, box.height - 16f);
                EditorGUI.DrawRect(stripe, accent);
            }

            var badgeStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                fontSize = 10,
                normal = { textColor = accent },
                alignment = TextAnchor.MiddleLeft
            };
            var headStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                fontSize = 12,
                normal = { textColor = Color.white },
                alignment = TextAnchor.MiddleLeft
            };
            var subStyle = new GUIStyle(EditorStyles.label)
            {
                fontSize = 10,
                normal = { textColor = new Color(0.76f, 0.78f, 0.84f, 1f) },
                alignment = TextAnchor.MiddleLeft
            };
            var detailStyle = new GUIStyle(EditorStyles.miniLabel)
            {
                fontSize = 9,
                normal = { textColor = new Color(0.56f, 0.58f, 0.64f, 1f) },
                alignment = TextAnchor.MiddleLeft
            };

            float ix = box.x + 12f;
            float iw = Mathf.Max(120f, box.width - 22f);
            GUI.Label(new Rect(ix, box.y + 7f, iw, 15f), badgeText, badgeStyle);
            GUI.Label(new Rect(ix, box.y + 22f, iw, 17f), hudHeadline, headStyle);
            GUI.Label(new Rect(ix, box.y + 39f, iw, 15f), hudSubline, subStyle);

            if (progressRatio >= 0f)
            {
                Rect barBg = new Rect(ix, box.y + 57f, iw, 5f);
                if (Event.current.type == EventType.Repaint)
                {
                    EditorGUI.DrawRect(barBg, new Color(0.18f, 0.19f, 0.23f, 1f));
                    EditorGUI.DrawRect(new Rect(barBg.x, barBg.y, barBg.width * Mathf.Clamp01(progressRatio), barBg.height), accent);
                }
                GUI.Label(new Rect(ix, box.y + 65f, iw, 14f), hudDetail, detailStyle);
            }
            else
            {
                GUI.Label(new Rect(ix, box.y + 55f, iw, 14f), hudDetail, detailStyle);
            }

            GUILayout.Space(6f);

            // Plain-language explanation
            AvatarVerifyGui.DrawCardNote($"<color=#D4D4D8><b>When:</b></color> <color=#A1A1AA>{whenText}</color>");
            GUILayout.Space(2f);
            AvatarVerifyGui.DrawCardNote($"<color=#D4D4D8><b>Example use:</b></color> <color=#A1A1AA>{exampleUse}</color>");
            GUILayout.Space(2f);
            AvatarVerifyGui.DrawCardNote($"<color=#8E8E98>{metaText}</color>");

            GUILayout.Space(6f);

            // Mini snippet header + Copy button
            EditorGUILayout.BeginHorizontal();
            AvatarVerifyGui.DrawCardNote("<color=#D4D4D8><b>Quick UdonSharp snippet</b></color>");
            GUILayout.FlexibleSpace();
            bool copied = EditorApplication.timeSinceStartup < eventExampleCopiedUntil;
            if (AvatarVerifyGui.RoundedButton(copied ? "Copied ✓" : "Copy", 20f, primaryWhite: false, 68f))
            {
                EditorGUIUtility.systemCopyBuffer = snippet;
                eventExampleCopiedUntil = EditorApplication.timeSinceStartup + 1.5d;
                Repaint();
            }
            EditorGUILayout.EndHorizontal();

            GUILayout.Space(3f);
            var codeStyle = new GUIStyle(EditorStyles.textArea)
            {
                fontSize = 10,
                wordWrap = true,
                padding = new RectOffset(8, 8, 6, 6),
                normal = { textColor = new Color(0.86f, 0.90f, 0.94f, 1f) }
            };
            float codeH = codeStyle.CalcHeight(new GUIContent(snippet), Mathf.Max(240f, EditorGUIUtility.currentViewWidth - 76f));
            EditorGUILayout.SelectableLabel(snippet, codeStyle, GUILayout.MinWidth(0f), GUILayout.ExpandWidth(true), GUILayout.Height(Mathf.Max(52f, codeH + 4f)));
        }

        private void DrawEventFullScriptExamples()
        {
            eventExampleTab = Mathf.Clamp(eventExampleTab, 0, 1);
            EditorGUILayout.BeginHorizontal();
            eventExampleTab = EditorGUILayout.Popup(eventExampleTab, new[]
            {
                "Receive Results", "Control Button"
            });
            GUILayout.Space(6f);
            bool copied = EditorApplication.timeSinceStartup < eventExampleCopiedUntil;
            if (AvatarVerifyGui.RoundedButton(copied ? "Copied ✓" : "Copy", 22f, primaryWhite: false, 72f))
            {
                EditorGUIUtility.systemCopyBuffer = eventExampleTab == 0 ? ExampleEventListenerScript : ExampleControlEventScript;
                eventExampleCopiedUntil = EditorApplication.timeSinceStartup + 1.5d;
                Repaint();
            }
            EditorGUILayout.EndHorizontal();

            GUILayout.Space(6f);
            if (eventExampleTab == 0)
            {
                AvatarVerifyGui.DrawCardNote("<color=#A1A1AA>Attach this script to any object, click <b>+ Add</b> above, drop it in, and pick which result events to receive.</color>");
            }
            else
            {
                AvatarVerifyGui.DrawCardNote("<color=#A1A1AA>No bool needed: drop your button object under <b>Custom Listeners</b>, pick <b>Control (Incoming)</b> (Toggle / Turn On / Turn Off / Bypass / Clear Bypass), and click <b>Apply</b>.</color>");
            }

            GUILayout.Space(4f);
            string code = eventExampleTab == 0 ? ExampleEventListenerScript : ExampleControlEventScript;
            var codeStyle = new GUIStyle(EditorStyles.textArea)
            {
                fontSize = 10,
                wordWrap = true,
                padding = new RectOffset(8, 8, 6, 6),
                normal = { textColor = new Color(0.86f, 0.90f, 0.94f, 1f) }
            };
            float codeH = codeStyle.CalcHeight(new GUIContent(code), Mathf.Max(260f, EditorGUIUtility.currentViewWidth - 76f));
            EditorGUILayout.SelectableLabel(code, codeStyle, GUILayout.MinWidth(0f), GUILayout.ExpandWidth(true), GUILayout.Height(Mathf.Max(90f, codeH + 6f)));
        }

        private void RevertEvents(AvatarVerifyScanner scanner)
        {
            eventsDraft = EventsSnapshot.From(scanner);
            eventsBaseline = eventsDraft.Clone();
            eventsLinkerNotice = "";
            GUI.FocusControl(null);
            SyncUnsavedChangesFlag();
            Repaint();
        }

        private void ApplyEvents(AvatarVerifyScanner scanner)
        {
            VRC.Udon.UdonBehaviour[] previousListeners = scanner.eventListeners != null
                ? (VRC.Udon.UdonBehaviour[])scanner.eventListeners.Clone()
                : new VRC.Udon.UdonBehaviour[0];

            Undo.RecordObject(scanner, "Apply Avatar Verify Events");
            VRC.Udon.UdonBehaviour[] listenersCopy = eventsDraft.eventListeners != null
                ? (VRC.Udon.UdonBehaviour[])eventsDraft.eventListeners.Clone()
                : new VRC.Udon.UdonBehaviour[0];
            int len = listenersCopy.Length;
            scanner.eventListeners = listenersCopy;
            scanner.listenerOnChecking = EventsSnapshot.NormalizeStringArray(eventsDraft.listenerOnChecking, len);
            scanner.listenerOnPass = EventsSnapshot.NormalizeStringArray(eventsDraft.listenerOnPass, len);
            scanner.listenerOnOverLimit = EventsSnapshot.NormalizeStringArray(eventsDraft.listenerOnOverLimit, len);
            scanner.listenerOnUnable = EventsSnapshot.NormalizeStringArray(eventsDraft.listenerOnUnable, len);
            scanner.listenerOnChecksOff = EventsSnapshot.NormalizeStringArray(eventsDraft.listenerOnChecksOff, len);
            scanner.listenerOnResult = EventsSnapshot.NormalizeStringArray(eventsDraft.listenerOnResult, len);
            scanner.listenerExemptVar = EventsSnapshot.NormalizeStringArray(eventsDraft.listenerExemptVar, len);
            scanner.listenerSystemOnVar = EventsSnapshot.NormalizeStringArray(eventsDraft.listenerSystemOnVar, len);
            scanner.listenerSystemOffVar = EventsSnapshot.NormalizeStringArray(eventsDraft.listenerSystemOffVar, len);
            scanner.eventOnChecking = eventsDraft.eventOnChecking ?? "";
            scanner.eventOnPass = eventsDraft.eventOnPass ?? "";
            scanner.eventOnOverLimit = eventsDraft.eventOnOverLimit ?? "";
            scanner.eventOnUnable = eventsDraft.eventOnUnable ?? "";
            scanner.eventOnChecksOff = eventsDraft.eventOnChecksOff ?? "";
            scanner.eventOnResultChanged = eventsDraft.eventOnResultChanged ?? "";
            EditorUtility.SetDirty(scanner);
            UdonSharpEditorUtility.CopyProxyToUdon(scanner);

            var desiredCtrl = new AvatarVerifyEventLinker.ControlEventBindings[len];
            for (int i = 0; i < len; i++)
            {
                desiredCtrl[i] = new AvatarVerifyEventLinker.ControlEventBindings
                {
                    toggleEvent = EventsSnapshot.GetAt(eventsDraft.controlToggleEvent, i),
                    systemOnEvent = EventsSnapshot.GetAt(eventsDraft.controlSystemOnEvent, i),
                    systemOffEvent = EventsSnapshot.GetAt(eventsDraft.controlSystemOffEvent, i),
                    exemptEvent = EventsSnapshot.GetAt(eventsDraft.controlExemptEvent, i),
                    clearExemptEvent = EventsSnapshot.GetAt(eventsDraft.controlClearExemptEvent, i)
                };
            }

            AvatarVerifyEventLinker.SyncResult linkRes = AvatarVerifyEventLinker.SyncAllBindings(
                scanner,
                listenersCopy,
                desiredCtrl,
                previousListeners);

            if (linkRes.warnings != null && linkRes.warnings.Count > 0)
            {
                var visibleWarnings = new List<string>();
                for (int i = 0; i < linkRes.warnings.Count; i++)
                {
                    string w = linkRes.warnings[i];
                    if (string.IsNullOrEmpty(w)) continue;
                    if (w.StartsWith("Skipped read-only package script:", StringComparison.OrdinalIgnoreCase)) continue;
                    visibleWarnings.Add(w);
                }
                eventsLinkerNotice = visibleWarnings.Count > 0 ? string.Join("\n", visibleWarnings) : "";
            }
            else
            {
                eventsLinkerNotice = "";
            }

            AvatarVerifyStartupGuard.InvalidateCache();
            if (AvatarVerifyStartupGuard.EnsureStartupSafe(scanner, "Apply Events", out string startupRecoveryMsg, recordUndo: true))
            {
                eventsLinkerNotice = string.IsNullOrEmpty(eventsLinkerNotice)
                    ? startupRecoveryMsg
                    : (eventsLinkerNotice + "\n" + startupRecoveryMsg);
                if (rulesDraftInit && rulesTarget == scanner)
                {
                    rulesDraft = RulesSnapshot.From(scanner);
                    rulesBaseline = rulesDraft;
                }
                ShowNotification(new GUIContent("Enable on Startup turned back On (no Toggle / Turn On control)"), 3.2f);
            }

            eventsDraft = EventsSnapshot.From(scanner);
            eventsBaseline = eventsDraft.Clone();
            GUI.FocusControl(null);
            SyncUnsavedChangesFlag();
            Repaint();
        }

        private void DrawAnalyticsTab(AvatarVerifyUploader uploader, bool hasValidBp)
        {
            if (uploader == null)
            {
                AvatarVerifyGui.BeginCardBody();
                EditorGUILayout.HelpBox("AvatarVerifyUploader is missing in this scene.", MessageType.Warning);
                AvatarVerifyGui.EndCardBody();
                return;
            }

            EnsureAnalyticsDraftSynced(uploader, GetActiveSceneKey());

            int bakedCount = uploader.packedUrls != null ? uploader.packedUrls.Length : 0;
            string problem = AvatarVerifyBuildCheck.Check(uploader, out bool uploaderReady);

            AvatarVerifyGui.BeginCardBody();
            AvatarVerifyGui.DrawSubHeader("Connection");
            string statusLine = !uploaderReady
                ? "<color=#71717A>●</color>  <b>Off</b> — Local verification only"
                : (problem == null
                    ? $"<color=#34D399>●</color>  <b>Connected</b> — {bakedCount} routes ready for this world"
                    : $"<color=#FBBF24>●</color>  <b>Needs Reconnect</b> — {problem}");
            if (analyticsDraft.pendingAction == AnalyticsConnectionAction.ConnectOrReconnect)
            {
                string verb = (uploaderReady && problem == null) ? "Reconnect Routes" : "Connect & Enable";
                statusLine += $"  <color=#FBBF24>→ {verb}</color>";
            }
            else if (analyticsDraft.pendingAction == AnalyticsConnectionAction.TurnOff)
            {
                statusLine += "  <color=#FBBF24>→ Turn Off</color>";
            }
            AvatarVerifyGui.DrawCardNote(statusLine);
            GUILayout.Space(8f);

            EditorGUI.BeginChangeCheck();
            string newEndpointUrl = EditorGUILayout.TextField("Endpoint URL", analyticsDraft.endpointUrl);
            if (EditorGUI.EndChangeCheck())
            {
                analyticsDraft.endpointUrl = newEndpointUrl;
                SyncUnsavedChangesFlag();
                Repaint();
            }
            GUILayout.Space(8f);

            EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(!hasValidBp))
            {
                bool connectQueued = analyticsDraft.pendingAction == AnalyticsConnectionAction.ConnectOrReconnect;
                string connectLabel = connectQueued
                    ? "Cancel Connect"
                    : ((uploaderReady && problem == null) ? "Reconnect Routes" : "Connect & Enable");
                if (AvatarVerifyGui.RoundedButton(connectLabel, 32f, primaryWhite: !connectQueued && (!uploaderReady || problem != null)))
                {
                    analyticsDraft.pendingAction = connectQueued
                        ? AnalyticsConnectionAction.None
                        : AnalyticsConnectionAction.ConnectOrReconnect;
                    SyncUnsavedChangesFlag();
                    Repaint();
                }
            }
            if (uploaderReady)
            {
                GUILayout.Space(8f);
                bool turnOffQueued = analyticsDraft.pendingAction == AnalyticsConnectionAction.TurnOff;
                string offLabel = turnOffQueued ? "Cancel Off" : "Turn Off";
                if (AvatarVerifyGui.RoundedButton(offLabel, 32f, primaryWhite: false, 108f))
                {
                    analyticsDraft.pendingAction = turnOffQueued
                        ? AnalyticsConnectionAction.None
                        : AnalyticsConnectionAction.TurnOff;
                    SyncUnsavedChangesFlag();
                    Repaint();
                }
            }
            EditorGUILayout.EndHorizontal();

            GUILayout.Space(8f);
            string currentSyncBp = ProjectGAvatarVerifySetup.DetectSceneBlueprintId();
            bool hasStoredSyncToken = hasValidBp && AvatarVerifyWorldLimitsSync.HasStoredWorldToken(currentSyncBp);
            string tokenBadge = hasStoredSyncToken
                ? "<color=#34D399>● Saved locally (" + AvatarVerifyWorldLimitsSync.GetMaskedWorldToken(currentSyncBp) + ")</color>"
                : "<color=#8E8E98>Not set</color>";
            AvatarVerifyGui.DrawCardNote("<color=#D4D4DC><b>World Sync Token</b></color>  " + tokenBadge);
            GUILayout.Space(3f);
            using (new EditorGUI.DisabledScope(!hasValidBp))
            {
                EditorGUILayout.BeginHorizontal();
                worldSyncTokenInput = EditorGUILayout.PasswordField(worldSyncTokenInput ?? "", GUILayout.Height(24f));
                if (AvatarVerifyGui.RoundedButton("Save", 24f, primaryWhite: false, 58f))
                {
                    string trimmedTok = (worldSyncTokenInput ?? "").Trim();
                    if (!string.IsNullOrEmpty(trimmedTok))
                    {
                        AvatarVerifyWorldLimitsSync.SetStoredWorldToken(currentSyncBp, trimmedTok);
                        worldSyncTokenInput = "";
                        worldSyncTokenNotice = "<color=#34D399>Token saved locally on this machine.</color>";
                        GUI.FocusControl(null);
                    }
                    else
                    {
                        worldSyncTokenNotice = "<color=#FBBF24>Paste a World Sync Token before saving.</color>";
                    }
                    Repaint();
                }
                using (new EditorGUI.DisabledScope(!hasStoredSyncToken))
                {
                    if (AvatarVerifyGui.RoundedButton("Clear", 24f, primaryWhite: false, 58f))
                    {
                        AvatarVerifyWorldLimitsSync.SetStoredWorldToken(currentSyncBp, "");
                        worldSyncTokenInput = "";
                        worldSyncTokenNotice = "<color=#8E8E98>Local sync token cleared.</color>";
                        GUI.FocusControl(null);
                        Repaint();
                    }
                }
                EditorGUILayout.EndHorizontal();
            }
            if (!string.IsNullOrEmpty(worldSyncTokenNotice))
            {
                GUILayout.Space(2f);
                AvatarVerifyGui.DrawCardNote(worldSyncTokenNotice);
            }
            GUILayout.Space(2f);
            AvatarVerifyGui.DrawCardNote("<color=#71717A>Stored only in Unity EditorPrefs on this machine (never saved in scene, prefab, or Git).</color>");

            GUILayout.Space(8f);
            using (new EditorGUI.DisabledScope(!hasValidBp || !uploaderReady || AvatarVerifyWorldLimitsSync.IsBusy))
            {
                string syncLabel = AvatarVerifyWorldLimitsSync.IsBusy ? "Syncing Limits..." : "Sync World Limits to Web";
                if (AvatarVerifyGui.RoundedButton(syncLabel, 28f, primaryWhite: false))
                {
                    var sc = UnityEngine.Object.FindObjectOfType<AvatarVerifyScanner>();
                    AvatarVerifyWorldLimitsSync.SyncLimitsToWeb(currentSyncBp, sc, uploader, requireUploadEnabled: true);
                }
            }
            if (!string.IsNullOrEmpty(AvatarVerifyWorldLimitsSync.LastStatus))
            {
                GUILayout.Space(4f);
                AvatarVerifyGui.DrawCardNote(AvatarVerifyWorldLimitsSync.LastStatus);
            }
            else
            {
                GUILayout.Space(4f);
                AvatarVerifyGui.DrawCardNote("<color=#8E8E98>Limits also sync automatically after a VRChat World upload when Analytics is enabled.</color>");
            }

            GUILayout.Space(10f);
            AvatarVerifyGui.DrawHairline();
            AvatarVerifyGui.DrawSubHeader("Shared Data");
            EditorGUI.BeginChangeCheck();
            bool newVisit = AvatarVerifyGui.DrawToggleSwitch(FormatToggleLabel("World Visits", uploader.sendVisit, analyticsDraft.sendVisit), "Count world visits anonymously", analyticsDraft.sendVisit);
            bool newName = AvatarVerifyGui.DrawToggleSwitch(FormatToggleLabel("Player Names", uploader.sendPlayerName, analyticsDraft.sendPlayerName), "Include VRChat display names in analytics", analyticsDraft.sendPlayerName);
            bool newExact = AvatarVerifyGui.DrawToggleSwitch(FormatToggleLabel("Exact Avatar Stats", uploader.sendExactStats, analyticsDraft.sendExactStats), "Send exact triangles, materials, and VRAM", analyticsDraft.sendExactStats);

            GUILayout.Space(8f);
            AvatarVerifyGui.DrawHairline();
            GUILayout.Space(4f);
            bool newReportErrors = analyticsDraft.reportErrors;
            bool newDebugLog = analyticsDraft.debugLog;
            bool diagChanged = uploader.reportErrors != analyticsDraft.reportErrors || uploader.debugLog != analyticsDraft.debugLog;
            showAnalyticsDiag = AvatarVerifyGui.DrawFoldoutHeader("Diagnostics", showAnalyticsDiag, diagChanged);
            if (showAnalyticsDiag)
            {
                GUILayout.Space(2f);
                newReportErrors = AvatarVerifyGui.DrawToggleSwitch(FormatToggleLabel("Report Errors", uploader.reportErrors, analyticsDraft.reportErrors), null, analyticsDraft.reportErrors);
                newDebugLog = AvatarVerifyGui.DrawToggleSwitch(FormatToggleLabel("Debug Log", uploader.debugLog, analyticsDraft.debugLog), null, analyticsDraft.debugLog);
            }
            if (EditorGUI.EndChangeCheck())
            {
                analyticsDraft.sendVisit = newVisit;
                analyticsDraft.sendPlayerName = newName;
                analyticsDraft.sendExactStats = newExact;
                analyticsDraft.reportErrors = newReportErrors;
                analyticsDraft.debugLog = newDebugLog;
                SyncUnsavedChangesFlag();
                Repaint();
            }

            GUILayout.Space(8f);
            AvatarVerifyGui.DrawHairline();
            GUILayout.Space(4f);
            EditorGUILayout.BeginHorizontal();
            AvatarVerifyGui.DrawCardNote("<color=#8E8E98>Inform players in your world before enabling analytics. Results are estimates.</color>");
            if (AvatarVerifyGui.RoundedButton("Terms & Privacy", 24f, primaryWhite: false, 118f))
            {
                Application.OpenURL("https://projectg-vrc.com/vcc/avatar-verify/privacy");
            }
            EditorGUILayout.EndHorizontal();

            string cleanDraftUrl = (analyticsDraft.endpointUrl ?? "").Trim();
            bool invalidConnectUrl = analyticsDraft.pendingAction == AnalyticsConnectionAction.ConnectOrReconnect
                && (!hasValidBp || string.IsNullOrEmpty(cleanDraftUrl) || !cleanDraftUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase));
            if (invalidConnectUrl)
            {
                GUILayout.Space(6f);
                EditorGUILayout.HelpBox(
                    !hasValidBp
                        ? "A valid Blueprint ID (wrld_...) is required before connecting analytics."
                        : "Endpoint URL must start with https:// before applying connection.",
                    MessageType.Warning);
            }

            AvatarVerifyGui.EndCardBody();
        }

        private void RevertAnalytics(AvatarVerifyUploader uploader)
        {
            analyticsDraft = AnalyticsSnapshot.From(uploader, ExtractUploaderBaseUrl(uploader));
            analyticsBaseline = analyticsDraft;
            GUI.FocusControl(null);
            SyncUnsavedChangesFlag();
            Repaint();
        }

        private void ApplyAnalytics(AvatarVerifyUploader uploader, string cleanDraftUrl)
        {
            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Apply Avatar Verify Analytics");

            if (analyticsDraft.pendingAction == AnalyticsConnectionAction.ConnectOrReconnect)
            {
                ProjectGAvatarVerifySetup.ConfigureUploader(cleanDraftUrl, detectedBlueprintId);
            }

            Undo.RecordObject(uploader, "Apply Avatar Verify Analytics");
            if (analyticsDraft.pendingAction == AnalyticsConnectionAction.TurnOff)
                uploader.uploadEnabled = false;
            uploader.sendVisit = analyticsDraft.sendVisit;
            uploader.sendPlayerName = analyticsDraft.sendPlayerName;
            uploader.sendExactStats = analyticsDraft.sendExactStats;
            uploader.reportErrors = analyticsDraft.reportErrors;
            uploader.debugLog = analyticsDraft.debugLog;
            EditorUtility.SetDirty(uploader);
            UdonSharpEditorUtility.CopyProxyToUdon(uploader);
            Undo.CollapseUndoOperations(undoGroup);

            analyticsDraft = AnalyticsSnapshot.From(uploader, ExtractUploaderBaseUrl(uploader));
            analyticsBaseline = analyticsDraft;
            GUI.FocusControl(null);
            SyncUnsavedChangesFlag();
            Repaint();
        }

        private void DrawToolsTab(AvatarVerifyScanner scanner, AvatarVerifyUploader uploader, AvatarVerifyPlayerSync sync, bool hasInScene)
        {
            AvatarVerifyGui.BeginCardBody();
            AvatarVerifyGui.DrawSubHeader("Version");
            AvatarVerifyVersionPanel.Draw();
            GUILayout.Space(8f);
            AvatarVerifyGui.DrawHairline();
            GUILayout.Space(8f);
            AvatarVerifyGui.DrawSubHeader("Scene Components");

            bool hasPlayerObj = sync != null && sync.GetComponent<VRC.SDK3.Components.VRCPlayerObject>() != null;
            int readyCount = (scanner != null ? 1 : 0) + (uploader != null ? 1 : 0) + (hasPlayerObj ? 1 : 0);
            Component anyComp = scanner != null ? (Component)scanner : (sync != null ? (Component)sync : uploader);
            GameObject rootObj = anyComp != null ? (PrefabUtility.GetOutermostPrefabInstanceRoot(anyComp.gameObject) ?? anyComp.gameObject) : null;

            AvatarVerifyGui.BeginSubCard(enabled: readyCount == 3);
            DrawComponentRow("Avatar Verify Root", readyCount == 3, readyCount == 3 ? "3/3 Ready" : $"{readyCount}/3 Partial", rootObj);
            GUILayout.Space(5f);
            AvatarVerifyGui.DrawHairline();
            GUILayout.Space(5f);
            DrawComponentRow("Scanner & HUD", scanner != null, scanner != null ? "Ready" : "Missing", scanner != null ? scanner.gameObject : null);
            GUILayout.Space(5f);
            AvatarVerifyGui.DrawHairline();
            GUILayout.Space(5f);
            DrawComponentRow("Player Sync", hasPlayerObj, hasPlayerObj ? "Ready" : "Missing", sync != null ? sync.gameObject : null);
            AvatarVerifyGui.EndSubCard();

            GUILayout.Space(6f);
            AvatarVerifyGui.DrawHairline();
            GUILayout.Space(2f);
            AvatarVerifyGui.DrawSubHeader("Scene Tools");

            AvatarVerifyGui.BeginSubCard(enabled: true);
            if (AvatarVerifyGui.DrawActionRow("Create New Scene", "Generate a clean Avatar Verify scene", "Create"))
                ProjectGAvatarVerifySetup.CreateNewVerifyScene();
            GUILayout.Space(6f);
            AvatarVerifyGui.DrawHairline();
            GUILayout.Space(6f);
            if (AvatarVerifyGui.DrawActionRow("Refresh Prefab", "Rebuild the standalone Avatar Verify prefab", "Refresh"))
                ProjectGAvatarVerifySetup.BuildPrefabMenu();
            GUILayout.Space(6f);
            AvatarVerifyGui.DrawHairline();
            GUILayout.Space(6f);
            if (AvatarVerifyGui.DrawActionRow("Validate Assets", "Check scripts, shaders, and font dependencies", "Validate"))
                ProjectGAvatarVerifySetup.ValidateDependenciesMenu();
            AvatarVerifyGui.EndSubCard();

            AvatarVerifyGui.EndCardBody();
        }

        private static void DrawComponentRow(string label, bool ok, string statusText, GameObject targetObj)
        {
            if (AvatarVerifyGui.DrawComponentStatusRow(label, ok, statusText, targetObj != null) && targetObj != null)
            {
                Selection.activeGameObject = targetObj;
                EditorGUIUtility.PingObject(targetObj);
            }
        }
    }
}
#else
using UnityEditor;
using UnityEngine;

namespace ProjectG.AvatarVerify
{
    /// <summary>
    /// Fallback Editor Window shown when VRChat Worlds SDK / UdonSharp is not installed yet.
    /// Ensures Tools > projectG > Avatar Verify still opens and guides the user to install the SDK first.
    /// </summary>
    public class ProjectGAvatarVerifySdkGateWindow : EditorWindow
    {
        private static string LogoPath => AssetDatabase.IsValidFolder("Packages/com.projectg.avatar-verify")
            ? "Packages/com.projectg.avatar-verify/Editor/ProjectGEditorLogo.png"
            : "Assets/projectG/AvatarVerify/Editor/ProjectGEditorLogo.png";
        private Texture2D cachedLogo;
        private GUIStyle titleStyle;
        private GUIStyle subStyle;

        [MenuItem("Tools/projectG/Avatar Verify", false, 10)]
        public static void ShowWindow()
        {
            var win = GetWindow<ProjectGAvatarVerifySdkGateWindow>("Avatar Verify");
            win.minSize = new Vector2(430f, 320f);
        }

        private void OnEnable()
        {
            titleContent = new GUIContent("Avatar Verify");
            cachedLogo = AssetDatabase.LoadAssetAtPath<Texture2D>(LogoPath);
        }

        private void OnGUI()
        {
            if (titleStyle == null)
                titleStyle = new GUIStyle(EditorStyles.boldLabel) { fontSize = 24, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(0, 0, 0, 0), normal = { textColor = Color.white } };
            if (subStyle == null)
                subStyle = new GUIStyle(EditorStyles.label) { fontSize = 11, richText = true, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(0, 0, 0, 0), normal = { textColor = new Color(0.78f, 0.78f, 0.82f, 1f) } };

            EditorGUILayout.BeginVertical(new GUIStyle { padding = new RectOffset(12, 12, 12, 16) });

            Rect bannerRect = GUILayoutUtility.GetRect(1f, 108f, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint)
            {
                GUI.DrawTexture(bannerRect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, Color.black, 0f, 10f);
                GUI.DrawTexture(bannerRect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, new Color(0.19f, 0.19f, 0.22f, 1f), 1f, 10f);
            }
            const string titleText = "AVATAR VERIFY";
            const string subPlain = "By projectG";
            const string subRich = "By projectG";
            float blockTextW = Mathf.Max(titleStyle.CalcSize(new GUIContent(titleText)).x, subStyle.CalcSize(new GUIContent(subPlain)).x);
            float logoSize = cachedLogo != null ? 74f : 0f;
            float gapLeft = cachedLogo != null ? 20f : 0f;
            float divW = cachedLogo != null ? 1f : 0f;
            float gapRight = cachedLogo != null ? 22f : 0f;
            float totalW = logoSize + gapLeft + divW + gapRight + blockTextW;
            float left = Mathf.Max(bannerRect.x + 16f, bannerRect.x + (bannerRect.width - totalW) * 0.5f);
            if (cachedLogo != null)
            {
                Rect logoRect = new Rect(left, bannerRect.y + (bannerRect.height - logoSize) * 0.5f, logoSize, logoSize);
                if (Event.current.type == EventType.Repaint)
                    GUI.DrawTexture(logoRect, cachedLogo, ScaleMode.ScaleToFit, true);
                float divX = logoRect.xMax + gapLeft;
                if (Event.current.type == EventType.Repaint)
                    EditorGUI.DrawRect(new Rect(divX, bannerRect.y + 18f, 1f, bannerRect.height - 36f), new Color(0.32f, 0.32f, 0.36f, 1f));
                left = divX + divW + gapRight;
            }
            float availW = Mathf.Max(120f, bannerRect.xMax - left - 16f);
            GUI.Label(new Rect(left, bannerRect.y + 28f, availW, 32f), titleText, titleStyle);
            GUI.Label(new Rect(left, bannerRect.y + 64f, availW, 18f), subRich, subStyle);

            GUILayout.Space(10f);
            EditorGUILayout.HelpBox(
                "VRCHAT WORLDS SDK REQUIRED\n\n" +
                "1. Install VRChat Worlds SDK (with UdonSharp) using VRChat Creator Companion (VCC).\n" +
                "2. Once Unity finishes importing the SDK, reopen this window to sign in and set up your world.",
                MessageType.Warning);

            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Get VRChat Creator Companion", GUILayout.Height(30f)))
                Application.OpenURL("https://vcc.docs.vrchat.com/");

            EditorGUILayout.EndVertical();
        }
    }
}
#endif
