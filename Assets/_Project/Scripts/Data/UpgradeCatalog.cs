using UnityEngine;

/// <summary>
/// 存在する強化パーツの一覧（#49）。強化選択 UI（#50）が Intermission でここから抽選する。
///
/// ScriptableObject なので Prefab には入らず、.asset として単独で存在する。
/// UI は [SerializeField] でこれを直接掴む（アセット参照なので §2 で許可）。
/// UI 担当が System の Prefab を開かずにカタログを読めるのがこの形の目的。
/// </summary>
[CreateAssetMenu(menuName = "Game/UpgradeCatalog")]
public class UpgradeCatalog : ScriptableObject
{
    public UpgradeData[] all;
}
