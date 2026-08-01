using UnityEngine;

/// <summary>
/// シーン上のプレイヤーを「探しに行く」のではなく「置かれた側が名乗る」ための置き場。
/// Find 系は使わない。登録は PlayerRoot が Awake、読むのは Start 以降。
/// 鉄則：空（null）のときは例外を投げず、読む側が「何もしない」。
/// </summary>
public static class PlayerRegistry
{
    /// <summary>体の基準（腰／XR Origin）。</summary>
    public static Transform Player { get; private set; }

    /// <summary>頭（HMD）。</summary>
    public static Transform Head { get; private set; }

    public static void Register(Transform player, Transform head)
    {
        Player = player;
        Head = head;
    }

    public static void Unregister(Transform player)
    {
        if (Player == player)
        {
            Player = null;
            Head = null;
        }
    }
}
