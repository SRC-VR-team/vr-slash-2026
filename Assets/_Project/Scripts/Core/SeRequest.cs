using UnityEngine;

/// <summary>
/// 鳴らす SE の種類。呼ぶ側は「何が起きたか」だけを伝え、どの音をどう鳴らすかは
/// AudioManager の SePlayer が SeData を引いて決める（#85〜#88）。
/// ★値を並べ替えない。SeData アセットにはこの値が数値で保存されるので、
///   途中に足すと既存のアセットが別の SE を指してしまう。足すときは末尾に足す。
/// </summary>
public enum SeId
{
    None = 0,

    // 戦闘の手応え
    GunHit = 1,
    SlashHit = 2,
    PlayerDamaged = 3,

    // UI
    UiSelect = 4,
    UiHover = 5,

    // 強化モジュール
    Explosion = 6,
    Lightning = 7,
    HomingLaunch = 8,
    Laser = 9, // ループ（撃っている間）
    SwordCharge = 10, // ループ（溜めている間）
    ChargedSlash = 11,
    DrainSuccess = 12,

    // 戦闘の手応え（後から追加）
    GunFire = 13,
    ShotgunFire = 14, // ショットガン装着時は GunFire の代わりにこちら

    // 戦闘の手応え・ゲームプレイ情報（#274）
    EnemyDamaged = 15,
    WaveAlarm = 16, // 増援ライン通過（ウェーブ出現の予兆）

    // 進行（#274）
    StageClear = 17,
    StageClearFinal = 18,
    GameOver = 19,
    GateOpen = 20, // ステージ開始時に交差点のゲートが開く
    ShutterClose = 21, // ゴール通過でシャッターが閉まる
}

/// <summary>SE の依頼1件。GameManager.OnSeRequested で SePlayer へ届く。</summary>
public readonly struct SeRequest
{
    public enum RequestKind
    {
        /// <summary>1回鳴らす。</summary>
        OneShot,

        /// <summary>止めるまで鳴らし続ける（Owner と Id の組で識別する）。</summary>
        LoopStart,

        LoopStop,
    }

    public readonly RequestKind Kind;
    public readonly SeId Id;

    /// <summary>false なら 2D（頭の中で鳴る。UI・自分の被弾など）。</summary>
    public readonly bool HasPosition;
    public readonly Vector3 Position;

    /// <summary>ループ中に追従する対象（銃口・剣など）。null なら Position に留まる。</summary>
    public readonly Transform Follow;

    /// <summary>ループの持ち主。同じ Id のループを複数の持ち主が同時に鳴らせるようにする。</summary>
    public readonly Object Owner;

    private SeRequest(
        RequestKind kind,
        SeId id,
        bool hasPosition,
        Vector3 position,
        Transform follow,
        Object owner
    )
    {
        Kind = kind;
        Id = id;
        HasPosition = hasPosition;
        Position = position;
        Follow = follow;
        Owner = owner;
    }

    public static SeRequest OneShot2D(SeId id) =>
        new SeRequest(RequestKind.OneShot, id, false, Vector3.zero, null, null);

    public static SeRequest OneShotAt(SeId id, Vector3 position) =>
        new SeRequest(RequestKind.OneShot, id, true, position, null, null);

    public static SeRequest LoopStart(SeId id, Object owner, Transform follow) =>
        new SeRequest(
            RequestKind.LoopStart,
            id,
            follow != null,
            follow != null ? follow.position : Vector3.zero,
            follow,
            owner
        );

    public static SeRequest LoopStop(SeId id, Object owner) =>
        new SeRequest(RequestKind.LoopStop, id, false, Vector3.zero, null, owner);
}
