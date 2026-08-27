using UnityEngine;

/// <summary>
/// プレイヤーの位置を PlayerRegistry に名乗る（#32）。
/// 敵（#44 #45）や UI は PlayerRig を開かず、Registry 越しに位置を取る。
///
/// ★死亡では解除しない。プレイヤーの Transform は死んでも存在し続けるし、
///   解除すると Title に戻って再開したとき敵が誰も追ってこなくなる。
///   解除するのは本当に消えるとき（OnDestroy）だけ。
/// </summary>
public sealed class PlayerRoot : MonoBehaviour
{
    [Header("体の基準（腰／XR Origin）。未設定ならこの GameObject")]
    [SerializeField]
    private Transform _player;

    [Header("頭（HMD）。CenterEyeAnchor")]
    [SerializeField]
    private Transform _head;

    private void Awake()
    {
        if (_player == null)
        {
            _player = transform;
        }

        PlayerRegistry.Register(_player, _head);
    }

    private void OnDestroy()
    {
        PlayerRegistry.Unregister(_player);
    }
}
