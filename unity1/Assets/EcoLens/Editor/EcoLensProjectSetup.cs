using System;
using System.Collections.Generic;
using System.IO;
using EcoLens.Api;
using EcoLens.AR;
using EcoLens.CameraCapture;
using EcoLens.Core;
using EcoLens.UI;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace EcoLens.Editor
{
    /// <summary>
    /// Automates EcoLens AR project configuration:
    /// 1. Adds <see cref="ARBackgroundRendererFeature"/> to URP Mobile and PC renderers.
    /// 2. Generates URP bin materials and 5 <see cref="BinType"/> AR prefabs.
    /// 3. Builds the clean <c>Assets/Scenes/EcoLensAR.unity</c> scene and sets Build Settings.
    /// </summary>
    [InitializeOnLoad]
    public static class EcoLensProjectSetup
    {
        private const string SessionAutoSetupKey = "EcoLens_AutoSetupAttempted_v2";
        private const string SetupVersionKey = "EcoLens_SetupVersion";
        private const int CurrentSetupVersion = 2;
        private const string ScenePath = "Assets/Scenes/EcoLensAR.unity";
        private const string PrefabsFolder = "Assets/EcoLens/Prefabs";
        private const string MaterialsFolder = "Assets/EcoLens/Materials";
        private const string MobileRendererPath = "Assets/SourceFiles/Settings/Mobile_Renderer.asset";
        private const string PcRendererPath = "Assets/SourceFiles/Settings/PC_Renderer.asset";
        private const string InterFontPath = "Assets/SourceFiles/Fonts/Inter-Variable SDF.asset";

        static EcoLensProjectSetup()
        {
            EditorApplication.delayCall += RunAutoSetupIfNeeded;
        }

        private static void RunAutoSetupIfNeeded()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || Application.isBatchMode)
            {
                return;
            }

            if (SessionState.GetBool(SessionAutoSetupKey, false))
            {
                return;
            }

            SessionState.SetBool(SessionAutoSetupKey, true);

            if (!File.Exists(ScenePath) || EditorPrefs.GetInt(SetupVersionKey, 0) < CurrentSetupVersion)
            {
                SetupAll();
                EditorPrefs.SetInt(SetupVersionKey, CurrentSetupVersion);
            }
            else
            {
                EnsureARBackgroundFeatureOnRenderer(MobileRendererPath);
                EnsureARBackgroundFeatureOnRenderer(PcRendererPath);
            }
        }

        [MenuItem("EcoLens/Setup AR Scene & Renderer")]
        public static void SetupAll()
        {
            try
            {
                EnsureFolder("Assets/EcoLens");
                EnsureFolder(MaterialsFolder);
                EnsureFolder(PrefabsFolder);
                EnsureFolder("Assets/Scenes");

                EnsureARBackgroundFeatureOnRenderer(MobileRendererPath);
                EnsureARBackgroundFeatureOnRenderer(PcRendererPath);

                TMP_FontAsset font = LoadDefaultFont();

                var prefabs = new Dictionary<BinType, GameObject>
                {
                    [BinType.BlueDry] = CreateOrUpdateBinPrefab("Bin_BlueDry", BinType.BlueDry, font),
                    [BinType.GreenWet] = CreateOrUpdateBinPrefab("Bin_GreenWet", BinType.GreenWet, font),
                    [BinType.RedHazardous] = CreateOrUpdateBinPrefab("Bin_RedHazardous", BinType.RedHazardous, font),
                    [BinType.GreyGeneral] = CreateOrUpdateBinPrefab("Bin_GreyGeneral", BinType.GreyGeneral, font),
                    [BinType.Unknown] = CreateOrUpdateBinPrefab("Bin_Unknown", BinType.Unknown, font)
                };

                BuildARScene(prefabs, font);
                UpdateBuildSettings(ScenePath);
                PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                Debug.Log("[EcoLens] Project setup complete: ARBackgroundRendererFeature configured, 5 bin prefabs created, and Assets/Scenes/EcoLensAR.unity built.");
            }
            catch (Exception ex)
            {
                Debug.LogError($"[EcoLens] Setup failed: {ex}");
            }
        }

        private static void EnsureARBackgroundFeatureOnRenderer(string rendererAssetPath)
        {
            var rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererAssetPath);
            if (rendererData == null)
            {
                Debug.LogWarning($"[EcoLens] Renderer asset not found at {rendererAssetPath}");
                return;
            }

            foreach (ScriptableRendererFeature existing in rendererData.rendererFeatures)
            {
                if (existing is ARBackgroundRendererFeature)
                {
                    return;
                }
            }

            var serialized = new SerializedObject(rendererData);
            serialized.Update();

            var featuresProp = serialized.FindProperty("m_RendererFeatures");
            var mapProp = serialized.FindProperty("m_RendererFeatureMap");

            if (featuresProp == null || mapProp == null)
            {
                Debug.LogWarning($"[EcoLens] Could not locate m_RendererFeatures on {rendererAssetPath}");
                return;
            }

            var arFeature = ScriptableObject.CreateInstance<ARBackgroundRendererFeature>();
            arFeature.name = nameof(ARBackgroundRendererFeature);
            arFeature.hideFlags |= HideFlags.HideInHierarchy;

            AssetDatabase.AddObjectToAsset(arFeature, rendererData);
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(arFeature, out _, out long localId);

            featuresProp.arraySize++;
            featuresProp.GetArrayElementAtIndex(featuresProp.arraySize - 1).objectReferenceValue = arFeature;

            mapProp.arraySize++;
            mapProp.GetArrayElementAtIndex(mapProp.arraySize - 1).longValue = localId;

            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(rendererData);
            AssetDatabase.SaveAssetIfDirty(rendererData);
            Debug.Log($"[EcoLens] Added ARBackgroundRendererFeature to {rendererAssetPath}");
        }

        private static GameObject CreateOrUpdateBinPrefab(string prefabName, BinType binType, TMP_FontAsset font)
        {
            Color accentColor = BinMetadata.GetColor(binType);
            Material bodyMat = CreateOrUpdateLitMaterial($"{MaterialsFolder}/Mat_{prefabName}.mat", accentColor, 0.35f);
            Material darkTrimMat = CreateOrUpdateLitMaterial($"{MaterialsFolder}/Mat_BinTrimDark.mat", new Color(0.14f, 0.16f, 0.19f, 1f), 0.25f);
            Material stripeMat = CreateOrUpdateLitMaterial($"{MaterialsFolder}/Mat_BinStripeLight.mat", new Color(0.95f, 0.96f, 0.98f, 1f), 0.15f);

            var root = new GameObject(prefabName);
            var visual = root.AddComponent<BinMarkerVisual>();

            var visualRoot = new GameObject("VisualRoot");
            visualRoot.transform.SetParent(root.transform, false);

            // Bin body (compact tabletop proportions)
            var body = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            body.name = "BinBody";
            body.transform.SetParent(visualRoot.transform, false);
            body.transform.localPosition = new Vector3(0f, 0.07f, 0f);
            body.transform.localScale = new Vector3(0.11f, 0.07f, 0.11f);
            DestroyCollider(body);
            body.GetComponent<MeshRenderer>().sharedMaterial = bodyMat;

            // Top rim
            var rim = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            rim.name = "BinRim";
            rim.transform.SetParent(visualRoot.transform, false);
            rim.transform.localPosition = new Vector3(0f, 0.142f, 0f);
            rim.transform.localScale = new Vector3(0.124f, 0.008f, 0.124f);
            DestroyCollider(rim);
            rim.GetComponent<MeshRenderer>().sharedMaterial = darkTrimMat;

            // Inner opening recess
            var opening = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            opening.name = "BinOpening";
            opening.transform.SetParent(visualRoot.transform, false);
            opening.transform.localPosition = new Vector3(0f, 0.146f, 0f);
            opening.transform.localScale = new Vector3(0.092f, 0.005f, 0.092f);
            DestroyCollider(opening);
            opening.GetComponent<MeshRenderer>().sharedMaterial = darkTrimMat;

            // Center identification band
            var band = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            band.name = "BinStripe";
            band.transform.SetParent(visualRoot.transform, false);
            band.transform.localPosition = new Vector3(0f, 0.08f, 0f);
            band.transform.localScale = new Vector3(0.114f, 0.014f, 0.114f);
            DestroyCollider(band);
            band.GetComponent<MeshRenderer>().sharedMaterial = stripeMat;

            // Floating downward pointer
            var pointer = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pointer.name = "PointerDiamond";
            pointer.transform.SetParent(visualRoot.transform, false);
            pointer.transform.localPosition = new Vector3(0f, 0.20f, 0f);
            pointer.transform.localRotation = Quaternion.Euler(45f, 45f, 0f);
            pointer.transform.localScale = new Vector3(0.028f, 0.028f, 0.028f);
            DestroyCollider(pointer);
            pointer.GetComponent<MeshRenderer>().sharedMaterial = bodyMat;

            // World-space billboard label
            var labelRoot = new GameObject("LabelBillboard");
            labelRoot.transform.SetParent(root.transform, false);
            labelRoot.transform.localPosition = new Vector3(0f, 0.275f, 0f);

            var titleGo = new GameObject("TitleLabel");
            titleGo.transform.SetParent(labelRoot.transform, false);
            var titleTmp = titleGo.AddComponent<TextMeshPro>();
            ConfigureWorldTmp(titleTmp, font, BinMetadata.GetDisplayTitle(binType), 0.30f, FontStyles.Bold, accentColor);
            titleTmp.rectTransform.anchoredPosition = new Vector2(0f, 0.028f);

            var subGo = new GameObject("SubtitleLabel");
            subGo.transform.SetParent(labelRoot.transform, false);
            var subTmp = subGo.AddComponent<TextMeshPro>();
            ConfigureWorldTmp(subTmp, font, "Ready", 0.22f, FontStyles.Normal, Color.white);
            subTmp.rectTransform.anchoredPosition = new Vector2(0f, -0.015f);

            var so = new SerializedObject(visual);
            SetObjectRef(so, "titleLabel", titleTmp);
            SetObjectRef(so, "subtitleLabel", subTmp);
            SetObjectRef(so, "animatedVisualRoot", visualRoot.transform);
            SetObjectRef(so, "labelBillboardRoot", labelRoot.transform);
            so.ApplyModifiedPropertiesWithoutUndo();

            string prefabPath = $"{PrefabsFolder}/{prefabName}.prefab";
            GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            UnityEngine.Object.DestroyImmediate(root);
            return savedPrefab;
        }

        private static void BuildARScene(Dictionary<BinType, GameObject> prefabs, TMP_FontAsset font)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Directional Light
            var lightGo = new GameObject("Directional Light");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.15f;
            light.color = new Color(1f, 0.98f, 0.94f, 1f);
            lightGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            // AR Session
            var arSessionGo = new GameObject("AR Session");
            arSessionGo.AddComponent<ARSession>();
            arSessionGo.AddComponent<ARInputManager>();

            // XR Origin + AR Camera
            var xrOriginGo = new GameObject("XR Origin");
            var xrOrigin = xrOriginGo.AddComponent<XROrigin>();
            xrOrigin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Device;

            var arRaycastManager = xrOriginGo.AddComponent<ARRaycastManager>();
            var arPlaneManager = xrOriginGo.AddComponent<ARPlaneManager>();
            arPlaneManager.requestedDetectionMode = PlaneDetectionMode.Horizontal | PlaneDetectionMode.Vertical;

            var cameraOffsetGo = new GameObject("Camera Offset");
            cameraOffsetGo.transform.SetParent(xrOriginGo.transform, false);

            var cameraGo = new GameObject("Main Camera");
            cameraGo.transform.SetParent(cameraOffsetGo.transform, false);
            cameraGo.tag = "MainCamera";

            var camera = cameraGo.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 25f;
            camera.GetUniversalAdditionalCameraData();

            cameraGo.AddComponent<AudioListener>();
            var arCameraManager = cameraGo.AddComponent<ARCameraManager>();
            cameraGo.AddComponent<ARCameraBackground>();

            var trackedPoseDriver = cameraGo.AddComponent<TrackedPoseDriver>();
            var posAction = new InputAction("Position", binding: "<XRHMD>/centerEyePosition", expectedControlType: "Vector3");
            posAction.AddBinding("<HandheldARInputDevice>/devicePosition");
            var rotAction = new InputAction("Rotation", binding: "<XRHMD>/centerEyeRotation", expectedControlType: "Quaternion");
            rotAction.AddBinding("<HandheldARInputDevice>/deviceRotation");
            trackedPoseDriver.positionInput = new InputActionProperty(posAction);
            trackedPoseDriver.rotationInput = new InputActionProperty(rotAction);

            xrOrigin.CameraFloorOffsetObject = cameraOffsetGo;
            xrOrigin.Camera = camera;

            // EventSystem (Input System)
            var eventSystemGo = new GameObject("EventSystem");
            eventSystemGo.AddComponent<EventSystem>();
            var uiInputModule = eventSystemGo.AddComponent<InputSystemUIInputModule>();
            uiInputModule.AssignDefaultActions();

            // Core System Managers
            var systemGo = new GameObject("EcoLensSystem");
            var apiClient = systemGo.AddComponent<ApiClient>();
            var cameraManager = systemGo.AddComponent<CameraManager>();
            var arManager = systemGo.AddComponent<ARManager>();
            var scanManager = systemGo.AddComponent<ScanManager>();

            // Wire CameraManager
            var camSo = new SerializedObject(cameraManager);
            SetObjectRef(camSo, "arCameraManager", arCameraManager);
            SetObjectRef(camSo, "targetCamera", camera);
            camSo.ApplyModifiedPropertiesWithoutUndo();

            // Wire ARManager
            var arSo = new SerializedObject(arManager);
            SetObjectRef(arSo, "arRaycastManager", arRaycastManager);
            SetObjectRef(arSo, "arCamera", camera);
            SetObjectRef(arSo, "blueDryPrefab", prefabs[BinType.BlueDry]);
            SetObjectRef(arSo, "greenWetPrefab", prefabs[BinType.GreenWet]);
            SetObjectRef(arSo, "redHazardousPrefab", prefabs[BinType.RedHazardous]);
            SetObjectRef(arSo, "greyGeneralPrefab", prefabs[BinType.GreyGeneral]);
            SetObjectRef(arSo, "unknownPrefab", prefabs[BinType.Unknown]);
            arSo.ApplyModifiedPropertiesWithoutUndo();

            // Build HUD Canvas & UIManager
            UIManager uiManager = BuildHudCanvas(font);

            // Wire ScanManager
            var scanSo = new SerializedObject(scanManager);
            SetObjectRef(scanSo, "cameraManager", cameraManager);
            SetObjectRef(scanSo, "apiClient", apiClient);
            SetObjectRef(scanSo, "uiManager", uiManager);
            SetObjectRef(scanSo, "arManager", arManager);
            scanSo.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.SaveScene(scene, ScenePath);
        }

        private static UIManager BuildHudCanvas(TMP_FontAsset font)
        {
            var canvasGo = new GameObject("HUD Canvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            canvasGo.AddComponent<GraphicRaycaster>();
            var uiManager = canvasGo.AddComponent<UIManager>();

            // Safe Area Root
            var safeArea = CreateRect("SafeAreaRoot", canvasGo.transform);
            StretchFull(safeArea);
            safeArea.gameObject.AddComponent<SafeAreaFitter>();

            // Top Bar
            var topBar = CreatePanel("TopBar", safeArea, new Color(0.07f, 0.09f, 0.12f, 0.78f));
            AnchorTopStretch(topBar, 24f, 24f, 16f, 110f);

            var appTitle = CreateTmpText("AppTitle", topBar, font, "EcoLens AR", 38f, FontStyles.Bold, Color.white, TextAlignmentOptions.Left);
            AnchorRect(appTitle.rectTransform, new Vector2(0f, 0f), new Vector2(0.5f, 1f), new Vector2(28f, 0f), new Vector2(0f, 0f));

            var locationBadge = CreatePanel("LocationBadge", topBar, new Color(0.16f, 0.20f, 0.26f, 0.95f));
            AnchorRect(locationBadge, new Vector2(0.50f, 0.2f), new Vector2(0.75f, 0.8f), new Vector2(8f, 0f), new Vector2(-8f, 0f));
            var locationText = CreateTmpText("LocationText", locationBadge, font, "Bengaluru", 24f, FontStyles.Bold, new Color(0.78f, 0.92f, 0.86f, 1f), TextAlignmentOptions.Center);
            StretchFull(locationText.rectTransform);

            var settingsBtn = CreateButton("SettingsButton", topBar, font, "Server", 25f, new Color(0.19f, 0.25f, 0.33f, 1f), Color.white);
            AnchorRect(settingsBtn.GetComponent<RectTransform>(), new Vector2(0.76f, 0.18f), new Vector2(1f, 0.82f), new Vector2(8f, 0f), new Vector2(-20f, 0f));

            // Collapsible Settings Panel
            var settingsPanel = CreatePanel("SettingsPanel", safeArea, new Color(0.08f, 0.10f, 0.14f, 0.94f));
            AnchorTopStretch(settingsPanel, 24f, 24f, 140f, 260f);

            var settingsTitle = CreateTmpText("SettingsTitle", settingsPanel, font, "Flask Server URL (Local Wi-Fi)", 26f, FontStyles.Bold, Color.white, TextAlignmentOptions.Left);
            AnchorTopStretch(settingsTitle.rectTransform, 24f, 24f, 16f, 40f);

            var urlInput = CreateInputField("ServerUrlInput", settingsPanel, font, "http://192.168.x.x:5001");
            AnchorTopStretch(urlInput.GetComponent<RectTransform>(), 24f, 24f, 64f, 76f);

            var saveUrlBtn = CreateButton("SaveUrlButton", settingsPanel, font, "Save URL", 26f, new Color(0.13f, 0.58f, 0.45f, 1f), Color.white);
            AnchorRect(saveUrlBtn.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(0.48f, 1f), new Vector2(24f, -206f), new Vector2(-8f, -152f));

            var testHealthBtn = CreateButton("TestHealthButton", settingsPanel, font, "Test /health", 26f, new Color(0.22f, 0.34f, 0.52f, 1f), Color.white);
            AnchorRect(testHealthBtn.GetComponent<RectTransform>(), new Vector2(0.52f, 1f), new Vector2(1f, 1f), new Vector2(8f, -206f), new Vector2(-24f, -152f));

            var healthStatusText = CreateTmpText("HealthStatusText", settingsPanel, font, "Checking server...", 22f, FontStyles.Normal, new Color(0.8f, 0.85f, 0.9f, 1f), TextAlignmentOptions.Left);
            AnchorTopStretch(healthStatusText.rectTransform, 24f, 24f, 214f, 38f);

            // Center Reticle (clean transparent container with subtle '+' crosshair)
            var reticle = CreatePanel("ReticleOverlay", safeArea, new Color(1f, 1f, 1f, 0f));
            AnchorCenter(reticle, new Vector2(140f, 140f));
            var reticleLabel = CreateTmpText("ReticleCross", reticle, font, "+", 60f, FontStyles.Normal, new Color(1f, 1f, 1f, 0.80f), TextAlignmentOptions.Center);
            StretchFull(reticleLabel.rectTransform);

            // Loading Banner
            var loadingBanner = CreatePanel("LoadingBanner", safeArea, new Color(0.08f, 0.11f, 0.15f, 0.90f));
            AnchorCenter(loadingBanner, new Vector2(680f, 90f));
            var loadingText = CreateTmpText("LoadingText", loadingBanner, font, "Analyzing waste item...", 28f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            StretchFull(loadingText.rectTransform);

            // Error Banner
            var errorBanner = CreatePanel("ErrorBanner", safeArea, new Color(0.68f, 0.16f, 0.18f, 0.95f));
            AnchorTopStretch(errorBanner, 24f, 24f, 140f, 150f);
            var errorText = CreateTmpText("ErrorText", errorBanner, font, "Error message", 25f, FontStyles.Normal, Color.white, TextAlignmentOptions.Left);
            AnchorRect(errorText.rectTransform, new Vector2(0f, 0f), new Vector2(0.78f, 1f), new Vector2(22f, 12f), new Vector2(-8f, -12f));
            var dismissBtn = CreateButton("DismissErrorButton", errorBanner, font, "OK", 25f, new Color(0.45f, 0.10f, 0.12f, 1f), Color.white);
            AnchorRect(dismissBtn.GetComponent<RectTransform>(), new Vector2(0.80f, 0.22f), new Vector2(1f, 0.78f), new Vector2(4f, 0f), new Vector2(-18f, 0f));

            // Bottom Action Bar
            var bottomBar = CreateRect("BottomBar", safeArea);
            AnchorBottomStretch(bottomBar, 28f, 28f, 24f, 120f);

            var scanBtn = CreateButton("ScanButton", bottomBar, font, "Scan Waste", 34f, new Color(0.13f, 0.62f, 0.46f, 1f), Color.white);
            AnchorRect(scanBtn.GetComponent<RectTransform>(), new Vector2(0.04f, 0f), new Vector2(0.72f, 1f), Vector2.zero, Vector2.zero);

            var clearBtn = CreateButton("ClearButton", bottomBar, font, "Clear", 26f, new Color(0.22f, 0.25f, 0.30f, 0.95f), Color.white);
            AnchorRect(clearBtn.GetComponent<RectTransform>(), new Vector2(0.75f, 0.08f), new Vector2(0.98f, 0.92f), Vector2.zero, Vector2.zero);

            // Result Card (above BottomBar, auto-sizes vertically via ContentSizeFitter)
            var resultCard = CreatePanel("ResultCard", safeArea, new Color(0.07f, 0.09f, 0.13f, 0.92f));
            resultCard.pivot = new Vector2(0.5f, 0f);
            AnchorBottomStretch(resultCard, 24f, 24f, 162f, 480f);

            var cardFitter = resultCard.gameObject.AddComponent<ContentSizeFitter>();
            cardFitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            cardFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var cardLayout = resultCard.gameObject.AddComponent<VerticalLayoutGroup>();
            cardLayout.padding = new RectOffset(28, 28, 24, 24);
            cardLayout.spacing = 14f;
            cardLayout.childControlWidth = true;
            cardLayout.childControlHeight = false;
            cardLayout.childForceExpandWidth = true;
            cardLayout.childForceExpandHeight = false;

            var binBadge = CreatePanel("BinBadge", resultCard, BinMetadata.GetColor(BinType.BlueDry));
            AddLayoutElement(binBadge.gameObject, 56f);
            var binBadgeText = CreateTmpText("BinBadgeText", binBadge, font, "Blue Bin (Dry Waste)", 28f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            StretchFull(binBadgeText.rectTransform);

            var objectTitleText = CreateTmpText("ObjectTitle", resultCard, font, "Bottle (96% confidence)", 34f, FontStyles.Bold, Color.white, TextAlignmentOptions.Left);
            AddLayoutElement(objectTitleText.gameObject, 44f);

            var conditionSummaryText = CreateTmpText("ConditionSummary", resultCard, font, "Condition: Unknown · Action: Recycle", 24f, FontStyles.Bold, new Color(0.75f, 0.82f, 0.90f, 1f), TextAlignmentOptions.Left);
            AddLayoutElement(conditionSummaryText.gameObject, 34f);

            var instructionText = CreateTmpText("InstructionText", resultCard, font, "Instruction goes here.", 27f, FontStyles.Normal, new Color(0.94f, 0.96f, 0.98f, 1f), TextAlignmentOptions.Left);
            instructionText.gameObject.AddComponent<LayoutElement>().minHeight = 64f;

            var warningContainer = CreatePanel("WarningContainer", resultCard, new Color(0.78f, 0.44f, 0.09f, 0.92f));
            AddLayoutElement(warningContainer.gameObject, 92f);
            var warningText = CreateTmpText("WarningText", warningContainer, font, "Warning text", 24f, FontStyles.Bold, Color.white, TextAlignmentOptions.Left);
            StretchFullWithPadding(warningText.rectTransform, 16f, 8f);

            var conditionSection = CreateRect("ConditionSection", resultCard);
            AddLayoutElement(conditionSection.gameObject, 90f);
            var condSectionLayout = conditionSection.gameObject.AddComponent<VerticalLayoutGroup>();
            condSectionLayout.spacing = 8f;
            condSectionLayout.childControlWidth = true;
            condSectionLayout.childControlHeight = false;
            condSectionLayout.childForceExpandWidth = true;

            var condHeader = CreateTmpText("ConditionPrompt", conditionSection, font, "Refine Condition:", 22f, FontStyles.Bold, new Color(0.72f, 0.78f, 0.85f, 1f), TextAlignmentOptions.Left);
            AddLayoutElement(condHeader.gameObject, 28f);

            var chipsContainer = CreateRect("ChipsContainer", conditionSection);
            AddLayoutElement(chipsContainer.gameObject, 54f);
            var chipsLayout = chipsContainer.gameObject.AddComponent<HorizontalLayoutGroup>();
            chipsLayout.spacing = 12f;
            chipsLayout.childControlWidth = true;
            chipsLayout.childControlHeight = true;
            chipsLayout.childForceExpandWidth = true;
            chipsLayout.childForceExpandHeight = true;

            var chipTemplate = CreateButton("ConditionChipTemplate", chipsContainer, font, "Empty", 24f, new Color(0.20f, 0.23f, 0.28f, 0.95f), Color.white);

            var arHintText = CreateTmpText("ARPlacementHint", resultCard, font, "AR bin placed.", 20f, FontStyles.Italic, new Color(0.62f, 0.70f, 0.78f, 1f), TextAlignmentOptions.Left);
            AddLayoutElement(arHintText.gameObject, 28f);

            // Wire UIManager SerializeFields
            var uiSo = new SerializedObject(uiManager);
            SetObjectRef(uiSo, "locationText", locationText);
            SetObjectRef(uiSo, "settingsToggleButton", settingsBtn);
            SetObjectRef(uiSo, "settingsPanel", settingsPanel.gameObject);
            SetObjectRef(uiSo, "serverUrlInput", urlInput);
            SetObjectRef(uiSo, "saveServerUrlButton", saveUrlBtn);
            SetObjectRef(uiSo, "testHealthButton", testHealthBtn);
            SetObjectRef(uiSo, "healthStatusText", healthStatusText);

            SetObjectRef(uiSo, "reticleOverlay", reticle.gameObject);
            SetObjectRef(uiSo, "scanButton", scanBtn);
            SetObjectRef(uiSo, "scanButtonLabel", scanBtn.GetComponentInChildren<TMP_Text>());
            SetObjectRef(uiSo, "clearButton", clearBtn);
            SetObjectRef(uiSo, "loadingBanner", loadingBanner.gameObject);
            SetObjectRef(uiSo, "loadingBannerText", loadingText);

            SetObjectRef(uiSo, "errorBanner", errorBanner.gameObject);
            SetObjectRef(uiSo, "errorBannerText", errorText);
            SetObjectRef(uiSo, "dismissErrorButton", dismissBtn);

            SetObjectRef(uiSo, "resultCard", resultCard.gameObject);
            SetObjectRef(uiSo, "binBadgeBackground", binBadge.GetComponent<Image>());
            SetObjectRef(uiSo, "binBadgeText", binBadgeText);
            SetObjectRef(uiSo, "objectTitleText", objectTitleText);
            SetObjectRef(uiSo, "conditionSummaryText", conditionSummaryText);
            SetObjectRef(uiSo, "instructionText", instructionText);
            SetObjectRef(uiSo, "warningContainer", warningContainer.gameObject);
            SetObjectRef(uiSo, "warningText", warningText);
            SetObjectRef(uiSo, "arPlacementHintText", arHintText);

            SetObjectRef(uiSo, "conditionSection", conditionSection.gameObject);
            SetObjectRef(uiSo, "conditionChipsContainer", chipsContainer);
            SetObjectRef(uiSo, "conditionChipTemplate", chipTemplate);
            uiSo.ApplyModifiedPropertiesWithoutUndo();

            return uiManager;
        }

        private static void UpdateBuildSettings(string scenePath)
        {
            var scenes = new List<EditorBuildSettingsScene>
            {
                new EditorBuildSettingsScene(scenePath, true)
            };

            foreach (var existing in EditorBuildSettings.scenes)
            {
                if (!string.Equals(existing.path, scenePath, StringComparison.OrdinalIgnoreCase))
                {
                    scenes.Add(new EditorBuildSettingsScene(existing.path, false));
                }
            }

            EditorBuildSettings.scenes = scenes.ToArray();
        }

        private static Material CreateOrUpdateLitMaterial(string assetPath, Color color, float smoothness)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (mat == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, assetPath);
            }

            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static TMP_FontAsset LoadDefaultFont()
        {
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(InterFontPath);
            return font != null ? font : TMP_Settings.defaultFontAsset;
        }

        private static void ConfigureWorldTmp(
            TextMeshPro tmp,
            TMP_FontAsset font,
            string text,
            float fontSize,
            FontStyles style,
            Color color)
        {
            if (font != null) tmp.font = font;
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.fontStyle = style;
            tmp.color = color;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.rectTransform.sizeDelta = new Vector2(0.75f, 0.14f);
        }

        private static RectTransform CreateRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go.GetComponent<RectTransform>();
        }

        private static RectTransform CreatePanel(string name, Transform parent, Color color)
        {
            var rect = CreateRect(name, parent);
            var img = rect.gameObject.AddComponent<Image>();
            img.color = color;
            return rect;
        }

        private static TMP_Text CreateTmpText(
            string name,
            Transform parent,
            TMP_FontAsset font,
            string text,
            float fontSize,
            FontStyles style,
            Color color,
            TextAlignmentOptions alignment)
        {
            var rect = CreateRect(name, parent);
            var tmp = rect.gameObject.AddComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.fontStyle = style;
            tmp.color = color;
            tmp.alignment = alignment;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            return tmp;
        }

        private static Button CreateButton(
            string name,
            Transform parent,
            TMP_FontAsset font,
            string label,
            float fontSize,
            Color bgColor,
            Color textColor)
        {
            var rect = CreatePanel(name, parent, bgColor);
            var btn = rect.gameObject.AddComponent<Button>();
            var tmp = CreateTmpText("Label", rect, font, label, fontSize, FontStyles.Bold, textColor, TextAlignmentOptions.Center);
            StretchFull(tmp.rectTransform);
            return btn;
        }

        private static TMP_InputField CreateInputField(string name, Transform parent, TMP_FontAsset font, string placeholderText)
        {
            var root = CreatePanel(name, parent, new Color(0.15f, 0.18f, 0.23f, 1f));
            var input = root.gameObject.AddComponent<TMP_InputField>();

            var textArea = CreateRect("Text Area", root);
            StretchFullWithPadding(textArea, 18f, 10f);
            textArea.gameObject.AddComponent<RectMask2D>();

            var placeholder = CreateTmpText("Placeholder", textArea, font, placeholderText, 26f, FontStyles.Italic, new Color(0.55f, 0.60f, 0.68f, 1f), TextAlignmentOptions.Left);
            StretchFull(placeholder.rectTransform);

            var text = CreateTmpText("Text", textArea, font, string.Empty, 26f, FontStyles.Normal, Color.white, TextAlignmentOptions.Left);
            StretchFull(text.rectTransform);

            input.textViewport = textArea;
            input.textComponent = text;
            input.placeholder = placeholder;
            input.fontAsset = font;
            return input;
        }

        private static void AddLayoutElement(GameObject go, float preferredHeight)
        {
            var le = go.AddComponent<LayoutElement>();
            le.preferredHeight = preferredHeight;
        }

        private static void StretchFull(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static void StretchFullWithPadding(RectTransform rect, float horizontal, float vertical)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(horizontal, vertical);
            rect.offsetMax = new Vector2(-horizontal, -vertical);
        }

        private static void AnchorRect(RectTransform rect, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax)
        {
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
        }

        private static void AnchorTopStretch(RectTransform rect, float left, float right, float topOffset, float height)
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.offsetMin = new Vector2(left, -(topOffset + height));
            rect.offsetMax = new Vector2(-right, -topOffset);
        }

        private static void AnchorBottomStretch(RectTransform rect, float left, float right, float bottomOffset, float height)
        {
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(1f, 0f);
            rect.offsetMin = new Vector2(left, bottomOffset);
            rect.offsetMax = new Vector2(-right, bottomOffset + height);
        }

        private static void AnchorCenter(RectTransform rect, Vector2 size)
        {
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = size;
            rect.anchoredPosition = Vector2.zero;
        }

        private static void DestroyCollider(GameObject go)
        {
            var col = go.GetComponent<Collider>();
            if (col != null) UnityEngine.Object.DestroyImmediate(col);
        }

        private static void SetObjectRef(SerializedObject so, string propName, UnityEngine.Object value)
        {
            SerializedProperty prop = so.FindProperty(propName);
            if (prop != null)
            {
                prop.objectReferenceValue = value;
            }
            else
            {
                Debug.LogWarning($"[EcoLens] Property '{propName}' not found on {so.targetObject.GetType().Name}");
            }
        }

        private static void EnsureFolder(string folderPath)
        {
            if (AssetDatabase.IsValidFolder(folderPath)) return;
            int idx = folderPath.LastIndexOf('/');
            string parent = folderPath.Substring(0, idx);
            string child = folderPath.Substring(idx + 1);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, child);
        }
    }
}
