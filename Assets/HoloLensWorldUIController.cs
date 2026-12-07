using System.Collections;
using System.Collections.Generic;
using MixedReality.Toolkit.SpatialManipulation;
using MixedReality.Toolkit.UX;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;

/// <summary>
/// Runtime controller for the HoloLens 2 / MRTK3 In-World (World-Space) Liquid Simulation UI panel.
/// Replaces the legacy 2D screen-space OnGUI overlay with a grabbable, interactable 3D floating console
/// supporting hand rays, near poke/pinch, gaze-pinch, and mouse simulation.
/// </summary>
public class HoloLensWorldUIController : MonoBehaviour
{
    public static HoloLensWorldUIController Instance { get; private set; }

    [Header("Core References")]
    [SerializeField] private ShowcaseCameraController showcaseController;
    [SerializeField] private RadialView radialViewSolver;
    [SerializeField] private GameObject fullControlsContainer;

    [Header("Startup Placement (In Front of User)")]
    [SerializeField] private bool placeInFrontOfUserOnStart = true;
    [SerializeField] private float initialDistanceMeters = 0.85f;
    [SerializeField] private float initialVerticalOffset = -0.14f;
    [SerializeField] private float initialTiltDegrees = 10f;

    [Header("Header & Status Readouts")]
    [SerializeField] private TMP_Text vesselTitleText;
    [SerializeField] private TMP_Text vesselSubText;
    [SerializeField] private TMP_Text telemetryText;
    [SerializeField] private TMP_Text sliderValueText;

    [Header("Header Action Buttons")]
    [SerializeField] private PressableButton followButton;
    [SerializeField] private TMP_Text followButtonText;
    [SerializeField] private PressableButton collapseButton;
    [SerializeField] private TMP_Text collapseButtonText;
    [SerializeField] private PressableButton recenterButton;

    [Header("Vessel Selection & Global Controls")]
    [SerializeField] private PressableButton prevVesselButton;
    [SerializeField] private PressableButton nextVesselButton;
    [SerializeField] private PressableButton sloshAllButton;
    [SerializeField] private PressableButton resetAllButton;

    [Header("Fracture & Fill Controls")]
    [SerializeField] private PressableButton crackRestoreButton;
    [SerializeField] private TMP_Text crackButtonText;
    [SerializeField] private Graphic crackButtonBackplate;
    [SerializeField] private MixedReality.Toolkit.UX.Slider fillSlider;
    [SerializeField] private PressableButton fill0Button;
    [SerializeField] private PressableButton fill25Button;
    [SerializeField] private PressableButton fill50Button;
    [SerializeField] private PressableButton fill75Button;
    [SerializeField] private PressableButton fill100Button;
    [SerializeField] private PressableButton autoCycleButton;
    [SerializeField] private TMP_Text autoCycleButtonText;

    [Header("Fluid Presets (Up to 7 Slots)")]
    [SerializeField] private PressableButton[] fluidPresetButtons = new PressableButton[7];
    [SerializeField] private TMP_Text[] fluidPresetLabels = new TMP_Text[7];

    [Header("Orientation & Vessel Actions")]
    [SerializeField] private PressableButton sloshSelectedButton;
    [SerializeField] private PressableButton tiltNegButton;
    [SerializeField] private PressableButton tiltPosButton;
    [SerializeField] private PressableButton levelButton;
    [SerializeField] private PressableButton invertButton;
    [SerializeField] private PressableButton resetVesselButton;

    [Header("Showcase Line Viewpoints")]
    [SerializeField] private PressableButton viewWeek10Button;
    [SerializeField] private PressableButton viewWeek9Button;
    [SerializeField] private PressableButton viewWeek2Button;
    [SerializeField] private PressableButton viewWeek1Button;
    [SerializeField] private PressableButton viewOverviewButton;
    [SerializeField] private PressableButton viewFocusButton;

    private static readonly string[] Week10PresetNames =
    {
        "Petrol", "Mercury", "MotorOil", "Coolant", "CryoGas", "TreeSap", "MazeGel"
    };

    private static readonly string[] Week78PresetNames =
    {
        "Water", "VegOil", "Honey", "Ketchup", "Milk"
    };

