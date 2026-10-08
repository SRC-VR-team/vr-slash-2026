using UnityEngine;

/// <summary>E-13 ドレインエフェクトを Play Mode 外で任意の進行度に止めて確認する。</summary>
[ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(DrainEffect))]
public sealed class DrainEffectPreview : MonoBehaviour
{
    [SerializeField, Range(0f, 1f)] private float _normalizedTime = 0.35f;

    private DrainEffect _effect;

    private void OnEnable()
    {
        Refresh();
    }

    private void Update()
    {
        Refresh();
    }

    private void OnValidate()
    {
        _normalizedTime = Mathf.Clamp01(_normalizedTime);
    }

    private void OnDisable()
    {
        if (!Application.isPlaying && _effect != null)
            _effect.ClearGeneratedLayers();
    }

    private void Refresh()
    {
        if (Application.isPlaying)
            return;

        _effect ??= GetComponent<DrainEffect>();
        _effect.ApplyEditorPreview(_normalizedTime);
    }
}
