using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// チャンクを順に生成して繋ぐ（#60）。M1 は「起動時に生成して繋ぐだけ」で、破棄も先読みもしない。
///
/// ★この方式の最大の利点はリセットが単純になること。
///   ResetStage / ResetSession で Stage が戻すべきもの（_fired の解除・破壊済み障害物の復元）は、
///   チャンクを作り直せば全部新品になるので、復元ロジックを書かなくてよい。
/// </summary>
public sealed class StageStreamer : MonoBehaviour
{
    [Header("チャンクの並び（アセット参照）")]
    [SerializeField]
    private StageSequence _sequence;

    [Header("生成したチャンクの親。★チャンク同士を親子にしない")]
    [SerializeField]
    private Transform _chunkRoot;

    [Header("最初のチャンクを繋ぐ位置（Dock の出口）")]
    [SerializeField]
    private Transform _start;

    /// <summary>
    /// 常に「前・現在・次」の3つを保つ（M1 は列が2個なので実質2つで止まる）。
    /// M2 で破棄を足すとき「どこまで残すか」の判断が要らなくなる。
    /// </summary>
    private const int ResidentChunks = 3;

    private readonly List<StageChunk> _loaded = new List<StageChunk>();

    private void OnEnable()
    {
        PhaseManager.OnPhaseChanged += HandlePhaseChanged;
    }

    private void OnDisable()
    {
        PhaseManager.OnPhaseChanged -= HandlePhaseChanged;
    }

    // 起動時（Title で Dock に居る間）から世界が見えているように、ここで一度組む。
    private void Start()
    {
        BuildInitial();
    }

    /// <summary>
    /// ★Clear と BuildInitial を<b>同じフレームで呼ばない</b>。
    ///
    /// Destroy はフレームの終わりに実行されるので、同フレームで作り直すと
    ///   ①古いチャンクの Destroy を予約
    ///   ②新しいチャンクが Awake で Registry に登録
    ///   ③フレーム終了 → 古いチャンクの OnDestroy が Unregister
    /// の順になり、②で入れたものを③が消してしまう
    /// （ShipPathRegistry / StageAnchorRegistry は key で消すため、誰が登録したかを見ない）。
    ///
    /// そこで Title 突入で破棄だけ行い、Title → InStage で作り直す。間にフレームが挟まる。
    /// </summary>
    private void HandlePhaseChanged(GamePhase prev, GamePhase next)
    {
        // Passthrough は現実が見えている（#56）ので、入った時点で破棄しても見えない。
        if (next == GamePhase.Passthrough)
        {
            Clear();
            return;
        }

        if (next == GamePhase.Title)
        {
            // ★GameOver の間はノイズが視界を覆っていく途中なので、ステージを残しておく（#188）。
            //   覆い尽くした後の Title で破棄し、★作り直しは次のフレームに回す（上の理由）。
            if (prev == GamePhase.GameOver)
            {
                Clear();
                StartCoroutine(BuildInitialNextFrame());
                return;
            }

            // Title で組み直す。Dock に居る間もステージが見えている状態になる。
            BuildInitial();
        }
    }

    private IEnumerator BuildInitialNextFrame()
    {
        yield return null;
        BuildInitial();
    }

    /// <summary>
    /// 常駐数まで埋める。既に埋まっていれば GetChunkAt が null を返すので何も起きない
    /// （＝何度呼んでも安全）。
    /// </summary>
    public void BuildInitial()
    {
        for (int i = 0; i < ResidentChunks; i++)
        {
            LoadNext();
        }
    }

    /// <summary>全部破棄して最初からやり直せる状態に戻す。Stage 側のリセットはこれだけで済む。</summary>
    public void Clear()
    {
        foreach (StageChunk chunk in _loaded)
        {
            if (chunk != null)
            {
                Destroy(chunk.gameObject);
            }
        }

        _loaded.Clear();
    }

    private void LoadNext()
    {
        if (_sequence == null)
        {
            Debug.LogWarning("[StageStreamer] _sequence が未設定です。", this);
            return;
        }

        // ★添字（0 始まり）と stageId（1 始まり）は別物。
        int index = _loaded.Count;
        StageChunk prefab = _sequence.GetChunkAt(index);
        if (prefab == null)
        {
            return; // 列の終わり。何もしない
        }

        Transform socket = index == 0 ? _start : _loaded[index - 1].Exit;
        Vector3 pos = socket != null ? socket.position : transform.position;
        Quaternion rot = socket != null ? socket.rotation : transform.rotation;

        // ★位置は Instantiate の引数で渡す。後から動かすと ShipPath が「移動前の位置」で経路を焼く。
        // ★Prefab のルートが非アクティブなので、この時点では Awake がまだ走らない。
        StageChunk chunk = Instantiate(prefab, pos, rot, _chunkRoot);

        if (chunk.gameObject.activeSelf)
        {
            Debug.LogWarning(
                "[StageStreamer] チャンク Prefab のルートがアクティブです。"
                    + "AssignStageId より先に Awake が走るため、stageId と waveId のオフセットが反映されません。"
                    + "Prefab のルートを非アクティブで保存してください。",
                chunk
            );
        }

        int stageId = index + 1;
        bool isFinal = _sequence.IsFinal(index); // ★IsFinal は添字を受け取る

        // ②番号を配る（GetComponentsInChildren(true) なので非アクティブでも拾える）
        chunk.AssignStageId(stageId, isFinal);

        // ③有効化。ここで初めて Awake が走り、各 Registry に登録される
        chunk.gameObject.SetActive(true);

        Debug.Log($"[Chunk] index={index} stageId={stageId} isFinal={isFinal} pos={pos}", chunk);

        _loaded.Add(chunk);
    }
}
