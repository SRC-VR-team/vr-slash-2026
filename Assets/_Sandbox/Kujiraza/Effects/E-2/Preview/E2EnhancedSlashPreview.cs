using UnityEngine;

[ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(EnhancedSlashEffect))]
public sealed class E2EnhancedSlashPreview : MonoBehaviour
{
    EnhancedSlashEffect effect;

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
        effect = GetComponent<EnhancedSlashEffect>();
    }
}