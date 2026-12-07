using System;
using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;
using Unity.Netcode.Components;

/// <summary>
/// Controls the audience of Szene 1. Runs on the PC (host) only; animations and head turns reach the headset over the network.
///
/// The therapist chooses one of three stages (Niedrig / Mittel / Hoch). Every NPC has a fixed role per stage
/// (fields "Niedrig", "Mittel", "Hoch" on each NPC). A role is never done the whole time: it alternates with
/// looking at the patient at random times, and two NPCs never start a nod, head shake, laugh or yawn together.
/// A stage change reaches the NPCs one after another, not all at once.
///
/// Random glances and random chair movements continue in the background for NPCs who look at the patient.
/// NPCs with more than one sitting idle ("Idle Count") change their sitting idle now and then, one NPC at a time.
/// If more than two NPCs whisper in a stage, neighbours form pairs that can change after a pause.
///
/// Animations: each role uses an Animator parameter (see "Parameters"). As long as NPC_Shared.controller has
/// no state for it, only the head movement is shown. A new animation needs a state using that parameter, no code.
/// </summary>
public class TherapistControl : MonoBehaviour
{
    public enum Stage { Niedrig, Mittel, Hoch }

    public enum Role
    {
        Attentive,      // looks at the patient, nods now and then
        Whisper,        // whispers with the neighbour (they take turns), looks at the patient now and then
        TalkLoud,       // talks loudly with the neighbour, looks at the patient now and then
        Phone,          // looks at the phone, looks up at the patient now and then
        ArmsCrossed,    // arms crossed, shakes the head now and then
        Laugh,          // laughs at the patient now and then
        Yawn            // yawns now and then
    }

    [Serializable]
    public class Npc
    {
        [Tooltip("Where the NPC sits (seen from the patient).")]
        public string label;
        public Animator animator;
        [Tooltip("Mirror the head shake: shake towards the table.")]
        public bool mirrorHeadShake;
        [Tooltip("Animator Bools that are on the whole time.")]
        public string[] startOn = new string[0];
        [Tooltip("How many sitting idles fit this NPC (Animator states Idle0, Idle1, ... filled in its override controller). " +
                 "With more than one, the NPC changes its sitting idle now and then.")]
        [Range(1, 3)] public int idleCount = 1;
        [Tooltip("Sitting idle (0, 1, 2) whose legs point to the NPC's left, e.g. crossed legs. While the NPC whispers or talks " +
                 "with someone on its right, this idle plays mirrored (legs towards the partner). -1 = none.")]
        [Range(-1, 2)] public int legsLeftIdle = -1;
        [Tooltip("How many nod types fit this NPC (Animator states HeadNod0, HeadNod1, ... filled in its override controller). " +
                 "Each nod picks one at random, never the same twice in a row.")]
        [Range(1, 3)] public int nodCount = 1;
        [Tooltip("How many head shake types fit this NPC (Animator states HeadShake0, HeadShake1, filled in its override controller). " +
                 "Each head shake picks one at random.")]
        [Range(1, 2)] public int shakeCount = 1;
        [Tooltip("Small restless movements (Animator Trigger or Bool, e.g. FidgetFeet, RubbingArm), one at random now and then " +
                 "from the 'Fidget From' stage on. A Bool stays on for 'Fidget Hold' seconds.")]
        public string[] fidgets = new string[0];

        [Header("Role per stage")]
        public Role niedrig = Role.Attentive;
        public Role mittel = Role.Attentive;
        public Role hoch = Role.Attentive;

        [NonSerialized] public HeadLookAt headLook;
        [NonSerialized] public Transform defaultTarget;      // look target set in the scene (used while no headset is connected)
        [NonSerialized] public ChairSwivel chair;
        [NonSerialized] public NetworkAnimator netAnimator;
        [NonSerialized] public int armFitLayer;              // additive correction layer (always on)
        [NonSerialized] public int headLayer;                // layer of the head gestures (nod, head shake)
        [NonSerialized] public bool hasRole;                 // false until the first role is applied
        [NonSerialized] public Role role;                    // role being played right now
        [NonSerialized] public Npc partner;                  // Whisper/TalkLoud: the neighbour
        [NonSerialized] public bool acting;                  // Whisper/TalkLoud/Phone: true = doing it, false = looking at the patient
        [NonSerialized] public bool partnerActing;           // what the partner (pair leader) wants this NPC to do next
        [NonSerialized] public bool speaker;                 // Whisper: true = whispers, false = turns the head and listens
        [NonSerialized] public bool whisperSpare;            // should whisper in this stage; waits for a partner (looks at the patient meanwhile)
        [NonSerialized] public int idle;                     // sitting idle playing right now
        [NonSerialized] public int nodType;                  // nod type the next nod will use
        [NonSerialized] public float nextIdle;               // time of the next sitting idle change
        [NonSerialized] public float nextFidget = -1f;       // time of the next fidget (-1: not planned yet)
        [NonSerialized] public string fidgetOn;              // fidget Bool that is on right now
        [NonSerialized] public float fidgetEnd;              // time to switch it off
        [NonSerialized] public float nextSwitch;             // time to switch between acting and looking at the patient
        [NonSerialized] public float nextGesture;            // time of the next nod / head shake / laugh / yawn
        [NonSerialized] public float nextGlance, glanceEnd;  // random looking
        [NonSerialized] public float nextChair;              // time of the next chair move
        [NonSerialized] public float chairRate;              // slider value the next move was planned with
        [NonSerialized] public bool busy;                    // an animation is running (chair waits)

