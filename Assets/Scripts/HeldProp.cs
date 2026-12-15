using UnityEngine;

/// <summary>
/// Shows a prop (e.g. a phone in the hand) only while the Animator plays one of the given states.
/// Runs on the host and on the headset: the Animator parameters are synced, so both show the prop at the same time.
/// Put this on the NPC (next to its Animator), not on the prop itself, because the prop gets switched off.
/// </summary>
public class HeldProp : MonoBehaviour
{
    [Tooltip("The NPC's Animator. Empty = the Animator on this object.")]
    public Animator animator;

    [Tooltip("The prop to show, e.g. the phone under the hand bone.")]
    public GameObject prop;

    [Tooltip("Animator layer with the states below.")]
    public string layer = "UpperBody";

    [Tooltip("The prop is visible while one of these states plays (also while blending into or out of them).")]
    public string[] states = { "PhoneIn", "PhoneLoop" };

    int layerIndex = -1;
    int[] hashes;

    void Start()
    {
        if (animator == null) animator = GetComponent<Animator>();
        if (animator != null) layerIndex = animator.GetLayerIndex(layer);

        hashes = new int[states.Length];
        for (int i = 0; i < states.Length; i++) hashes[i] = Animator.StringToHash(states[i]);

        if (prop != null) prop.SetActive(false);
    }

    void LateUpdate()
    {
        if (prop == null || animator == null || layerIndex < 0 || !animator.isActiveAndEnabled) return;

        bool show = Plays(animator.GetCurrentAnimatorStateInfo(layerIndex)) ||
                    (animator.IsInTransition(layerIndex) && Plays(animator.GetNextAnimatorStateInfo(layerIndex)));
        if (prop.activeSelf != show) prop.SetActive(show);
    }

    bool Plays(AnimatorStateInfo info)
    {
        foreach (int h in hashes)
            if (info.shortNameHash == h) return true;
        return false;
    }
}
