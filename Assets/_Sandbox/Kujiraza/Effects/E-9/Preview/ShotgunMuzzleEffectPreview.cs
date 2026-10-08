using UnityEngine;

[ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(ShotgunMuzzleEffect))]
public sealed class ShotgunMuzzleEffectPreview : MonoBehaviour
{
    ShotgunMuzzleEffect effect;

    void OnEnable()
    {
        RefreshEffect();
        if (!Application.isPlaying)
            effect.ApplyEditorPreview(0.2f);
    }

    void Update()
    {
        if (Application.isPlaying)
            return;

        if (effect == null)
            RefreshEffect();
        effect.ApplyEditorPreview(0.2f);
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
        effect = GetComponent<ShotgunMuzzleEffect>();
    }
}
