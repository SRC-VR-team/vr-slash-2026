using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 操作説明（銃・斬撃・チャージ斬撃）。HP の Console の下に並べる。
///
/// ★「今その操作が使えるか」で明るさを変える。条件は武器側と同じにする。
///   武器が働くのは InStage の間だけ（GunWeapon / ChargeModule）で、銃はオーバーヒート中も撃てない。
/// ★銃と斬撃はゲームを始めてから（Title を出てから）、チャージ斬撃はそのモジュールを適用してから出す。
///   Dock（Title）に居る間は出さない。
/// ★Passthrough で消すのは HUD の PhaseVisibility の仕事。ここでは持たない。
///   ここでも消すと、HP の板が CRT 演出で閉じ終わる前に操作説明だけが先に消えてしまう。
/// ★色は MaterialPropertyBlock の _Color で掛ける。SpriteRenderer.color のアルファは
///   HudGroupAlpha が毎フレーム書き換えるので、そちらには触らない。
/// </summary>
public sealed class ActionGuide : MonoBehaviour
{
    [SerializeField]
    private SpriteRenderer _gun;

    [SerializeField]
    private SpriteRenderer _slash;

    [SerializeField]
    private SpriteRenderer _chargeSlash;

    [Header("チャージ斬撃を出すきっかけになるモジュール")]
    [SerializeField]
    private UpgradeData _chargeUpgrade;

    [Header("使えるとき / 使えないときの色")]
    [SerializeField]
    private Color _usableColor = Color.white;

    [Tooltip("暗くしすぎると背景に沈んで、何の操作か読めなくなる")]
    [SerializeField]
    private Color _unusableColor = new Color(0.45f, 0.45f, 0.45f, 0.5f);

    private static readonly int ColorId = Shader.PropertyToID("_Color");

    private MaterialPropertyBlock _block;

    // 最後に書いた状態。変わったときだけ書き込む（毎フレーム SetPropertyBlock しない）。
    private readonly Dictionary<SpriteRenderer, bool> _applied =
        new Dictionary<SpriteRenderer, bool>();

    /// <summary>
    /// ★毎フレーム見る。オーバーヒートには通知が無く、強化のリセット（ResetSession）にも通知が無いため。
    /// </summary>
    private void Update()
    {
        GameManager gm = GameManager.Instance;

        // Sandbox で GameSystem が無いときは、全部使える見た目にしておく。
        bool inStage = gm == null || gm.Phase == GamePhase.InStage;

        // ゲームを始めたか。Title へ戻ると ResetSession で強化も消えるので、チャージ斬撃も一緒に消える。
        bool started = gm == null || gm.Phase != GamePhase.Title;
        bool hasCharge = gm != null && Contains(gm.AppliedUpgrades, _chargeUpgrade);

        SetShown(_gun, started);
        SetShown(_slash, started);
        SetShown(_chargeSlash, started && hasCharge);

        Apply(_gun, inStage && !GunOverheatRegistry.IsOverHeat);
        Apply(_slash, inStage);
        Apply(_chargeSlash, inStage);
    }

    private static void SetShown(SpriteRenderer target, bool shown)
    {
        if (target != null && target.gameObject.activeSelf != shown)
        {
            target.gameObject.SetActive(shown);
        }
    }

    private void Apply(SpriteRenderer target, bool usable)
    {
        if (target == null)
        {
            return;
        }

        if (_applied.TryGetValue(target, out bool current) && current == usable)
        {
            return;
        }

        _applied[target] = usable;
        _block ??= new MaterialPropertyBlock();
        target.GetPropertyBlock(_block);
        _block.SetColor(ColorId, usable ? _usableColor : _unusableColor);
        target.SetPropertyBlock(_block);
    }

    private static bool Contains(IReadOnlyList<UpgradeData> applied, UpgradeData target)
    {
        if (target == null)
        {
            return false;
        }

        for (int i = 0; i < applied.Count; i++)
        {
            if (applied[i] == target)
            {
                return true;
            }
        }

        return false;
    }
}
