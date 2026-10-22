using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 指定したフェーズの間だけ、対象を隠す。
///
/// 用途：パススルー中に HP / スコア / 脅威リングの HUD を消す（設計ガイド §5.5 の表）。
/// 現実世界が見えている間に HUD が浮いたままだと、体験として明確に壊れる。
/// しかも HUD は頭に固定してあるので、どこを向いても視界の同じ位置に残ってしまう。
///
/// ★表示するものごとにフェーズ購読を書くと、同じコードが #52 #53 #98 に3つ並ぶ。
///   「隠す」だけを担当する小さな部品にして、HUD のルートに1つ付ける。
/// </summary>
public sealed class PhaseVisibility : MonoBehaviour
{
    [Header("隠す対象。★このスクリプトが載る物とは別にすること")]
    [SerializeField]
    private GameObject _target;

    [Header("このフェーズの間は隠す")]
    [SerializeField]
    private GamePhase[] _hideIn = { GamePhase.Passthrough };

    // 隠した対象の中の PhaseVisibility が外れても列挙が壊れないよう、回すときは複製する。
    private static readonly List<PhaseVisibility> s_enabled = new List<PhaseVisibility>();

    /// <summary>HUD の板ごとに中身を包む子の名前。</summary>
    public const string CrtRootName = "CrtRoot";

    private CrtUiTransition _transition;
    private CrtUiTransition[] _transitions;

    private void OnEnable()
    {
        s_enabled.Add(this);
        PhaseManager.OnPhaseChanged += HandlePhaseChanged;
        Refresh();
    }

    private void OnDisable()
    {
        s_enabled.Remove(this);
        PhaseManager.OnPhaseChanged -= HandlePhaseChanged;
        _transition?.Stop();
        if (_transitions != null)
        {
            foreach (CrtUiTransition transition in _transitions)
            {
                transition.Stop();
            }
        }
    }

    /// <summary>
    /// 次のフェーズで隠れるものを、切り替えを待たずに先に隠す。
    /// スタート時に画面の UI をまとめて消してから開始するために使う。表示側は先取りしない。
    /// </summary>
    public static void HideAhead(GamePhase next)
    {
        foreach (PhaseVisibility visibility in s_enabled.ToArray())
        {
            if (visibility.ShouldHide(next))
            {
                visibility.Apply(false);
            }
        }
    }

    /// <summary>HideAhead を取り消し、今のフェーズの表示に戻す。</summary>
    public static void RefreshAll()
    {
        foreach (PhaseVisibility visibility in s_enabled.ToArray())
        {
            visibility.Refresh();
        }
    }

    /// <summary>
    /// ★シーン開始時はここが本番。イベントは「変化」しか伝えないので、
    /// Play 開始直後の状態はここで引く（#52 で踏んだのと同じ罠）。
    /// </summary>
    private void Start()
    {
        Refresh();
    }

    private void HandlePhaseChanged(GamePhase prev, GamePhase next)
    {
        Refresh();
    }

    private void Refresh()
    {
        if (_target == null)
        {
            return;
        }

        // ★自分自身を対象にすると、隠した瞬間に OnDisable で購読が外れ、
        //   フェーズが戻っても二度と表示されなくなる。構造的に防ぐ。
        if (_target == gameObject)
        {
            Debug.LogError(
                "[PhaseVisibility] 対象に自分自身を指定できません。子オブジェクトを指定してください。",
                this
            );
            return;
        }

        GameManager gm = GameManager.Instance;
        if (gm == null)
        {
            return; // Sandbox で GameSystem が無くても落ちない（表示したままにする）
        }

        Apply(!ShouldHide(gm.Phase));
    }

    private void Apply(bool visible)
    {
        if (_target == null || _target == gameObject)
        {
            return;
        }

        if (GetComponent<HudPanelAnchor>() != null)
        {
            ApplyEach(visible);
            return;
        }

        // 船体やステージも使うため、座標を変えるCRT演出はUIだけに限る。
        if (GetComponent<ScoreboardView>() == null)
        {
            _target.SetActive(visible);
            return;
        }

        _transition ??= new CrtUiTransition(this, _target);
        _transition.SetVisible(visible);
    }

    /// <summary>
    /// HUD は板が視界の端に離れて並ぶため、まとめて点灯させると間の空間ごと光って画面全体にかかる。
    /// 板ごとに点灯・消灯させる。板自体の位置や大きさは他（デスクトップ用の画面配置など）が
    /// 動かすことがあるので、中身を包む子を作り、その子だけを縮める。
    /// </summary>
    private void ApplyEach(bool visible)
    {
        if (_transitions == null)
        {
            _target.SetActive(true);
            var elements = new List<Transform>();
            foreach (Transform element in _target.transform)
            {
                elements.Add(element);
            }

            _transitions = new CrtUiTransition[elements.Count];
            for (int i = 0; i < elements.Count; i++)
            {
                _transitions[i] = new CrtUiTransition(this, Wrap(elements[i]));
            }
        }

        foreach (CrtUiTransition transition in _transitions)
        {
            transition.SetVisible(visible);
        }
    }

    private static GameObject Wrap(Transform element)
    {
        var root = new GameObject(CrtRootName);
        root.layer = element.gameObject.layer;
        root.transform.SetParent(element, false);
        // 包む子は最後に足したので、先頭から順に移せば並び順も保たれる。
        while (element.childCount > 1)
        {
            element.GetChild(0).SetParent(root.transform, false);
        }

        return root;
    }

    private bool ShouldHide(GamePhase phase)
    {
        if (_hideIn == null)
        {
            return false;
        }

        foreach (GamePhase p in _hideIn)
        {
            if (p == phase)
            {
                return true;
            }
        }

        return false;
    }
}
