using UnityEngine;

/// <summary>
/// 【Sandbox 専用】#60 の StageStreamer の最小版。チャンクを順に生成して繋ぐだけ。
///
/// ★順序に意味がある：
///     Instantiate（ルートが非アクティブなので Awake は走らない）
///       → AssignStageId（waveId のオフセットと stageId を配る）
///       → SetActive(true)（ここで初めて Awake が走り、各 Registry に登録される）
///   逆順にすると ShipPath が Inspector の _stageId のまま登録し、
///   2個目が1個目を上書きして GetSegment(2) が null になる。
/// </summary>
public sealed class debugStageStreamer : MonoBehaviour
{
    [Header("生成するチャンク（★ルートを非アクティブで保存しておくこと）")]
    [SerializeField]
    private StageChunk _chunkPrefab;

    [Header("1個目を置く位置。未設定ならこの GameObject の位置")]
    [SerializeField]
    private Transform _start;

    [Header("生成したチャンクの親。未設定なら親なし（★チャンク同士を親子にしない）")]
    [SerializeField]
    private Transform _chunkRoot;

    private int _nextStageId = 1;
    private StageChunk _current;
    private bool _needNextChunk;

    private void OnEnable()
    {
        PhaseManager.OnPhaseChanged += HandlePhaseChanged;
    }

    private void OnDisable()
    {
        PhaseManager.OnPhaseChanged -= HandlePhaseChanged;
    }

    // ★OnEnable ではなく Start で生成する。
    //   OnEnable は再有効化のたびに走るので、そのたびにチャンクが増えてしまう。
    private void Start()
    {
        Spawn(_start);
    }

    private void HandlePhaseChanged(GamePhase prev, GamePhase next)
    {
        if (next == GamePhase.Intermission)
        {
            _needNextChunk = true;
            return;
        }

        if (next == GamePhase.InStage && _needNextChunk)
        {
            _needNextChunk = false;
            Spawn(_current != null ? _current.Exit : _start);
        }
    }

    /// <summary>socket の位置・向きにチャンクを1つ置く（Entry がローカル原点にある前提）。</summary>
    private void Spawn(Transform socket)
    {
        if (_chunkPrefab == null)
        {
            Debug.LogWarning("[debugStageStreamer] _chunkPrefab が未設定です。", this);
            return;
        }

        Vector3 pos = socket != null ? socket.position : transform.position;
        Quaternion rot = socket != null ? socket.rotation : transform.rotation;

        // ①生成（非アクティブのまま）
        StageChunk chunk = Instantiate(_chunkPrefab, pos, rot, _chunkRoot);

        if (chunk.gameObject.activeSelf)
        {
            Debug.LogWarning(
                "[debugStageStreamer] チャンク Prefab のルートがアクティブです。"
                    + "AssignStageId より先に Awake が走るため、stageId が反映されません。"
                    + "Prefab のルートを非アクティブで保存してください。",
                chunk
            );
        }

        // ②番号を配る（GetComponentsInChildren(true) なので非アクティブでも拾える）
        chunk.AssignStageId(_nextStageId,true);

        // ③有効化。ここで各コンポーネントの Awake が走り、Registry に登録される
        chunk.gameObject.SetActive(true);

        Debug.Log($"[Chunk] stageId={_nextStageId} を {pos} に生成", chunk);

        _current = chunk;
        _nextStageId++;
    }
}