        public bool Usable => animator != null && animator.isActiveAndEnabled;

        public Role RoleIn(Stage s) => s == Stage.Niedrig ? niedrig : s == Stage.Mittel ? mittel : hoch;
    }

    public Npc[] npcs = new Npc[0];

    [Header("Stage")]
    [Tooltip("Stage of the audience. Can be changed while playing (later with the slider in the therapist window).")]
    public Stage stage = Stage.Niedrig;
    [Tooltip("A stage change reaches the NPCs one after another, in random order: seconds between two NPCs (or a pair, " +
             "which changes together) starting to change. Keep the shortest value at least as long as the slowest blend " +
             "(about 2.5 s), then never more than two NPCs move at the same time.")]
    public Vector2 changeStep = new Vector2(2.5f, 4f);

    [Header("Now and then (seconds: shortest, longest)")]
    public Vector2 nodEvery = new Vector2(8f, 20f);
    public Vector2 headShakeEvery = new Vector2(7f, 16f);
    public Vector2 laughEvery = new Vector2(6f, 14f);
    public Vector2 yawnEvery = new Vector2(14f, 28f);
    [Tooltip("Whispering lasts this long, then the pair looks at the patient for 'Whisper Pause'.")]
    public Vector2 whisperFor = new Vector2(6f, 14f);
    public Vector2 whisperPause = new Vector2(3f, 7f);
    public Vector2 talkFor = new Vector2(8f, 16f);
    public Vector2 talkPause = new Vector2(2f, 5f);
    public Vector2 phoneFor = new Vector2(8f, 20f);
    public Vector2 phonePause = new Vector2(2f, 5f);
    [Tooltip("At least this many seconds between two nods, head shakes, laughs or yawns of different NPCs.")]
    public float gestureGap = 6f;

    [Header("Whisper pairs")]
    [Tooltip("Only neighbours closer than this (metres) whisper together.")]
    public float whisperPairDistance = 1.5f;
    [Tooltip("If more than two NPCs whisper in a stage, the pairs can change after a pause. Chance per pause (0..1).")]
    [Range(0f, 1f)] public float whisperSwapChance = 0.5f;

    [Header("Sitting idles")]
    [Tooltip("An NPC with more than one sitting idle changes it after this many seconds (shortest, longest).")]
    public Vector2 idleEvery = new Vector2(25f, 60f);
    [Tooltip("At least this many seconds between two NPCs changing their sitting idle.")]
    public float idleGap = 6f;

    [Header("Fidgeting (restless movements, set per NPC)")]
    [Tooltip("NPCs fidget from this stage on (calm in the stages before).")]
    public Stage fidgetFrom = Stage.Mittel;
    [Tooltip("Seconds between two fidgets of one NPC (shortest, longest).")]
    public Vector2 fidgetEvery = new Vector2(25f, 50f);
    [Tooltip("A fidget Bool (e.g. RubbingArm) stays on this many seconds (shortest, longest).")]
    public Vector2 fidgetHold = new Vector2(4f, 8f);
    [Tooltip("Fidget Bool with a looping clip whose length depends on the stage (the restless feet).")]
    public string feetFidget = "FidgetFeet";
    [Tooltip("Seconds the feet fidget lasts in Mittel (shortest, longest). About 2 s = the clip once.")]
    public Vector2 feetHold = new Vector2(2f, 2.5f);
    [Tooltip("Seconds the feet fidget lasts in Hoch (shortest, longest): the feet keep moving longer.")]
    public Vector2 feetHoldHoch = new Vector2(6f, 10f);
    [Tooltip("At least this many seconds between two NPCs starting to fidget.")]
    public float fidgetGap = 4f;

    [Header("Parameters (Animator)")]
    public string nodTrigger = "HeadNod";
    public string headShakeTrigger = "HeadShake";
    public string laughTrigger = "Laugh";
    public string yawnTrigger = "Yawn";
    public string whisperBool = "Whisper";
    public string talkBool = "TalkLoud";
    public string phoneBool = "Phone";
    public string armsCrossedBool = "ArmsCrossed";
    [Tooltip("Bool: the NPC smiles the whole time (on for the laughing NPC, read by NpcVoice).")]
    public string smileBool = "Smile";
    [Tooltip("Bool: mirror the whisper / loud talk so the NPC turns to the left (partner on its left).")]
    public string whisperMirrorBool = "WhisperMirror";
    [Tooltip("Int: which sitting idle (state Idle0, Idle1, ...) plays.")]
    public string idleInt = "Idle";
    [Tooltip("Int: which nod type (state HeadNod0, HeadNod1, ...) the next nod uses.")]
    public string nodTypeInt = "NodType";
    [Tooltip("Int: which head shake type (state HeadShake0, HeadShake1) the next head shake uses.")]
    public string shakeTypeInt = "ShakeType";

