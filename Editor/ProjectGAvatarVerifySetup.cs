#if UDONSHARP
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using TMPro;
using UdonSharp;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using VRC.SDK3.Components;
using VRC.SDKBase;

namespace ProjectG.AvatarVerify
{
    /// <summary>
    /// Standalone Editor setup utility for projectG / Avatar Verify.
    /// Single drag-and-drop Prefab (projectG_AvatarVerify.prefab) with:
    ///   - AvatarVerifySystem: AvatarVerifyScanner + ScanCamera + HUD + Limit Card + 2D Audio + AvatarVerifyUploader
    ///   - AvatarVerifyPlayerObject: VRCPlayerObject + AvatarVerifyPlayerSync (separate sibling per VRChat PlayerObject rules)
    /// Zero runtime/editor code dependency on Assets/PolygonChecker/.
    /// </summary>
    public static class ProjectGAvatarVerifySetup
    {
        public const string VpmPackageRoot = "Packages/com.projectg.avatar-verify";
        public const string AssetsPackageRoot = "Assets/projectG/AvatarVerify";
        public static string PackageRoot => AssetDatabase.IsValidFolder(VpmPackageRoot) ? VpmPackageRoot : AssetsPackageRoot;
        public static string UdonFolder => PackageRoot + "/Udon";
        public static string ShadersFolder => PackageRoot + "/Shaders";
        public static string AudioFolder => PackageRoot + "/Audio";
        public static string PrefabsFolder => PackageRoot + "/Prefabs";
        public static string SinglePrefabPath => PrefabsFolder + "/projectG_AvatarVerify.prefab";

        // Standalone asset paths inside PackageRoot (supports both Packages/com.projectg.avatar-verify and Assets/projectG/AvatarVerify)
        private static string ScannerScriptPath => UdonFolder + "/AvatarVerifyScanner.cs";
        private static string SyncScriptPath => UdonFolder + "/AvatarVerifyPlayerSync.cs";
        private static string UploaderScriptPath => UdonFolder + "/AvatarVerifyUploader.cs";

        private const string CounterShaderName = "Hidden/projectG/AvatarVerify/TriangleCounter";
        private const string TexShaderName = "Hidden/projectG/AvatarVerify/TriangleCounterTex";
        private const string HudShaderName = "projectG/AvatarVerify/Hud";

        private static string CounterShaderPath => ShadersFolder + "/AvatarVerifyTriangleCounter.shader";
        private static string TexShaderPath => ShadersFolder + "/AvatarVerifyTriangleCounterTex.shader";
        private static string HudShaderPath => ShadersFolder + "/AvatarVerifyHud.shader";
        private static string VerifyLogoPath => ShadersFolder + "/AvatarGLogo.png";
        private static string VerifyPanelMatPath => ShadersFolder + "/AvatarVerifyPanel.mat";
        private static string ResultTexturePath => ShadersFolder + "/AvatarVerifyScanResult.renderTexture";
        private static string OverlayMatPath => ShadersFolder + "/AvatarVerifyLabel Overlay.mat";
        private static string CardNoOutlineMatPath => ShadersFolder + "/AvatarVerifyCard No Outline.mat";

        private static string PassAudioPath => AudioFolder + "/VerifyPass.wav";
        private static string LimitAudioPath => AudioFolder + "/VerifyLimit.wav";
        private static string UnavailableAudioPath => AudioFolder + "/VerifyUnavailable.wav";

        // Shared TMP primary font (standard Unity TMP Essentials)
        private const string PrimaryFontPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";
        public const string DefaultWorkerBaseUrl = "https://projectg-vrc.com/api/v1";

        private static readonly Regex BlueprintIdRegex = new Regex(
            "^wrld_[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$",
            RegexOptions.Compiled);

        private static string[] RequiredSourceAssets => new[]
        {
            ScannerScriptPath,
            SyncScriptPath,
            UploaderScriptPath,
            CounterShaderPath,
            TexShaderPath,
            HudShaderPath,
            ShadersFolder + "/AvatarVerifyExperimentalAnchoredText.shader",
            ShadersFolder + "/AvatarVerifyExperimentalAnchor.cginc",
            VerifyLogoPath,
            PassAudioPath,
            LimitAudioPath,
            UnavailableAudioPath,
            PrimaryFontPath,
        };

        public static void AddToCurrentScene()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog("projectG / Avatar Verify", "Exit Play Mode before modifying the scene.", "OK");
                return;
            }

