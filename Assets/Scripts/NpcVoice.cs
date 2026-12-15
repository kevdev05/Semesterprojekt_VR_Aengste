using UnityEngine;

/// <summary>
/// Moves the mouth while the NPC laughs, talks or yawns, and can play matching sounds.
/// Mouth: face blend shapes (e.g. mouthOpen / mouthSmile) or, for characters without them, a jaw bone.
/// Driven by the Animator states, so it runs the same on the host and on the headset (the Animator parameters are synced).
/// Put this on the NPC (next to its Animator).
/// </summary>
public class NpcVoice : MonoBehaviour
{
    [Tooltip("The NPC's Animator. Empty = the Animator on this object.")]
    public Animator animator;

    [Tooltip("Animator states (on any layer) that move the mouth.")]
    public string[] talkStates = { "TalkIn", "TalkLoop" };
    public string[] laughStates = { "Laugh" };
    public string[] yawnStates = { "Yawn" };
    [Tooltip("Animator states of the whispering NPC (the one listening does not play them).")]
    public string[] whisperStates = { "WhisperIn", "WhisperLoop" };

    [Header("Mouth: blend shapes (on all face meshes)")]
    public string openShape = "mouthOpen";
    public string smileShape = "mouthSmile";

    [Header("Mouth: jaw bone (characters without blend shapes)")]
    [Tooltip("Jaw bone to rotate. Leave empty if the face has blend shapes.")]
    public Transform jaw;
    [Tooltip("Local axis of the jaw bone that opens the mouth.")]
    public Vector3 jawAxis = Vector3.forward;
    [Tooltip("Jaw rotation in degrees when the mouth is fully open.")]
    public float jawOpenDegrees = 20f;

    [Header("How the mouth moves (0-100)")]
    [Range(0f, 100f)] public float talkOpen = 55f;
    [Tooltip("Syllables per second when talking.")]
    public float syllablesPerSecond = 4.5f;
    [Range(0f, 100f)] public float laughOpen = 75f;
    [Range(0f, 100f)] public float laughSmile = 90f;
    [Tooltip("'Ha' pulses per second when laughing.")]
    public float laughPulses = 4f;
    [Range(0f, 100f)] public float yawnOpen = 100f;
    [Tooltip("Smile while the Animator Bool below is on (TherapistControl turns it on for the laughing NPC).")]
    [Range(0f, 100f)] public float steadySmile = 60f;
    public string smileBool = "Smile";

    [Header("Sound (optional: leave empty for no sound)")]
    [Tooltip("One of these plays when a laugh starts.")]
    public AudioClip[] laughClips = new AudioClip[0];
    [Tooltip("One of these loops while the NPC talks.")]
    public AudioClip[] talkClips = new AudioClip[0];
    [Tooltip("One of these plays when a yawn starts.")]
    public AudioClip[] yawnClips = new AudioClip[0];
    [Tooltip("One of these loops while the NPC whispers.")]
    public AudioClip[] whisperClips = new AudioClip[0];
    [Range(0f, 1f)] public float volume = 0.8f;
    [Tooltip("Whispering is played this much quieter than the other sounds.")]
    [Range(0f, 1f)] public float whisperVolume = 0.5f;

    enum Mode { None, Talk, Laugh, Yawn, Whisper }

    int[] talkHashes, laughHashes, yawnHashes, whisperHashes;
    SkinnedMeshRenderer[] faces;
    int[] openIndex, smileIndex;
    float open, smile;          // current weights (0-100)
    float seed;
    Mode lastMode;
    AudioSource source;
    Quaternion jawRest;
    int smileHash;              // 0 = the Animator has no smile Bool

    void Start()
    {
        if (animator == null) animator = GetComponent<Animator>();
        foreach (var p in animator.parameters)
            if (p.name == smileBool && p.type == AnimatorControllerParameterType.Bool) smileHash = p.nameHash;
        talkHashes = Hashes(talkStates);
        laughHashes = Hashes(laughStates);
        yawnHashes = Hashes(yawnStates);
        whisperHashes = Hashes(whisperStates);
        seed = Random.value * 100f;
        if (jaw != null) jawRest = jaw.localRotation;

        // Every mesh with the mouth shapes (head, teeth, beard, ...) moves together.
        var all = GetComponentsInChildren<SkinnedMeshRenderer>(true);
        int count = 0;
        foreach (var r in all) if (r.sharedMesh != null && r.sharedMesh.GetBlendShapeIndex(openShape) >= 0) count++;
        faces = new SkinnedMeshRenderer[count];
        openIndex = new int[count];
        smileIndex = new int[count];
        int i = 0;
        foreach (var r in all)
        {
            if (r.sharedMesh == null || r.sharedMesh.GetBlendShapeIndex(openShape) < 0) continue;
            faces[i] = r;
            openIndex[i] = r.sharedMesh.GetBlendShapeIndex(openShape);
            smileIndex[i] = r.sharedMesh.GetBlendShapeIndex(smileShape);
            i++;
        }
    }