    [Header("Random looking")]
    [Tooltip("NPCs who look at the patient glance away now and then.")]
    public bool randomGlances = true;
    [Tooltip("Seconds an NPC looks at the patient before it glances away (shortest, longest).")]
    public Vector2 lookAtPatient = new Vector2(12f, 30f);
    [Tooltip("Seconds a glance lasts (shortest, longest).")]
    public Vector2 lookAway = new Vector2(1.5f, 4f);
    [Tooltip("Largest head turn away from the patient, in degrees. Small turns are much more frequent.")]
    [Range(10f, 70f)] public float maxTurn = 55f;
    [Tooltip("How many NPCs may look away at the same time.")]
    public int maxAway = 2;
    [Tooltip("At least this many seconds between two NPCs starting to look away.")]
    public float minGap = 1.5f;

    [Header("Random chairs")]
    [Tooltip("Chairs turn a little now and then. (How often: slider on each chair's Chair Swivel.)")]
    public bool randomChairs = true;
    [Tooltip("How many chairs may move at the same time.")]
    public int maxChairs = 1;
    [Tooltip("After an animation, the chair waits at least this many seconds (shortest, longest).")]
    public Vector2 chairWait = new Vector2(3f, 6f);

    /// <summary>Stage the NPCs are playing (or moving to) right now.</summary>
    public Stage CurrentStage => appliedStage;

    /// <summary>Called on the host whenever the stage changes.</summary>
    public event Action<Stage> StageChanged;

    readonly List<HeadLookAt> heads = new List<HeadLookAt>();
    readonly List<Npc> toChange = new List<Npc>();   // NPCs still to change to the new stage (in this order)
    float nextChange;
    Stage appliedStage;
    float lastGlance = -100f;
    float lastGesture = -100f;
    float lastIdleChange = -100f;
    float lastFidget = -100f;
    readonly List<Npc> spares = new List<Npc>();
    bool initialized;
    Transform assignedQuestHead;
    bool questHeadAssigned;

    static readonly int MirrorHash = Animator.StringToHash("MirrorHeadShake");
    static readonly int OffsetHash = Animator.StringToHash("IdleOffset");
    const string HoldTag = "Hold";

    /// <summary>For the therapist window: 0 = Niedrig, 1 = Mittel, 2 = Hoch.</summary>
    public void SetStage(int index) => SetStage((Stage)Mathf.Clamp(index, 0, 2));

    public void SetStage(Stage s)
    {
        stage = s;
        if (!initialized || s == appliedStage) return;
        appliedStage = s;

        // The NPCs change one after another in random order (see UpdateStageChange).
        toChange.Clear();
        foreach (var n in npcs)
            if (n.Usable) toChange.Insert(UnityEngine.Random.Range(0, toChange.Count + 1), n);
        nextChange = Time.time + 0.5f;

        Debug.Log("Audience stage: " + s);
        StageChanged?.Invoke(s);
    }

    void InitializeHost()
    {
        for (int i = 0; i < npcs.Length; i++)
        {
            var n = npcs[i];
            if (!n.Usable) continue;

            n.headLook = n.animator.GetComponent<HeadLookAt>();
            if (n.headLook != null) { heads.Add(n.headLook); n.defaultTarget = n.headLook.target; }
            n.netAnimator = n.animator.GetComponent<NetworkAnimator>();
            n.chair = n.animator.GetComponentInParent<ChairSwivel>();
            n.armFitLayer = n.animator.GetLayerIndex("ArmFit");
            n.headLayer = n.animator.GetLayerIndex("Head");

            n.animator.SetBool(MirrorHash, n.mirrorHeadShake);
            n.animator.SetFloat(OffsetHash, i / (float)npcs.Length);
            foreach (var p in n.startOn) n.animator.SetBool(p, true);

            // Start in a random sitting idle, without a transition.
            n.idle = UnityEngine.Random.Range(0, Mathf.Max(1, n.idleCount));
            if (HasParameter(n.animator, idleInt))
            {
                n.animator.SetInteger(idleInt, IdleValue(n));
                n.animator.Play(IdleState(n), 0, UnityEngine.Random.value);
            }
            n.nextIdle = Time.time + RandomIn(idleEvery) * UnityEngine.Random.Range(0.3f, 1f);

            n.nodType = UnityEngine.Random.Range(0, Mathf.Max(1, n.nodCount));
            SetInt(n, nodTypeInt, n.nodType);
            SetInt(n, shakeTypeInt, UnityEngine.Random.Range(0, Mathf.Max(1, n.shakeCount)));

            n.nextGlance = Time.time + UnityEngine.Random.Range(2f, lookAtPatient.y);
            FirstChairMove(n);
        }

        appliedStage = stage;
        foreach (var n in npcs)
            if (n.Usable) ApplyRole(n);

        initialized = true;
        Debug.Log("TherapistControl initialized on host. Stage: " + appliedStage);
    }

