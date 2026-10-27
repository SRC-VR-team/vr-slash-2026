using UnityEngine;

/// <summary>
/// SE 1種ぶんの鳴らし方（#85〜#88）。音源と調整値はここに集め、コードには書かない。
/// 新しい SE は「SeId に1つ足す → この .asset を1つ作る → AudioManager の SePlayer に登録」で増える。
/// </summary>
[CreateAssetMenu(menuName = "Game/SeData")]
public sealed class SeData : ScriptableObject
{
    [Tooltip("どの SE か。SePlayer はこの値で引く")]
    public SeId id;

    [Tooltip("鳴らすクリップ。複数あれば毎回ランダムに選ぶ（連射で同じ音が続かないように）")]
    public AudioClip[] clips;

    [Range(0f, 1f)]
    public float volume = 1f;

    [Tooltip("ピッチの揺らぎ（±）。0.05 なら 0.95〜1.05")]
    [Range(0f, 0.5f)]
    public float pitchRandom = 0.05f;

    [Header("3D（位置付きで頼まれたときだけ使う）")]
    [Tooltip(
        "位置付きで頼まれても 2D で鳴らす。遠くでも同じ音量で聞かせたい手応えの音（銃のヒットなど）用"
    )]
    public bool always2D;

    [Tooltip("この距離までは最大音量")]
    [Min(0.01f)]
    public float minDistance = 1f;

    [Tooltip("この距離より遠いと聞こえない")]
    [Min(0.01f)]
    public float maxDistance = 30f;

    [Header("鳴りすぎ防止")]
    [Tooltip(
        "同じ SE を続けて鳴らす最短間隔（秒）。ショットガンや連鎖で同じフレームに何十回も来るため"
    )]
    [Min(0f)]
    public float minInterval = 0.05f;

    [Tooltip("同じ SE を同時に鳴らせる数。超えたら一番古いものを止めて新しい音を鳴らす")]
    [Min(1)]
    public int maxVoices = 4;

    [Header("ループ")]
    [Tooltip(
        "LoopStart で頼まれたときに繰り返すか。false なら1回鳴らして終わる（固定尺のチャージ音など）"
    )]
    public bool loop;

    public AudioClip PickClip()
    {
        if (clips == null || clips.Length == 0)
        {
            return null;
        }

        return clips[Random.Range(0, clips.Length)];
    }
}
