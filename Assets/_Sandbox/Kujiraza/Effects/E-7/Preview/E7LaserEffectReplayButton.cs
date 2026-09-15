using UnityEngine;

[DisallowMultipleComponent]
public sealed class E7LaserEffectReplayButton : MonoBehaviour
{
    E7LaserEffect effect;

    void Awake() => effect = FindAnyObjectByType<E7LaserEffect>(FindObjectsInactive.Include);

    void OnGUI()
    {
        if (!Application.isPlaying)
            return;

        if (effect != null && GUI.Button(new Rect(24f, 24f, 180f, 52f), "Replay E-7"))
            effect.Play();
    }
}
