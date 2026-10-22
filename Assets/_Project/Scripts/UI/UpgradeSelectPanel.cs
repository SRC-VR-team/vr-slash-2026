using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 強化アイテム選択パネル（#50）。表示と、選択の受理まで。
/// <b>効果は一切知らない</b>（適用するのは UpgradeSystem・#51）。
///
/// 流れ：
///   Intermission に入る → 残り回数ぶん開く → 3件抽選して Bind
///   → Select で RequestUpgrade（または Skip で RequestSkipUpgrade）
///   → 回数が1減って再抽選 → 0 で閉じる
///
/// ★このコンポーネント自身は非アクティブにしない。
///   自分を SetActive(false) すると OnDisable で購読が外れ、
///   「次に Intermission に入った」ことを聞けなくなって二度と開かなくなる。
///   出し入れするのは <see cref="_visualRoot"/> だけ。
/// </summary>
public sealed class UpgradeSelectPanel : MonoBehaviour
{
    [Header("出し入れする見た目のルート。★このスクリプトが載る物とは別にする")]
    [SerializeField]
    private GameObject _visualRoot;

    [Header("抽選元（アセット参照なので §2 で許可・#49）")]
    [SerializeField]
    private UpgradeCatalog _catalog;

    [Header("カード3枚")]
    [SerializeField]
    private UpgradeButton[] _cards;

    [Header("「何も選ばない」ボタン。★3枚と見た目を明確に分ける")]
    [SerializeField]
    private UpgradeButton _skipButton;

    [Header("アンカーが取れないときに船の正面へ出す距離（m）")]
    [SerializeField]
    private float _fallbackDistance = 1.2f;

    /// <summary>抽選の作業用。毎回 new しないよう使い回す。</summary>
    private readonly List<UpgradeData> _pool = new List<UpgradeData>();

    private bool _isOpen;
    private CrtUiTransition _transition;

    private CrtUiTransition Transition => _transition ??= new CrtUiTransition(this, _visualRoot);

    private void OnEnable()
    {
        PhaseManager.OnPhaseChanged += HandlePhaseChanged;
        PhaseManager.OnShipStopped += HandleShipStopped;
        LevelSystem.OnUpgradeChoicesChanged += HandleChoicesChanged;

        // ★イベントは「変化」しか伝えない。Play 開始直後は一度も飛ばないので、今の状態を引く。
        Refresh();
    }

    private void OnDisable()
    {
        PhaseManager.OnPhaseChanged -= HandlePhaseChanged;
        PhaseManager.OnShipStopped -= HandleShipStopped;
        LevelSystem.OnUpgradeChoicesChanged -= HandleChoicesChanged;
        _transition?.Stop();
    }

    /// <summary>
    /// ★シーン開始時はここが本番。GameManager は Execution Order -100 で先に起きるため、
    /// OnEnable では各 System の Awake がまだ走っておらず、初期値を引いてしまう（#52 と同じ罠）。
    /// </summary>
    private void Start()
    {
        Refresh();
    }

    /// <summary>カードが選ばれた。★効果は知らない。窓口に渡すだけ。</summary>
    public void Select(UpgradeData data)
    {
        if (!_isOpen || _transition.IsAnimating || data == null)
        {
            return;
        }

        // 消費 → OnUpgradeChoicesChanged が飛ぶ → HandleChoicesChanged が再抽選か閉じるかを決める。
        GameManager.Instance?.RequestUpgrade(data);
    }

    /// <summary>
    /// 「何も選ばない」。★スキップでも選択回数を1つ消費する（#48）。
    ///   消費しないと選択画面が終わらず、Intermission → InStage が成立せずに進行が止まる。
    /// </summary>
    public void Skip()
    {
        if (!_isOpen || _transition.IsAnimating)
        {
            return;
        }

        GameManager.Instance?.RequestSkipUpgrade();
    }

    private void HandlePhaseChanged(GamePhase prev, GamePhase next)
    {
        Refresh();
    }

    private void HandleChoicesChanged(int pending)
    {
        Refresh();
    }

    private void HandleShipStopped()
    {
        Refresh();
    }

