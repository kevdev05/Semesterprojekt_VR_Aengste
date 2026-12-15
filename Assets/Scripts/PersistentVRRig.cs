
using UnityEngine;

public class PersistentVRRig : MonoBehaviour
{
    private static PersistentVRRig instance;

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);
    }
}