    private static readonly Color IntactButtonTint = new Color(0.75f, 0.18f, 0.16f, 0.92f);
    private static readonly Color CrackedButtonTint = new Color(0.16f, 0.62f, 0.30f, 0.92f);
    private static readonly Color DisabledButtonTint = new Color(0.25f, 0.28f, 0.34f, 0.85f);

    private bool isFollowingUser = false;
    private bool isCollapsed = false;
    private bool suppressSliderCallback = false;
    private readonly List<ObjectManipulator> trackedManipulators = new List<ObjectManipulator>();

    private void Awake()
    {
        Instance = this;
        if (showcaseController == null)
        {
            showcaseController = FindObjectOfType<ShowcaseCameraController>();
        }
        if (radialViewSolver == null)
        {
            radialViewSolver = GetComponent<RadialView>();
        }
        if (radialViewSolver != null)
        {
            radialViewSolver.enabled = isFollowingUser;
        }
    }

    private void Start()
    {
        BindUIEvents();
        BindBottleGrabAutoSelection();
        UpdateHeaderToggleLabels();
        RefreshTelemetryUI();

        if (placeInFrontOfUserOnStart)
        {
            StartCoroutine(PlaceInFrontOfCameraAfterXRInit());
        }
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        UnbindBottleGrabAutoSelection();
    }

    private void Update()
    {
        RefreshTelemetryUI();
    }

    private IEnumerator PlaceInFrontOfCameraAfterXRInit()
    {
        // Wait one frame so XROrigin / Camera Offset initializes the tracked camera pose.
        yield return null;
        RecenterInFrontOfUser();
    }

    /// <summary>
    /// Places the world-space control panel comfortably in front of the user's current gaze direction.
    /// </summary>
    public void RecenterInFrontOfUser()
    {
        Camera cam = Camera.main;
        if (cam == null) return;

        Vector3 flatForward = cam.transform.forward;
        flatForward.y = 0f;
        if (flatForward.sqrMagnitude < 0.001f)
        {
            flatForward = Vector3.forward;
        }
        flatForward.Normalize();

        Vector3 targetPos = cam.transform.position
            + flatForward * initialDistanceMeters
            + Vector3.up * initialVerticalOffset;

        transform.position = targetPos;
        Quaternion lookRot = Quaternion.LookRotation(flatForward, Vector3.up);
        transform.rotation = lookRot * Quaternion.Euler(initialTiltDegrees, 0f, 0f);
    }

    private void BindUIEvents()
    {
        BindButton(followButton, ToggleFollowMode);
        BindButton(collapseButton, ToggleCollapse);
        BindButton(recenterButton, RecenterInFrontOfUser);

        BindButton(prevVesselButton, () => CycleVessel(-1));
        BindButton(nextVesselButton, () => CycleVessel(1));
        BindButton(sloshAllButton, () => GetController()?.TriggerAllSlosh());
        BindButton(resetAllButton, () => GetController()?.RestartAllWeek10Vessels());

        BindButton(crackRestoreButton, ToggleCrackOrRepair);

        if (fillSlider != null)
        {
            fillSlider.OnValueUpdated.AddListener(OnFillSliderChanged);
        }

        BindButton(fill0Button, () => SetSelectedFill(0.0f));
        BindButton(fill25Button, () => SetSelectedFill(0.25f));
        BindButton(fill50Button, () => SetSelectedFill(0.50f));
        BindButton(fill75Button, () => SetSelectedFill(0.75f));
        BindButton(fill100Button, () => SetSelectedFill(1.0f));
        BindButton(autoCycleButton, ToggleAutoCycle);

        for (int i = 0; i < fluidPresetButtons.Length; i++)
        {
            int presetIdx = i;
            BindButton(fluidPresetButtons[i], () => SetSelectedFluidPreset(presetIdx));
        }

        BindButton(sloshSelectedButton, () => GetSelectedVessel()?.TriggerSlosh());
        BindButton(tiltNegButton, () => RotateSelected(Vector3.forward, 15f));
        BindButton(tiltPosButton, () => RotateSelected(Vector3.forward, -15f));
        BindButton(levelButton, LevelSelected);
        BindButton(invertButton, () => RotateSelected(Vector3.forward, 180f));
        BindButton(resetVesselButton, () => GetSelectedVessel()?.ResetToInitial());

        BindButton(viewWeek10Button, () => SetViewMode(ShowcaseCameraController.CameraViewMode.Week10_EnclosedCrackingLine));
        BindButton(viewWeek9Button, () => SetViewMode(ShowcaseCameraController.CameraViewMode.Week9_RealisticLine));
        BindButton(viewWeek2Button, () => SetViewMode(ShowcaseCameraController.CameraViewMode.Week2_ArbitraryLine));
        BindButton(viewWeek1Button, () => SetViewMode(ShowcaseCameraController.CameraViewMode.Week1_OriginalLine));
        BindButton(viewOverviewButton, () => SetViewMode(ShowcaseCameraController.CameraViewMode.TieredOverview));
        BindButton(viewFocusButton, () => SetViewMode(ShowcaseCameraController.CameraViewMode.IndividualVesselFocus));
    }

