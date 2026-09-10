using System.Reflection;
using UnityEngine;

[ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(E4EnemyHitEffect))]
public sealed class E4EnemyHitEffectPreview : MonoBehaviour
{
    [SerializeField, Range(0f, 1f)] float normalizedTime = 0.22f;
    static readonly MethodInfo ApplyPreview = typeof(E4EnemyHitEffect).GetMethod(
        "ApplyEditorPreview", BindingFlags.Instance | BindingFlags.NonPublic);
    static readonly MethodInfo ClearLayers = typeof(E4EnemyHitEffect).GetMethod(
        "ClearGeneratedLayers", BindingFlags.Instance | BindingFlags.NonPublic);
    E4EnemyHitEffect effect;

    void OnEnable() { RefreshEffect(); if (!Application.isPlaying) ApplyPreview.Invoke(effect, new object[] { normalizedTime }); }
    void Update() { if (Application.isPlaying) return; if (effect == null) RefreshEffect(); ApplyPreview.Invoke(effect, new object[] { normalizedTime }); }
    void OnDisable() { if (!Application.isPlaying && effect != null) ClearLayers.Invoke(effect, null); }
    void OnDestroy() { if (!Application.isPlaying && effect != null) ClearLayers.Invoke(effect, null); }
    void RefreshEffect() => effect = GetComponent<E4EnemyHitEffect>();
}
