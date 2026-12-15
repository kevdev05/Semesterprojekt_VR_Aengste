using System;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Scene button(s) in the therapist window. From Szene 1 and Szene 2 the therapist can only go to the Eingewöhnungsraum;
/// the patient chooses the next scene there by walking through one of its doors.
/// The PC (host) switches the scene for PC and headset together, the same way as the door
/// in the Eingewöhnungsraum. A button only works if its scene is in the build list
/// (File > Build Profiles > Scene List) and it is not the scene that is open right now.
/// Otherwise it shows "aktuell" or "noch nicht verfügbar".
/// </summary>
public class SceneSwitchButtons : MonoBehaviour
{
    [Serializable]
    public class SceneButton
    {
        public Button button;
        [Tooltip("Scene file name without .unity, e.g. SafeSpaceRoom. Leave empty if the scene does not exist yet.")]
        public string sceneName;
        [NonSerialized] public string label;
        [NonSerialized] public TMP_Text text;
    }

    public SceneButton[] scenes;

    bool switching;

    void Start()
    {
        foreach (var s in scenes)
        {
            if (s.button == null) continue;
            s.text = s.button.GetComponentInChildren<TMP_Text>();
            if (s.text != null) s.label = s.text.text;
            var target = s;
            s.button.onClick.AddListener(() => Switch(target));
        }
    }

    void Update()
    {
        string current = SceneManager.GetActiveScene().name;
        foreach (var s in scenes)
        {
            if (s.button == null) continue;
            bool isCurrent = s.sceneName == current;
            bool available = IsAvailable(s.sceneName);
            s.button.interactable = available && !isCurrent && CanSwitch();
            if (s.text != null)
            {
                string note = isCurrent ? "aktuell" : available ? "" : "noch nicht verfügbar";
                s.text.text = note.Length > 0 ? $"{s.label}  <size=80%><color=#C8CCD2>({note})</color></size>" : s.label;
            }
        }
    }

    static bool IsAvailable(string sceneName) =>
        !string.IsNullOrEmpty(sceneName) && Application.CanStreamedLevelBeLoaded(sceneName);

    /// <summary>Only the PC switches scenes. Without a connection (e.g. testing offline) it switches locally.</summary>
    bool CanSwitch()
    {
        if (switching) return false;
        var nm = NetworkManager.Singleton;
        return nm == null || !nm.IsListening || nm.IsServer;
    }

    void Switch(SceneButton s)
    {
        if (!IsAvailable(s.sceneName) || !CanSwitch()) return;
        switching = true;

        var nm = NetworkManager.Singleton;
        if (nm != null && nm.IsListening)
        {
            // The headset follows automatically.
            var status = nm.SceneManager.LoadScene(s.sceneName, LoadSceneMode.Single);
            if (status != SceneEventProgressStatus.Started)
            {
                Debug.LogWarning($"Scene switch to {s.sceneName} failed: {status}");
                switching = false;
            }
        }
        else
        {
            SceneManager.LoadScene(s.sceneName, LoadSceneMode.Single);
        }
    }
}