    private static void BindButton(PressableButton btn, UnityEngine.Events.UnityAction action)
    {
        if (btn != null && action != null)
        {
            btn.OnClicked.AddListener(action);
        }
    }

    private void BindBottleGrabAutoSelection()
    {
        var manipulators = FindObjectsOfType<ObjectManipulator>();
        foreach (var manip in manipulators)
        {
            if (manip == null || manip.transform.IsChildOf(transform)) continue;
            manip.selectEntered.AddListener(OnBottleManipulatorSelected);
            trackedManipulators.Add(manip);
        }
    }

    private void UnbindBottleGrabAutoSelection()
    {
        foreach (var manip in trackedManipulators)
        {
            if (manip != null)
            {
                manip.selectEntered.RemoveListener(OnBottleManipulatorSelected);
            }
        }
        trackedManipulators.Clear();
    }

    private void OnBottleManipulatorSelected(SelectEnterEventArgs args)
    {
        var ctrl = GetController();
        if (ctrl == null || args.interactableObject == null) return;
        ctrl.SelectVessel(args.interactableObject.transform);
    }

    private ShowcaseCameraController GetController()
    {
        if (showcaseController == null)
        {
            showcaseController = ShowcaseCameraController.Instance ?? FindObjectOfType<ShowcaseCameraController>();
        }
        return showcaseController;
    }

    private ShowcaseCameraController.VesselEntry GetSelectedVessel()
    {
        return GetController()?.GetSelectedVessel();
    }

    private void ToggleFollowMode()
    {
        isFollowingUser = !isFollowingUser;
        if (radialViewSolver != null)
        {
            radialViewSolver.enabled = isFollowingUser;
        }
        UpdateHeaderToggleLabels();
    }

    private void ToggleCollapse()
    {
        isCollapsed = !isCollapsed;
        if (fullControlsContainer != null)
        {
            fullControlsContainer.SetActive(!isCollapsed);
        }
        UpdateHeaderToggleLabels();
    }

    private void UpdateHeaderToggleLabels()
    {
        if (followButtonText != null)
        {
            followButtonText.text = isFollowingUser ? "Follow: ON" : "Follow: OFF";
        }
        if (collapseButtonText != null)
        {
            collapseButtonText.text = isCollapsed ? "Expand" : "Compact";
        }
    }

    private void CycleVessel(int dir)
    {
        var ctrl = GetController();
        if (ctrl != null)
        {
            ctrl.CycleVessel(dir);
            RefreshTelemetryUI();
        }
    }

    private void SetViewMode(ShowcaseCameraController.CameraViewMode mode)
    {
        GetController()?.SetViewMode(mode, true);
    }

    private void ToggleCrackOrRepair()
    {
        var sel = GetSelectedVessel();
        if (sel == null) return;

        if (sel.UniversalSim != null)
        {
            if (sel.UniversalSim.isCracked) sel.UniversalSim.RepairCrack();
            else sel.UniversalSim.TriggerCrack();
        }
        else if (sel.Week10Sim != null)
        {
            if (sel.Week10Sim.isCracked) sel.Week10Sim.RepairCrack();
            else sel.Week10Sim.TriggerCrack();
        }
        else if (sel.Transform != null)
        {
            var uSim = sel.Transform.gameObject.AddComponent<UniversalAdaptiveFluidController>();
            sel.UniversalSim = uSim;
            uSim.TriggerCrack();
        }
    }

