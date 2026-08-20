using UnityEngine;

/// <summary>
/// 【Sandbox 専用・製品には載せない】ShipMover(#40) を単体で動かすための最小ハーネス。
///
/// やること3つだけ：
///   1) Inspector に並べた Transform を通過点として ShipPathSegment を作り、ShipPathRegistry に登録
///   2) 再生時に GameManager / PhaseManager が無ければ用意し、RequestStartGame() で InStage(1) を発火
///   3) 焼いた経路を Gizmo で可視化（点の間隔をわざと不均一にして、累積距離補間の等速性を確認できる）
///
/// これは #33 の本物の ShipPath ではない（Catmull-Rom を焼かない・直線区間をそのまま通過点にするだけ）。
/// ShipMover の Evaluate/BuildCumulative を検証するための足場。
/// </summary>
public sealed class SandboxShipPathHarness : MonoBehaviour
{
    [Header("経路（子に空オブジェクトを数個置いて並べる。間隔は不均一でよい＝等速性の確認になる）")]
    [SerializeField]
    private Transform[] _controlPoints;

    [Header("走破時間（秒）")]
    [SerializeField]
    private float _duration = 10f;

    [Header("登録するステージ番号（ShipMover は GameManager.StageId で引く。既定は 1）")]
    [SerializeField]
    private int _stageId = 1;

    [Header("再生と同時に InStage を発火する")]
    [SerializeField]
    private bool _autoStart = true;

    [Header("手動発火キー（autoStart が false でも、これで開始できる）")]
    [SerializeField]
    private KeyCode _startKey = KeyCode.Space;

    private void Awake()
    {
        // ★Awake で登録：どのフェーズ発火より先に経路を用意しておく（取れるまで待つ の待ち時間を最小化）。
        ShipPathRegistry.Register(_stageId, new ShipPathSegment(BuildPoses(), _duration));
    }

    private void OnDestroy()
    {
        ShipPathRegistry.Unregister(_stageId);
    }

    private void Start()
    {
        if (_autoStart)
        {
            TriggerInStage();
        }
    }

    private void Update()
    {
        if (Input.GetKeyDown(_startKey))
        {
            TriggerInStage();
        }
    }

    /// <summary>Title → InStage(1) を起こす。必要な最小スタック（GameManager / PhaseManager）が無ければ用意する。</summary>
    private void TriggerInStage()
    {
        // GameManager が居ないと ShipMover の GameManager.Instance.StageId で落ちるので、無ければ作る。
        if (GameManager.Instance == null)
        {
            new GameObject("(Sandbox) GameManager").AddComponent<GameManager>();
        }

        var phase = FindObjectOfType<PhaseManager>();
        if (phase == null)
        {
            phase = new GameObject("(Sandbox) PhaseManager").AddComponent<PhaseManager>();
        }

        // RequestStartGame は Phase==Title のときだけ通る（既に InStage なら無視される）。
        phase.RequestStartGame();
    }

    /// <summary>通過点 Transform 列を Pose[]（位置＋進行方向の向き・水平固定）に変換する。</summary>
    private Pose[] BuildPoses()
    {
        if (_controlPoints == null || _controlPoints.Length < 2)
        {
            Debug.LogWarning("[SandboxShipPathHarness] 通過点が2つ未満。経路を登録しません。");
            return null;
        }

        int n = _controlPoints.Length;
        var poses = new Pose[n];
        for (int i = 0; i < n; i++)
        {
            Vector3 pos = _controlPoints[i].position;
            Vector3 fwd = i < n - 1
                ? _controlPoints[i + 1].position - pos
                : pos - _controlPoints[i - 1].position;
            fwd.y = 0f; // 船は水平を保つ（#33 の Bake と同じ方針）
            Quaternion rot = fwd.sqrMagnitude > 1e-6f
                ? Quaternion.LookRotation(fwd)
                : Quaternion.identity;
            poses[i] = new Pose(pos, rot);
        }
        return poses;
    }

    private void OnDrawGizmos()
    {
        if (_controlPoints == null)
        {
            return;
        }

        Gizmos.color = Color.cyan;
        for (int i = 0; i < _controlPoints.Length; i++)
        {
            if (_controlPoints[i] == null)
            {
                continue;
            }

            Gizmos.DrawWireSphere(_controlPoints[i].position, 0.15f);
            if (i < _controlPoints.Length - 1 && _controlPoints[i + 1] != null)
            {
                Gizmos.DrawLine(_controlPoints[i].position, _controlPoints[i + 1].position);
            }
        }
    }
}