    void Update()
    {
        var nm = NetworkManager.Singleton;

        // Do nothing until networking is running as host.
        if (nm == null || !nm.IsListening || !nm.IsServer)
            return;

        if (!initialized)
            InitializeHost();

        TryAssignQuestHead();

        // Stage changed in the Inspector while playing.
        if (stage != appliedStage) SetStage(stage);

        UpdateStageChange();

        foreach (var n in npcs)
            if (n.Usable && n.hasRole) UpdateRole(n);

        UpdateWhisperPairs();
        UpdateIdles();
        UpdateFidgets();
        UpdateGlances();
        UpdateChairs();
    }

    // ------------------------------------------------ roles

    /// <summary>
    /// After a stage change: the next NPC takes its new role. Its partner (the whisper partner of now, or the
    /// loud-talk partner of the new stage) changes at the same moment, so a pair never falls apart for long.
    /// </summary>
    /// <summary>
    /// A stage change is running (until the last NPC has finished blending). Meanwhile nothing else starts on its own
    /// (no idle changes, fidgets, pauses, laughs or yawns), so at most two NPCs move at the same time.
    /// </summary>
    bool StageChanging => toChange.Count > 0 || Time.time < nextChange;

    static readonly string[] BodyLayers = { "Base Layer", "UpperBody", "ArmsCrossed" };

    /// <summary>How many NPCs are blending their body from one animation to another right now.</summary>
    int BlendingCount()
    {
        int count = 0;
        foreach (var n in npcs)
        {
            if (!n.Usable) continue;
            foreach (var layer in BodyLayers)
            {
                int i = n.animator.GetLayerIndex(layer);
                if (i >= 0 && n.animator.IsInTransition(i)) { count++; break; }
            }
        }
        return count;
    }

    void UpdateStageChange()
    {
        if (toChange.Count == 0 || Time.time < nextChange) return;
        var n = toChange[0];
        var p = n.partner ?? (n.RoleIn(appliedStage) == Role.TalkLoud ? FindPartner(n, Role.TalkLoud) : null);

        // Still blending (e.g. a laugh that started before the change): wait, never more than two at once.
        int changing = p != null && toChange.Contains(p) ? 2 : 1;
        if (BlendingCount() + changing > 2) { nextChange = Time.time + 0.3f; return; }

        toChange.RemoveAt(0);
        if (!n.Usable) return;

        ApplyRole(n);
        if (p != null && toChange.Remove(p)) ApplyRole(p);
        nextChange = Time.time + RandomIn(changeStep);
    }

    /// <summary>Starts the NPC's role for the current stage.</summary>
    void ApplyRole(Npc n)
    {
        Role r = n.RoleIn(appliedStage);
        if (n.role == Role.Whisper && n.partner != null) BreakPair(n);

        // Whisperers wait (looking at the patient) until UpdateWhisperPairs gives them a partner.
        n.whisperSpare = r == Role.Whisper;
        n.partner = null;
        StartRole(n, r == Role.Whisper ? Role.Attentive : r);
    }

    void StartRole(Npc n, Role r)
    {
        n.role = r;
        n.hasRole = true;

        SetBool(n, whisperBool, false);
        SetBool(n, talkBool, false);
        SetBool(n, phoneBool, r == Role.Phone);
        SetBool(n, armsCrossedBool, r == Role.ArmsCrossed);
        SetBool(n, smileBool, r == Role.Laugh);

        // Whisper partners are set by Pair(), loud talkers talk with their nearest neighbour.
        if (r == Role.TalkLoud) n.partner = FindPartner(n, r);
        else if (r != Role.Whisper) n.partner = null;
        RefreshIdle(n);

        if (r == Role.Whisper || r == Role.TalkLoud || r == Role.Phone)
        {
            if (!IsLeader(n)) n.partnerActing = true;
            SetActing(n, true);
            // In a pair only the leader decides when to pause; the partner follows.
            n.nextSwitch = IsLeader(n) ? Time.time + RandomIn(ActFor(n)) : float.MaxValue;
        }
        else
        {
            n.acting = false;
            if (n.headLook != null) n.headLook.LookAtPatient();
        }

        // First gesture somewhere within the normal interval, so the NPCs don't start together.
        n.nextGesture = Time.time + RandomIn(GestureEvery(r)) * UnityEngine.Random.Range(0.3f, 1f);
        n.nextGlance = Time.time + RandomIn(lookAtPatient) * 0.5f;
    }

