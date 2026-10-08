using UnityEngine;

/// <summary>E-14 斬撃ヒットエフェクトを Play Mode 外で任意の進行度に止めて確認する。</summary>
[ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(EnemySlashHitEffect))]
public sealed class EnemySlashHitEffectPreview : MonoBehaviour
{
    [SerializeField, Range(0f, 1f)] private float _normalizedTime = 0.06f;

    EnemySlashHitEffect _effect;

    void OnEnable()
    {
        Refresh();
    }

    void Update()
    {
        Refresh();
    }

    void OnValidate()
    {
        // OnValidate では生成を行わず、次の Update で反映する。
        _normalizedTime = Mathf.Clamp01(_normalizedTime);
    }

    void OnDisable()
    {
        if (!Application.isPlaying && _effect != null)
            _effect.ClearGeneratedLayers();
    }

    void Refresh()
    {
        if (Application.isPlaying)
            return;

        if (_effect == null)
            _effect = GetComponent<EnemySlashHitEffect>();
        _effect.ApplyEditorPreview(_normalizedTime);
    }
}
