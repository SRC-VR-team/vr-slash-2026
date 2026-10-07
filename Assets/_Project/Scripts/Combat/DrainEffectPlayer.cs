using UnityEngine;

/// <summary>E-13 ドレイン発動通知をプレイヤー中心のエフェクト再生へ橋渡しする。</summary>
[DisallowMultipleComponent]
public sealed class DrainEffectPlayer : MonoBehaviour
{
    [SerializeField] private DrainEffect _drainEffectPrefab;
    [SerializeField] private Vector3 _localOffset = new Vector3(0f, -0.25f, 0f);

    private DrainEffect _instance;

    public DrainEffect Instance => _instance;

    private void Awake()
    {
        if (_drainEffectPrefab == null)
        {
            Debug.LogError("[DrainEffectPlayer] ドレインエフェクトのPrefabが未設定です。", this);
            return;
        }

        _instance = Instantiate(_drainEffectPrefab, transform);
        _instance.name = _drainEffectPrefab.name + " (Player)";
        _instance.Stop();
    }

    private void OnEnable()
    {
        DrainModule.Activated += HandleActivated;
    }

    private void OnDisable()
    {
        DrainModule.Activated -= HandleActivated;
        if (_instance != null)
            _instance.Stop();
    }

    private void OnDestroy()
    {
        DrainModule.Activated -= HandleActivated;
    }

    private void HandleActivated(float amount)
    {
        if (_instance == null)
            return;

        Transform player = PlayerRegistry.Player != null
            ? PlayerRegistry.Player
            : transform;
        _instance.transform.position = player.TransformPoint(_localOffset);
        _instance.transform.rotation = player.rotation;
        _instance.Play();
    }
}