    void UpdateRole(Npc n)
    {
        // Whisper / talk / phone: switch between doing it and looking at the patient.
        if ((n.role == Role.Whisper || n.role == Role.TalkLoud || n.role == Role.Phone) && Time.time >= n.nextSwitch && !StageChanging)
        {
            if (IsLeader(n))
            {
                // After a pause, a whisper pair may split up so other neighbours can whisper.
                if (!n.acting && n.role == Role.Whisper && n.partner != null &&
                    WhisperCandidates() > 2 && UnityEngine.Random.value < whisperSwapChance)
                {
                    BreakPair(n);
                    return;
                }
                SetActing(n, !n.acting);
                n.nextSwitch = Time.time + RandomIn(n.acting ? ActFor(n) : ActPause(n));
                var p = n.partner;
                if (p != null && p.role == n.role)
                {
                    p.partnerActing = n.acting;
                    p.nextSwitch = Time.time + UnityEngine.Random.Range(0.2f, 1f); // not exactly together
                }
            }
            else
            {
                SetActing(n, n.partnerActing);
                n.nextSwitch = float.MaxValue;
            }
        }

        // Nod / head shake / laugh / yawn now and then, never two NPCs at the same moment.
        string trigger = GestureTrigger(n.role);
        if (trigger == null || Time.time < n.nextGesture) return;
        bool headFree = n.headLook == null || !n.headLook.IsGlancing;
        // Laughs and yawns keep their timing (they may start shortly after another NPC's nod or head shake),
        // but wait while the stage changes.
        bool keepsTiming = trigger == laughTrigger || trigger == yawnTrigger;
        if (!headFree || (!keepsTiming && Time.time < lastGesture + gestureGap) || (keepsTiming && StageChanging))
        {
            n.nextGesture = Time.time + UnityEngine.Random.Range(0.5f, 2f); // try again a bit later
            return;
        }
        Fire(n, trigger);
        if (trigger == nodTrigger && n.nodCount > 1)
        {
            // Choose the next nod type now, so it has reached the headset long before the next nod.
            int next = UnityEngine.Random.Range(0, n.nodCount - 1);
            n.nodType = next >= n.nodType ? next + 1 : next;
            SetInt(n, nodTypeInt, n.nodType);
        }
        if (trigger == headShakeTrigger && n.shakeCount > 1)
            SetInt(n, shakeTypeInt, UnityEngine.Random.Range(0, n.shakeCount));   // already for the next head shake
        lastGesture = Time.time;
        n.nextGesture = Time.time + RandomIn(GestureEvery(n.role));
        n.nextGlance = Mathf.Max(n.nextGlance, Time.time + 3f);
    }

    void SetActing(Npc n, bool on)
    {
        n.acting = on;
        var h = n.headLook;
        switch (n.role)
        {
            case Role.Whisper:
            case Role.TalkLoud:
                if (n.role == Role.Whisper)
                {
                    // Whispering: one whispers, the other turns the head and listens. Each round the pair
                    // leader picks who whispers, so they take turns at random.
                    if (on && IsLeader(n))
                    {
                        n.speaker = n.partner == null || UnityEngine.Random.value < 0.5f;
                        var p = n.partner;
                        if (p != null && p.partner == n)
                        {
                            p.speaker = !n.speaker;
                            if (p.role == Role.Whisper && p.acting) SetBool(p, whisperBool, p.speaker);
                        }
                    }
                    SetBool(n, whisperMirrorBool, PartnerOnLeft(n));
                    SetBool(n, whisperBool, on && n.speaker);
                }
                else
                {
                    SetBool(n, whisperMirrorBool, PartnerOnLeft(n));   // the talk animation turns to the right
                    SetBool(n, talkBool, on);
                }
                if (h != null)
                {
                    if (on && n.partner != null && n.partner.headLook != null) h.LookAtPerson(n.partner.headLook);
                    else h.LookAtPatient();
                }
                break;
            case Role.Phone:
                if (h != null)
                {
                    if (on) h.LookDown(); else h.LookAtPatient();
                }
                break;
        }
    }

    // ------------------------------------------------ whisper pairs

    /// <summary>How many NPCs should whisper in this stage.</summary>
    int WhisperCandidates()
    {
        int count = 0;
        foreach (var n in npcs)
            if (n.Usable && n.RoleIn(appliedStage) == Role.Whisper) count++;
        return count;
    }

    /// <summary>Gives waiting whisperers a partner: a random pair of neighbours.</summary>
    void UpdateWhisperPairs()
    {
        spares.Clear();
        foreach (var n in npcs)
            if (n.Usable && n.hasRole && n.whisperSpare && n.partner == null) spares.Add(n);

        while (spares.Count >= 2)
        {
            // Shuffle, then take the first pair of neighbours.
            for (int i = spares.Count - 1; i > 0; i--)
            {
                int j = UnityEngine.Random.Range(0, i + 1);
                (spares[i], spares[j]) = (spares[j], spares[i]);
            }
            bool paired = false;
            for (int i = 0; i < spares.Count && !paired; i++)
                for (int j = i + 1; j < spares.Count && !paired; j++)
                {
                    var a = spares[i];
                    var b = spares[j];
                    if (Vector3.Distance(a.animator.transform.position, b.animator.transform.position) > whisperPairDistance) continue;
                    Pair(a, b);
                    spares.Remove(a);
                    spares.Remove(b);
                    paired = true;
                }
            if (!paired) return;
        }
    }

