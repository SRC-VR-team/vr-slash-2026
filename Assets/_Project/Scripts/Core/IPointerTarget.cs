/// <summary>
/// VRコントローラのポインタで指せる物すべてが実装する。UIボタン・レバー・スイッチ共通。
/// Player 側がポインタを飛ばし、UI 側がこれを実装して反応する。
/// 構造は武器の当たり判定（IDamageable）と完全に同じ。
/// </summary>
public interface IPointerTarget
{
    void OnPointerEnter();

    void OnPointerExit();

    void OnPointerSelect();
}
