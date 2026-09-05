using UnityEngine;

[ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(E1NormalSlashEffect))]
public sealed class E1NormalSlashEffectPreview : MonoBehaviour
{
    E1NormalSlashEffect effect;

    void OnEnable()
    {
        RefreshEffect();
        if (!Application.isPlaying)
            effect.ApplyEditorPreview();
    }

    void Update()
    {
        if (Application.isPlaying)
            return;

        if (effect == null)
            RefreshEffect();
        effect.ApplyEditorPreview();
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
        effect = GetComponent<E1NormalSlashEffect>();
    }
}