            if (EnsureAllProgramAssets())
            {
                EditorUtility.DisplayDialog("projectG / Avatar Verify", "Udon program assets were just created and are compiling. Run the menu again in a moment.", "OK");
                return;
            }

            if (!ValidateDependencies(showDialog: true, onlyShowOnFailure: true))
                return;

            var existing = Object.FindObjectOfType<AvatarVerifyScanner>(true);
            if (existing != null)
            {
                EditorUtility.DisplayDialog(
                    "projectG / Avatar Verify",
                    "This scene already has an AvatarVerifyScanner (" + existing.gameObject.name + ").",
                    "OK");
                Selection.activeGameObject = existing.gameObject;
                return;
            }

            GameObject instance = InstantiateOrBuildInScene(registerUndo: true);
            string bp = DetectSceneBlueprintId();
            if (IsValidBlueprintId(bp))
            {
                ConfigureUploader(DefaultWorkerBaseUrl, bp);
            }
            else
            {
                Debug.Log(
                    "[projectG/AvatarVerify] Added to scene with AvatarVerifyUploader disabled (no World Blueprint ID detected yet). " +
                    "After assigning a Blueprint ID on PipelineManager, run Tools > projectG > Avatar Verify > Configure Cloudflare Uploader.");
            }

            EditorSceneManager.MarkSceneDirty(instance.scene);
            Selection.activeGameObject = instance;
        }

        public static void CreateNewVerifyScene()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog("projectG / Avatar Verify", "Exit Play Mode before creating a scene.", "OK");
                return;
            }

            if (EnsureAllProgramAssets())
            {
                EditorUtility.DisplayDialog("projectG / Avatar Verify", "Udon program assets were just created and are compiling. Run the menu again in a moment.", "OK");
                return;
            }

            if (!ValidateDependencies(showDialog: true, onlyShowOnFailure: true))
                return;

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            string scenesDir = AssetsPackageRoot + "/Scenes";
            if (!Directory.Exists(scenesDir))
            {
                Directory.CreateDirectory(scenesDir);
                AssetDatabase.Refresh();
            }

            string savePath = EditorUtility.SaveFilePanelInProject(
                "Save New projectG / Avatar Verify Scene",
                "projectG_AvatarVerify_Scene",
                "unity",
                "Choose where to save the new Avatar Verify scene.",
                scenesDir);
            if (string.IsNullOrEmpty(savePath))
                return;

            Scene newScene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "Floor";
            floor.transform.position = Vector3.zero;
            floor.transform.localScale = new Vector3(2f, 1f, 2f);

            string[] vrcWorldGuids = AssetDatabase.FindAssets("VRCWorld t:Prefab");
            if (vrcWorldGuids != null && vrcWorldGuids.Length > 0)
            {
                string worldPrefabPath = AssetDatabase.GUIDToAssetPath(vrcWorldGuids[0]);
                var worldPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(worldPrefabPath);
                if (worldPrefab != null)
                {
                    var worldInst = PrefabUtility.InstantiatePrefab(worldPrefab, newScene) as GameObject;
                    if (worldInst != null)
                        worldInst.transform.position = Vector3.zero;
                }
            }

            var root = InstantiateOrBuildInScene(registerUndo: false);
            EditorSceneManager.SaveScene(newScene, savePath);
            Selection.activeGameObject = root;
            Debug.Log("[projectG/AvatarVerify] Created new verify-only scene at " + savePath + ".");
        }

        public static void OpenUploaderWindow()
        {
            AvatarVerifyUploaderWindow.ShowWindow();
        }

        public static void BuildPrefabMenu()
        {
            string summary = BuildSinglePrefab();
            EditorUtility.DisplayDialog("projectG / Avatar Verify", summary, "OK");
        }

        public static string BuildSinglePrefab()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                return "FAILED: Cannot build prefab in Play Mode.";

            if (EnsureAllProgramAssets())
                return "PENDING: Created UdonSharp program assets; wait for compile and run BuildSinglePrefab again.";

            if (!ValidateDependencies(showDialog: false, onlyShowOnFailure: false, out string report))
                return "FAILED: Missing dependencies.\n" + report;

            EnsureFolder(PackageRoot);
            EnsureFolder(PrefabsFolder);
            EnsureGeneratedAssets();

            GameObject tempRoot = null;
            try
            {
                tempRoot = BuildCombinedHierarchy(registerUndo: false);
                PrefabUtility.SaveAsPrefabAsset(tempRoot, SinglePrefabPath, out bool ok);
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();

                if (!ok)
                    return "FAILED: PrefabUtility.SaveAsPrefabAsset returned false.";

                string msg = "Built single prefab: " + SinglePrefabPath;
                Debug.Log("[projectG/AvatarVerify] " + msg);
                return msg;
            }
            finally
            {
                if (tempRoot != null) Object.DestroyImmediate(tempRoot);
            }
        }

        public static void ValidateDependenciesMenu()
        {
            ValidateDependencies(showDialog: true, onlyShowOnFailure: false);
        }

        public static bool ValidateDependencies(bool showDialog, bool onlyShowOnFailure)
        {
            return ValidateDependencies(showDialog, onlyShowOnFailure, out _);
        }

        public static bool ValidateDependencies(bool showDialog, bool onlyShowOnFailure, out string report)
        {
            var missing = new List<string>();
            for (int i = 0; i < RequiredSourceAssets.Length; i++)
            {
                if (AssetDatabase.LoadMainAssetAtPath(RequiredSourceAssets[i]) == null)
                    missing.Add(RequiredSourceAssets[i]);
            }

            if (Shader.Find(CounterShaderName) == null) missing.Add("Shader: " + CounterShaderName);
            if (Shader.Find(TexShaderName) == null) missing.Add("Shader: " + TexShaderName);
            if (Shader.Find(HudShaderName) == null) missing.Add("Shader: " + HudShaderName);

            bool ok = missing.Count == 0;
            report = ok
                ? "All " + RequiredSourceAssets.Length + " standalone assets and 3 shaders are present (0 dependencies on Assets/PolygonChecker)."
                : "Missing " + missing.Count + " item(s):\n- " + string.Join("\n- ", missing);

            if (ok) Debug.Log("[projectG/AvatarVerify] Dependency check PASSED. " + report);
            else Debug.LogError("[projectG/AvatarVerify] Dependency check FAILED.\n" + report);

            if (showDialog && (!ok || !onlyShowOnFailure))
                EditorUtility.DisplayDialog("projectG / Avatar Verify — Dependency Check", report, "OK");

            return ok;
        }

        public static void ExportStandaloneUnityPackage()
        {
            if (!ValidateDependencies(showDialog: true, onlyShowOnFailure: true))
                return;

            string outPath = EditorUtility.SaveFilePanel(
                "Export projectG / Avatar Verify Package",
                "",
                "projectG_AvatarVerify.unitypackage",
                "unitypackage");
            if (string.IsNullOrEmpty(outPath))
                return;

            AssetDatabase.ExportPackage(
                new[] { PackageRoot },
                outPath,
                ExportPackageOptions.Recurse | ExportPackageOptions.Interactive);
        }

        public static bool EnsureAllProgramAssets()
        {
            bool created = EnsureProgramAsset("AvatarVerifyScanner", typeof(AvatarVerifyScanner));
            created |= EnsureProgramAsset("AvatarVerifyPlayerSync", typeof(AvatarVerifyPlayerSync));
            created |= EnsureProgramAsset("AvatarVerifyUploader", typeof(AvatarVerifyUploader));
            if (created)
            {
                AssetDatabase.SaveAssets();
                UdonSharpProgramAsset.CompileAllCsPrograms(true);
            }
            return created;
        }

        private static bool EnsureProgramAsset(string scriptName, System.Type type)
        {
            var script = AssetDatabase.LoadAssetAtPath<MonoScript>(UdonFolder + "/" + scriptName + ".cs");
            if (script == null) return false;
            if (UdonSharpEditorUtility.GetUdonSharpProgramAsset(type) != null) return false;
            var asset = ScriptableObject.CreateInstance<UdonSharpProgramAsset>();
            asset.sourceCsScript = script;
            AssetDatabase.CreateAsset(asset, UdonFolder + "/" + scriptName + ".asset");
            return true;
        }

        public static void EnsureGeneratedAssets()
        {
            // 1. Scan Result RenderTexture (16384x1 RFloat)
            var rt = AssetDatabase.LoadAssetAtPath<RenderTexture>(ResultTexturePath);
            if (rt == null)
            {
                rt = new RenderTexture(16384, 1, 0, RenderTextureFormat.RFloat)
                {
                    name = "AvatarVerifyScanResult",
                    filterMode = FilterMode.Point,
                    useMipMap = false,
                    autoGenerateMips = false,
                    antiAliasing = 1,
                };
                AssetDatabase.CreateAsset(rt, ResultTexturePath);
            }

            // 2. HUD Panel Material
            var hudShader = Shader.Find(HudShaderName);
            var panelMat = AssetDatabase.LoadAssetAtPath<Material>(VerifyPanelMatPath);
            if (panelMat == null && hudShader != null)
            {
                panelMat = new Material(hudShader) { name = "AvatarVerifyPanel" };
                AssetDatabase.CreateAsset(panelMat, VerifyPanelMatPath);
            }
            if (panelMat != null && hudShader != null)
            {
                panelMat.shader = hudShader;
                var logo = AssetDatabase.LoadAssetAtPath<Texture2D>(VerifyLogoPath);
                if (logo != null) panelMat.SetTexture("_Logo", logo);
                EditorUtility.SetDirty(panelMat);
            }

            // 3. TMP Overlay materials (outline = 0)
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(PrimaryFontPath);
            EnsureNoOutlineOverlayMat(OverlayMatPath, "AvatarVerifyLabel Overlay", font);
            EnsureNoOutlineOverlayMat(CardNoOutlineMatPath, "AvatarVerifyCard No Outline", font);

            // 4. Ensure DecompressOnLoad on AudioClips
            EnsureAudioImport(PassAudioPath);
            EnsureAudioImport(LimitAudioPath);
            EnsureAudioImport(UnavailableAudioPath);

            AssetDatabase.SaveAssets();
        }

        private static void EnsureNoOutlineOverlayMat(string matPath, string matName, TMP_FontAsset font)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            var overlayShader = Shader.Find("projectG/AvatarVerify/ExperimentalAnchoredText");
            if (mat == null && font != null && overlayShader != null)
            {
                mat = new Material(font.material) { shader = overlayShader, name = matName };
                mat.SetFloat(ShaderUtilities.ID_OutlineWidth, 0f);
                mat.DisableKeyword("OUTLINE_ON");
                AssetDatabase.CreateAsset(mat, matPath);
            }
            else if (mat != null)
            {
                if (overlayShader != null) mat.shader = overlayShader;
                mat.SetFloat(ShaderUtilities.ID_OutlineWidth, 0f);
                mat.DisableKeyword("OUTLINE_ON");
                EditorUtility.SetDirty(mat);
            }
        }

        private static void EnsureAudioImport(string audioPath)
        {
            var importer = AssetImporter.GetAtPath(audioPath) as AudioImporter;
            if (importer == null) return;
            var s = importer.defaultSampleSettings;
            if (s.loadType != AudioClipLoadType.DecompressOnLoad)
            {
                s.loadType = AudioClipLoadType.DecompressOnLoad;
                importer.defaultSampleSettings = s;
                importer.SaveAndReimport();
            }
        }

        private static GameObject InstantiateOrBuildInScene(bool registerUndo)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SinglePrefabPath);
            if (prefab != null)
            {
                var inst = PrefabUtility.InstantiatePrefab(prefab) as GameObject;
                if (inst != null)
                {
                    inst.transform.position = Vector3.zero;
                    if (registerUndo) Undo.RegisterCreatedObjectUndo(inst, "Instantiate projectG Avatar Verify");
                    return inst;
                }
            }
            EnsureGeneratedAssets();
            return BuildCombinedHierarchy(registerUndo);
        }

        /// <summary>
        /// Builds the single combined root containing two separate siblings:
        ///   1) AvatarVerifySystem (Scanner + ScanCamera + HUD + Limit Card + 2D Audio + Uploader)
        ///   2) AvatarVerifyPlayerObject (VRCPlayerObject + AvatarVerifyPlayerSync)
        /// Keeping VRCPlayerObject as a sibling ensures VRChat clones ONLY the PlayerObject per player.
        /// </summary>
        private static GameObject BuildCombinedHierarchy(bool registerUndo)
        {
            var root = new GameObject("projectG_AvatarVerify");
            if (registerUndo) Undo.RegisterCreatedObjectUndo(root, "Create projectG Avatar Verify");
            root.transform.position = Vector3.zero;

            // --- Sibling 1: AvatarVerifySystem (Scanner + HUD + Sound + Uploader) ---
            var systemGo = new GameObject("AvatarVerifySystem");
            systemGo.transform.SetParent(root.transform, false);

            var rt = AssetDatabase.LoadAssetAtPath<RenderTexture>(ResultTexturePath);
            var camGo = new GameObject("ScanCamera");
            camGo.transform.SetParent(systemGo.transform, false);
            var cam = camGo.AddComponent<Camera>();
            cam.enabled = false;
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.cullingMask = (1 << 9) | (1 << 10);
            cam.useOcclusionCulling = false;
            cam.allowHDR = false;
            cam.allowMSAA = false;
            cam.targetTexture = rt;

            var soundSource = systemGo.AddComponent<AudioSource>();
            soundSource.playOnAwake = false;
            soundSource.loop = false;
            soundSource.mute = false;
            soundSource.spatialBlend = 0f;

            var primaryFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(PrimaryFontPath);
            var overlayMat = AssetDatabase.LoadAssetAtPath<Material>(OverlayMatPath);
            var cardNoOutlineMat = AssetDatabase.LoadAssetAtPath<Material>(CardNoOutlineMatPath);
            var verifyPanelMat = AssetDatabase.LoadAssetAtPath<Material>(VerifyPanelMatPath);

            var hudText = CreateTmp(
                systemGo.transform,
                "AvatarGVerifyText",
                new Vector2(0.34f, 0.13f),
                0.30f,
                TextAlignmentOptions.MidlineLeft,
                primaryFont,
                overlayMat,
                "<b>AvatarG  VERIFY</b>\n<size=75%>CHECKING YOUR AVATAR...</size>");

            var hudPanel = GameObject.CreatePrimitive(PrimitiveType.Quad);
            hudPanel.name = "AvatarGVerifyPanel";
            hudPanel.transform.SetParent(systemGo.transform, false);
            hudPanel.transform.localPosition = Vector3.zero;
            hudPanel.transform.localScale = new Vector3(0.50f, 0.14f, 1f);
            var panelCol = hudPanel.GetComponent<Collider>();
            if (panelCol != null) Object.DestroyImmediate(panelCol);
            if (verifyPanelMat != null)
                hudPanel.GetComponent<Renderer>().sharedMaterial = verifyPanelMat;

            var cardRoot = new GameObject("AvatarGVerifyCardRoot");
            cardRoot.transform.SetParent(systemGo.transform, false);
            cardRoot.transform.localPosition = Vector3.zero;
            cardRoot.transform.localScale = Vector3.one;

            var cardHeader = CreateTmp(cardRoot.transform, "CardHeaderText", new Vector2(0.42f, 0.06f), 0.29f, TextAlignmentOptions.MidlineLeft, primaryFont, cardNoOutlineMat, "");
            var cardOverBadge = CreateTmp(cardRoot.transform, "CardOverBadgeText", new Vector2(0.08f, 0.03f), 0.165f, TextAlignmentOptions.Center, primaryFont, cardNoOutlineMat, "");
            var rowLeft = new TextMeshPro[3];
            var rowRight = new TextMeshPro[3];
            for (int i = 0; i < 3; i++)
            {
                rowLeft[i] = CreateTmp(cardRoot.transform, "CardRow" + i + "Left", new Vector2(0.28f, 0.03f), 0.215f, TextAlignmentOptions.MidlineLeft, primaryFont, cardNoOutlineMat, "");
                rowRight[i] = CreateTmp(cardRoot.transform, "CardRow" + i + "Right", new Vector2(0.26f, 0.03f), 0.215f, TextAlignmentOptions.MidlineRight, primaryFont, cardNoOutlineMat, "");
            }
            var cardTryBadge = CreateTmp(cardRoot.transform, "CardTryBadgeText", new Vector2(0.07f, 0.02f), 0.16f, TextAlignmentOptions.Center, primaryFont, cardNoOutlineMat, "");
            var cardTryBody = CreateTmp(cardRoot.transform, "CardTryBodyText", new Vector2(0.46f, 0.02f), 0.215f, TextAlignmentOptions.MidlineLeft, primaryFont, cardNoOutlineMat, "");
            var cardTrySub = CreateTmp(cardRoot.transform, "CardTrySubText", new Vector2(0.52f, 0.02f), 0.10f, TextAlignmentOptions.MidlineLeft, primaryFont, cardNoOutlineMat, "");
            cardTrySub.gameObject.SetActive(false);
            var cardOptBadge = CreateTmp(cardRoot.transform, "CardOptBadgeText", new Vector2(0.10f, 0.02f), 0.16f, TextAlignmentOptions.Center, primaryFont, cardNoOutlineMat, "");
            var cardOptBody = CreateTmp(cardRoot.transform, "CardOptBodyText", new Vector2(0.43f, 0.02f), 0.21f, TextAlignmentOptions.MidlineLeft, primaryFont, cardNoOutlineMat, "");
            cardRoot.SetActive(false);

            var scanner = UdonSharpUndo.AddComponent<AvatarVerifyScanner>(systemGo);
            scanner.scanCamera = cam;
            scanner.counterShader = Shader.Find(CounterShaderName);
            scanner.textureShader = Shader.Find(TexShaderName);
            scanner.resultTexture = rt;
            scanner.boardText = null;
            scanner.alertText = null;

            scanner.verifyHudText = hudText;
            scanner.verifyHudPanel = hudPanel;

            scanner.verifySoundSource = soundSource;
            scanner.verifyPassSound = AssetDatabase.LoadAssetAtPath<AudioClip>(PassAudioPath);
            scanner.verifyLimitSound = AssetDatabase.LoadAssetAtPath<AudioClip>(LimitAudioPath);
            scanner.verifyUnavailableSound = AssetDatabase.LoadAssetAtPath<AudioClip>(UnavailableAudioPath);
            scanner.limitIncludesParticles = true;
            scanner.verifySoundEnabled = true;
            scanner.verifySoundVolume = 0.35f;
            scanner.verifySoundRepeatSeconds = 30f;

            scanner.verifyCardRoot = cardRoot;
            scanner.verifyCardHeaderText = cardHeader;
            scanner.verifyCardOverBadgeText = cardOverBadge;
            scanner.verifyCardRowLeft = rowLeft;
            scanner.verifyCardRowRight = rowRight;
            scanner.verifyCardTryBadgeText = cardTryBadge;
            scanner.verifyCardTryBodyText = cardTryBody;
            scanner.verifyCardTrySubText = cardTrySub;
            scanner.verifyCardOptBadgeText = cardOptBadge;
            scanner.verifyCardOptBodyText = cardOptBody;
            UdonSharpEditorUtility.CopyProxyToUdon(scanner);

            // Uploader child under AvatarVerifySystem (safe default: disabled + empty URLs)
            var uploaderGo = new GameObject("AvatarVerifyUploader");
            uploaderGo.transform.SetParent(systemGo.transform, false);
            var uploader = UdonSharpUndo.AddComponent<AvatarVerifyUploader>(uploaderGo);
            ClearAndDisableUploader(uploader);

            // --- Sibling 2: AvatarVerifyPlayerObject (VRCPlayerObject + AvatarVerifyPlayerSync ONLY) ---
            var playerObjGo = new GameObject("AvatarVerifyPlayerObject");
            playerObjGo.transform.SetParent(root.transform, false);
            playerObjGo.AddComponent<VRCPlayerObject>();
            var sync = UdonSharpUndo.AddComponent<AvatarVerifyPlayerSync>(playerObjGo);
            UdonSharpEditorUtility.CopyProxyToUdon(sync);

            return root;
        }

        public static void ClearAndDisableUploader(AvatarVerifyUploader uploader)
        {
            if (uploader == null) return;
            uploader.packedUrls = new VRCUrl[0];
            uploader.errorUrls = new VRCUrl[0];
            uploader.nameByteUrls = new VRCUrl[0];
            uploader.nameStatusUrl = null;
            uploader.nameDoneUrl = null;
            uploader.nameResetUrl = null;
            uploader.statByteUrls = new VRCUrl[0];
            uploader.statStatusUrl = null;
            uploader.statDoneUrl = null;
            uploader.statResetUrl = null;
            uploader.visitUrl = null;
            uploader.chClaimUrl = null;
            uploader.chByteUrls = new VRCUrl[0];
            uploader.chStatusUrls = new VRCUrl[0];
            uploader.chResetUrls = new VRCUrl[0];
            uploader.chDoneStatUrls = new VRCUrl[0];
            uploader.chDoneNameUrls = new VRCUrl[0];
            uploader.uploadEnabled = false;
            uploader.enabled = false;
            EditorUtility.SetDirty(uploader);
            UdonSharpEditorUtility.CopyProxyToUdon(uploader);
            var backing = UdonSharpEditorUtility.GetBackingUdonBehaviour(uploader);
            if (backing != null) backing.enabled = false;
        }

        public static string DetectSceneBlueprintId()
        {
            var behaviours = Object.FindObjectsOfType<MonoBehaviour>(true);
            for (int i = 0; i < behaviours.Length; i++)
            {
                var mb = behaviours[i];
                if (mb == null) continue;
                var t = mb.GetType();
                if (t.Name != "PipelineManager") continue;

                var field = t.GetField("blueprintId", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (field != null && field.FieldType == typeof(string))
                {
                    string val = (field.GetValue(mb) as string ?? "").Trim();
                    if (!string.IsNullOrEmpty(val)) return val;
                }
                var prop = t.GetProperty("blueprintId", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (prop != null && prop.PropertyType == typeof(string))
                {
                    string val = (prop.GetValue(mb, null) as string ?? "").Trim();
                    if (!string.IsNullOrEmpty(val)) return val;
                }
            }
            return "";
        }

        public static bool IsValidBlueprintId(string id)
        {
            return !string.IsNullOrEmpty(id) && BlueprintIdRegex.IsMatch(id.Trim());
        }

        public static void ConfigureUploader(string cleanBaseUrl, string rawBlueprintId = "")
        {
            if (string.IsNullOrEmpty(cleanBaseUrl) || !cleanBaseUrl.StartsWith("https://"))
            {
                EditorUtility.DisplayDialog("projectG / Avatar Verify", "Base URL must start with https://", "OK");
                return;
            }

            string cleanBp = (rawBlueprintId ?? "").Trim();
            if (string.IsNullOrEmpty(cleanBp)) cleanBp = DetectSceneBlueprintId();

            var uploader = Object.FindObjectOfType<AvatarVerifyUploader>(true);
            if (uploader == null)
            {
                EditorUtility.DisplayDialog("projectG / Avatar Verify", "No AvatarVerifyUploader found in the active scene. Add projectG_AvatarVerify first.", "OK");
                return;
            }

            if (!IsValidBlueprintId(cleanBp))
            {
                Undo.RecordObject(uploader, "Disable AvatarVerifyUploader (Missing Blueprint ID)");
                ClearAndDisableUploader(uploader);
                EditorUtility.DisplayDialog(
                    "projectG / Avatar Verify — Blueprint ID Required",
                    "Valid VRChat World Blueprint ID (wrld_...) is required on PipelineManager. Uploader has been cleared and disabled.",
                    "OK");
                return;
            }

            cleanBp = cleanBp.ToLowerInvariant();
            string rootBase = cleanBaseUrl.Trim().TrimEnd('/');
            if (rootBase.EndsWith("/scan")) rootBase = rootBase.Substring(0, rootBase.Length - 5);

            string worldPrefix = rootBase + "/" + cleanBp;
            string scanBase = worldPrefix + "/scan";
            string errorBase = worldPrefix + "/error";
            string sBase = worldPrefix + "/s";

            Undo.RecordObject(uploader, "Populate AvatarVerifyUploader VRCUrls");

            var urls = new VRCUrl[AvatarVerifyUploader.TotalUrls];
            int idx = 0;
            for (int t = 0; t < AvatarVerifyUploader.TriBuckets; t++)
                for (int v = 0; v < AvatarVerifyUploader.VramBuckets; v++)
                    for (int m = 0; m < AvatarVerifyUploader.MatBuckets; m++)
                        urls[idx++] = new VRCUrl(scanBase + "/" + t + "-" + v + "-" + m);
            uploader.packedUrls = urls;

            var errUrls = new VRCUrl[AvatarVerifyUploader.ErrorCodeCount];
            for (int c = 1; c <= AvatarVerifyUploader.ErrorCodeCount; c++)
                errUrls[c - 1] = new VRCUrl(errorBase + "/" + c);
            uploader.errorUrls = errUrls;

            // Clear legacy v1/v2 URLs; populate 4-channel v3 URLs
            uploader.nameByteUrls = new VRCUrl[0];
            uploader.nameStatusUrl = null;
            uploader.nameDoneUrl = null;
            uploader.nameResetUrl = null;
            uploader.statByteUrls = new VRCUrl[0];
            uploader.statStatusUrl = null;
            uploader.statDoneUrl = null;
            uploader.statResetUrl = null;

            uploader.visitUrl = new VRCUrl(worldPrefix + "/ch/visit");
            uploader.chClaimUrl = new VRCUrl(worldPrefix + "/ch/claim");

            var chBytes = new VRCUrl[1024];
            var chStatus = new VRCUrl[4];
            var chReset = new VRCUrl[4];
            var chDoneStat = new VRCUrl[4];
            var chDoneName = new VRCUrl[4];
            for (int ch = 0; ch < 4; ch++)
            {
                string chPrefix = sBase + "/" + ch;
                for (int b = 0; b < 256; b++)
                    chBytes[ch * 256 + b] = new VRCUrl(chPrefix + "/" + b.ToString("x2"));
                chStatus[ch] = new VRCUrl(chPrefix + "/status");
                chReset[ch] = new VRCUrl(chPrefix + "/reset");
                chDoneStat[ch] = new VRCUrl(chPrefix + "/done-stat");
                chDoneName[ch] = new VRCUrl(chPrefix + "/done-name");
            }
            uploader.chByteUrls = chBytes;
            uploader.chStatusUrls = chStatus;
            uploader.chResetUrls = chReset;
            uploader.chDoneStatUrls = chDoneStat;
            uploader.chDoneNameUrls = chDoneName;

            uploader.uploadEnabled = true;
            uploader.enabled = true;
            EditorUtility.SetDirty(uploader);
            UdonSharpEditorUtility.CopyProxyToUdon(uploader);
            var backing = UdonSharpEditorUtility.GetBackingUdonBehaviour(uploader);
            if (backing != null)
            {
                backing.enabled = true;
                EditorUtility.SetDirty(backing);
            }
            EditorSceneManager.MarkSceneDirty(uploader.gameObject.scene);
            Debug.Log("[projectG/AvatarVerify] Populated 1,343 VRCUrls on AvatarVerifyUploader for " + cleanBp + ".");
        }

        private static TextMeshPro CreateTmp(
            Transform parent,
            string name,
            Vector2 sizeDelta,
            float fontSize,
            TextAlignmentOptions alignment,
            TMP_FontAsset font,
            Material sharedMat,
            string initialText)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localScale = Vector3.one;
            var tmp = go.AddComponent<TextMeshPro>();
            tmp.rectTransform.sizeDelta = sizeDelta;
            tmp.fontSize = fontSize;
            tmp.alignment = alignment;
            tmp.enableWordWrapping = false;
            tmp.color = Color.white;
            if (font != null) tmp.font = font;
            if (sharedMat != null) tmp.fontSharedMaterial = sharedMat;
            tmp.text = initialText;
            return tmp;
        }

        private static void EnsureFolder(string assetFolderPath)
        {
            if (AssetDatabase.IsValidFolder(assetFolderPath)) return;
            string[] parts = assetFolderPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }
    }

    public class AvatarVerifyUploaderWindow : EditorWindow
    {
        private string baseUrl = ProjectGAvatarVerifySetup.DefaultWorkerBaseUrl;
        private string detectedBlueprintId = "";

        public static void ShowWindow()
        {
            var win = GetWindow<AvatarVerifyUploaderWindow>("projectG Uploader");
            win.minSize = new Vector2(460, 220);
            win.detectedBlueprintId = ProjectGAvatarVerifySetup.DetectSceneBlueprintId();
        }

        private void OnEnable()
        {
            detectedBlueprintId = ProjectGAvatarVerifySetup.DetectSceneBlueprintId();
        }

        private void OnGUI()
        {
            GUILayout.Label("projectG / Avatar Verify — Cloudflare Uploader", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Populates 1,343 pre-baked VRCUrls (294 scan + 7 error + 1,042 4-channel) on AvatarVerifyUploader using /api/v1/{wrld_UUID}/...",
                MessageType.Info);

            bool hasValidBp = ProjectGAvatarVerifySetup.IsValidBlueprintId(detectedBlueprintId);
            if (!hasValidBp)
            {
                EditorGUILayout.HelpBox(
                    "No valid VRChat World Blueprint ID (wrld_...) found on PipelineManager in this scene.",
                    MessageType.Error);
            }

            baseUrl = EditorGUILayout.TextField("Endpoint Base URL", baseUrl);

            EditorGUILayout.BeginHorizontal();
            EditorGUI.BeginDisabledGroup(true);
            EditorGUILayout.TextField("World Blueprint ID", string.IsNullOrEmpty(detectedBlueprintId) ? "(Not attached)" : detectedBlueprintId);
            EditorGUI.EndDisabledGroup();
            if (GUILayout.Button("Re-detect", GUILayout.Width(84)))
                detectedBlueprintId = ProjectGAvatarVerifySetup.DetectSceneBlueprintId();
            EditorGUILayout.EndHorizontal();

            GUILayout.Space(8);
            EditorGUI.BeginDisabledGroup(!hasValidBp);
            if (GUILayout.Button("Populate VRCUrl[] on AvatarVerifyUploader", GUILayout.Height(32)))
                ProjectGAvatarVerifySetup.ConfigureUploader(baseUrl, detectedBlueprintId);
            EditorGUI.EndDisabledGroup();
        }
    }
}
#endif
