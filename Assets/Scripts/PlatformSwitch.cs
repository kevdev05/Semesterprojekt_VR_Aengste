using UnityEngine;

public class PlatformSwitch : MonoBehaviour
{

    [SerializeField] GameObject vrRig;   // XR Origin
    [SerializeField] GameObject pcSetup; // normal camera
    [SerializeField] bool forceVR;       // for testing the VR rig in the editor

    void Awake()
    {
        Debug.Log("Changing Rigs!");
        bool isVR = forceVR || Application.platform == RuntimePlatform.Android;
        if (vrRig != null)
        {
            vrRig.SetActive(isVR);
        }
        
        pcSetup.SetActive(!isVR);
    }
}
