using System;
using System.IO;
using UnityEngine;

/// <summary>
/// 剣モジュールのテスト用に、実機でのコントローラー操作を録画してJSONへ出力する（#205）。
///
/// 使い方:
///   - シーンに OVRCameraRig が1つ存在すること（RightHandSwordFollower と同様、実行時に自動取得する）。
///   - _toggleButton（既定は右手のBボタン＝OVRInput.Button.Two）を押すたびに、録画開始/停止を切り替える。
///   - 録画停止時に Application.persistentDataPath へJSONを書き出す。
///     実機（Quest）からの取り出しは adb pull、またはヘッドセット側のファイルアプリを使う。
///   - _recordingIndicator / _startCueClip・_stopCueClip は、別撮りした動画と録画データを
///     目視で大まかに合わせるための開始・終了マーカー（軸の取り違えなどを後から検知するため）。
///     OnGUIはVRのステレオ描画では正しく映らないことがあるため、ワールド空間オブジェクトと
///     音の合図で代用する。どちらも未設定なら何もしない。
///
/// なぜ毎フレームそのまま記録しないのか:
///   Update は端末の実リフレッシュレート（Quest系は72/90/120Hz）で呼ばれるため、
///   そのまま記録すると sampleRateHz と一致しない。経過時間を蓄積し、
///   1サンプル分（1 / sampleRateHz 秒）貯まるたびに1個だけ記録することで、
///   実行時フレームレートに依存せず固定レートのデータにする。
/// </summary>
public sealed class ControllerMotionRecorder : MonoBehaviour
{
    [Header("対象")]
    [Tooltip("追従元の右手アンカー。未指定ならシーンの OVRCameraRig.rightHandAnchor を自動取得。")]
    [SerializeField]
    private Transform _rightHandAnchor;

    [Header("録画設定")]
    [Tooltip("1秒あたりのサンプル数。60が無理な端末では30にする。")]
    [SerializeField, Range(1, 90)]
    private int _sampleRateHz = 60;

    [Tooltip("この入力で録画開始/停止をトグルする。")]
    [SerializeField]
    private OVRInput.Button _toggleButton = OVRInput.Button.Two;

    [SerializeField]
    private OVRInput.Controller _toggleController = OVRInput.Controller.RTouch;

    [Header("開始/終了タイミング確認用（任意・動画との目視合わせ用）")]
    [Tooltip(
        "録画中だけ有効化するワールド空間のオブジェクト。ヘッドセットの視界に入る位置に置く。未設定なら何もしない。"
    )]
    [SerializeField]
    private GameObject _recordingIndicator;

    [Tooltip("録画開始の瞬間に鳴らす効果音。未設定なら鳴らさない。")]
    [SerializeField]
    private AudioSource _cueAudioSource;

    [SerializeField]
    private AudioClip _startCueClip;

    [SerializeField]
    private AudioClip _stopCueClip;

    private ControllerRecording _recording;
    private float _accumulator;
    private bool _isRecording;

    public bool IsRecording => _isRecording;

    private void Start()
    {
        if (_rightHandAnchor == null)
        {
            OVRCameraRig rig = FindObjectOfType<OVRCameraRig>();
            if (rig != null)
                _rightHandAnchor = rig.rightHandAnchor;
        }

        if (_rightHandAnchor == null)
            Debug.LogWarning(
                "[ControllerMotionRecorder] OVRCameraRig / rightHandAnchor が見つかりません。シーンに OVRCameraRig を配置してください。",
                this
            );
    }

    private void Update()
    {
        bool togglePressed = OVRInput.GetDown(_toggleButton, _toggleController);
#if UNITY_EDITOR
        // エディタでの動作確認用（実機のBボタンが無いので代用）。
        togglePressed |= Input.GetKeyDown(KeyCode.R);
#endif
        if (togglePressed)
        {
            if (_isRecording)
                StopRecordingAndSave();
            else
                StartRecording();
        }

        if (!_isRecording || _rightHandAnchor == null)
            return;

        float interval = 1f / Mathf.Max(1, _sampleRateHz);
        _accumulator += Time.deltaTime;
        while (_accumulator >= interval)
        {
            _accumulator -= interval;
            RecordSample(interval);
        }
    }

    public void StartRecording()
    {
        _recording = new ControllerRecording { sampleRateHz = Mathf.Max(1, _sampleRateHz) };
        _accumulator = 0f;
        _isRecording = true;

        if (_recordingIndicator != null)
            _recordingIndicator.SetActive(true);
        if (_cueAudioSource != null && _startCueClip != null)
            _cueAudioSource.PlayOneShot(_startCueClip);

        Debug.Log("[ControllerMotionRecorder] 録画を開始しました。");
    }

    public void StopRecordingAndSave()
    {
        if (!_isRecording)
            return;

        _isRecording = false;

        if (_recordingIndicator != null)
            _recordingIndicator.SetActive(false);
        if (_cueAudioSource != null && _stopCueClip != null)
            _cueAudioSource.PlayOneShot(_stopCueClip);

        if (_recording == null || _recording.samples.Count == 0)
        {
            Debug.LogWarning(
                "[ControllerMotionRecorder] サンプルが無いため保存をスキップしました。"
            );
            return;
        }

        string json = JsonUtility.ToJson(_recording, prettyPrint: true);
        string fileName = $"ControllerRecording_{DateTime.Now:yyyyMMdd_HHmmss}.json";
        string path = Path.Combine(Application.persistentDataPath, fileName);
        File.WriteAllText(path, json);
        Debug.Log(
            $"[ControllerMotionRecorder] 録画を保存しました: {path} (samples={_recording.samples.Count})"
        );
    }

    private void RecordSample(float interval)
    {
        var sample = new ControllerFrameSample
        {
            timeSeconds = _recording.samples.Count * interval,
            rightPosition = _rightHandAnchor.position,
            rightRotation = _rightHandAnchor.rotation,
            // PlayerInput と同じ入力をここでも直接読む。
            // Recorder はテスト用の単独コンポーネントとして、PlayerRigの構成に依存せず動かしたいため、
            // PlayerInput経由にせずOVRInputを直接参照する（PlayerInputが同じシーンに無くても録画できる）。
            fireHeld = OVRInput.Get(
                OVRInput.Button.PrimaryIndexTrigger,
                OVRInput.Controller.LTouch
            ),
            gripHeld = OVRInput.Get(OVRInput.Button.PrimaryHandTrigger, OVRInput.Controller.LTouch),
            rightTriggerHeld = OVRInput.Get(
                OVRInput.Button.PrimaryIndexTrigger,
                OVRInput.Controller.RTouch
            ),
        };

        _recording.samples.Add(sample);
    }
}
