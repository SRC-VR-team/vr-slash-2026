using UnityEngine;

/// <summary>
/// 強化パーツ1種のデータ。強化は「数値の加算」ではなく「モジュールの装着」なので、
/// データが挙動（modulePrefab に付く IWeaponModule）と見た目（メッシュ）の両方を指す。
/// 新しいパーツは Prefab を1つ作って .asset を1つ足すだけで増える。
///
/// 中身の作り込みは #49 の担当。ここでは GameManager / UpgradeSystem の署名を固めるために
/// 型と公開フィールドだけを先に確定させる。
/// </summary>
[CreateAssetMenu(menuName = "Game/UpgradeData")]
public class UpgradeData : ScriptableObject
{
    public string displayName;
    public string description;

    [Header("リザルト画面（スコアボード）のアイコン")]
    [Tooltip("適用していないときのアイコン（白黒の _negative 版）。少し暗くして表示する")]
    public Sprite icon;

    [Tooltip("適用したときのアイコン（色付き）")]
    public Sprite iconSelected;

    public Sprite image;

    public Sprite onHoverImage;

    /// <summary>剣用モジュールを銃に付けないための振り分け。</summary>
    public WeaponKind target;

    /// <summary>装着するソケット名。同じパーツは1個までなので、パーツごとに固定できる。</summary>
    public string socketName;

    /// <summary>見た目 ＋ IWeaponModule を持つ Prefab（アセット参照なので §2 で許可）。</summary>
    public GameObject modulePrefab;
}
