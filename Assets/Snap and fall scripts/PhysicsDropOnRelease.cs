using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using MixedReality.Toolkit.SpatialManipulation;

/// <summary>
/// Cube floats while held/released in air. On release, if a surface is below,
/// physics turns on and the cube falls. Otherwise it stays floating.
/// </summary>
[RequireComponent(typeof(ObjectManipulator), typeof(Rigidbody))]
public class PhysicsDropOnRelease : MonoBehaviour
{
    public LayerMask surfaceLayers = ~0;
    public float maxSearchDistance = 3f;
    [Range(0f, 1f)] public float minUpNormal = 0.7f;

    ObjectManipulator manipulator;
    Rigidbody rb;
    Collider col;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        col = GetComponent<Collider>();
        Freeze();
    }

    void OnEnable()
    {
        manipulator = GetComponent<ObjectManipulator>();
        manipulator.selectEntered.AddListener(OnGrab);
        manipulator.selectExited.AddListener(OnRelease);
    }

    void OnDisable()
    {
        if (manipulator == null) return;
        manipulator.selectEntered.RemoveListener(OnGrab);
        manipulator.selectExited.RemoveListener(OnRelease);
    }

    void OnGrab(SelectEnterEventArgs args) => Freeze();

    void OnRelease(SelectExitEventArgs args) => StartCoroutine(DecideNextFrame());

    // Wait one frame so ObjectManipulator finishes its own release logic first.
    IEnumerator DecideNextFrame()
    {
        yield return null;

        if (SurfaceBelow())
        {
            Debug.Log($"Drop: surface below, kinematic before = {rb.isKinematic}");
            rb.isKinematic = false;
            rb.useGravity = true;
            rb.WakeUp();
        }
        else
        {
            Debug.Log("Drop: no surface below, staying frozen");
            Freeze();
        }
    }

    void Freeze()
    {
        if (!rb.isKinematic)
        {
            rb.velocity = Vector3.zero;          // Unity 2022.3
            rb.angularVelocity = Vector3.zero;
        }
        rb.isKinematic = true;
    }

    bool SurfaceBelow()
    {
        Bounds b = col.bounds;
        float dist = b.extents.y + maxSearchDistance;

        return Physics.RaycastAll(b.center, Vector3.down, dist, surfaceLayers,
                                  QueryTriggerInteraction.Ignore)
                      .Any(h => !h.collider.transform.IsChildOf(transform)
                                && h.normal.y >= minUpNormal);
    }
}