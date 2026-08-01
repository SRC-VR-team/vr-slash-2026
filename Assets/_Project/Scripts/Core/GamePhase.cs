/// <summary>
/// ゲーム全体のフェーズ。遷移を決めるのは PhaseManager のみで、他は OnPhaseChanged を購読するだけ。
/// enum を足すときは必ず宣言すること（全員が switch を書いているため、無言で足すと分岐漏れが出る）。
/// </summary>
public enum GamePhase
{
    /// <summary>開始前の待機空間。スタート／コンフィグの操作を受ける。</summary>
    Title,

    /// <summary>船が経路を進行中。増援ラインの通過でウェーブが湧く（移動と戦闘は同時）。</summary>
    InStage,

    /// <summary>ステージ間の休息区間。船が停止し強化選択を行う。時間制限なし。</summary>
    Intermission,

    /// <summary>HP0。演出後 Title へ戻る（将来コンティニューを足すならここで分岐）。</summary>
    GameOver,

    /// <summary>最終ステージのゴール到達後の余韻。</summary>
    Cleared,

    /// <summary>現実世界表示。</summary>
    Passthrough,
}