    void Pair(Npc a, Npc b)
    {
        a.partner = b;
        b.partner = a;
        Npc leader = IsLeader(a) ? a : b;
        StartRole(leader, Role.Whisper);            // the leader picks who whispers first
        StartRole(leader == a ? b : a, Role.Whisper);
    }

    /// <summary>Ends a whisper pair. Both look at the patient until they get a (maybe new) partner.</summary>
    void BreakPair(Npc n)
    {
        var p = n.partner;
        n.partner = null;
        StartRole(n, Role.Attentive);
        if (p != null && p.partner == n)
        {
            p.partner = null;
            StartRole(p, Role.Attentive);
        }
    }

    /// <summary>Is the partner on the NPC's left side? (The whisper animation leans to the right.)</summary>
    static bool PartnerOnLeft(Npc n)
    {
        if (n.partner == null) return false;
        Vector3 toPartner = n.partner.animator.transform.position - n.animator.transform.position;
        return Vector3.Dot(toPartner, n.animator.transform.right) < 0f;
    }

    // ------------------------------------------------ sitting idles

    const int MirroredIdle = 3;   // Animator: Idle 0-2 = states Idle0-Idle2, Idle 3-5 = the same idles mirrored (Idle0Mirrored, ...)

    /// <summary>Plays the sitting idle mirrored if its legs would point away from the partner.</summary>
    static bool MirrorIdle(Npc n) => n.idle == n.legsLeftIdle && n.partner != null && !PartnerOnLeft(n);

    static int IdleValue(Npc n) => n.idle + (MirrorIdle(n) ? MirroredIdle : 0);

    static string IdleState(Npc n) => "Idle" + n.idle + (MirrorIdle(n) ? "Mirrored" : "");

    /// <summary>After a partner change: turn the legs towards the new partner (slow blend, like re-crossing the legs).
    /// Without a partner the legs stay as they are until the next idle change.</summary>
    void RefreshIdle(Npc n)
    {
        if (n.partner != null && n.Usable && HasParameter(n.animator, idleInt) && n.animator.GetInteger(idleInt) != IdleValue(n))
            n.animator.SetInteger(idleInt, IdleValue(n));
    }

    /// <summary>Now and then an NPC changes to another of its sitting idles (slow blend, set in the Animator) and turns its chair a little.</summary>
    void UpdateIdles()
    {
        if (Time.time < lastIdleChange + idleGap || StageChanging) return;
        foreach (var n in npcs)
        {
            if (!n.Usable || n.idleCount < 2 || Time.time < n.nextIdle) continue;
            if (IsAnimating(n) || (n.headLook != null && n.headLook.IsGlancing))
            {
                n.nextIdle = Time.time + UnityEngine.Random.Range(1f, 3f); // not during a gesture: try again a bit later
                continue;
            }
            int next = UnityEngine.Random.Range(0, n.idleCount - 1);
            if (next >= n.idle) next++;                                     // always a different idle
            n.idle = next;
            n.animator.SetInteger(idleInt, IdleValue(n));
            n.nextIdle = Time.time + RandomIn(idleEvery);

            // Changing the sitting position also moves the chair a little, as if the NPC pushed it.
            if (n.chair != null && n.chair.isActiveAndEnabled)
            {
                n.chair.StartMove();
                n.nextChair = Time.time + n.chair.Duration + RandomIn(chairWait);
            }
            lastIdleChange = Time.time;
            return;                                                         // one NPC at a time
        }
    }

    // ------------------------------------------------ fidgeting

