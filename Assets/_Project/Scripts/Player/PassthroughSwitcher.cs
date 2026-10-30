using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// クリア後に現実世界（パススルー）へ切り替える（#56）。
///
/// ★パススルーはクリアの報酬。入るのは GamePhase.Passthrough のときだけで、
///   ゲームオーバーは短い演出で Dock に戻る（#47）。
///
/// ★§5.5 のとおり、ここから他 Prefab の SetActive は呼ばない。
///   Stage / Enemy / UI は各オーナーが OnPhaseChanged を購読して自分の中身を消す。
///   このクラスが担当するのは「カメラの映し方」と「PlayerRig 自身の見た目」だけ。
///
/// ★Editor では確認できない。Link 経由か実機ビルドでのみ現実が見える。
/// </summary>
public sealed class PassthroughSwitcher : MonoBehaviour
{
    [Header("参照（同 Prefab 内・未設定なら子から自動取得）")]
    [SerializeField]
    private OVRPassthroughLayer _passthroughLayer;

    /// <summary>CenterEyeAnchor の Camera。ClearFlags と背景色を切り替える。</summary>
    [SerializeField]
    private Camera _camera;

    [Header("パススルー中に隠すもの（★PlayerRig 内のものだけ）")]
    [Tooltip(
        "船体など、自分の Prefab の見た目。Stage や Enemy はここに入れない（各オーナーが自分で消す）"
    )]
    [SerializeField]
    private GameObject[] _hideOnPassthrough;

    [Header("パススルー中に切るもの")]
    [Tooltip("ビネット等のフルスクリーン効果。切らないと現実世界に黒い縁が乗る")]
    [SerializeField]
    private Behaviour[] _disableOnPassthrough;

    // 元に戻せるように、切り替える前の値を覚えておく。
    private CameraClearFlags _savedClearFlags;
    private Color _savedBackground;
    private bool _savedPostProcessing;
    private bool _savedHdr;
    private bool _saved;

    private void Awake()
    {
        if (_passthroughLayer == null)
        {
            _passthroughLayer = GetComponentInChildren<OVRPassthroughLayer>(true);
        }

        if (_camera == null)
        {
            _camera = GetComponentInChildren<Camera>(true);
        }

        // パススルーは Passthrough フェーズでだけ使う。既定は必ず切っておく。
        if (_passthroughLayer != null)
        {
            _passthroughLayer.enabled = false;
        }
    }

    private void OnEnable()
    {
        PhaseManager.OnPhaseChanged += HandlePhaseChanged;

        // 購読は「これから起きる変化」しか受け取れないので、今の状態をここで1回同期する。
        bool now =
            GameManager.Instance != null && GameManager.Instance.Phase == GamePhase.Passthrough;
        SetPassthrough(now);
    }

    private void OnDisable()
    {
        PhaseManager.OnPhaseChanged -= HandlePhaseChanged;

        // 無効化されたまま現実が見え続けないよう、必ず元に戻す。
        SetPassthrough(false);
    }

    private void HandlePhaseChanged(GamePhase prev, GamePhase next)
    {
        SetPassthrough(next == GamePhase.Passthrough);
    }

    private void SetPassthrough(bool on)
    {
        ApplyCamera(on);

        // 0. ★パススルー機能そのものの起動。これが無いとレイヤーを有効にしても映像が来ない。
        //
        //    OVRManager は毎フレームこのフラグを見て、パススルーの初期化と停止を切り替える
        //    （OVRManager.UpdateInsightPassthrough）。だからここで立てるだけでよい。
        //
        //    ★Inspector のチェックボックスを ON で保存する手もあるが、そうすると
        //      Passthrough 以外のフェーズでもパススルーが起動しっぱなしになる。
        //      使うフェーズでだけ起動するほうが、電力にもフェーズ設計にも合う。
        if (OVRManager.instance != null)
        {
            OVRManager.instance.isInsightPassthroughEnabled = on;
        }

        // 3. パススルーレイヤーの有効化（placement = Underlay で OVRCameraRig に付ける）
        if (_passthroughLayer != null)
        {
            _passthroughLayer.enabled = on;
        }

        // 2. PlayerRig 自身の見た目（船体など）。他 Prefab には触らない。
        if (_hideOnPassthrough != null)
        {
            foreach (GameObject go in _hideOnPassthrough)
            {
                if (go != null)
                {
                    go.SetActive(!on);
                }
            }
        }

        // 4. フルスクリーンのポストエフェクトを強制 OFF。忘れると現実に黒い縁が乗る。
        if (_disableOnPassthrough != null)
        {
            foreach (Behaviour b in _disableOnPassthrough)
            {
                if (b != null)
                {
                    b.enabled = !on;
                }
            }
        }
    }

    /// <summary>
    /// 1. Camera Clear Flags を Solid Color、背景色のアルファを 0 にする（Skybox を切る）。
    /// アルファ 0 で塗らないと、パススルー映像の手前に不透明な背景が残って現実が見えない。
    ///
    /// ★ポストプロセスもパススルー中は切る。RP Asset の「Post Processing の Alpha 出力」が
    ///   オフなので、ポストプロセスを通すとアルファが 1 で塗られ、現実の映像が隠れてしまう
    ///   （ビネット等が現実に乗る問題もこれで一緒に消える）。
    ///
    /// ★HDR もパススルー中は切る。URP は HDR（32bit）のとき、GPU が対応していれば中間バッファに
    ///   アルファの無い B10G11R11 を選ぶ（Player Settings の Preserve framebuffer alpha が OFF のため）。
    ///   すると背景のアルファ 0 が消えて全面がアルファ 1 になり、Underlay のパススルーが隠れて真っ黒になる。
    ///   Quest 実機はこの形式を使えずアルファ付きの形式に落ちるので映るが、
    ///   Link 経由の Editor（PC の GPU）ではこの形式が選ばれて映らなかった。
    /// </summary>
    private void ApplyCamera(bool on)
    {
        if (_camera == null)
        {
            return;
        }

        UniversalAdditionalCameraData cameraData = _camera.GetUniversalAdditionalCameraData();

        if (on)
        {
            if (!_saved)
            {
                _savedClearFlags = _camera.clearFlags;
                _savedBackground = _camera.backgroundColor;
                _savedPostProcessing = cameraData != null && cameraData.renderPostProcessing;
                _savedHdr = _camera.allowHDR;
                _saved = true;
            }

            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
            _camera.allowHDR = false;
            if (cameraData != null)
            {
                cameraData.renderPostProcessing = false;
            }

            return;
        }

        if (_saved)
        {
            _camera.clearFlags = _savedClearFlags;
            _camera.backgroundColor = _savedBackground;
            _camera.allowHDR = _savedHdr;
            if (cameraData != null)
            {
                cameraData.renderPostProcessing = _savedPostProcessing;
            }

            _saved = false;
        }
    }
}
