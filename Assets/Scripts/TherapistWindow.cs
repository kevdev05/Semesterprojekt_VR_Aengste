using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The therapist's window on the PC screen (never visible in the headset).
///  - Slider "Verhalten des Publikums": neutral / gemischt / ablehnend = audience stage Niedrig / Mittel / Hoch.
///  - Slider "Peinlichkeit der Gegenstände": niedrig / mittel / hoch, and the button "Gegenstand einblenden"
///    shows a random image of that level on the TV for a few seconds.
///  - Status: is the headset connected?
/// </summary>
public class TherapistWindow : MonoBehaviour
{
    [Header("Audience")]
    public TherapistControl audience;
    public Slider audienceSlider;
    [Tooltip("Short description of the chosen stage.")]
    public TMP_Text audienceInfo;

    [Header("Objects on the TV")]
    public MonitorImageDisplay tv;
    public Slider objectSlider;
    public Button showImageButton;
    public TMP_Text imageInfo;

    [Header("Status")]
    public TMP_Text headsetInfo;

    [Header("Colours (left, middle, right position of a slider)")]
    public Color low = new Color(0.30f, 0.69f, 0.31f);
    public Color medium = new Color(0.96f, 0.62f, 0.04f);
    public Color high = new Color(0.90f, 0.25f, 0.21f);

    static readonly string[] StageText =
    {
        "Stufe Niedrig: überwiegend aufmerksam",
        "Stufe Mittel: gemischt, einzelne ablehnende Signale",
        "Stufe Hoch: ablehnend, gelangweilt und unruhig"
    };

    void Start()
    {
        if (audience != null && audienceSlider != null)
        {
            audienceSlider.SetValueWithoutNotify((int)audience.stage);
            audienceSlider.onValueChanged.AddListener(v => audience.SetStage(Mathf.RoundToInt(v)));
        }
        if (showImageButton != null)
            showImageButton.onClick.AddListener(ShowImage);
    }

    /// <summary>Shows a random image of the chosen level on the TV.</summary>
    public void ShowImage()
    {
        if (tv != null && objectSlider != null)
            tv.ActivateStage(Mathf.RoundToInt(objectSlider.value) + 1);
    }

    void Update()
    {
        if (audienceSlider != null)
        {
            Tint(audienceSlider);
            if (audienceInfo != null) audienceInfo.text = StageText[Mathf.RoundToInt(audienceSlider.value)];
        }

        if (objectSlider != null) Tint(objectSlider);
        if (tv != null)
        {
            float left = tv.SecondsLeft;
            if (showImageButton != null) showImageButton.interactable = tv.CanShowImage;
            if (imageInfo != null)
                imageInfo.text = left > 0f ? $"Gegenstand eingeblendet: noch {Mathf.CeilToInt(left)} s" : "Bereit";
        }

        if (headsetInfo != null)
        {
            var nm = NetworkManager.Singleton;
            bool connected = nm != null && nm.IsServer && nm.ConnectedClientsIds.Count > 1;
            headsetInfo.text = connected ? "<color=#4CAF50>●</color> Headset verbunden" : "<color=#F44336>●</color> Headset nicht verbunden";
        }
    }

    /// <summary>The slider's fill shows how strong the chosen level is: green, orange, red.</summary>
    void Tint(Slider s)
    {
        int i = Mathf.RoundToInt(s.value - s.minValue);
        Color c = i <= 0 ? low : i == 1 ? medium : high;
        foreach (var rect in new[] { s.fillRect, s.handleRect })
        {
            var image = rect != null ? rect.GetComponent<Image>() : null;
            if (image != null) image.color = c;
        }
    }
}
