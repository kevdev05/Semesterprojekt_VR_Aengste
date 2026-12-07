
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

public class DoorSceneTrigger : NetworkBehaviour
{
    [Header("Scene Settings")]
    [SerializeField] private string destinationScene;

    private bool transitionStarted;

    private void OnTriggerEnter(Collider other)
    {
        if (!IsPlayerCollider(other))
            return;

        if (!IsSpawned || transitionStarted)
        {
            Debug.Log("Checking if transition started!");
            return;
        }
            
        Debug.Log("Continuing!");

        // The host changes the scene directly.
        if (IsServer)
        {
            Debug.Log("Server starting!");
            ChangeScene();
        }
        else
        {
            Debug.Log("Client requesting!");
            // A Quest client asks the host to change the scene.
            RequestSceneChangeServerRpc();
        }
    }

    private bool IsPlayerCollider(Collider other)
    {
        // Check the collider and all its parents for the Player tag.
        Transform currentTransform = other.transform;

        while (currentTransform != null)
        {
            Debug.Log("Triggered");
            if (currentTransform.CompareTag("Player")){
                Debug.Log("True!");
                return true;
            }

            Debug.Log("Checking parent!");
            currentTransform = currentTransform.parent;
        }

        return false;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void RequestSceneChangeServerRpc()
    {
        ChangeScene();
    }

    private void ChangeScene()
    {
        if (transitionStarted)
            return;

        transitionStarted = true;

        if (NetworkManager.Singleton == null ||
            !NetworkManager.Singleton.IsServer)
        {
            return;
        }

        NetworkManager.Singleton.SceneManager.LoadScene(
            destinationScene,
            LoadSceneMode.Single
        );
    }
}
