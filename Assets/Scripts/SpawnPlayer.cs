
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
        // Back in SafeSpaceRoom there are two rigs for one frame: the kept one and the scene's copy,
        // which removes itself. Move the kept one (it lives in DontDestroyOnLoad).
        VrRigReferences rig = null;
        foreach (var r in FindObjectsByType<VrRigReferences>(FindObjectsSortMode.None))
            if (rig == null || r.gameObject.scene.name == "DontDestroyOnLoad")
                rig = r;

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
