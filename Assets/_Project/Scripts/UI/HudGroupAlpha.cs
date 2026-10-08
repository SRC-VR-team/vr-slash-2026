using TMPro;
using UnityEngine;

/// <summary>
/// HUDパネル全体をまとめて半透明にする。
///
/// ★既存スクリプト（HpBarUI / ScoreUI など）は MaterialPropertyBlock の _Color（Tint）で
///   自分の表示色を決めている。SpriteRenderer にはそれとは別に .color（頂点色）があり、
///   どのスクリプトも使っていない。シェーダーは両方を掛け合わせる
///   （texColor * _Color * 頂点色）ので、ここだけがこのチャンネルを専有すれば、
///   既存スクリプトの色計算と競合せずに全体の不透明度だけを掛けられる。
///
/// ★TMP_Text は .color を直接書くスクリプトがあるため、LateUpdate で毎フレーム
///   「アルファだけ」上書きする。Unity は全ての Update を終えてから LateUpdate を呼ぶので、
///   同じフレーム中に他スクリプトが決めた色の RGB を壊さず、アルファだけ揃えられる。
/// </summary>
public sealed class HudGroupAlpha : MonoBehaviour
{
    [Range(0f, 1f)]
    [SerializeField]
    private float _alpha = 1f;

    private SpriteRenderer[] _spriteRenderers;
    private TMP_Text[] _texts;

    public float Alpha
    {
        get => _alpha;
        set => _alpha = Mathf.Clamp01(value);
    }

    private void Awake()
    {
        _spriteRenderers = GetComponentsInChildren<SpriteRenderer>(true);
        _texts = GetComponentsInChildren<TMP_Text>(true);
    }

    private void LateUpdate()
    {
        for (int i = 0; i < _spriteRenderers.Length; i++)
        {
            SpriteRenderer renderer = _spriteRenderers[i];
            if (renderer == null)
            {
                continue;
            }

            Color color = renderer.color;
            color.a = _alpha;
            renderer.color = color;
        }

        for (int i = 0; i < _texts.Length; i++)
        {
            TMP_Text text = _texts[i];
            if (text == null)
            {
                continue;
            }

            Color color = text.color;
            color.a = _alpha;
            text.color = color;
        }
    }
}