    void LateUpdate()
    {
        if (animator == null || !animator.isActiveAndEnabled) return;

        Mode mode = CurrentMode(out float stateTime);
        float t = Time.time + seed;
        float wantOpen = 0f, wantSmile = 0f;

        switch (mode)
        {
            case Mode.Talk:
            {
                // Syllables, with short breaks now and then (the neighbour gets a word in).
                float speaking = Mathf.PerlinNoise(t * 0.35f, seed) > 0.38f ? 1f : 0f;
                float syllable = Mathf.Abs(Mathf.Sin(t * Mathf.PI * syllablesPerSecond)) * (0.5f + 0.5f * Mathf.PerlinNoise(t * 3f, seed + 7f));
                wantOpen = talkOpen * syllable * speaking;
                wantSmile = 10f;
                break;
            }
            case Mode.Laugh:
            {
                // Smile the whole time, the mouth opens in "ha" pulses; softer at the start and the end.
                float envelope = Mathf.Clamp01(stateTime / 0.1f) * Mathf.Clamp01((1f - stateTime) / 0.2f);
                wantSmile = laughSmile * Mathf.Clamp01(stateTime / 0.05f) * Mathf.Clamp01((1f - stateTime) / 0.1f);
                wantOpen = laughOpen * envelope * (0.4f + 0.6f * Mathf.Abs(Mathf.Sin(t * Mathf.PI * laughPulses)));
                break;
            }
            case Mode.Yawn:
                // Wide open in the middle of the yawn.
                wantOpen = yawnOpen * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.12f, 0.3f, stateTime))
                                    * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.85f, 0.68f, stateTime));
                break;
        }

        if (smileHash != 0 && animator.GetBool(smileHash)) wantSmile = Mathf.Max(wantSmile, steadySmile);

        float k = 1f - Mathf.Exp(-(mode == Mode.Yawn ? 6f : 20f) * Time.deltaTime);
        open = Mathf.Lerp(open, wantOpen, k);
        smile = Mathf.Lerp(smile, wantSmile, 1f - Mathf.Exp(-8f * Time.deltaTime));
        for (int i = 0; i < faces.Length; i++)
        {
            if (faces[i] == null) continue;
            faces[i].SetBlendShapeWeight(openIndex[i], open);
            if (smileIndex[i] >= 0) faces[i].SetBlendShapeWeight(smileIndex[i], smile);
        }
        if (jaw != null)
            jaw.localRotation = jawRest * Quaternion.AngleAxis(jawOpenDegrees * open / 100f, jawAxis);

        if (mode != lastMode) PlaySound(mode);
        lastMode = mode;
    }

    /// <summary>Which mouth movement the Animator asks for right now (any layer). stateTime: 0..1 through the state.</summary>
    Mode CurrentMode(out float stateTime)
    {
        stateTime = 0f;
        for (int layer = 0; layer < animator.layerCount; layer++)
        {
            // While blending out of a state, the mouth already closes.
            var info = animator.IsInTransition(layer) ? animator.GetNextAnimatorStateInfo(layer) : animator.GetCurrentAnimatorStateInfo(layer);
            if (Has(laughHashes, info)) { stateTime = Mathf.Clamp01(info.normalizedTime); return Mode.Laugh; }
            if (Has(yawnHashes, info)) { stateTime = Mathf.Clamp01(info.normalizedTime); return Mode.Yawn; }
            if (Has(talkHashes, info)) return Mode.Talk;
            if (Has(whisperHashes, info)) return Mode.Whisper;   // sound only, the mouth stays as it is
        }
        return Mode.None;
    }

    void PlaySound(Mode mode)
    {
        AudioClip[] clips = mode == Mode.Laugh ? laughClips : mode == Mode.Talk ? talkClips : mode == Mode.Yawn ? yawnClips : mode == Mode.Whisper ? whisperClips : null;
        if (source != null && (mode == Mode.None || source.loop)) source.Stop();
        if (clips == null || clips.Length == 0) return;

        if (source == null)
        {
            // 3D sound from the head, so the patient hears where it comes from.
            Transform head = animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Head) : transform;
            source = head.gameObject.AddComponent<AudioSource>();
            source.spatialBlend = 1f;
            source.playOnAwake = false;
            source.minDistance = 1f;
            source.maxDistance = 15f;
        }
        source.clip = clips[Random.Range(0, clips.Length)];
        source.loop = mode == Mode.Talk || mode == Mode.Whisper;
        source.volume = mode == Mode.Whisper ? volume * whisperVolume : volume;
        source.Play();
        if (source.loop) source.timeSamples = Random.Range(0, source.clip.samples);   // not the same words every time
    }

    static int[] Hashes(string[] names)
    {
        var h = new int[names.Length];
        for (int i = 0; i < names.Length; i++) h[i] = Animator.StringToHash(names[i]);
        return h;
    }

    static bool Has(int[] hashes, AnimatorStateInfo info)
    {
        foreach (int h in hashes)
            if (info.shortNameHash == h) return true;
        return false;
    }
}
