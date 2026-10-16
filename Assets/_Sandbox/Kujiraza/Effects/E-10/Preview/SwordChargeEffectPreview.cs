using UnityEngine;

[ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(SwordChargeEffect))]
public sealed class SwordChargeEffectPreview : MonoBehaviour
{
    [SerializeField] bool previewCompletion;
    SwordChargeEffect effect;

    void OnEnable()
    {
        RefreshEffect();
        if (!Application.isPlaying)
            ApplyPreview();
    }

    void Update()
    {
        if (Application.isPlaying)
            return;

        if (effect == null)
            RefreshEffect();
        ApplyPreview();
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

    void RefreshEffect() => effect = GetComponent<SwordChargeEffect>();

    void ApplyPreview()
    {
        if (previewCompletion)
            effect.ApplyCompletionEditorPreview(0.35f);
        else
            effect.ApplyEditorPreview(0.62f);
    }
}
