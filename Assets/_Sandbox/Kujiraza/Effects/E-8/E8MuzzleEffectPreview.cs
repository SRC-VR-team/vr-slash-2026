using UnityEngine;

[ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(E8MuzzleEffect))]
public sealed class E8MuzzleEffectPreview : MonoBehaviour
{
    E8MuzzleEffect effect;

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
        if (!Application.isPlaying && effect != null)
            effect.ClearGeneratedLayers();
    }

    void OnDestroy()
    {
        if (!Application.isPlaying && effect != null)
            effect.ClearGeneratedLayers();
    }

    void RefreshEffect()
    {
        effect = GetComponent<E8MuzzleEffect>();
    }
}
