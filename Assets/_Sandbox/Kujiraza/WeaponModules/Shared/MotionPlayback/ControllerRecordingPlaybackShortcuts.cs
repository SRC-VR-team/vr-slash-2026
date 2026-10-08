using UnityEngine;

/// <summary>
/// 【Sandbox 専用】<see cref="ControllerRecordingPlayer"/> の再生をキーボードで頭出しする。
/// 数字キーは SandboxPhaseDriver（フェーズ遷移）が使うので避けている。
///
///   F1〜F8 … 選択中の種類の区間 1〜8 を再生（Tab で TriggerHold / Swing を切替）
///   [ / ]  … 前 / 次の区間を再生
///   Space  … 直前と同じ範囲をもう一度再生
///   Enter  … 録画全体を再生
///   L      … ループ切替
///   Pause  … 一時停止切替
///   Backspace … 再生をやめてトラッキングへ戻す
/// </summary>
public sealed class ControllerRecordingPlaybackShortcuts : MonoBehaviour
{
    private static readonly KeyCode[] SegmentKeys =
    {
        KeyCode.F1,
        KeyCode.F2,
        KeyCode.F3,
        KeyCode.F4,
        KeyCode.F5,
        KeyCode.F6,
        KeyCode.F7,
        KeyCode.F8,
    };

    [SerializeField]
    private ControllerRecordingPlayer _player;

    [SerializeField]
    private RecordingSegmentKind _kind = RecordingSegmentKind.TriggerHold;

    [Tooltip("Game View 左上に再生状態を出す。")]
    [SerializeField]
    private bool _showOverlay = true;

    private int _index = -1;
    private GUIStyle _style;

    public RecordingSegmentKind Kind => _kind;
    public int SelectedIndex => _index;

    private void Awake()
    {
        if (_player == null)
            _player = FindAnyObjectByType<ControllerRecordingPlayer>();
    }

    private void Update()
    {
        if (_player == null)
            return;

        for (int i = 0; i < SegmentKeys.Length; i++)
        {
            if (Input.GetKeyDown(SegmentKeys[i]))
                Play(i);
        }

        if (Input.GetKeyDown(KeyCode.Tab))
        {
            _kind =
                _kind == RecordingSegmentKind.TriggerHold
                    ? RecordingSegmentKind.Swing
                    : RecordingSegmentKind.TriggerHold;
            _index = -1;
            Debug.Log($"[RecordingShortcuts] 区間の種類 = {_kind}（{_player.Segments(_kind).Count} 区間）", this);
        }

        if (Input.GetKeyDown(KeyCode.LeftBracket))
            Play(Wrap(_index - 1));
        if (Input.GetKeyDown(KeyCode.RightBracket))
            Play(Wrap(_index + 1));
        if (Input.GetKeyDown(KeyCode.Space))
            _player.Replay();
        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
            _player.PlayAll();
        if (Input.GetKeyDown(KeyCode.L))
            _player.Loop = !_player.Loop;
        if (Input.GetKeyDown(KeyCode.Pause))
            _player.Paused = !_player.Paused;
        if (Input.GetKeyDown(KeyCode.Backspace))
            _player.Release();
    }

    public void Play(int index)
    {
        if (_player.Segments(_kind).Count == 0)
            return;

        _index = index;
        _player.PlaySegment(_kind, index);
        Debug.Log($"[RecordingShortcuts] PLAY {_player.Snapshot()}", this);
    }

    private int Wrap(int index)
    {
        int count = _player.Segments(_kind).Count;
        return count == 0 ? 0 : (index % count + count) % count;
    }

    private void OnGUI()
    {
        if (!_showOverlay || _player == null)
            return;

        _style ??= new GUIStyle(GUI.skin.label) { fontSize = 14 };
        string text =
            $"{_player.Snapshot()}\n"
            + $"[{_kind} {_player.Segments(_kind).Count}区間] F1-F8:区間 [ ]:前/次 Tab:種類 Space:再生し直し "
            + "Enter:全体 L:ループ Pause:一時停止 Backspace:解除";
        GUI.Label(new Rect(10, 10, Screen.width - 20, 60), text, _style);
    }
}
