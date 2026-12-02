using UnityEngine;

/// <summary>
/// Put this on the XR Origin of the headset and assign the three transforms.
/// The networked avatar copies these poses.
/// </summary>
public class VrRigReferences : MonoBehaviour
{
    public Transform head;       // the XR camera
    public Transform leftHand;   // left controller
    public Transform rightHand;  // right controller
}