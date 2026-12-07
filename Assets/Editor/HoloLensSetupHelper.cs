#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

public static class HoloLensSetupHelper
{
    private const string MENU_PREFIX = "HoloLens/";

    [MenuItem(MENU_PREFIX + "1. Configure Project Settings for HoloLens 2", false, 1)]
    public static void ConfigureProjectForHoloLens()
    {
        bool confirm = EditorUtility.DisplayDialog(
            "Configure for HoloLens 2",
            "This will configure Player Settings, UWP target settings (ARM64, IL2CPP), " +
            "capabilities (Spatial Perception, etc.), and rendering settings for HoloLens 2.\n\n" +
            "Your models, shaders, and scene objects will NOT be touched.\n\nProceed?",
            "Yes, Configure",
            "Cancel"
        );

        if (!confirm) return;

        Debug.Log("[HoloLensSetup] Starting HoloLens 2 project configuration...");

        // 1. Color Space - HoloLens 2 requires Linear
        PlayerSettings.colorSpace = ColorSpace.Linear;
        Debug.Log("[HoloLensSetup] Set Color Space to Linear.");

        // 2. Stereo Rendering Path
        PlayerSettings.stereoRenderingPath = StereoRenderingPath.Instancing;
        Debug.Log("[HoloLensSetup] Set Stereo Rendering to Instancing.");

        // 3. Switch build target to Universal Windows Platform (WSA)
        BuildTarget currentTarget = EditorUserBuildSettings.activeBuildTarget;
        if (currentTarget != BuildTarget.WSAPlayer)
        {
            Debug.Log("[HoloLensSetup] Switching active platform to UWP (WSAPlayer)...");
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.WSA, BuildTarget.WSAPlayer);
        }

        // 4. UWP Architecture & Target
        EditorUserBuildSettings.wsaArchitecture = "ARM64";
        EditorUserBuildSettings.wsaUWPBuildType = WSAUWPBuildType.D3D;
        EditorUserBuildSettings.wsaMinUWPSDK = "10.0.18362.0";
        Debug.Log("[HoloLensSetup] Configured UWP: Architecture=ARM64, BuildType=D3D.");

        // 5. Scripting Backend & API Compatibility
        PlayerSettings.SetScriptingBackend(BuildTargetGroup.WSA, ScriptingImplementation.IL2CPP);
        PlayerSettings.SetApiCompatibilityLevel(BuildTargetGroup.WSA, ApiCompatibilityLevel.NET_Standard);
        Debug.Log("[HoloLensSetup] Configured Scripting Backend to IL2CPP and .NET Standard.");

        // 6. Capabilities required by HoloLens 2
        PlayerSettings.WSA.SetCapability(PlayerSettings.WSACapability.SpatialPerception, true);
        PlayerSettings.WSA.SetCapability(PlayerSettings.WSACapability.InternetClient, true);
        PlayerSettings.WSA.SetCapability(PlayerSettings.WSACapability.GazeInput, true);
        PlayerSettings.WSA.SetCapability(PlayerSettings.WSACapability.WebCam, true);
        PlayerSettings.WSA.SetCapability(PlayerSettings.WSACapability.Microphone, true);
        Debug.Log("[HoloLensSetup] Enabled UWP Capabilities: SpatialPerception, InternetClient, GazeInput, WebCam, Microphone.");

        // Save settings to disk
        AssetDatabase.SaveAssets();

        EditorUtility.DisplayDialog(
            "Configuration Complete",
            "HoloLens 2 project settings configured successfully!\n\n" +
            "Summary:\n" +
            "• Platform: UWP (HoloLens)\n" +
            "• Architecture: ARM64\n" +
            "• Scripting: IL2CPP (.NET Standard 2.1)\n" +
            "• Rendering: Single Pass Instanced\n" +
            "• Capabilities: Spatial Perception, Gaze, Webcam, etc. enabled",
            "OK"
        );

