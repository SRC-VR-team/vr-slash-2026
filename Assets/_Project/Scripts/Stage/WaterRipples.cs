using UnityEngine;

/// <summary>
/// 水面に波紋を起こす発生源を集めて、シェーダーへ渡す（#57 の水面）。
///
/// 考え方:
///   ・「いつ・どこで」水面が乱されたかを記録するだけ。波の形はシェーダーが決める。
///   ・敵の着水、被弾、斬撃、船の通過などが発生源になる。
///   ・シェーダーの配列には上限があるので、古いものから捨てる（リングバッファ）。
///
/// ★シェーダー側の配列は固定長。ここの MaxRipples と、シェーダーの
///   MAX_RIPPLES を必ず一致させること。片方だけ変えると、はみ出した分が無視されるか
///   ゴミを読む（エラーは出ない）。
/// </summary>
public sealed class WaterRipples : MonoBehaviour
{
    /// <summary>シェーダーに渡せる波紋の最大数。★シェーダーの MAX_RIPPLES と同じ値にすること。</summary>
    public const int MaxRipples = 16;

    /// <summary>どこからでも波紋を足せるようにする。★null チェックを忘れない側の責任にする。</summary>
    public static WaterRipples Instance { get; private set; }

    [Header("波紋の強さの既定値")]
    [SerializeField]
    private float _defaultStrength = 1f;

    /// <summary>
    /// 波紋が消えるまでの秒数。
    ///
    /// ★マテリアルの _RippleLifetime と同じ値にすること。
    ///   ここが長いと「まだ生きている」と判断して枠を空けず、
    ///   短いと「もう消えた」と判断してまだ見えている波紋を潰す。
    ///   MaxRipples / MAX_RIPPLES と同じく、二重管理になっている箇所。
    /// </summary>
    [Header("波紋の寿命（秒）★マテリアルの _RippleLifetime と一致させる")]
    [SerializeField]
    private float _lifetime = 3f;

    // シェーダーへ渡す配列。x,y = ワールドXZ / z = 発生時刻 / w = 強さ
    private readonly Vector4[] _ripples = new Vector4[MaxRipples];

    // 次に書き込む位置（リングバッファ）
    private int _next;

    // Shader.PropertyToID はフレームごとに文字列検索しないための定石。
    private static readonly int RipplesId = Shader.PropertyToID("_Ripples");
    private static readonly int RippleCountId = Shader.PropertyToID("_RippleCount");

    private void Awake()
    {
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    public void AddRipple(Vector3 worldPosition, float strength = -1f)
    {
        if (strength < 0f)
        {
            strength = _defaultStrength;
        }

        int slot = FindSlot(strength);

        // ★見つからなかった＝入れる価値が無かった。何もしないのが正しい。
        if (slot < 0)
        {
            return;
        }

        _ripples[slot] = new Vector4(worldPosition.x, worldPosition.z, Time.time, strength);
    }

    private int FindSlot(float strength)
    {
        int index = 0;
        int weakestIndex = 100000;
        bool isWeakest = true;
        bool hasLifeOver = false;
        for (int i = 0; i < MaxRipples; i++)
        {
            if (weakestIndex > MaxRipples)
            {
                if (strength > _ripples[i].w)
                {
                    isWeakest = false;
                    weakestIndex = i;
                }
            }
            else
            {
                if (_ripples[weakestIndex].w > _ripples[i].w)
                {
                    weakestIndex = i;
                }
            }
            if (Time.time - _ripples[i].z > _lifetime)
            {
                index = i;
                hasLifeOver = true;
            }
        }

        if (hasLifeOver)
        {
            return index;
        }
        else if (isWeakest)
        {
            return -1;
        }
        else
        {
            return weakestIndex;
        }
    }

    private void Update()
    {
        Shader.SetGlobalFloat(RippleCountId, MaxRipples);
        Shader.SetGlobalVectorArray(RipplesId, _ripples);
    }
}
