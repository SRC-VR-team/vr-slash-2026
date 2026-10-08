using UnityEngine;

/// <summary>
/// 背景の不透明度を、シェーダーの _Color のアルファで決める。
///
/// ★SpriteRenderer.color（頂点色）ではなく _Color を書く。マテリアルの _Color を下げると
///   効くことを確認済みのため。MaterialPropertyBlock を使うので、マテリアル資産は複製されない。
///   背景には他のスクリプトが色を書いていないので、競合しない。
/// </summary>
[RequireComponent(typeof(SpriteRenderer))]
public sealed class BackgroundAlpha : MonoBehaviour
{
    [Range(0f, 1f)]
    [SerializeField]
    private float _alpha = 1f;

    private static readonly int ColorId = Shader.PropertyToID("_Color");

    private SpriteRenderer _renderer;
    private MaterialPropertyBlock _block;

    public float Alpha
    {
        get => _alpha;
        set
        {
            _alpha = Mathf.Clamp01(value);
            Apply();
        }
    }

    private void Awake()
    {
        _renderer = GetComponent<SpriteRenderer>();
        _block = new MaterialPropertyBlock();
        Apply();
    }

    /// <summary>エディタでも Inspector の値をすぐ見えるように。</summary>
    private void OnValidate()
    {
        Apply();
    }

    private void Apply()
    {
        if (_renderer == null)
        {
            _renderer = GetComponent<SpriteRenderer>();
        }

        if (_renderer == null || _renderer.sharedMaterial == null)
        {
            return;
        }

        if (_block == null)
        {
            _block = new MaterialPropertyBlock();
        }

        Color color = _renderer.sharedMaterial.HasProperty(ColorId)
            ? _renderer.sharedMaterial.GetColor(ColorId)
            : Color.white;
        color.a = _alpha;

        _block.SetColor(ColorId, color);
        _renderer.SetPropertyBlock(_block);
    }
}
