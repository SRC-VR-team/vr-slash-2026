/// <summary>
/// ワンシーン構成なので、シーンをロードし直さない＝状態は自分で戻すしかない。
/// GameSystem 配下の各 System はこれを実装し、<b>自分の中身だけ</b>を戻す。
///
/// ResetSession() は必ず ResetStage() を内側に含む形で実装すること。
/// この入れ子を最初から作っておけば、コンティニューを足すときに
/// 「ResetStage() だけを呼ぶ分岐を1本増やすだけ」で済む。
/// </summary>
public interface IGameStateResettable
{
    /// <summary>
    /// ステージ開始時、および（将来）コンティニュー時。
    /// HP全回復 / コンボ / ウェーブ状態 / 難易度の計測値 など。
    /// </summary>
    void ResetStage();

    /// <summary>
    /// Title に戻るとき。ResetStage() ＋ スコア・経験値・レベル・強化・難易度。
    /// </summary>
    void ResetSession();
}
