using UnityEngine;
using UnityEngine.UI;

[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(Canvas))]
public sealed class BreathingGuide : MonoBehaviour
{
    private const float MinimumDuration = 0.1f;
    private const int TextureSize = 128;

    [SerializeField, Min(MinimumDuration)] private float inhaleSeconds = 4f;
    [SerializeField, Min(MinimumDuration)] private float exhaleSeconds = 6f;

    private RectTransform circle;
    private Text phaseLabel;
    private Texture2D circleTexture;
    private double cycleStart;

    private void CreateVisuals()
    {
        circle = CreateElement("Atemkreis", new Vector2(0f, 45f), new Vector2(320f, 320f));
        circleTexture = CreateCircleTexture();
        circleTexture.hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild;
        var image = circle.gameObject.AddComponent<RawImage>();
        image.texture = circleTexture;
        image.raycastTarget = false;

        var label = CreateElement("Atemphase", new Vector2(0f, -139f), new Vector2(840f, 160f));
        phaseLabel = label.gameObject.AddComponent<Text>();
        phaseLabel.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        phaseLabel.rectTransform.localScale = Vector3.one * 0.5f;
        phaseLabel.fontSize = 100;
        phaseLabel.alignment = TextAnchor.MiddleCenter;
        phaseLabel.color = new Color32(53, 61, 48, 255);
        phaseLabel.raycastTarget = false;
    }

    private void OnEnable()
    {
        if (Application.IsPlaying(gameObject))
        {
            CreateVisuals();
            cycleStart = Time.unscaledTimeAsDouble;
            ShowPhase(true, 0f);
            return;
        }

#if UNITY_EDITOR
        UnityEditor.EditorApplication.delayCall += CreatePreview;
#endif
    }

#if UNITY_EDITOR
    private void CreatePreview()
    {
        if (!this || !isActiveAndEnabled || circle || Application.IsPlaying(gameObject) ||
            UnityEditor.EditorUtility.IsPersistent(this))
            return;

        CreateVisuals();
        ShowPhase(true, 0.6f);
        UnityEditor.SceneView.RepaintAll();
    }
#endif

    private void Update()
    {
        if (!Application.IsPlaying(gameObject) || !circle)
            return;

        float inhale = Mathf.Max(MinimumDuration, inhaleSeconds);
        float exhale = Mathf.Max(MinimumDuration, exhaleSeconds);
        double elapsed = (Time.unscaledTimeAsDouble - cycleStart) % (inhale + exhale);
        bool inhaling = elapsed < inhale;
        float progress = inhaling ? (float)(elapsed / inhale) : (float)((elapsed - inhale) / exhale);
        ShowPhase(inhaling, progress);
    }

    private void OnDisable()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.delayCall -= CreatePreview;
#endif
        ReleaseVisual(circle ? circle.gameObject : null);
        ReleaseVisual(phaseLabel ? phaseLabel.gameObject : null);
        ReleaseVisual(circleTexture);
        circle = null;
        phaseLabel = null;
        circleTexture = null;
    }

    private static void ReleaseVisual(Object visual)
    {
        if (!visual)
            return;

        if (Application.isPlaying)
            Destroy(visual);
        else
            DestroyImmediate(visual);
    }

    private void ShowPhase(bool inhaling, float progress)
    {
        float expansion = Mathf.SmoothStep(0f, 1f, inhaling ? progress : 1f - progress);
        circle.localScale = Vector3.one * Mathf.Lerp(0.52f, 1f, expansion);

        string instruction = inhaling ? "Einatmen" : "Ausatmen";
        if (phaseLabel.text != instruction)
            phaseLabel.text = instruction;
    }

    private RectTransform CreateElement(string elementName, Vector2 position, Vector2 size)
    {
        var element = new GameObject(elementName, typeof(RectTransform));
        element.layer = gameObject.layer;
        element.hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild;
        var rect = (RectTransform)element.transform;
        rect.SetParent(transform, false);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        return rect;
    }

    private static Texture2D CreateCircleTexture()
    {
        var texture = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, false)
        {
            name = "Pastellgrüner Atemkreis",
            wrapMode = TextureWrapMode.Clamp
        };
        var pixels = new Color32[TextureSize * TextureSize];
        var center = new Color32(219, 228, 197, 255);
        var edge = new Color32(154, 174, 138, 255);
        for (int y = 0; y < TextureSize; y++)
        {
            for (int x = 0; x < TextureSize; x++)
            {
                float radius = (new Vector2(x + 0.5f, y + 0.5f) * (2f / TextureSize) - Vector2.one).magnitude;
                Color32 color = Color32.Lerp(center, edge, Mathf.InverseLerp(0f, 0.78f, radius));
                float disc = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.76f, 0.79f, radius));
                float glow = 0.19f * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.76f, 1f, radius)));
                color.a = (byte)Mathf.RoundToInt(255f * Mathf.Lerp(glow, 1f, disc));
                pixels[y * TextureSize + x] = color;
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return texture;
    }
}
