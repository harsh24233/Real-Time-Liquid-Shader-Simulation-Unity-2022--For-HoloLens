#if UNITY_EDITOR
using System.IO;
using Microsoft.MixedReality.GraphicsTools;
using MixedReality.Toolkit.SpatialManipulation;
using MixedReality.Toolkit.UX;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

/// <summary>
/// Builds and configures the MRTK3 In-World (World-Space) HoloLens 2 Liquid Simulation UI panel,
/// ensures an EventSystem with XRUIInputModule exists, and migrates ShowcaseCameraController
/// onto an active ShowcaseController object so it stays active when the old desktop camera is disabled.
/// </summary>
public static class HoloLensWorldUISetup
{
    private const string MENU_PATH = "HoloLens/4. Setup In-World HoloLens UI in Scene";
    private const string SCENE_PATH = "Assets/Scenes/SampleScene.unity";
    private const string PREFAB_OUT_PATH = "Assets/Prefabs/HoloLens_WorldUI_Panel.prefab";

    private const string ACTION_BUTTON_PREFAB = "Packages/org.mixedrealitytoolkit.uxcomponents/Button/Prefabs/Action Button.prefab";
    private const string CANVAS_SLIDER_PREFAB = "Packages/org.mixedrealitytoolkit.uxcomponents/Slider/CanvasSlider.prefab";
    private const string BACKPLATE_R16_PREFAB = "Packages/org.mixedrealitytoolkit.uxcomponents/Button/Prefabs/UIPanelBackplate_R16.prefab";
    private const string SELAWIK_BOLD_FONT = "Packages/org.mixedrealitytoolkit.standardassets/Fonts/Selawik-Bold-MRTKIcons SDF.asset";
    private const string SELAWIK_SEMIBOLD_FONT = "Packages/org.mixedrealitytoolkit.standardassets/Fonts/Selawik-Semibold-MRTKIcons SDF.asset";
    private const string SELAWIK_REGULAR_FONT = "Packages/org.mixedrealitytoolkit.standardassets/Fonts/Selawik-Regular-MRTKIcons SDF.asset";

    private const float PANEL_WIDTH = 540f;
    private const float PANEL_HEIGHT = 435f;

    [MenuItem(MENU_PATH, false, 4)]
    public static void SetupInWorldUIInActiveScene()
    {
        BuildInWorldUI(interactiveDialogs: true);
    }

    /// <summary>
    /// Batchmode entry point (-executeMethod HoloLensWorldUISetup.BuildInWorldUIForBatchmode).
    /// </summary>
    public static void BuildInWorldUIForBatchmode()
    {
        if (File.Exists(SCENE_PATH))
        {
            EditorSceneManager.OpenScene(SCENE_PATH, OpenSceneMode.Single);
        }
        BuildInWorldUI(interactiveDialogs: false);
    }

