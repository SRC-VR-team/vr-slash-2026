using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 適用済みの強化（重複・上限）を持つ。武器側は「言われた通りに装着する」だけ。
/// UI は効果を一切知らず、displayName と description を表示するだけ。
/// </summary>
public sealed class UpgradeSystem : MonoBehaviour, IGameStateResettable
{
    public static event Action<UpgradeData> OnUpgradeApplied;

    private readonly List<UpgradeData> _applied = new List<UpgradeData>();

    public IReadOnlyList<UpgradeData> Applied => _applied;

    /// <summary>
    /// 強化を確定する。同じパーツを2回取得した場合も履歴には積む
    /// （メッシュを増やさず効果だけ加算するかは武器側の判断・#51）。
    /// </summary>
    public void Apply(UpgradeData data)
    {
        if (data == null)
        {
            return;
        }

        _applied.Add(data);
        OnUpgradeApplied?.Invoke(data);
    }

    public bool Has(UpgradeData data)
    {
        return data != null && _applied.Contains(data);
    }

    /// <summary>強化はセッション単位。ステージをまたいでも失わない。</summary>
    public void ResetStage()
    {
    }

    public void ResetSession()
    {
        ResetStage();
        _applied.Clear();
    }
}
