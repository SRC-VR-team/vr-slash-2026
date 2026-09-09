using UnityEngine;

[ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(E4EnemyHitEffect))]
public sealed class E4EnemyHitEffectPreview : MonoBehaviour
{
    [SerializeField, Range(0f, 1f)] float normalizedTime = 0.22f;
    E4EnemyHitEffect effect;

    void OnEnable() { RefreshEffect(); if (!Application.isPlaying) effect.ApplyEditorPreview(normalizedTime); }
    void Update() { if (Application.isPlaying) return; if (effect == null) RefreshEffect(); effect.ApplyEditorPreview(normalizedTime); }
    void OnDisable() { if (!Application.isPlaying) effect?.ClearGeneratedLayers(); }
    void OnDestroy() { if (!Application.isPlaying) effect?.ClearGeneratedLayers(); }
    void RefreshEffect() => effect = GetComponent<E4EnemyHitEffect>();
}
