
using Unity.Netcode;
using UnityEngine;

public class SpawnPlayer : MonoBehaviour
{
    private void Awake()
    {
        if (NetworkManager.Singleton == null)
            return;

        // Only the Quest client should teleport itself.
        if (NetworkManager.Singleton.IsServer)
            return;

        TeleportPlayer();
    }

    private void TeleportPlayer()
    {
        VrRigReferences rig =
            FindFirstObjectByType<VrRigReferences>();

        if (rig == null || rig.head == null)
        {
            Debug.LogWarning("Teleporter: VR Rig not found.");
            return;
        }

        Transform xrOrigin = rig.transform;

        // Rotate the player to match the destination.
        float rotationDifference = Mathf.DeltaAngle(
            rig.head.eulerAngles.y,
            transform.eulerAngles.y
        );

        xrOrigin.RotateAround(
            rig.head.position,
            Vector3.up,
            rotationDifference
        );

        // Move the headset to the destination position.
        xrOrigin.position = transform.position;

        Debug.Log("Quest player teleported to destination.");
    }
}