    /// <summary>
    /// 開くか閉じるかを決める唯一の場所。イベント経由でも pull 経由でもここに集める。
    /// </summary>
    private void Refresh()
    {
        GameManager gm = GameManager.Instance;

        // Sandbox で GameSystem が無くても落ちない。手で Open() を呼んで確認できるよう、
        // ここでは閉じにも行かない。
        if (gm == null)
        {
            return;
        }

        // ★船が止まるまで開かない。ゴール直後はゲートが遠く、開閉演出が見えないうちに終わる（#187）。
        bool shouldOpen =
            gm.Phase == GamePhase.Intermission && gm.IsShipStopped && gm.PendingUpgradeChoices > 0;

        if (shouldOpen)
        {
            Open();
        }
        else
        {
            Close();
        }
    }

    /// <summary>
    /// 開く（もう開いていれば引き直すだけ）。
    /// ★位置は Open のたびに取り直す。Start で一度だけ取ると2ステージ目以降でずれる
    ///   （3チャンク常駐なので UpgradeGate は同時に3つあり、ステージごとに別インスタンス・#60）。
    /// </summary>
    [ContextMenu("テスト：開く")]
    public void Open()
    {
        PlaceAtGate();
        Draw();

        _isOpen = true;

        Transition.SetVisible(true);
    }

    [ContextMenu("テスト：閉じる")]
    public void Close()
    {
        // ★_isOpen による早期 return を置かない。
        //   起動時は _isOpen が false なので、そこで抜けると Prefab に保存された表示状態が
        //   そのまま残る（Title なのにパネルが出たままになる）。閉じる指示は常に実行する。

        // ★消える前にハイライトを戻す。ポインタは消えた対象に OnPointerExit を呼べない。
        ResetHighlights();

        _isOpen = false;

        Transition.SetVisible(false);
    }

    /// <summary>
    /// 今のステージのゲートに自分を置く。取れなければ船の正面へ、それも無ければその場のまま。
    /// ★頭には追従させない。ゲートに置くことで「通るために1つ選ぶ」流れが世界の中で完結する。
    /// </summary>
    private void PlaceAtGate()
    {
        GameManager gm = GameManager.Instance;
        int stageId = gm != null ? gm.StageId : 1;

        if (StageAnchorRegistry.TryGet(StageAnchorId.UpgradeGate, stageId, out Pose pose))
        {
            transform.SetPositionAndRotation(pose.position, pose.rotation);
            return;
        }

        // フォールバック：船の正面。#35 がまだ登録していなくても検証できる。
        Transform player = PlayerRegistry.Player;
        if (player == null)
        {
            return; // Prefab に置いたままの位置で出す（Sandbox 対応）
        }

        Vector3 forward = player.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.0001f)
        {
            forward = Vector3.forward;
        }

        forward.Normalize();

        transform.SetPositionAndRotation(
            player.position + forward * _fallbackDistance,
            Quaternion.LookRotation(forward, Vector3.up)
        );
    }

    /// <summary>
    /// カードの枚数ぶんだけ、重複なしで抽選して配る。
    /// ★カタログが枚数に足りなくても落ちない。余ったカードは隠す。
    /// </summary>
    private void Draw()
    {
        if (_cards == null)
        {
            return;
        }

        _pool.Clear();
        if (_catalog != null && _catalog.all != null)
        {
            foreach (UpgradeData data in _catalog.all)
            {
                if (data != null)
                {
                    _pool.Add(data);
                }
            }
        }

        for (int i = 0; i < _cards.Length; i++)
        {
            UpgradeButton card = _cards[i];
            if (card == null)
            {
                continue;
            }

            if (_pool.Count == 0)
            {
                card.gameObject.SetActive(false);
                continue;
            }

            // ★引いたら取り除く。残さないと同じパーツが2枚並ぶ。
            int index = Random.Range(0, _pool.Count);
            card.Bind(_pool[index]);
            _pool.RemoveAt(index);

            card.gameObject.SetActive(true);
        }
    }

    private void ResetHighlights()
    {
        if (_cards != null)
        {
            foreach (UpgradeButton card in _cards)
            {
                if (card != null)
                {
                    card.ResetHighlight();
                }
            }
        }

        if (_skipButton != null)
        {
            _skipButton.ResetHighlight();
        }
    }
}
