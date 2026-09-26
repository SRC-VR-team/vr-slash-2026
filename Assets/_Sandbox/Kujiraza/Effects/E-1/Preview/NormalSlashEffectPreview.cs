using UnityEngine;

[ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(NormalSlashEffect))]
public sealed class NormalSlashEffectPreview : MonoBehaviour
{
    NormalSlashEffect effect;

    void OnEnable()
    {
        RefreshEffect();
        if (!Application.isPlaying)
            effect.ApplyEditorPreview(0.28f);
    }

    void Update()
    {
        if (Application.isPlaying)
            return;

        if (effect == null)
            RefreshEffect();
        effect.ApplyEditorPreview(0.28f);
    }

    void OnDisable()
    {
        if (!Application.isPlaying)
            effect?.ClearGeneratedLayers();
    }

    void OnDestroy()
    {
        if (!Application.isPlaying)
            effect?.ClearGeneratedLayers();
    }

    void RefreshEffect()
    {
        effect = GetComponent<NormalSlashEffect>();
    }
}