    private void OnFillSliderChanged(SliderEventData data)
    {
        if (suppressSliderCallback) return;
        SetSelectedFill(data.NewValue);
    }

    private void SetSelectedFill(float fill)
    {
        var sel = GetSelectedVessel();
        if (sel == null) return;

        if (sel.UniversalSim != null)
        {
            sel.UniversalSim.fillAmount = Mathf.Clamp01(fill);
            sel.UniversalSim.UpdateFillCutPlane(false);
        }
        else if (sel.Week10Sim != null)
        {
            sel.Week10Sim.fillAmount = Mathf.Clamp01(fill);
            sel.Week10Sim.UpdateFillCutPlane(false);
        }
        else if (sel.Week9Sim != null)
        {
            sel.Week9Sim.fillAmount = Mathf.Clamp(fill, 0.02f, 0.98f);
            sel.Week9Sim.UpdateFillCutPlane(false);
        }
    }

    private void ToggleAutoCycle()
    {
        var sel = GetSelectedVessel();
        if (sel == null) return;

        if (sel.UniversalSim != null) sel.UniversalSim.enableAutoFillDrainCycle = !sel.UniversalSim.enableAutoFillDrainCycle;
        else if (sel.Week10Sim != null) sel.Week10Sim.enableAutoFillDrainCycle = !sel.Week10Sim.enableAutoFillDrainCycle;
        else if (sel.Week9Sim != null) sel.Week9Sim.enableAutoFillDrainCycle = !sel.Week9Sim.enableAutoFillDrainCycle;
    }

    private void SetSelectedFluidPreset(int idx)
    {
        GetSelectedVessel()?.SetFluid(idx);
    }

    private void RotateSelected(Vector3 axis, float angleDegrees)
    {
        var sel = GetSelectedVessel();
        if (sel != null && sel.Transform != null)
        {
            sel.Transform.Rotate(axis, angleDegrees, Space.World);
        }
    }

    private void LevelSelected()
    {
        var sel = GetSelectedVessel();
        if (sel != null && sel.Transform != null)
        {
            sel.Transform.rotation = Quaternion.Euler(0f, sel.Transform.eulerAngles.y, 0f);
        }
    }

