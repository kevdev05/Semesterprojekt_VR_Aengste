using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Root of the networked avatar prefab (needs a NetworkObject).
/// The owner (headset) copies its real rig poses onto Head / LeftHand / RightHand.
/// Each of those three children needs a NetworkTransform with Authority Mode = Owner,
/// so the poses are sent to everyone else. Keep the prefab root at position 0 / rotation 0.
/// </summary>
public class VrAvatar : NetworkBehaviour
{
    [SerializeField] private Transform head;
    [SerializeField] private Transform leftHand;
    [SerializeField] private Transform rightHand;

    public Transform Head => head;

    [Tooltip("Renderers the owner should not see (e.g. the head mesh).")]
    [SerializeField] private Renderer[] hideForOwner;

    private VrRigReferences rig;

    public override void OnNetworkSpawn()
    {
        if (!IsOwner) return;

        rig = FindFirstObjectByType<VrRigReferences>();
        if (rig == null)
        {
            Debug.LogWarning("VrAvatar: no VrRigReferences found in the scene.", this);
        }

        foreach (Renderer r in hideForOwner)
        {
            if (r != null) r.enabled = false;
        }
    }

    private void LateUpdate()
    {
        if (!IsOwner) return;

        // Keep looking until the VR rig is found.
        if (rig == null)
            rig = FindFirstObjectByType<VrRigReferences>();

        if (rig == null) return;

        Copy(rig.head, head);
        Copy(rig.leftHand, leftHand);
        Copy(rig.rightHand, rightHand);
    }

    private static void Copy(Transform source, Transform target)
    {
        if (source == null || target == null) return;
        target.SetPositionAndRotation(source.position, source.rotation);
    }
}