using UnityEngine;

/// <summary>
/// 右手から Ray を飛ばし、当たった IPointerTarget に Enter / Exit / Select を呼ぶ（#42）。
/// 相手が何の UI かは知らない。
/// </summary>
public sealed class VrPointer : MonoBehaviour
{
    // TODO(1): Inspector から挿す参照と設定値。
    //   PlayerInput / Ray の原点 / LineRenderer / LayerMask / 最大距離
    [SerializeField]
    private PlayerInput _input;

    [SerializeField]
    private Transform _rayOrigin;

    [SerializeField]
    private LineRenderer _beam;

    [SerializeField]
    private LayerMask _mask;

    [SerializeField]
    private float _maxDistance = 10f;

    // TODO(2): 現在指している対象を保持するフィールド。
    private IPointerTarget _pointed;

    [SerializeField]
    private bool _active;

    // TODO(3): 有効・無効を決めるフィールドと、それを切り替えるフェーズ購読。
    //   OnEnable / OnDisable / HandlePhaseChanged(GamePhase prev, GamePhase next)

    void Start()
    {
        _beam.positionCount = 2;
    }

    void OnEnable()
    {
        PhaseManager.OnPhaseChanged += HandlePhaseChanged;
        _beam.enabled = true;
    }

    void OnDisable()
    {
        PhaseManager.OnPhaseChanged -= HandlePhaseChanged;
    }

    void HandlePhaseChanged(GamePhase prev, GamePhase next)
    {
        // Passthrough でも有効にする（#56）。現実が見えている間、「ゲームに戻る」ボタンだけは
        // 押せる必要があるため。ここに含めないと Ray が飛ばず、Title へ戻れなくなる。
        if (
            next == GamePhase.Intermission
            || next == GamePhase.Title
            || next == GamePhase.GameOver
            || next == GamePhase.Passthrough
        )
        {
            _active = true;
        }
        else
        {
            _active = false;
        }
    }

    // TODO(4): Update。
    //   Ray を飛ばして対象を決める → 現在の対象を更新する → 決定入力を処理する → ビームを描く

    void Update()
    {
        if (_active)
        {
            _beam.enabled = true;
            if (
                Physics.Raycast(
                    new Ray(_rayOrigin.position, _rayOrigin.forward),
                    out RaycastHit hit,
                    _maxDistance,
                    _mask
                )
            )
            {
                IPointerTarget target = hit.collider.GetComponentInParent<IPointerTarget>();
                ReplacePoint(target);
                if (_input.SelectPressed)
                {
                    if (IsAlive(_pointed))
                    {
                        _pointed.OnPointerSelect();
                    }
                }
                DrawBeam(hit.point);
            }
            else
            {
                ReplacePoint(null);
                DrawBeam(_rayOrigin.position + _maxDistance * _rayOrigin.forward);
            }
        }
        else
        {
            _beam.enabled = false;
        }
    }

    // TODO(5): 現在の対象を差し替えるメソッド。
    //   前の対象に Exit、新しい対象にEnter を1回ずつ呼ぶ。
    void ReplacePoint(IPointerTarget target)
    {
        if (_pointed == target)
            return;
        if (IsAlive(_pointed))
        {
            _pointed.OnPointerExit();
        }
        _pointed = target;
        if (IsAlive(target))
        {
            _pointed.OnPointerEnter();
        }
    }

    // TODO(6): 対象がまだ生存しているかを判定するメソッド。
    //   IPointerTarget はインターフェースなので、UnityEngine.Object の null 判定がそのままでは効かない。
    bool IsAlive(IPointerTarget target)
    {
        MonoBehaviour component = target as MonoBehaviour;
        return component != null;
    }

    // TODO(7): ビームの描画メソッド。
    void DrawBeam(Vector3 point)
    {
        _beam.SetPosition(0, _rayOrigin.position);
        _beam.SetPosition(1, point);
    }
}
