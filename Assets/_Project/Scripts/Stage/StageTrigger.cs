using UnityEngine;

/// <summary>
/// 増援ライン（#34）。船が通過したら「そのウェーブのラインを跨いだ」と報告するだけ。
/// 何体湧くか・どこに湧くかは知らない（それは #43 と SpawnPoint の仕事）。
///
/// ★相手が船かどうかを判定しない。Layer Collision Matrix で絞る。
///   コード内で型名やタグを見ると Player 担当への依存が生まれる。
/// </summary>
public sealed class StageTrigger : MonoBehaviour
{
    [Header("このラインに対応するウェーブ番号（チャンク内ローカル。生成時にオフセットが足される）")]
    [SerializeField]
    private int _waveId = 1;

    // Collider は複数フレームにわたって重なるうえ、船の Collider が複数あると
    // OnTriggerEnter が何度も来る。1本のラインは1回だけ報告する。
    private bool _fired;

    private BoxCollider _box;

    /// <summary>★速いと箱を飛び越えて OnTriggerEnter が来ないので、通った線でも調べる。</summary>
    private readonly ShipPassage _passage = new ShipPassage();

    /// <summary>
    /// #60 の Streamer が SetActive の直前に呼ぶ。同じチャンク Prefab を複数回使うため、
    /// waveId をステージごとに一意にする（Stage1 → 101,102 / Stage2 → 201,202）。
    /// ★2回呼ぶと二重に足されるので、生成時に1回だけ。
    /// </summary>
    public void AssignWaveOffset(int offset)
    {
        _waveId += offset;
    }

    private void Awake()
    {
        _box = GetComponent<BoxCollider>();
    }

    private void Update()
    {
        if (!_fired && _passage.Crossed(_box))
        {
            Fire();
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        Fire();
    }

    private void Fire()
    {
        if (_fired)
        {
            return;
        }

        _fired = true;
        GameManager.Instance?.ReportWaveTriggerCrossed(_waveId);
    }

    // ★増援ラインの位置調整がこのゲームの難易度調整そのもの。見えないと調整できない。
    private void OnDrawGizmos()
    {
        Gizmos.color = Color.cyan;
        var box = GetComponent<BoxCollider>();
        if (box != null)
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(box.center, box.size);
        }
    }
}
