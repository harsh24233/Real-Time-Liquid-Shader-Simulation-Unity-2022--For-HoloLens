using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using MixedReality.Toolkit.SpatialManipulation;

/// <summary>
/// On release, the face of the cube that points most downward is snapped flat onto the surface below.
/// Works with all 6 faces. Put on the same GameObject as ObjectManipulator.
/// </summary>
[RequireComponent(typeof(ObjectManipulator))]
public class CubeSnapAnyFace : MonoBehaviour
{
    [Header("Surface search")]
    public LayerMask surfaceLayers = ~0;
    public float maxSearchDistance = 2f;
    [Range(0f, 1f)] public float minUpNormal = 0.7f;

    [Header("Behaviour")]
    public bool snapOnRelease = true;
    [Tooltip("Also round the left-right turn (yaw) to the nearest 90 degrees.")]
    public bool snapYawTo90 = false;
    public float settleTime = 0.25f;
    [Tooltip("Positive lifts the cube, negative pushes it down (meters).")]
    public float bottomOffset = 0f;

    [Header("Which renderers define the bounds")]
    public string[] ignoreNameContains = { "rigRoot", "Handle" };
    public Transform[] ignoreRoots;

    ObjectManipulator manipulator;
    Coroutine settleRoutine;

    static readonly Vector3[] LocalAxes =
    {
        Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back
    };

    void OnEnable()
    {
        manipulator = GetComponent<ObjectManipulator>();
        if (manipulator != null) manipulator.selectExited.AddListener(OnSelectExited);
    }

    void OnDisable()
    {
        if (manipulator != null) manipulator.selectExited.RemoveListener(OnSelectExited);
    }

    void OnSelectExited(SelectExitEventArgs args)
    {
        if (snapOnRelease) SnapToSurface();
    }

    [ContextMenu("Snap Now")]
    public void SnapToSurface()
    {
        Quaternion startRot = transform.rotation;
        Vector3 startPos = transform.position;

        // 1. Find the face that points most downward right now.
        Vector3 bestAxis = Vector3.down;
        float bestDot = -2f;
        foreach (var axis in LocalAxes)
        {
            Vector3 worldDir = transform.TransformDirection(axis);
            float d = Vector3.Dot(worldDir, Vector3.down);
            if (d > bestDot) { bestDot = d; bestAxis = worldDir; }
        }

        // 2. Rotate minimally so that face points exactly down.
        Quaternion targetRot = Quaternion.FromToRotation(bestAxis, Vector3.down) * startRot;

        if (snapYawTo90)
        {
            Vector3 e = targetRot.eulerAngles;
            e.y = Mathf.Round(e.y / 90f) * 90f;
            targetRot = Quaternion.Euler(e);
        }

        // 3. Measure bounds at the target rotation.
        transform.rotation = targetRot;
        if (!TryGetBounds(out Bounds b, out Renderer lowest))
        {
            transform.rotation = startRot;
            Debug.LogWarning("CubeSnapAnyFace: no usable Renderers found.");
            return;
        }

        Vector3 origin = b.center;
        float distance = b.extents.y + maxSearchDistance;

        var hits = Physics.RaycastAll(origin, Vector3.down, distance, surfaceLayers,
                                      QueryTriggerInteraction.Ignore)
                          .Where(h => !h.collider.transform.IsChildOf(transform))
                          .OrderBy(h => h.distance);

        foreach (var hit in hits)
        {
            if (hit.normal.y < minUpNormal) continue;

            float deltaY = hit.point.y - b.min.y + bottomOffset;
            Vector3 targetPos = startPos + Vector3.up * deltaY;

            transform.rotation = startRot; // restore, then glide
            if (settleRoutine != null) StopCoroutine(settleRoutine);
            settleRoutine = StartCoroutine(MoveTo(targetPos, targetRot));

            Debug.Log($"CubeSnapAnyFace: snapped face dir {bestAxis} onto '{hit.collider.name}', moving {deltaY:F3} m in Y.");
            return;
        }

        transform.rotation = startRot;
        Debug.Log("CubeSnapAnyFace: no valid surface found below.");
    }

    IEnumerator MoveTo(Vector3 targetPos, Quaternion targetRot)
    {
        Vector3 sp = transform.position;
        Quaternion sr = transform.rotation;

        if (settleTime <= 0f)
        {
            transform.SetPositionAndRotation(targetPos, targetRot);
            yield break;
        }

        float t = 0f;
        while (t < 1f)
        {
            t += Time.deltaTime / settleTime;
            float s = Mathf.SmoothStep(0f, 1f, t);
            transform.SetPositionAndRotation(Vector3.Lerp(sp, targetPos, s),
                                             Quaternion.Slerp(sr, targetRot, s));
            yield return null;
        }
        transform.SetPositionAndRotation(targetPos, targetRot);
        settleRoutine = null;
    }

    bool IsIgnored(Renderer r)
    {
        if (!r.enabled || !r.gameObject.activeInHierarchy) return true;
        if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) return true;

        if (ignoreRoots != null)
            foreach (var root in ignoreRoots)
                if (root != null && r.transform.IsChildOf(root)) return true;

        if (ignoreNameContains != null)
            for (Transform t = r.transform; t != null && t != transform; t = t.parent)
                foreach (var n in ignoreNameContains)
                    if (!string.IsNullOrEmpty(n) &&
                        t.name.IndexOf(n, System.StringComparison.OrdinalIgnoreCase) >= 0)
                        return true;
        return false;
    }

    bool TryGetBounds(out Bounds bounds, out Renderer lowest)
    {
        bounds = default;
        lowest = null;
        bool first = true;

        foreach (var r in GetComponentsInChildren<Renderer>())
        {
            if (IsIgnored(r)) continue;
            if (first) { bounds = r.bounds; first = false; }
            else bounds.Encapsulate(r.bounds);

            if (lowest == null || r.bounds.min.y < lowest.bounds.min.y) lowest = r;
        }
        return !first;
    }
}