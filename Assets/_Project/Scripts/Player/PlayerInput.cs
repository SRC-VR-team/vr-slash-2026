using UnityEngine;

/// <summary>
/// OVRInput を読む唯一の窓口。武器（#38 #39）やポインタ（#42）は OVRInput を直接読まず、
/// このクラスのプロパティを読む。読むのは Update 内（OVRManager が毎フレーム OVRInput を
/// 更新した後）。PlayerRig 直下に置き、他 Prefab は触らない。
/// </summary>
public sealed class PlayerInput : MonoBehaviour
{
    /// <summaryda>左トリガーを引き続けている（射撃）。</summary>
    public bool FireHeld { get; private set; }

    /// <summary>左トリガーを押した瞬間（1フレームだけ true）。</summary>
    public bool FirePressed { get; private set; }

    /// <summary>左グリップを握り続けている。</summary>
    public bool GripHeld { get; private set; }

    public bool ChargeHeld { get; private set; }

    /// <summary>
    /// UI 確定（#42 で使用）。物理的には FirePressed と同じトリガーでよいが、
    /// 用途を混ぜると「UI選択中に銃が暴発する」の切り分けができないのでプロパティは分ける。
    /// </summary>
    public bool SelectPressed { get; private set; }

    private void Update()
    {
        // ── 実機の入力（右手コントローラー = OVRInput.Controller.RTouch）──
        // Get   … 押しっぱなし（held）    → FireHeld / GripHeld
        // GetDown … 押した瞬間（pressed）→ FirePressed
        // 右トリガー = Button.PrimaryIndexTrigger / 右グリップ = Button.PrimaryHandTrigger
        //
        // TODO: 4プロパティを埋める（ヒントの API を使う）
        FireHeld = OVRInput.Get(OVRInput.Button.PrimaryIndexTrigger, OVRInput.Controller.LTouch);
        FirePressed = OVRInput.GetDown(
            OVRInput.Button.PrimaryIndexTrigger,
            OVRInput.Controller.LTouch
        );
        GripHeld = OVRInput.Get(OVRInput.Button.PrimaryHandTrigger, OVRInput.Controller.LTouch);
        ChargeHeld = OVRInput.Get(
            OVRInput.Button.PrimaryIndexTrigger,
            OVRInput.Controller.RTouch);
        SelectPressed = FirePressed; // 物理は同じ。でもプロパティは分ける
#if UNITY_EDITOR
        // ── エディタ用デバッグ入力 ──
        // エディタ Play では実機の入力が来ないので、マウス左で代用する。
        // このプロジェクトは Legacy Input（Active Input Handling = 0）なので Input.GetMouseButton が使える。
        //
        // TODO: マウス左を OR（|=）で足す。実機の値を消さずに、エディタでも動くようにする
        FireHeld |= Input.GetMouseButton(0);
        FirePressed |= Input.GetMouseButtonDown(0);
        ChargeHeld |= Input.GetMouseButton(1);
        SelectPressed |= Input.GetMouseButtonDown(0);
        if (FirePressed)
            Debug.Log($"[PlayerInput] Fire! held={FireHeld} grip={GripHeld}");
#endif
    }
}
