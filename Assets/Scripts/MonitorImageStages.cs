using UnityEngine;

[CreateAssetMenu(menuName = "Training/Monitor Image Stages")]
public sealed class MonitorImageStages : ScriptableObject
{
    [SerializeField] private Texture2D[] neutral;
    [SerializeField] private Texture2D[] unusual;
    [SerializeField] private Texture2D[] embarrassing;

    public Texture2D[] GetStage(int stage) => stage switch
    {
        1 => neutral,
        2 => unusual,
        3 => embarrassing,
        _ => null
    };
}
