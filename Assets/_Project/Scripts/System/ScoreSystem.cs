using System;
using UnityEngine;

/// <summary>
/// スコアの実体。<b>コンボ倍率を掛けるのはここ1箇所だけ</b>にする。
/// GameManager にも敵にも計算式を置かない。
/// </summary>
public sealed class ScoreSystem : MonoBehaviour, IGameStateResettable
{
    [SerializeField]
    private ComboSystem _comboSystem;

    public static event Action<int> OnScoreChanged;

    public int Score { get; private set; }

    /// <summary>
    /// 素点を受け取り、コンボ倍率を掛けて加算する。
    /// 端数処理は RoundToInt に確定（表示と内部値をズラさないため、先に決めておく）。
    /// </summary>
    public void Add(int points)
    {
        float multiplier = _comboSystem != null ? _comboSystem.Multiplier : 1f;
        Score += Mathf.RoundToInt(points * multiplier);
        OnScoreChanged?.Invoke(Score);
    }

    /// <summary>ステージ開始時。スコアはセッション単位なのでここでは戻さない。</summary>
    public void ResetStage() { }

    /// <summary>Title に戻るとき。</summary>
    public void ResetSession()
    {
        Score = 0;
        OnScoreChanged?.Invoke(Score);
    }

    private void Awake()
    {
        if (_comboSystem == null)
        {
            _comboSystem =
                GetComponentInParent<GameManager>() != null
                    ? GetComponentInParent<GameManager>().GetComponentInChildren<ComboSystem>(true)
                    : null;
        }
    }
}
