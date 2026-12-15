using System;
using Unity.Netcode;
using UnityEngine;

[RequireComponent(typeof(NetworkObject))]
public sealed class MonitorImageDisplay : NetworkBehaviour
{
    [SerializeField] private MonitorImageStages images;
    [SerializeField] private Renderer screenRenderer;
    [SerializeField, Min(0)] private int screenMaterialSlot;
    [SerializeField] private Shader screenShader;
    [Tooltip("Physical width divided by height of the visible screen.")]
    [SerializeField, Min(0.01f)] private float screenAspect = 16f / 9f;
    [Tooltip("Minimum U/V of the visible screen in the imported mesh.")]
    [SerializeField] private Vector2 uvMin;
    [Tooltip("Maximum U/V of the visible screen in the imported mesh.")]
    [SerializeField] private Vector2 uvMax = Vector2.one;
    [Tooltip("Seconds each selected image is visible.")]
    [SerializeField, Min(0.01f)] private float displaySeconds = 5f;

    private static readonly int Picture = Shader.PropertyToID("_Picture");
    private static readonly int VisibleFraction = Shader.PropertyToID("_VisibleFraction");
    private static readonly int ScreenUv = Shader.PropertyToID("_ScreenUv");
    private static readonly int Countdown = Shader.PropertyToID("_Countdown");
    private const float CountdownBand = 0.035f;
    // Let connected clients receive the selection before its scheduled first frame.
    private const double NetworkLeadSeconds = 0.25;
    private readonly System.Random random = new();
    private readonly NetworkVariable<Presentation> presentation = new();
    private Presentation editorPresentation;
    private Material originalMaterial;
    private Material displayMaterial;
    private Texture2D displayedTexture;

    private void Awake()
    {
        if (!screenRenderer || !screenShader || !images ||
            uvMax.x <= uvMin.x || uvMax.y <= uvMin.y)
        {
            Debug.LogError("Monitor needs a renderer, shader, image stages and valid UV bounds.", this);
            return;
        }

        var materials = screenRenderer.sharedMaterials;
        if (screenMaterialSlot < 0 || screenMaterialSlot >= materials.Length)
        {
            Debug.LogError("Monitor material slot is out of range.", this);
            return;
        }

        originalMaterial = materials[screenMaterialSlot];
        displayMaterial = new Material(screenShader);
        displayMaterial.SetVector(ScreenUv, new Vector4(
            uvMin.x, uvMin.y, 1f / (uvMax.x - uvMin.x), 1f / (uvMax.y - uvMin.y)));
        materials[screenMaterialSlot] = displayMaterial;
        screenRenderer.sharedMaterials = materials;
        Show(Texture2D.blackTexture);
    }

    public override void OnNetworkSpawn()
    {
        if (IsServer && editorPresentation.Stage != 0)
        {
            var elapsed = Time.realtimeSinceStartupAsDouble - editorPresentation.Start;
            var start = NetworkManager.ServerTime.Time - elapsed;
            var duration = editorPresentation.End - editorPresentation.Start;
            editorPresentation.Start = start;
            editorPresentation.End = start + duration;
            presentation.Value = editorPresentation;
        }

        editorPresentation = default;
        RefreshScreen();
    }

    public override void OnNetworkDespawn()
    {
        editorPresentation = default;
        Show(Texture2D.blackTexture);
        base.OnNetworkDespawn();
    }

    private void Update()
    {
        RefreshScreen();
    }

    /// <summary>Seconds the current image is still on the screen (0 = no image).</summary>
    public float SecondsLeft
    {
        get
        {
            var state = IsSpawned ? presentation.Value : editorPresentation;
            var left = state.Stage > 0 ? state.End - CurrentTime() : 0;
            return left > 0 ? (float)left : 0f;
        }
    }

    /// <summary>Can a new image be shown right now? (Only on the PC, and only after the current image has ended.)</summary>
    public bool CanShowImage => displayMaterial && CanControl() && SecondsLeft <= 0f;

