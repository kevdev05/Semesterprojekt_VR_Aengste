
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

public class DoorSceneTrigger : NetworkBehaviour
{
    [Header("Scene Settings")]
    [SerializeField] private string destinationScene;
    public GameObject loadingIcon;

    private bool transitionStarted;

    private void OnTriggerEnter(Collider other)
    {
        if (IsPlayerCollider(other))
            RequestTransition();
    }

    public void RequestTransition()
    {
        loadingIcon.SetActive(true);
        if (!IsSpawned || transitionStarted)
            return;

        if (IsServer)
            ChangeScene();
        else
            RequestSceneChangeServerRpc();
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

        if (!IsServer)
            return;

        if (!Application.CanStreamedLevelBeLoaded(destinationScene))
        {
            Debug.LogError($"Türziel '{destinationScene}' fehlt in den Build-Szenen.", this);
            return;
        }

        var status = NetworkManager.SceneManager.LoadScene(destinationScene, LoadSceneMode.Single);
        transitionStarted = status == SceneEventProgressStatus.Started;
        if (!transitionStarted)
            Debug.LogWarning($"Szenenwechsel nach {destinationScene}: {status}", this);
    }
}