    public static void BuildInWorldUI(bool interactiveDialogs)
    {
        // 1. Ensure EventSystem + XRUIInputModule
        EnsureXREventSystem();

        // 2. Ensure ShowcaseCameraController is on an active GameObject
        ShowcaseCameraController showcaseCtrl = EnsureActiveShowcaseController();

        // 3. Load MRTK3 UX prefabs & Selawik fonts
        GameObject actionBtnPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ACTION_BUTTON_PREFAB);
        GameObject sliderPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CANVAS_SLIDER_PREFAB);
        GameObject backplatePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BACKPLATE_R16_PREFAB);

        TMP_FontAsset fontBold = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(SELAWIK_BOLD_FONT);
        TMP_FontAsset fontSemi = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(SELAWIK_SEMIBOLD_FONT);
        TMP_FontAsset fontReg = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(SELAWIK_REGULAR_FONT);

        if (actionBtnPrefab == null || sliderPrefab == null || backplatePrefab == null)
        {
            string err = "[HoloLensWorldUISetup] Missing MRTK3 UX prefabs in Packages/org.mixedrealitytoolkit.uxcomponents!";
            Debug.LogError(err);
            if (interactiveDialogs) EditorUtility.DisplayDialog("Missing MRTK3 Prefabs", err, "OK");
            return;
        }

        // 4. Remove existing panel if re-running so setup is cleanly idempotent
        GameObject existingPanel = GameObject.Find("HoloLens_WorldUI_Panel");
        if (existingPanel != null)
        {
            Object.DestroyImmediate(existingPanel);
        }

        // 5. Build root World-Space Canvas Panel
        GameObject panelRoot = new GameObject("HoloLens_WorldUI_Panel");
        panelRoot.layer = 5; // UI layer
        Undo.RegisterCreatedObjectUndo(panelRoot, "Create HoloLens World UI Panel");

        RectTransform rootRect = panelRoot.AddComponent<RectTransform>();
        rootRect.sizeDelta = new Vector2(PANEL_WIDTH, PANEL_HEIGHT);
        rootRect.localScale = new Vector3(0.001f, 0.001f, 0.001f); // 1 unit = 1 mm -> 0.54m x 0.435m
        rootRect.position = new Vector3(0f, 2.15f, -3.90f);
        rootRect.rotation = Quaternion.Euler(10f, 0f, 0f);

        Canvas canvas = panelRoot.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1
            | AdditionalCanvasShaderChannels.Normal
            | AdditionalCanvasShaderChannels.Tangent;

        panelRoot.AddComponent<TrackedDeviceGraphicRaycaster>();

        // Spatial Follow Solver (disabled by default; toggled via Follow button)
        SolverHandler solverHandler = panelRoot.AddComponent<SolverHandler>();
        solverHandler.TrackedTargetType = TrackedObjectType.Head;

        RadialView radialView = panelRoot.AddComponent<RadialView>();
        radialView.ReferenceDirection = RadialViewReferenceDirection.FacingWorldUp;
        radialView.MinDistance = 0.68f;
        radialView.MaxDistance = 0.95f;
        radialView.MinViewDegrees = 0f;
        radialView.MaxViewDegrees = 25f;
        radialView.enabled = false;

        // Manipulation support (grab top bar to move & place panel anywhere in 3D space)
        ConstraintManager constraintMgr = panelRoot.AddComponent<ConstraintManager>();
        FaceUserConstraint faceUser = panelRoot.AddComponent<FaceUserConstraint>();
        faceUser.FaceAway = true;
        faceUser.GravityAlign = false;
        ObjectManipulator panelManipulator = panelRoot.AddComponent<ObjectManipulator>();
        //panelManipulator.AllowFarManipulation = true;

        HoloLensWorldUIController uiCtrl = panelRoot.AddComponent<HoloLensWorldUIController>();

        // 6. Backplate (MRTK3 Rounded Glass Backplate)
        GameObject backplateObj = PrefabUtility.InstantiatePrefab(backplatePrefab, panelRoot.transform) as GameObject;
        backplateObj.name = "PanelBackplate";
        RectTransform bpRect = backplateObj.GetComponent<RectTransform>();
        bpRect.anchorMin = Vector2.zero;
        bpRect.anchorMax = Vector2.one;
        bpRect.offsetMin = Vector2.zero;
        bpRect.offsetMax = Vector2.zero;
        bpRect.localPosition = new Vector3(0f, 0f, 4f);
        var bpRounded = backplateObj.GetComponent<CanvasElementRoundedRect>();
        if (bpRounded != null)
        {
            bpRounded.color = new Color(0.05f, 0.08f, 0.14f, 0.92f);
            bpRounded.raycastTarget = false;
        }

        // 7. Top Grab / Manipulation Bar
        GameObject grabBar = new GameObject("ManipulationBar");
        grabBar.layer = 5;
        grabBar.transform.SetParent(panelRoot.transform, false);
        RectTransform grabRect = grabBar.AddComponent<RectTransform>();
        grabRect.anchorMin = new Vector2(0f, 1f);
        grabRect.anchorMax = new Vector2(1f, 1f);
        grabRect.pivot = new Vector2(0.5f, 1f);
        grabRect.anchoredPosition = new Vector2(0f, -4f);
        grabRect.sizeDelta = new Vector2(-16f, 22f);

        Image grabImg = grabBar.AddComponent<Image>();
        grabImg.color = new Color(0.14f, 0.38f, 0.64f, 0.90f);
        grabImg.raycastTarget = true;

        BoxCollider grabCollider = grabBar.AddComponent<BoxCollider>();
        grabCollider.size = new Vector3(PANEL_WIDTH - 16f, 22f, 14f);
        grabCollider.center = new Vector3(0f, -11f, 0f);
        grabBar.AddComponent<UGUIInputAdapterDraggable>();

        panelManipulator.colliders.Clear();
        panelManipulator.colliders.Add(grabCollider);

        TMP_Text grabLabel = CreateTMP(grabBar.transform, "GrabBarLabel", "GRAB HERE TO MOVE  |  HOLOLENS LIQUID SIMULATION",
            fontBold ?? fontSemi, 6.5f, new Color(0.85f, 0.94f, 1f, 0.95f), TextAlignmentOptions.Center);
        StretchFill(grabLabel.rectTransform, 6f, 0f, 6f, 0f);

        // 8. Main Content Vertical Stack
        GameObject contentRoot = new GameObject("ContentRoot");
        contentRoot.layer = 5;
        contentRoot.transform.SetParent(panelRoot.transform, false);
        RectTransform contentRect = contentRoot.AddComponent<RectTransform>();
        StretchFill(contentRect, 14f, 12f, 14f, 30f);

        VerticalLayoutGroup rootVLayout = contentRoot.AddComponent<VerticalLayoutGroup>();
        rootVLayout.spacing = 6f;
        rootVLayout.childAlignment = TextAnchor.UpperCenter;
        rootVLayout.childControlWidth = true;
        rootVLayout.childControlHeight = true;
        rootVLayout.childForceExpandWidth = true;
        rootVLayout.childForceExpandHeight = false;

        // --- Row 1: Header Bar ---
        GameObject headerRow = CreateRow(contentRoot.transform, "HeaderRow", 32f, 6f);
        TMP_Text headerTitle = CreateTMP(headerRow.transform, "HeaderTitle", "LIQUID CONTROL",
            fontBold ?? fontSemi, 10f, new Color(0.48f, 0.86f, 1f), TextAlignmentOptions.MidlineLeft);
        SetLayoutElement(headerTitle.gameObject, minW: 160f, prefW: 210f, minH: 30f, prefH: 30f, flexW: 1f);

        var (followBtn, followTxt) = CreateMRTKButton(headerRow.transform, actionBtnPrefab, fontSemi, "FollowButton", "Follow: OFF", 98f, 30f, 7.2f);
        var (recenterBtn, _) = CreateMRTKButton(headerRow.transform, actionBtnPrefab, fontSemi, "RecenterButton", "Recenter", 88f, 30f, 7.2f);
        var (collapseBtn, collapseTxt) = CreateMRTKButton(headerRow.transform, actionBtnPrefab, fontSemi, "CollapseButton", "Compact", 84f, 30f, 7.2f);

        // --- Row 2: Vessel Selector & Telemetry Card ---
        GameObject infoCard = new GameObject("VesselInfoCard");
        infoCard.layer = 5;
        infoCard.transform.SetParent(contentRoot.transform, false);
        infoCard.AddComponent<RectTransform>();
        SetLayoutElement(infoCard, prefH: 76f, minH: 76f);
        Image cardBg = infoCard.AddComponent<Image>();
        cardBg.color = new Color(0.08f, 0.13f, 0.21f, 0.88f);
        cardBg.raycastTarget = false;

        VerticalLayoutGroup cardVLayout = infoCard.AddComponent<VerticalLayoutGroup>();
        cardVLayout.padding = new RectOffset(8, 8, 5, 5);
        cardVLayout.spacing = 3f;
        cardVLayout.childControlWidth = true;
        cardVLayout.childControlHeight = true;
        cardVLayout.childForceExpandWidth = true;
        cardVLayout.childForceExpandHeight = false;

        GameObject selectorRow = CreateRow(infoCard.transform, "SelectorRow", 34f, 8f);
        var (prevBtn, _) = CreateMRTKButton(selectorRow.transform, actionBtnPrefab, fontBold ?? fontSemi, "PrevVesselBtn", "< PREV", 84f, 32f, 7.5f);

        GameObject titleBox = new GameObject("TitleBox");
        titleBox.layer = 5;
        titleBox.transform.SetParent(selectorRow.transform, false);
        titleBox.AddComponent<RectTransform>();
        SetLayoutElement(titleBox, minW: 200f, prefW: 300f, minH: 34f, prefH: 34f, flexW: 1f);
        VerticalLayoutGroup titleVLayout = titleBox.AddComponent<VerticalLayoutGroup>();
        titleVLayout.childControlWidth = true;
        titleVLayout.childControlHeight = true;
        titleVLayout.childForceExpandWidth = true;
        titleVLayout.childForceExpandHeight = false;

        TMP_Text vesselTitleTxt = CreateTMP(titleBox.transform, "VesselTitleText", "[1/32] Vessel Name",
            fontBold ?? fontSemi, 9.5f, Color.white, TextAlignmentOptions.Center);
        SetLayoutElement(vesselTitleTxt.gameObject, prefH: 18f);

        TMP_Text vesselSubTxt = CreateTMP(titleBox.transform, "VesselSubText", "Fluid  |  INTACT  |  Fill: 80%",
            fontSemi ?? fontReg, 7.5f, new Color(0.70f, 0.90f, 1f), TextAlignmentOptions.Center);
        SetLayoutElement(vesselSubTxt.gameObject, prefH: 15f);

        var (nextBtn, _) = CreateMRTKButton(selectorRow.transform, actionBtnPrefab, fontBold ?? fontSemi, "NextVesselBtn", "NEXT >", 84f, 32f, 7.5f);

        TMP_Text telemetryTxt = CreateTMP(infoCard.transform, "TelemetryText", "Density: -- kg/m3  |  Viscosity: -- Pa.s",
            fontReg ?? fontSemi, 7.2f, new Color(0.84f, 0.89f, 0.96f), TextAlignmentOptions.Center);
        SetLayoutElement(telemetryTxt.gameObject, prefH: 28f);

        // --- Full Controls Container (Collapsible) ---
        GameObject fullContainer = new GameObject("FullControlsContainer");
        fullContainer.layer = 5;
        fullContainer.transform.SetParent(contentRoot.transform, false);
        fullContainer.AddComponent<RectTransform>();
        SetLayoutElement(fullContainer, prefH: 266f, minH: 266f);
        VerticalLayoutGroup fullVLayout = fullContainer.AddComponent<VerticalLayoutGroup>();
        fullVLayout.spacing = 6f;
        fullVLayout.childControlWidth = true;
        fullVLayout.childControlHeight = true;
        fullVLayout.childForceExpandWidth = true;
        fullVLayout.childForceExpandHeight = false;

        // --- Row 3: Primary Crack / Slosh All / Reset All ---
        GameObject primaryRow = CreateRow(fullContainer.transform, "PrimaryActionRow", 38f, 6f);
        var (crackBtn, crackTxt) = CreateMRTKButton(primaryRow.transform, actionBtnPrefab, fontBold ?? fontSemi,
            "CrackRestoreButton", "BREAK & SHATTER VESSEL", 316f, 36f, 8.5f);
        Graphic crackBackplate = FindBackplateGraphic(crackBtn.transform);
        if (crackBackplate != null) crackBackplate.color = new Color(0.75f, 0.18f, 0.16f, 0.92f);

        var (sloshAllBtn, _) = CreateMRTKButton(primaryRow.transform, actionBtnPrefab, fontSemi, "SloshAllBtn", "Slosh All", 92f, 36f, 7.5f);
        var (resetAllBtn, _) = CreateMRTKButton(primaryRow.transform, actionBtnPrefab, fontSemi, "ResetAllBtn", "Reset All", 92f, 36f, 7.5f);

        // --- Row 4: Fill Slider & Auto Cycle ---
        GameObject sliderRow = CreateRow(fullContainer.transform, "FillSliderRow", 32f, 8f);
        TMP_Text sliderValTxt = CreateTMP(sliderRow.transform, "SliderValueText", "Fill: 100%",
            fontSemi ?? fontReg, 8.2f, Color.white, TextAlignmentOptions.MidlineLeft);
        SetLayoutElement(sliderValTxt.gameObject, minW: 82f, prefW: 82f, prefH: 30f);

        MixedReality.Toolkit.UX.Slider fillSlider = CreateMRTKSlider(sliderRow.transform, sliderPrefab, "FillSlider", 322f, 26f);
        var (autoCycleBtn, autoCycleTxt) = CreateMRTKButton(sliderRow.transform, actionBtnPrefab, fontSemi, "AutoCycleBtn", "Auto: OFF", 92f, 30f, 7.2f);

        // --- Row 5: Quick Fill Presets ---
        GameObject quickFillRow = CreateRow(fullContainer.transform, "QuickFillRow", 32f, 6f);
        var (fill0Btn, _) = CreateMRTKButton(quickFillRow.transform, actionBtnPrefab, fontSemi, "Fill0Btn", "0% Empty", 98f, 30f, 7.2f);
        var (fill25Btn, _) = CreateMRTKButton(quickFillRow.transform, actionBtnPrefab, fontSemi, "Fill25Btn", "25%", 98f, 30f, 7.5f);
        var (fill50Btn, _) = CreateMRTKButton(quickFillRow.transform, actionBtnPrefab, fontSemi, "Fill50Btn", "50% Peak", 98f, 30f, 7.2f);
        var (fill75Btn, _) = CreateMRTKButton(quickFillRow.transform, actionBtnPrefab, fontSemi, "Fill75Btn", "75%", 98f, 30f, 7.5f);
        var (fill100Btn, _) = CreateMRTKButton(quickFillRow.transform, actionBtnPrefab, fontSemi, "Fill100Btn", "100% Full", 98f, 30f, 7.2f);

        // --- Row 6: Fluid Presets (7 adaptive slots) ---
        TMP_Text fluidHdr = CreateTMP(fullContainer.transform, "FluidPresetHeader", "FLUID PRESETS",
            fontSemi ?? fontReg, 6.6f, new Color(0.65f, 0.85f, 1f), TextAlignmentOptions.MidlineLeft);
        SetLayoutElement(fluidHdr.gameObject, prefH: 13f);

        GameObject fluidRow = CreateRow(fullContainer.transform, "FluidPresetRow", 32f, 4f);
        string[] defaultFluidNames = { "Petrol", "Mercury", "MotorOil", "Coolant", "CryoGas", "TreeSap", "MazeGel" };
        PressableButton[] fluidBtns = new PressableButton[7];
        TMP_Text[] fluidLbls = new TMP_Text[7];
        for (int i = 0; i < 7; i++)
        {
            var (fb, fl) = CreateMRTKButton(fluidRow.transform, actionBtnPrefab, fontSemi, $"FluidBtn_{i}", defaultFluidNames[i], 69f, 30f, 6.4f);
            fluidBtns[i] = fb;
            fluidLbls[i] = fl;
        }

        // --- Row 7: Orientation & Vessel Actions ---
        GameObject transformRow = CreateRow(fullContainer.transform, "TransformRow", 32f, 5f);
        var (sloshSelBtn, _) = CreateMRTKButton(transformRow.transform, actionBtnPrefab, fontSemi, "SloshBtn", "Slosh", 81f, 30f, 7.2f);
        var (tiltNegBtn, _) = CreateMRTKButton(transformRow.transform, actionBtnPrefab, fontSemi, "TiltNegBtn", "Tilt -15", 81f, 30f, 7.0f);
        var (tiltPosBtn, _) = CreateMRTKButton(transformRow.transform, actionBtnPrefab, fontSemi, "TiltPosBtn", "Tilt +15", 81f, 30f, 7.0f);
        var (levelBtn, _) = CreateMRTKButton(transformRow.transform, actionBtnPrefab, fontSemi, "LevelBtn", "Level 0", 81f, 30f, 7.0f);
        var (invertBtn, _) = CreateMRTKButton(transformRow.transform, actionBtnPrefab, fontSemi, "InvertBtn", "Invert 180", 81f, 30f, 6.8f);
        var (resetVesselBtn, _) = CreateMRTKButton(transformRow.transform, actionBtnPrefab, fontSemi, "ResetVesselBtn", "Reset", 81f, 30f, 7.2f);

        // --- Row 8: Showcase Line Viewpoints ---
        TMP_Text viewHdr = CreateTMP(fullContainer.transform, "ViewpointHeader", "SHOWCASE VIEWPOINTS",
            fontSemi ?? fontReg, 6.6f, new Color(0.65f, 0.85f, 1f), TextAlignmentOptions.MidlineLeft);
        SetLayoutElement(viewHdr.gameObject, prefH: 13f);

        GameObject viewRow = CreateRow(fullContainer.transform, "ViewpointsRow", 32f, 5f);
        var (viewW10Btn, _) = CreateMRTKButton(viewRow.transform, actionBtnPrefab, fontSemi, "ViewWeek10Btn", "Week 10", 81f, 30f, 7.0f);
        var (viewW9Btn, _) = CreateMRTKButton(viewRow.transform, actionBtnPrefab, fontSemi, "ViewWeek9Btn", "Week 9", 81f, 30f, 7.0f);
        var (viewW2Btn, _) = CreateMRTKButton(viewRow.transform, actionBtnPrefab, fontSemi, "ViewWeek2Btn", "12-Vessels", 81f, 30f, 6.8f);
        var (viewW1Btn, _) = CreateMRTKButton(viewRow.transform, actionBtnPrefab, fontSemi, "ViewWeek1Btn", "5-Bottles", 81f, 30f, 6.8f);
        var (viewOverviewBtn, _) = CreateMRTKButton(viewRow.transform, actionBtnPrefab, fontSemi, "ViewOverviewBtn", "Overview", 81f, 30f, 7.0f);
        var (viewFocusBtn, _) = CreateMRTKButton(viewRow.transform, actionBtnPrefab, fontSemi, "ViewFocusBtn", "Focus", 81f, 30f, 7.0f);

        // Force layout rebuild & sync all RectTransformColliderFitters so every button collider matches its width
        ApplyLayoutElementSizes(panelRoot);
        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(rootRect);
        SyncButtonAndSliderColliders(panelRoot);

        // 9. Wire all serialized fields on HoloLensWorldUIController via SerializedObject
        SerializedObject so = new SerializedObject(uiCtrl);
        so.FindProperty("showcaseController").objectReferenceValue = showcaseCtrl;
        so.FindProperty("radialViewSolver").objectReferenceValue = radialView;
        so.FindProperty("fullControlsContainer").objectReferenceValue = fullContainer;

        so.FindProperty("vesselTitleText").objectReferenceValue = vesselTitleTxt;
        so.FindProperty("vesselSubText").objectReferenceValue = vesselSubTxt;
        so.FindProperty("telemetryText").objectReferenceValue = telemetryTxt;
        so.FindProperty("sliderValueText").objectReferenceValue = sliderValTxt;

        so.FindProperty("followButton").objectReferenceValue = followBtn;
        so.FindProperty("followButtonText").objectReferenceValue = followTxt;
        so.FindProperty("collapseButton").objectReferenceValue = collapseBtn;
        so.FindProperty("collapseButtonText").objectReferenceValue = collapseTxt;
        so.FindProperty("recenterButton").objectReferenceValue = recenterBtn;

        so.FindProperty("prevVesselButton").objectReferenceValue = prevBtn;
        so.FindProperty("nextVesselButton").objectReferenceValue = nextBtn;
        so.FindProperty("sloshAllButton").objectReferenceValue = sloshAllBtn;
        so.FindProperty("resetAllButton").objectReferenceValue = resetAllBtn;

        so.FindProperty("crackRestoreButton").objectReferenceValue = crackBtn;
        so.FindProperty("crackButtonText").objectReferenceValue = crackTxt;
        so.FindProperty("crackButtonBackplate").objectReferenceValue = crackBackplate;
        so.FindProperty("fillSlider").objectReferenceValue = fillSlider;
        so.FindProperty("fill0Button").objectReferenceValue = fill0Btn;
        so.FindProperty("fill25Button").objectReferenceValue = fill25Btn;
        so.FindProperty("fill50Button").objectReferenceValue = fill50Btn;
        so.FindProperty("fill75Button").objectReferenceValue = fill75Btn;
        so.FindProperty("fill100Button").objectReferenceValue = fill100Btn;
        so.FindProperty("autoCycleButton").objectReferenceValue = autoCycleBtn;
        so.FindProperty("autoCycleButtonText").objectReferenceValue = autoCycleTxt;

        SerializedProperty fpBtnsProp = so.FindProperty("fluidPresetButtons");
        SerializedProperty fpLblsProp = so.FindProperty("fluidPresetLabels");
        fpBtnsProp.arraySize = 7;
        fpLblsProp.arraySize = 7;
        for (int i = 0; i < 7; i++)
        {
            fpBtnsProp.GetArrayElementAtIndex(i).objectReferenceValue = fluidBtns[i];
            fpLblsProp.GetArrayElementAtIndex(i).objectReferenceValue = fluidLbls[i];
        }

        so.FindProperty("sloshSelectedButton").objectReferenceValue = sloshSelBtn;
        so.FindProperty("tiltNegButton").objectReferenceValue = tiltNegBtn;
        so.FindProperty("tiltPosButton").objectReferenceValue = tiltPosBtn;
        so.FindProperty("levelButton").objectReferenceValue = levelBtn;
        so.FindProperty("invertButton").objectReferenceValue = invertBtn;
        so.FindProperty("resetVesselButton").objectReferenceValue = resetVesselBtn;

        so.FindProperty("viewWeek10Button").objectReferenceValue = viewW10Btn;
        so.FindProperty("viewWeek9Button").objectReferenceValue = viewW9Btn;
        so.FindProperty("viewWeek2Button").objectReferenceValue = viewW2Btn;
        so.FindProperty("viewWeek1Button").objectReferenceValue = viewW1Btn;
        so.FindProperty("viewOverviewButton").objectReferenceValue = viewOverviewBtn;
        so.FindProperty("viewFocusButton").objectReferenceValue = viewFocusBtn;

        so.ApplyModifiedPropertiesWithoutUndo();

        // 10. Save reusable prefab & save active scene
        string prefabDir = Path.GetDirectoryName(PREFAB_OUT_PATH);
        if (!string.IsNullOrEmpty(prefabDir) && !Directory.Exists(prefabDir))
        {
            Directory.CreateDirectory(prefabDir);
        }
        PrefabUtility.SaveAsPrefabAssetAndConnect(panelRoot, PREFAB_OUT_PATH, InteractionMode.AutomatedAction);

        var activeScene = EditorSceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(activeScene);
        EditorSceneManager.SaveScene(activeScene);
        AssetDatabase.SaveAssets();

        Debug.Log("[HoloLensWorldUISetup] ✅ Built & saved HoloLens_WorldUI_Panel, EventSystem (XRUIInputModule), and active ShowcaseController in " + activeScene.path);

        if (interactiveDialogs)
        {
            EditorUtility.DisplayDialog(
                "HoloLens In-World UI Ready",
                "Interactive MRTK3 World-Space UI has been added to the scene and saved!\n\n" +
                "• HoloLens_WorldUI_Panel (World-Space Canvas + TrackedDeviceGraphicRaycaster)\n" +
                "• EventSystem with XRUIInputModule\n" +
                "• Active ShowcaseController migrated off disabled Main Camera\n" +
                "• Saved Prefab: " + PREFAB_OUT_PATH,
                "Awesome"
            );
        }
    }

    /// <summary>
    /// Ensures an EventSystem with XRUIInputModule exists in the scene so MRTK3 World-Space Canvas UI receives XR & mouse input.
    /// </summary>
    private static void EnsureXREventSystem()
    {
        EventSystem es = Object.FindObjectOfType<EventSystem>(true);
        if (es == null)
        {
            GameObject esGo = new GameObject("EventSystem");
            Undo.RegisterCreatedObjectUndo(esGo, "Create XR EventSystem");
            es = esGo.AddComponent<EventSystem>();
        }
        if (!es.gameObject.activeSelf)
        {
            es.gameObject.SetActive(true);
        }

        StandaloneInputModule legacyModule = es.GetComponent<StandaloneInputModule>();
        if (legacyModule != null)
        {
            Object.DestroyImmediate(legacyModule);
        }

        if (es.GetComponent<XRUIInputModule>() == null)
        {
            es.gameObject.AddComponent<XRUIInputModule>();
        }
    }

    /// <summary>
    /// Ensures ShowcaseCameraController lives on an active GameObject instead of the disabled desktop Main Camera.
    /// </summary>
    public static ShowcaseCameraController EnsureActiveShowcaseController()
    {
        ShowcaseCameraController[] allCtrls = Object.FindObjectsOfType<ShowcaseCameraController>(true);
        ShowcaseCameraController activeCtrl = null;
        ShowcaseCameraController inactiveCtrl = null;

        foreach (var c in allCtrls)
        {
            if (c == null) continue;
            if (c.gameObject.activeInHierarchy && c.GetComponent<Camera>() == null)
            {
                activeCtrl = c;
            }
            else if (inactiveCtrl == null)
            {
                inactiveCtrl = c;
            }
        }

        if (activeCtrl != null) return activeCtrl;

        GameObject holder = GameObject.Find("ShowcaseController");
        if (holder == null)
        {
            holder = new GameObject("ShowcaseController");
            Undo.RegisterCreatedObjectUndo(holder, "Create ShowcaseController");
        }
        holder.SetActive(true);

        if (inactiveCtrl != null && UnityEditorInternal.ComponentUtility.CopyComponent(inactiveCtrl))
        {
            UnityEditorInternal.ComponentUtility.PasteComponentAsNew(holder);
            activeCtrl = holder.GetComponent<ShowcaseCameraController>();
            Object.DestroyImmediate(inactiveCtrl);
            Debug.Log("[HoloLensWorldUISetup] Migrated ShowcaseCameraController from disabled Main Camera to active ShowcaseController.");
        }
        else
        {
            activeCtrl = holder.AddComponent<ShowcaseCameraController>();
            activeCtrl.RefreshAllVessels();
        }

        // Point targetCamera at the active XR Main Camera
        if (activeCtrl != null && Camera.main != null)
        {
            SerializedObject ctrlSo = new SerializedObject(activeCtrl);
            ctrlSo.FindProperty("targetCamera").objectReferenceValue = Camera.main;
            ctrlSo.ApplyModifiedPropertiesWithoutUndo();
        }

        return activeCtrl;
    }

    private static GameObject CreateRow(Transform parent, string name, float height, float spacing)
    {
        GameObject row = new GameObject(name);
        row.layer = 5;
        row.transform.SetParent(parent, false);
        row.AddComponent<RectTransform>();
        SetLayoutElement(row, minH: height, prefH: height);

        HorizontalLayoutGroup hLayout = row.AddComponent<HorizontalLayoutGroup>();
        hLayout.spacing = spacing;
        hLayout.childAlignment = TextAnchor.MiddleCenter;
        hLayout.childControlWidth = true;
        hLayout.childControlHeight = true;
        hLayout.childForceExpandWidth = false;
        hLayout.childForceExpandHeight = false;
        return row;
    }

    private static (PressableButton button, TMP_Text label) CreateMRTKButton(
        Transform parent, GameObject prefab, TMP_FontAsset font,
        string name, string text, float width, float height, float fontSize)
    {
        GameObject btnObj = PrefabUtility.InstantiatePrefab(prefab, parent) as GameObject;
        btnObj.name = name;

        RectTransform rt = btnObj.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(width, height);
        SetLayoutElement(btnObj, minW: width, prefW: width, minH: height, prefH: height);

        // Hide default icon and enable TMP text label
        Transform iconTf = btnObj.transform.Find("Frontplate/AnimatedContent/Icon");
        if (iconTf != null) iconTf.gameObject.SetActive(false);

        TMP_Text label = null;
        Transform textTf = btnObj.transform.Find("Frontplate/AnimatedContent/Text");
        if (textTf != null)
        {
            textTf.gameObject.SetActive(true);
            label = textTf.GetComponent<TMP_Text>();
            if (label != null)
            {
                if (font != null) label.font = font;
                label.text = text;
                label.fontSize = fontSize;
                label.enableWordWrapping = false;
                label.overflowMode = TextOverflowModes.Ellipsis;
                label.alignment = TextAlignmentOptions.Center;
            }
        }

        // Size BoxCollider to match the resized button
        BoxCollider box = btnObj.GetComponent<BoxCollider>();
        if (box != null)
        {
            box.size = new Vector3(width, height, box.size.z);
        }

        PressableButton pb = btnObj.GetComponent<PressableButton>();
        return (pb, label);
    }

    private static MixedReality.Toolkit.UX.Slider CreateMRTKSlider(
        Transform parent, GameObject prefab, string name, float width, float height)
    {
        GameObject sliderObj = PrefabUtility.InstantiatePrefab(prefab, parent) as GameObject;
        sliderObj.name = name;

        RectTransform rt = sliderObj.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(width, height);
        SetLayoutElement(sliderObj, minW: width, prefW: width, minH: height, prefH: height, flexW: 1f);

        Transform trackTf = sliderObj.transform.Find("SliderTrack");
        if (trackTf != null)
        {
            BoxCollider trackCol = trackTf.GetComponent<BoxCollider>();
            if (trackCol != null)
            {
                trackCol.size = new Vector3(width, Mathf.Max(14f, height * 0.6f), trackCol.size.z);
            }
        }

        return sliderObj.GetComponent<MixedReality.Toolkit.UX.Slider>();
    }

    private static TMP_Text CreateTMP(
        Transform parent, string name, string text, TMP_FontAsset font,
        float fontSize, Color color, TextAlignmentOptions alignment)
    {
        GameObject go = new GameObject(name);
        go.layer = 5;
        go.transform.SetParent(parent, false);
        go.AddComponent<RectTransform>();

        TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
        if (font != null) tmp.font = font;
        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.color = color;
        tmp.alignment = alignment;
        tmp.raycastTarget = false;
        tmp.enableWordWrapping = true;
        return tmp;
    }

    private static Graphic FindBackplateGraphic(Transform buttonRoot)
    {
        Transform bp = buttonRoot.Find("Backplate");
        if (bp != null) return bp.GetComponent<Graphic>();
        return buttonRoot.GetComponentInChildren<Graphic>(true);
    }

    private static void SyncButtonAndSliderColliders(GameObject root)
    {
        foreach (var fitter in root.GetComponentsInChildren<RectTransformColliderFitter>(true))
        {
            if (fitter.ThisCollider != null && fitter.AttachedRectTransform != null)
            {
                Rect r = fitter.AttachedRectTransform.rect;
                if (r.width > 0.1f && r.height > 0.1f)
                {
                    Vector3 s = fitter.ThisCollider.size;
                    fitter.ThisCollider.size = new Vector3(r.width + fitter.Padding.x, r.height + fitter.Padding.y, s.z);
                }
            }
        }
    }

    private static void ApplyLayoutElementSizes(GameObject root)
    {
        foreach (var le in root.GetComponentsInChildren<LayoutElement>(true))
        {
            RectTransform rt = le.GetComponent<RectTransform>();
            if (rt == null) continue;
            if (le.preferredHeight > 0f)
                rt.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, le.preferredHeight);
            if (le.preferredWidth > 0f)
                rt.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, le.preferredWidth);
        }
    }

    private static void StretchFill(RectTransform rt, float left, float bottom, float right, float top)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(left, bottom);
        rt.offsetMax = new Vector2(-right, -top);
    }

    private static void SetLayoutElement(
        GameObject go, float minW = -1f, float prefW = -1f, float minH = -1f, float prefH = -1f, float flexW = -1f)
    {
        LayoutElement le = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
        le.minWidth = minW;
        le.preferredWidth = prefW;
        le.minHeight = minH;
        le.preferredHeight = prefH;
        le.flexibleWidth = flexW;
    }
}
#endif
