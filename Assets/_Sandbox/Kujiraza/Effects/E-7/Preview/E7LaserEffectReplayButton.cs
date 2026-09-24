using UnityEngine;

[DisallowMultipleComponent]
public sealed class E7LaserEffectReplayButton : MonoBehaviour
{
    E7LaserEffectPreview preview;

    void Awake() => preview = GetComponent<E7LaserEffectPreview>();

    void OnGUI()
    {
        if (!Application.isPlaying)
            return;

        if (preview != null && GUI.Button(new Rect(24f, 24f, 180f, 52f), "Replay E-7"))
            preview.Replay();
    }
}