    /// <summary>Shows a random image of the stage (1 = neutral, 2 = unusual, 3 = embarrassing) for a few seconds.</summary>
    public void ActivateStage(int stage)
    {
        if (!displayMaterial || !CanControl() || stage < 1 || stage > 3)
            return;

        var current = IsSpawned ? presentation.Value : editorPresentation;
        var now = CurrentTime();
        if (now < current.End)
            return;

        var candidates = images.GetStage(stage);
        if (candidates == null || candidates.Length == 0 || Array.Exists(candidates, image => !image))
        {
            Debug.LogError($"Monitor stage {stage} has missing images.", this);
            return;
        }

        var start = now + (IsSpawned && NetworkManager.ConnectedClientsIds.Count > 1 ? NetworkLeadSeconds : 0);
        var next = new Presentation
        {
            Stage = stage,
            ImageIndex = random.Next(candidates.Length),
            Start = start,
            End = start + Mathf.Max(0.01f, displaySeconds)
        };
        if (IsSpawned)
            presentation.Value = next;
        else
            editorPresentation = next;

        RefreshScreen();
    }

    private bool CanControl()
    {
        if (IsSpawned)
            return IsServer;
#if UNITY_EDITOR
        var manager = Unity.Netcode.NetworkManager.Singleton;
        return manager == null || !manager.IsListening;
#else
        return false;
#endif
    }

    private double CurrentTime() => IsSpawned ? NetworkManager.ServerTime.Time : Time.realtimeSinceStartupAsDouble;

    private void RefreshScreen()
    {
        var state = IsSpawned ? presentation.Value : editorPresentation;
        var now = CurrentTime();
        var texture = Texture2D.blackTexture;
        var remaining = 0f;
        if (state.Stage > 0 && now >= state.Start && now < state.End)
        {
            var stage = images.GetStage(state.Stage);
            if (stage != null && state.ImageIndex >= 0 && state.ImageIndex < stage.Length && stage[state.ImageIndex])
            {
                texture = stage[state.ImageIndex];
                remaining = Mathf.Clamp01((float)((state.End - now) / (state.End - state.Start)));
            }
        }
        Show(texture, remaining);
    }

    private void Show(Texture2D texture, float remaining = 0f)
    {
        if (!displayMaterial)
            return;

        displayMaterial.SetFloat(Countdown, remaining);
        if (texture == displayedTexture)
            return;

        displayedTexture = texture;
        var relativeAspect = (float)texture.width / texture.height / Mathf.Max(0.01f, screenAspect);
        var imageHeight = Mathf.Min(1f - CountdownBand, 1f / relativeAspect);
        displayMaterial.SetTexture(Picture, texture);
        displayMaterial.SetVector(VisibleFraction, new Vector4(
            imageHeight * relativeAspect, imageHeight, 0.5f + CountdownBand * 0.5f, 0f));
    }

    public override void OnDestroy()
    {
        if (displayMaterial)
        {
            if (screenRenderer)
            {
                var materials = screenRenderer.sharedMaterials;
                if (screenMaterialSlot >= 0 && screenMaterialSlot < materials.Length &&
                    materials[screenMaterialSlot] == displayMaterial)
                {
                    materials[screenMaterialSlot] = originalMaterial;
                    screenRenderer.sharedMaterials = materials;
                }
            }
            Destroy(displayMaterial);
        }
        base.OnDestroy();
    }

    internal struct Presentation : INetworkSerializable, IEquatable<Presentation>
    {
        public int Stage;
        public int ImageIndex;
        public double Start;
        public double End;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Stage);
            serializer.SerializeValue(ref ImageIndex);
            serializer.SerializeValue(ref Start);
            serializer.SerializeValue(ref End);
        }

        public bool Equals(Presentation other) =>
            Stage == other.Stage && ImageIndex == other.ImageIndex && Start == other.Start && End == other.End;
    }
}
