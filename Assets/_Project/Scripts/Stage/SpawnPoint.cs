using UnityEngine;

/// <summary>
/// 敵の湧き場所の「印」（#35）。<b>敵は生成しない</b>（それは EnemySpawner #43 の仕事）。
/// 位置と設定を持って自己登録するだけで、自分が使われるかどうかは知らない。
///
/// この形にしておくと、Enemy 担当は Stage.prefab を開かずに湧き場所を読める（§3.3）。
/// </summary>
public sealed class SpawnPoint : MonoBehaviour, ISpawnPoint
{
    [Header("どの増援ラインに対応するか。ライン1本 ＝ 1ウェーブ ＝ 複数の SpawnPoint")]
    [SerializeField]
    private int _waveId;

    /// <summary>
    /// この難易度未満では使われない（#64）。絞り込むのは Spawner 側で、ここは値を持つだけ。
    /// 側面や背後の湧き場所にだけ高い値を入れておくと、
    /// 「難易度が上がると囲まれる」という変化をコードを書かずに配置だけで作れる。
    /// </summary>
    [Header("この難易度未満では使われない（1 なら常に使われる）")]
    [SerializeField]
    private int _minDifficulty = 1;

    public int WaveId => _waveId;

    public int MinDifficulty => _minDifficulty;

    /// <summary>
    /// 生成位置と向き。Registry は ISpawnPoint を返すので、読む側（#43）は具象型に触れない。
    /// インターフェースに Transform を持たせて位置を渡すことで、Core の依存方向が保たれる（§5.4）。
    /// </summary>
    public Transform Transform => transform;

    /// <summary>
    /// 生成時に waveId をずらす（#33 の StageChunk が SetActive の直前に呼ぶ）。
    /// 同じチャンク Prefab を2回使ったとき waveId=1 が2組登録されて衝突するのを防ぐ。
    /// ★2回呼ぶと二重に足されるので、生成時に1回だけ。Inspector では設定しない。
    /// </summary>
    public void AssignWaveOffset(int offset)
    {
        _waveId += offset;
    }

    private void Awake()
    {
        SpawnPointRegistry.Register(this);
    }

    private void OnDestroy()
    {
        SpawnPointRegistry.Unregister(this);
    }

    // 空の GameObject なのでシーンビューで見えない。配置調整のために描く。
    private void OnDrawGizmos()
    {
        Gizmos.color = _minDifficulty > 1 ? new Color(1f, 0.5f, 0f) : Color.red;
        Gizmos.DrawWireSphere(transform.position, 0.5f);
        Gizmos.DrawLine(transform.position, transform.position + transform.forward * 1f);
    }
}