        Debug.Log("[HoloLensSetup] ✅ Project settings configured successfully for HoloLens 2!");
    }

    [MenuItem(MENU_PREFIX + "2. Setup MRTK XR Rig & Simulator in Scene", false, 2)]
    public static void SetupMRTKInScene()
    {
        // 1. Check if MRTK XR Rig already exists
        GameObject existingRig = GameObject.Find("MRTK XR Rig");
        if (existingRig != null)
        {
            EditorUtility.DisplayDialog("Already Configured", "MRTK XR Rig is already present in this scene!", "OK");
            return;
        }

        // 2. Find Prefabs
        string rigPath = "Packages/org.mixedrealitytoolkit.input/Assets/Prefabs/MRTK XR Rig.prefab";
        GameObject rigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(rigPath);
        if (rigPrefab == null)
        {
            string[] guids = AssetDatabase.FindAssets("MRTK XR Rig t:Prefab");
            if (guids.Length > 0)
                rigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guids[0]));
        }

        string simPath = "Packages/org.mixedrealitytoolkit.input/Simulation/Prefabs/MRTKInputSimulator.prefab";
        GameObject simPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(simPath);
        if (simPrefab == null)
        {
            string[] guids = AssetDatabase.FindAssets("MRTKInputSimulator t:Prefab");
            if (guids.Length > 0)
                simPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guids[0]));
        }

        if (rigPrefab == null)
        {
            EditorUtility.DisplayDialog("Error", "Could not find MRTK XR Rig prefab. Ensure MRTK3 Input package is loaded.", "OK");
            return;
        }

        // 3. Match position with existing camera if available
        Vector3 spawnPos = new Vector3(0f, 1.6f, -9f);
        Quaternion spawnRot = Quaternion.identity;

        Camera oldCam = Camera.main;
        if (oldCam != null)
        {
            spawnPos = oldCam.transform.position;
            spawnRot = oldCam.transform.rotation;
            Undo.RecordObject(oldCam.gameObject, "Disable Old Camera");
            oldCam.gameObject.SetActive(false);
            Debug.Log("[HoloLensSetup] Preserved and disabled old Main Camera: " + oldCam.name);
        }

        // 4. Instantiate MRTK XR Rig
        GameObject instantiatedRig = PrefabUtility.InstantiatePrefab(rigPrefab) as GameObject;
        Undo.RegisterCreatedObjectUndo(instantiatedRig, "Create MRTK XR Rig");
        instantiatedRig.transform.position = spawnPos;
        instantiatedRig.transform.rotation = spawnRot;
        Debug.Log("[HoloLensSetup] Instantiated MRTK XR Rig at " + spawnPos);

        // 5. Configure XR Camera for HoloLens (Solid black background for AR pass-through)
        Camera xrCam = instantiatedRig.GetComponentInChildren<Camera>();
        if (xrCam != null)
        {
            xrCam.clearFlags = CameraClearFlags.SolidColor;
            xrCam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            xrCam.gameObject.tag = "MainCamera";
            Debug.Log("[HoloLensSetup] Configured XR Camera background to Solid Color Black for AR pass-through.");
        }

        // 6. Instantiate MRTKInputSimulator
        if (simPrefab != null && GameObject.Find("MRTKInputSimulator") == null)
        {
            GameObject instantiatedSim = PrefabUtility.InstantiatePrefab(simPrefab) as GameObject;
            Undo.RegisterCreatedObjectUndo(instantiatedSim, "Create MRTK Input Simulator");
            Debug.Log("[HoloLensSetup] Instantiated MRTKInputSimulator in scene.");
        }

        // 7. Ensure ShowcaseCameraController stays active (not disabled with old Main Camera)
        HoloLensWorldUISetup.EnsureActiveShowcaseController();

        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene());

        EditorUtility.DisplayDialog(
            "MRTK Scene Setup Complete",
            "MRTK XR Rig & Input Simulator have been added to the scene!\n\n" +
            "• Existing desktop camera preserved & disabled.\n" +
            "• XR Rig placed at previous camera position.\n" +
            "• Camera background set to solid black for AR.\n" +
            "• Input Simulator active for in-editor Play mode.\n\n" +
            "You can now click Play to test the MRTK Simulator!",
            "Awesome"
        );
    }

    [MenuItem(MENU_PREFIX + "3. Make All Bottles Grabbable (MRTK Hand Interaction)", false, 3)]
    public static void MakeAllBottlesGrabbable()
    {
        // 1. Find MRTK ObjectManipulator Type dynamically
        System.Type manipType = null;
        foreach (var asm in System.AppDomain.CurrentDomain.GetAssemblies())
        {
            manipType = asm.GetType("MixedReality.Toolkit.SpatialManipulation.ObjectManipulator");
            if (manipType != null) break;
        }

        if (manipType == null)
        {
            EditorUtility.DisplayDialog("Error", "Could not find MRTK ObjectManipulator type. Ensure org.mixedrealitytoolkit.spatialmanipulation package is installed.", "OK");
            return;
        }

        // 2. Discover all fluid container GameObjects
        var fluidScripts = Object.FindObjectsOfType<MonoBehaviour>();
        var targetObjects = new System.Collections.Generic.HashSet<GameObject>();

        string[] fluidComponentNames = new string[]
        {
            "ViscousLiquidWobble",
            "ArbitraryViscousFluidFriction",
            "Week9FluidDynamicsController",
            "Week10FluidCrackingFlowController",
            "UniversalAdaptiveFluidController",
            "LiquidWobble"
        };

        foreach (var mb in fluidScripts)
        {
            if (mb == null) continue;
            string typeName = mb.GetType().Name;
            foreach (var name in fluidComponentNames)
            {
                if (typeName == name)
                {
                    targetObjects.Add(mb.gameObject);
                    break;
                }
            }
        }

        if (targetObjects.Count == 0)
        {
            EditorUtility.DisplayDialog("None Found", "No fluid container scripts found in active scene.", "OK");
            return;
        }

        int configuredCount = 0;

        foreach (var go in targetObjects)
        {
            Undo.RecordObject(go, "Make Grabbable for MRTK");

            // A. Fit BoxCollider based on renderers
            Renderer[] rends = go.GetComponentsInChildren<Renderer>();
            if (rends.Length > 0)
            {
                Bounds combined = rends[0].bounds;
                for (int i = 1; i < rends.Length; i++)
                {
                    if (rends[i] is ParticleSystemRenderer) continue;
                    combined.Encapsulate(rends[i].bounds);
                }

                BoxCollider box = go.GetComponent<BoxCollider>();
                if (box == null) box = go.AddComponent<BoxCollider>();

                box.center = go.transform.InverseTransformPoint(combined.center);
                Vector3 localSize = go.transform.InverseTransformVector(combined.size);
                box.size = new Vector3(
                    Mathf.Max(0.15f, Mathf.Abs(localSize.x)),
                    Mathf.Max(0.20f, Mathf.Abs(localSize.y)),
                    Mathf.Max(0.15f, Mathf.Abs(localSize.z))
                );
            }
            else
            {
                BoxCollider box = go.GetComponent<BoxCollider>();
                if (box == null) box = go.AddComponent<BoxCollider>();
                box.size = new Vector3(0.35f, 0.45f, 0.35f);
            }

            // B. Add Rigidbody (isKinematic so it stays in place when released)
            Rigidbody rb = go.GetComponent<Rigidbody>();
            if (rb == null) rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;

            // C. Add MRTK ObjectManipulator
            if (go.GetComponent(manipType) == null)
            {
                go.AddComponent(manipType);
            }

            configuredCount++;
        }

        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene());

        EditorUtility.DisplayDialog(
            "Bottles Configured!",
            $"Successfully configured {configuredCount} bottles for MRTK Hand Interaction!\n\n" +
            "Each bottle now has:\n" +
            "• Sized BoxCollider (detectable by hands)\n" +
            "• Kinematic Rigidbody\n" +
            "• MRTK3 ObjectManipulator (grab & rotate with hands)\n\n" +
            "Press Play in Unity and grab any bottle to test!",
            "Great"
        );

        Debug.Log($"[HoloLensSetup] ✅ Configured {configuredCount} containers for MRTK3 Hand Interaction.");
    }
}
#endif
