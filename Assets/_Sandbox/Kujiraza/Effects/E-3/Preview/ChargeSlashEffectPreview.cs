using UnityEngine;

/// <summary>E-3 ため斬撃を Play Mode 外でも任意の進行度で表示するプレビュー。</summary>
[ExecuteAlways]
public sealed class ChargeSlashEffectPreview : MonoBehaviour
{
    [SerializeField] private ChargeSlashEffect _effect;
    [SerializeField, Range(0f, 1f)] private float _progress = 0.35f;

    float appliedProgress = -1f;

    void OnEnable() => appliedProgress = -1f;

    // Refresh from Update instead of OnValidate so the effect never builds its hierarchy during validation.
    void Update()
    {
        if (Application.isPlaying || _effect == null || Mathf.Approximately(appliedProgress, _progress))
            return;

        appliedProgress = _progress;
        _effect.ApplyEditorPreview(_progress);
    }
}
