using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// チャンクを順に生成して繋ぐ（#60）。起動時に先頭から ResidentChunks 個を組み、
/// ステージが進むたびに「今のステージの2つ先」まで読み足す（破棄はしない）。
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

    /// <summary>起動時（Dock に居る間）に組んでおく数。ステージ1から見て「現在・次・その次」。</summary>
    private const int ResidentChunks = 3;

    /// <summary>
    /// ステージ開始時に、今のステージから何個先まで読み込んでおくか。
    /// ★1つ先だけだと、次のチャンクがステージの途中で目の前に突然現れることがあるので2つ先まで。
    /// </summary>
    private const int LookAheadChunks = 2;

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
            return;
        }

        // ★ステージが進んだら先を読み足す。起動時に組んだ数だけでは、ステージが
        //   ResidentChunks より多いと最後のほうのチャンク（と経路）が作られず、船が進めなくなる。
        //   PhaseManager は StageId を進めてから InStage にするので、ここで読む StageId は新しい値。
        if (next == GamePhase.InStage)
        {
            int stageId = GameManager.Instance != null ? GameManager.Instance.StageId : 1;
            EnsureLoaded(stageId + LookAheadChunks);
        }
    }

    private IEnumerator BuildInitialNextFrame()
    {
        yield return null;
        BuildInitial();
    }

    /// <summary>起動時の数まで埋める。既に埋まっていれば何もしない（＝何度呼んでも安全）。</summary>
    public void BuildInitial()
    {
        EnsureLoaded(ResidentChunks);
    }

    /// <summary>
    /// 先頭から count 個のチャンクがある状態にする。列の終わりに着いたらそこで止まる。
    /// ★「足りない分だけ足す」ので、何度呼んでも二重には作らない。
    ///   （以前の「ResidentChunks 回 LoadNext」は、既に埋まっていると更に先を作ってしまっていた）
    /// </summary>
    private void EnsureLoaded(int count)
    {
        while (_loaded.Count < count)
        {
            if (!LoadNext())
            {
                return;
            }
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

    /// <summary>次のチャンクを1つ作って繋ぐ。作れなかった（列の終わり・未設定）ら false。</summary>
    private bool LoadNext()
    {
        if (_sequence == null)
        {
            Debug.LogWarning("[StageStreamer] _sequence が未設定です。", this);
            return false;
        }

        // ★添字（0 始まり）と stageId（1 始まり）は別物。
        int index = _loaded.Count;
        StageChunk prefab = _sequence.GetChunkAt(index);
        if (prefab == null)
        {
            return false; // 列の終わり。何もしない
        }

        Transform socket = index == 0 ? _start : _loaded[index - 1].Exit;
        Vector3 socketPos = socket != null ? socket.position : transform.position;
        Quaternion socketRot = socket != null ? socket.rotation : transform.rotation;

        // ★ルートではなく Entry を socket に重ねる。シーンで組んだ物をそのまま Prefab にすると
        //   Entry がルートの原点から離れていることがあり、ルートを socket に置くとその分だけずれて生成される。
        PlaceByEntry(prefab, socketPos, socketRot, out Vector3 pos, out Quaternion rot);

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
        return true;
    }

    /// <summary>
    /// Entry が socket の位置・向きにぴったり重なるときの、チャンクのルートの位置と向きを求める。
    /// ★生成前なので、Prefab アセット上の「ルートから見た Entry の位置・向き」を読んで逆算する。
    ///   Entry がルートの原点・向き 0° にあれば、従来どおりルートを socket に置くのと同じ結果になる。
    /// </summary>
    private static void PlaceByEntry(
        StageChunk prefab,
        Vector3 socketPos,
        Quaternion socketRot,
        out Vector3 pos,
        out Quaternion rot
    )
    {
        Transform root = prefab.transform;
        Transform entry = prefab.Entry;
        if (entry == null)
        {
            pos = socketPos;
            rot = socketRot;
            return;
        }

        Quaternion entryLocalRot = Quaternion.Inverse(root.rotation) * entry.rotation;
        Vector3 entryLocalPos = root.InverseTransformPoint(entry.position);

        rot = socketRot * Quaternion.Inverse(entryLocalRot);
        pos = socketPos - rot * Vector3.Scale(root.localScale, entryLocalPos);
    }
}
