using UnityEngine;

[ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(GunExplosionEffect))]
public sealed class GunExplosionEffectPreview : MonoBehaviour
{
    [SerializeField, Range(0f, 1f)] float normalizedTime = 0.28f;

    GunExplosionEffect effect;

    void OnEnable()
    {
        RefreshEffect();
        RefreshFrame();
    }

    void Update()
    {
        if (Application.isPlaying)
            return;

        if (effect == null)
            RefreshEffect();
        RefreshFrame();
    }

    void OnDisable() => ClearPreviewLayers();

    void OnDestroy() => ClearPreviewLayers();

    void RefreshEffect()
    {
        effect = GetComponent<GunExplosionEffect>();
    }

    void RefreshFrame()
    {
        if (!Application.isPlaying && effect != null)
            effect.ApplyEditorPreview(normalizedTime);
    }

    void ClearPreviewLayers()
    {
        if (!Application.isPlaying && effect != null)
            effect.ClearGeneratedLayers();
    }
}
