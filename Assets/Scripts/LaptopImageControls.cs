using UnityEngine;

[DefaultExecutionOrder(-100)]
[RequireComponent(typeof(MonitorImageDisplay))]
public sealed class LaptopImageControls : MonoBehaviour
{
    private MonitorImageDisplay display;
    private int stage;

    private void Awake()
    {
        display = GetComponent<MonitorImageDisplay>();
        // Final is the foreground laptop FBX instance in SecondRoom.
        foreach (var root in gameObject.scene.GetRootGameObjects())
        {
            if (root.name != "Final") continue;
            foreach (var mesh in root.GetComponentsInChildren<MeshFilter>())
            {
                if (!mesh.sharedMesh || (mesh.name != "Screen" && mesh.name != "Screen.001")) continue;
                AlignWithLid(mesh);
                return;
            }
        }
        Debug.LogError("SecondRoom: Bildschirm am Laptop 'Final' fehlt.", this);
        enabled = false;
    }

    private void AlignWithLid(MeshFilter lid)
    {
        var bounds = lid.sharedMesh.bounds;
        var frame = lid.transform;
        // The FBX lid is wide along X. Determine its thin axis after Unity import.
        bool thinY = bounds.size.y < bounds.size.z;
        var depthAxis = thinY ? Vector3.up : Vector3.forward;
        var heightAxis = thinY ? Vector3.forward : Vector3.up;
        var center = frame.TransformPoint(bounds.center);
        var normal = frame.TransformDirection(depthAxis);
        var camera = Camera.main;
        if (camera && Vector3.Dot(normal, camera.transform.position - center) < 0f)
            normal = -normal;
        var up = frame.TransformDirection(heightAxis);
        if (Vector3.Dot(up, Vector3.up) < 0f) up = -up;
        float depth = frame.TransformVector(Vector3.Scale(bounds.extents, depthAxis)).magnitude;
        float width = frame.TransformVector(Vector3.right * bounds.size.x).magnitude * 0.95f;
        float height = frame.TransformVector(Vector3.Scale(bounds.size, heightAxis)).magnitude * 0.86f;
        transform.SetPositionAndRotation(center + normal * (depth + width * 0.001f),
            Quaternion.LookRotation(-normal, up));
        transform.localScale = new Vector3(width, height, 1f);
    }

    private static readonly string[] Labels = { "Neutral", "Leicht ungewöhnlich", "Sehr peinlich" };

    private void OnGUI()
    {
        if (Application.platform == RuntimePlatform.Android ||
            (display.IsSpawned && !display.IsServer)) return;

        GUILayout.BeginArea(new Rect(Screen.width - 360, 12, 348, 112), GUI.skin.box);
        GUILayout.Label("Peinlichkeit der Gegenstände");
        stage = GUILayout.Toolbar(stage, Labels);
        GUI.enabled = display.CanShowImage;
        if (GUILayout.Button("Gegenstand einblenden")) display.ActivateStage(stage + 1);
        GUI.enabled = true;
        GUILayout.EndArea();
    }
}