    private void RefreshTelemetryUI()
    {
        var ctrl = GetController();
        var sel = ctrl != null ? ctrl.GetSelectedVessel() : null;

        if (sel == null || sel.Transform == null)
        {
            if (vesselTitleText != null) vesselTitleText.text = "No Vessel Selected";
            if (vesselSubText != null) vesselSubText.text = "Grab any container or press NEXT";
            if (telemetryText != null) telemetryText.text = "";
            UpdateFluidPresetButtons(false);
            return;
        }

        string indexBadge = ctrl != null && ctrl.VesselCount > 0
            ? $"[{ctrl.ActiveVesselIndex + 1}/{ctrl.VesselCount}] "
            : "";

        if (vesselTitleText != null)
        {
            vesselTitleText.text = $"{indexBadge}{sel.Name}";
        }

        string fluidName = sel.GetFluidName();
        float currentFill = 1f;
        bool supportsFill = false;
        bool supportsCrack = false;
        bool isCracked = false;
        bool autoCycle = false;
        bool isWeek9Plus = false;
        string statusStr = "ACTIVE";
        string telemetryStr = "";

        if (sel.UniversalSim != null)
        {
            var u = sel.UniversalSim;
            supportsFill = true;
            supportsCrack = true;
            isCracked = u.isCracked;
            currentFill = u.fillAmount;
            autoCycle = u.enableAutoFillDrainCycle;
            isWeek9Plus = true;

            var preset = u.GetActivePreset();
            statusStr = !u.isCracked ? "<color=#7CFF99>INTACT</color>"
                : (u.IsOutflowing ? $"<color=#FFB040>FLOWING {u.CurrentDischargeRateMlPerSec:F0} mL/s</color>" : "<color=#77CCFF>EQUILIBRIUM</color>");

            telemetryStr = $"Density: {preset.densityKgM3:F0} kg/m3  |  Visc: {preset.dynamicViscosityPaS:F4} Pa.s";
            if (u.isCracked)
            {
                telemetryStr += $"\nHead: {u.CurrentHydrostaticHead * 100f:F1} cm  |  Vel: {u.CurrentExitVelocity:F2} m/s";
            }
        }
        else if (sel.Week10Sim != null)
        {
            var w10 = sel.Week10Sim;
            supportsFill = true;
            supportsCrack = true;
            isCracked = w10.isCracked;
            currentFill = w10.fillAmount;
            autoCycle = w10.enableAutoFillDrainCycle;
            isWeek9Plus = true;

            statusStr = !w10.isCracked ? "<color=#7CFF99>INTACT</color>"
                : (w10.IsOutflowing ? $"<color=#FFB040>FLOWING {w10.OutwardFlowRateMilliLitersPerSec:F0} mL/s</color>" : "<color=#77CCFF>EQUILIBRIUM</color>");

            telemetryStr = $"Density: {w10.Density:F0} kg/m3  |  Visc: {w10.DynamicViscosity:F4} Pa.s  |  {w10.vesselGeometry}";
            if (w10.isCracked)
            {
                telemetryStr += $"\nBreach: {w10.crackApertureMm:F1} mm  |  Head: {w10.CurrentHydrostaticHead * 100f:F1} cm  |  Vel: {w10.CurrentExitVelocity:F2} m/s";
            }
        }
        else if (sel.Week9Sim != null)
        {
            var w9 = sel.Week9Sim;
            supportsFill = true;
            currentFill = w9.fillAmount;
            autoCycle = w9.enableAutoFillDrainCycle;
            isWeek9Plus = true;
            statusStr = $"Slosh Psi: {w9.CurrentFillMagnitudeEnvelope:F2}";
            telemetryStr = $"Density: {w9.Density:F0} kg/m3  |  Visc: {w9.DynamicViscosity:F4} Pa.s  |  Freq: {w9.CurrentResonantFrequency:F2} Hz";
        }
        else
        {
            Vector3 rot = sel.Transform.eulerAngles;
            statusStr = $"Rot ({rot.x:F0}, {rot.y:F0}, {rot.z:F0})";
            telemetryStr = "Week 7/8 Viscoelastic Container  |  Grab container directly with hands or tilt below.";
        }

        if (vesselSubText != null)
        {
            string fillPart = supportsFill ? $"  |  Fill: {currentFill * 100f:F0}%" : "";
            vesselSubText.text = $"<color=#77CCFF>{fluidName}</color>  |  {statusStr}{fillPart}";
        }

        if (telemetryText != null)
        {
            telemetryText.text = telemetryStr;
        }

        if (sliderValueText != null)
        {
            sliderValueText.text = supportsFill ? $"Fill: {currentFill * 100f:F0}%" : "Fill: Fixed";
        }

        if (fillSlider != null)
        {
            suppressSliderCallback = true;
            fillSlider.Value = currentFill;
            suppressSliderCallback = false;
        }

        if (autoCycleButtonText != null)
        {
            autoCycleButtonText.text = autoCycle ? "Auto: ON" : "Auto: OFF";
        }

        UpdateCrackButtonVisuals(supportsCrack, isCracked);
        UpdateFluidPresetButtons(isWeek9Plus);
    }

    private void UpdateCrackButtonVisuals(bool supportsCrack, bool isCracked)
    {
        if (crackButtonText != null)
        {
            if (!supportsCrack) crackButtonText.text = "ADD CRACK & SHATTER";
            else crackButtonText.text = isCracked ? "RESTORE & SEAL VESSEL" : "BREAK & SHATTER VESSEL";
        }

        if (crackButtonBackplate != null)
        {
            if (!supportsCrack) crackButtonBackplate.color = DisabledButtonTint;
            else crackButtonBackplate.color = isCracked ? CrackedButtonTint : IntactButtonTint;
        }
    }

    private void UpdateFluidPresetButtons(bool isWeek9Plus)
    {
        string[] names = isWeek9Plus ? Week10PresetNames : Week78PresetNames;
        for (int i = 0; i < fluidPresetButtons.Length; i++)
        {
            PressableButton btn = fluidPresetButtons[i];
            if (btn == null) continue;

            bool active = i < names.Length;
            if (btn.gameObject.activeSelf != active)
            {
                btn.gameObject.SetActive(active);
            }
            if (active && i < fluidPresetLabels.Length && fluidPresetLabels[i] != null)
            {
                fluidPresetLabels[i].text = names[i];
            }
        }
    }
}