    /// <summary>From 'Fidget From' on, NPCs with fidgets move restlessly now and then (one NPC at a time).</summary>
    void UpdateFidgets()
    {
        foreach (var n in npcs)
        {
            if (!n.Usable || n.fidgets == null || n.fidgets.Length == 0) continue;

            // A fidget Bool is on: switch it off after its time (or right away in a calm stage).
            if (n.fidgetOn != null)
            {
                if (Time.time < n.fidgetEnd && appliedStage >= fidgetFrom) continue;
                SetBool(n, n.fidgetOn, false);
                n.fidgetOn = null;
                n.nextFidget = Time.time + RandomIn(fidgetEvery);
                continue;
            }

            if (appliedStage < fidgetFrom) { n.nextFidget = -1f; continue; }
            if (StageChanging) continue;                                       // calm while the stage changes
            if (n.nextFidget < 0f)          // stage just started: first fidget somewhere within the interval
                n.nextFidget = Time.time + RandomIn(fidgetEvery) * UnityEngine.Random.Range(0.3f, 1f);
            if (Time.time < n.nextFidget) continue;

            // Not during another body animation (nods and held poses are fine) and not together with another NPC.
            if (Time.time < lastFidget + fidgetGap || IsAnimating(n, ignoreHead: true))
            {
                n.nextFidget = Time.time + UnityEngine.Random.Range(1f, 3f); // try again a bit later
                continue;
            }

            string p = n.fidgets[UnityEngine.Random.Range(0, n.fidgets.Length)];
            if (ParameterType(n.animator, p) == AnimatorControllerParameterType.Bool)
            {
                SetBool(n, p, true);
                n.fidgetOn = p;
                Vector2 hold = p != feetFidget ? fidgetHold : appliedStage == Stage.Hoch ? feetHoldHoch : feetHold;
                n.fidgetEnd = Time.time + RandomIn(hold);
            }
            else
            {
                Fire(n, p);
                n.nextFidget = Time.time + RandomIn(fidgetEvery);
            }
            lastFidget = Time.time;
        }
    }

    // ------------------------------------------------ partners

    /// <summary>The nearest other NPC with the same role in this stage.</summary>
    Npc FindPartner(Npc n, Role r)
    {
        Npc best = null;
        float bestDistance = float.MaxValue;
        foreach (var o in npcs)
        {
            if (o == n || !o.Usable || o.RoleIn(appliedStage) != r) continue;
            float d = Vector3.Distance(o.animator.transform.position, n.animator.transform.position);
            if (d < bestDistance) { bestDistance = d; best = o; }
        }
        return best;
    }

    /// <summary>The first NPC of a pair (in the list) decides when the pair pauses. Without a pair: always the leader.</summary>
    bool IsLeader(Npc n) => n.partner == null || Array.IndexOf(npcs, n) < Array.IndexOf(npcs, n.partner);

    Vector2 ActFor(Npc n) => n.role == Role.Whisper ? whisperFor : n.role == Role.TalkLoud ? talkFor : phoneFor;
    Vector2 ActPause(Npc n) => n.role == Role.Whisper ? whisperPause : n.role == Role.TalkLoud ? talkPause : phonePause;

    string GestureTrigger(Role r)
    {
        switch (r)
        {
            case Role.Attentive: return nodTrigger;
            case Role.ArmsCrossed: return headShakeTrigger;
            case Role.Laugh: return laughTrigger;
            case Role.Yawn: return yawnTrigger;
            default: return null;
        }
    }

    Vector2 GestureEvery(Role r)
    {
        switch (r)
        {
            case Role.ArmsCrossed: return headShakeEvery;
            case Role.Laugh: return laughEvery;
            case Role.Yawn: return yawnEvery;
            default: return nodEvery;
        }
    }

    /// <summary>NPCs who mainly look at the patient may glance away now and then.</summary>
    static bool MayGlance(Npc n) => n.role == Role.Attentive || n.role == Role.ArmsCrossed || n.role == Role.Yawn;

    // ------------------------------------------------ animator

    static void SetBool(Npc n, string parameter, bool on)
    {
        if (!string.IsNullOrEmpty(parameter) && HasParameter(n.animator, parameter))
            n.animator.SetBool(parameter, on);
    }

    static void SetInt(Npc n, string parameter, int value)
    {
        if (!string.IsNullOrEmpty(parameter) && HasParameter(n.animator, parameter))
            n.animator.SetInteger(parameter, value);
    }

    /// <summary>Plays a trigger on the host and on the headset.</summary>
    static void Fire(Npc n, string trigger)
    {
        if (!HasParameter(n.animator, trigger)) return;
        if (n.netAnimator != null && n.netAnimator.IsSpawned) n.netAnimator.SetTrigger(trigger);
        else n.animator.SetTrigger(trigger);
    }

    static bool HasParameter(Animator a, string name)
    {
        foreach (var p in a.parameters)
            if (p.name == name) return true;
        return false;
    }

    static AnimatorControllerParameterType ParameterType(Animator a, string name)
    {
        foreach (var p in a.parameters)
            if (p.name == name) return p.type;
        return AnimatorControllerParameterType.Trigger;
    }

    /// <summary>
    /// Is an animation playing? True while any layer above the base plays a clip or the sitting pose changes.
    /// Additive correction layers are always on and don't count, nor do held poses (Animator state tag "Hold").
    /// ignoreHead: head-only gestures (nod, head shake) don't count, e.g. the chair may keep swinging during a nod.
    /// </summary>
    static bool IsAnimating(Npc n, bool ignoreHead = false, bool ignoreIdleChange = false)
    {
        var a = n.animator;
        if (!ignoreIdleChange && a.IsInTransition(0)) return true;
        for (int i = 1; i < a.layerCount; i++)
        {
            if (i == n.armFitLayer || (ignoreHead && i == n.headLayer)) continue;
            // Held poses (phone, crossed arms) last the whole role: chairs and sitting idles go on meanwhile.
            if (!a.IsInTransition(i) && a.GetCurrentAnimatorStateInfo(i).IsTag(HoldTag)) continue;
            if (a.GetCurrentAnimatorClipInfoCount(i) > 0 || a.IsInTransition(i)) return true;
        }
        return false;
    }

