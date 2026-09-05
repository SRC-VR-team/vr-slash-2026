using UnityEngine;

public sealed class EffectPreviewReplayButton : MonoBehaviour
{
    E1NormalSlashEffect effect;

    void Awake()
    {
        effect = FindFirstObjectByType<E1NormalSlashEffect>(FindObjectsInactive.Include);
    }

    void OnGUI()
    {
        if (effect == null)
            return;

        if (!GUI.Button(new Rect(24f, 24f, 180f, 52f), "Replay E-1"))
            return;

        effect.Play();
    }
}
