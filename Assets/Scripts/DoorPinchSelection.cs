using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Hands;

public sealed class DoorPinchSelection : MonoBehaviour
{
    [SerializeField] private Material rayMaterial;
    private readonly RaycastHit[] hits = new RaycastHit[32];
    private XROrigin origin;
    private LineRenderer leftRay;
    private LineRenderer rightRay;

    private void Start()
    {
        origin = FindFirstObjectByType<XROrigin>();
        if (origin == null || !origin.CameraFloorOffsetObject)
        {
            enabled = false;
            return;
        }

        leftRay = CreateRay("Handstrahl links");
        rightRay = CreateRay("Handstrahl rechts");
    }

    private LineRenderer CreateRay(string rayName)
    {
        var obj = new GameObject(rayName);
        obj.transform.SetParent(transform, false);
        var line = obj.AddComponent<LineRenderer>();
        line.sharedMaterial = rayMaterial;
        line.positionCount = 2;
        line.startWidth = 0.004f;
        line.endWidth = 0.012f;
        line.enabled = false;
        return line;
    }

    private void Update()
    {
        UpdateHand(MetaAimHand.left, leftRay);
        UpdateHand(MetaAimHand.right, rightRay);
    }

    private void UpdateHand(MetaAimHand hand, LineRenderer line)
    {
        line.enabled = false;
        if (hand == null || !hand.isTracked.isPressed ||
            ((MetaAimFlags)hand.aimFlags.ReadValue() & MetaAimFlags.Valid) == 0)
            return;

        Transform trackingSpace = origin.CameraFloorOffsetObject.transform;
        Vector3 start = trackingSpace.TransformPoint(hand.devicePosition.ReadValue());
        Vector3 direction = trackingSpace.rotation * hand.deviceRotation.ReadValue() * Vector3.forward;
        int count = Physics.RaycastNonAlloc(start, direction, hits, 10f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
        if (count == hits.Length)
            return;

        float closest = float.PositiveInfinity;
        DoorSceneTrigger target = null;
        Vector3 end = default;
        for (int i = 0; i < count; ++i)
        {
            RaycastHit hit = hits[i];
            if (hit.distance >= closest || hit.transform.IsChildOf(origin.transform))
                continue;
            var door = hit.collider.GetComponentInParent<DoorSceneTrigger>();
            if (hit.collider.isTrigger && !door)
                continue;
            closest = hit.distance;
            end = hit.point;
            target = door;
        }

        if (!target)
            return;

        line.SetPosition(0, start);
        line.SetPosition(1, end);
        line.enabled = true;
        if (hand.indexPressed.wasPressedThisFrame)
            target.RequestTransition();
    }
}
