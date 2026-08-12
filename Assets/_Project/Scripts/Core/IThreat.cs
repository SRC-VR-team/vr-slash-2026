using UnityEngine;

/// <summary>
/// プレイヤーに危害を加えるもの。表示側（脅威インジケーター #98）は
/// 「どこにいるか」「予兆中か」だけを知り、何体・どの敵かは知らない。
/// </summary>
public interface IThreat
{
    /// <summary>ワールド座標での現在位置。</summary>
    Vector3 Position { get; }

    /// <summary>攻撃予兆中か（AttackReady 中は true。緊急度が高い＝強い点滅に使う）。</summary>
    bool IsTelegraphing { get; }
}