    // ------------------------------------------------ random looking

    /// <summary>Random looking: NPCs who look at the patient glance away now and then, but only a few at the same time.</summary>
    void UpdateGlances()
    {
        int away = 0;
        foreach (var n in npcs)
            if (n.headLook != null && n.headLook.IsGlancing) away++;

        foreach (var n in npcs)
        {
            var h = n.headLook;
            if (h == null || !n.Usable || !h.isActiveAndEnabled) continue;

            if (h.IsGlancing)
            {
                if (Time.time < n.glanceEnd) continue;
                h.EndGlance(0f);
                n.nextGlance = Time.time + RandomIn(lookAtPatient);
                continue;
            }

            if (!randomGlances || !MayGlance(n) || !h.LooksAtPatient || Time.time < n.nextGlance) continue;
            if (away >= maxAway || Time.time < lastGlance + minGap || !h.StartGlance(heads, maxTurn))
            {
                n.nextGlance = Time.time + UnityEngine.Random.Range(0.5f, 2f); // try again a bit later
                continue;
            }
            n.glanceEnd = Time.time + h.TurnDuration + RandomIn(lookAway);
            lastGlance = Time.time;
            away++;
        }
    }

    // ------------------------------------------------ random chairs

    /// <summary>Random chairs: a chair turns a little now and then, but not during a body animation (nods and head shakes are fine).</summary>
    void UpdateChairs()
    {
        int moving = 0;
        foreach (var n in npcs)
            if (n.chair != null && n.chair.IsMoving) moving++;

        foreach (var n in npcs)
        {
            if (n.chair == null || !n.Usable) continue;
            if (n.chairRate != n.chair.movesPerMinute) FirstChairMove(n);   // slider changed while playing

            // Nods, head shakes and sitting idle changes don't stop the chair (an idle change even moves it).
            if (IsAnimating(n, ignoreHead: true, ignoreIdleChange: true))
            {
                if (!n.busy) n.chair.Stop();
                n.busy = true;
                continue;
            }
            if (n.busy)     // the animation has just ended
            {
                n.busy = false;
                n.nextChair = Mathf.Max(n.nextChair, Time.time + RandomIn(chairWait));
            }

            if (!randomChairs)
            {
                if (n.chair.IsMoving) n.chair.Stop();
                continue;
            }
            if (Time.time < n.nextChair) continue;
            if (moving >= maxChairs)
            {
                n.nextChair = Time.time + UnityEngine.Random.Range(1f, 5f); // try again a bit later
                continue;
            }
            n.chair.StartMove();
            n.nextChair = Time.time + Mathf.Max(n.chair.RandomInterval(), n.chair.Duration + 1f);
            moving++;
        }
    }

    /// <summary>Plan a chair's first move: some time within its normal interval, so the chairs don't start together.</summary>
    static void FirstChairMove(Npc n)
    {
        if (n.chair == null) return;
        n.chairRate = n.chair.movesPerMinute;
        n.nextChair = Time.time + 2f + n.chair.RandomInterval() * UnityEngine.Random.Range(0.1f, 0.8f);
    }

    static float RandomIn(Vector2 range) => UnityEngine.Random.Range(range.x, range.y);

    // ------------------------------------------------ headset

    /// <summary>Once the headset has joined, the NPCs look at the patient's real head.</summary>
    void TryAssignQuestHead()
    {
        // The headset left: its avatar head is destroyed, so look at the scene's default target again.
        if (questHeadAssigned && assignedQuestHead == null)
        {
            questHeadAssigned = false;
            foreach (var n in npcs)
                if (n.headLook != null)
                    n.headLook.SetTarget(n.defaultTarget);
            Debug.Log("TherapistControl: Quest headset left. NPCs look at the default target again.");
        }

        if (assignedQuestHead != null) return;

        var nm = NetworkManager.Singleton;
        if (nm == null) return;

        foreach (var client in nm.ConnectedClientsList)
        {
            // Ignore the host: the headset is the remote client.
            if (client.ClientId == NetworkManager.ServerClientId)
                continue;

            var playerObject = client.PlayerObject;
            if (playerObject == null)
                continue;

            var avatar = playerObject.GetComponent<VrAvatar>();
            if (avatar == null || avatar.Head == null)
                continue;

            assignedQuestHead = avatar.Head;
            questHeadAssigned = true;

            foreach (var n in npcs)
                if (n.headLook != null)
                    n.headLook.SetTarget(assignedQuestHead);

            Debug.Log("TherapistControl: Quest headset found. NPC head targets assigned.");
            return;
        }
    }
}
