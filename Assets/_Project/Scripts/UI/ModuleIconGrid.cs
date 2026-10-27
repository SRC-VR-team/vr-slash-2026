using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 全モジュールのアイコンを格子に並べる。適用したモジュールは色付きのアイコン（UpgradeData.iconSelected）、
/// 未適用は白黒のアイコン（UpgradeData.icon）を少し暗くして出す。
///
/// ★スコアボードの行（#193）と、リザルトの各ステージのカードで同じ見た目にするための共通部分。
///   並べ方を片方だけ直して見た目がずれないよう、ここ1箇所に置く。
/// ★アイコンの見本（template）は非アクティブにしておき、そこから複製する。
/// </summary>
public static class ModuleIconGrid
{
    /// <param name="parent">複製したアイコンの親。</param>
    /// <param name="origin">左上のアイコンの位置（parent の中の座標）。</param>
    /// <param name="applied">適用したモジュールの displayName。null なら全部未適用として出す。</param>
    public static void Build(
        SpriteRenderer template,
        Transform parent,
        Vector3 origin,
        UpgradeCatalog catalog,
        IEnumerable<string> applied,
        int columns,
        Vector2 spacing,
        Color appliedColor,
        Color unappliedColor
    )
    {
        if (template == null || parent == null)
        {
            return;
        }

        var appliedSet = new HashSet<string>(applied ?? Array.Empty<string>());
        UpgradeData[] all = catalog != null ? catalog.all : Array.Empty<UpgradeData>();
        columns = Mathf.Max(1, columns);

        int slot = 0;
        for (int i = 0; i < all.Length; i++)
        {
            UpgradeData module = all[i];
            if (module == null)
            {
                continue;
            }

            SpriteRenderer icon = UnityEngine.Object.Instantiate(template, parent);
            icon.gameObject.SetActive(true);

            int column = slot % columns;
            int row = slot / columns;
            icon.transform.localPosition =
                origin + new Vector3(column * spacing.x, -row * spacing.y, 0f);

            bool isApplied = appliedSet.Contains(module.displayName);
            icon.sprite = IconFor(module, isApplied);
            icon.color = isApplied ? appliedColor : unappliedColor;
            slot++;
        }
    }

    /// <summary>
    /// 適用したなら色付き、していないなら白黒のアイコン。
    /// ★片方しか設定されていない強化は、もう片方で代用する（空白にはしない）。
    /// </summary>
    private static Sprite IconFor(UpgradeData module, bool isApplied)
    {
        if (isApplied)
        {
            return module.iconSelected != null ? module.iconSelected : module.icon;
        }

        return module.icon != null ? module.icon : module.iconSelected;
    }
}
