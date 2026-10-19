using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 視界に走るノイズ（#188）。
///   被弾        … 一瞬だけ視界の端にノイズが走る。残り HP が少ないほど強く・長く
///   GameOver    … 少しずつモノクロになりながら、ノイズが端から視界を覆っていく
///   GameOver → Title … 覆い尽くした裏で Dock に戻り、ノイズが晴れる
///
/// ★ノイズはカメラの前に置いた板（頭に固定）に描く。フルスクリーンのポストプロセスを
///   常時有効にすると Quest では重いので、カメラのポストプロセスは<b>モノクロが必要な
///   GameOver の間だけ</b>有効にし、終わったら元に戻す。
/// ★板は強さ 0 のときは描画しない（全画面の重ね描きは何も出ていなくてもコストがかかる）。
///
/// PlayerRig 自身の見た目だけを扱う（PassthroughSwitcher と同じ方針）。
/// </summary>
public sealed class ScreenNoiseEffect : MonoBehaviour
{
    [SerializeField]
    private Shader _shader;

    [Tooltip("ノイズを重ねるカメラ。未設定なら子から探す（MainCamera タグ優先）")]
    [SerializeField]
    private Camera _camera;

    [Header("板の置き方")]
    [Tooltip("目からの距離（m）。Near Clip より遠くする")]
    [SerializeField]
    private float _distance = 0.5f;

    [Tooltip("板の一辺（m）。視野角より十分大きくする")]
    [SerializeField]
    private float _size = 4f;

    [Header("被弾（残り HP が少ないほど強く・長く）")]
    [Tooltip("HP が満タン近くで被弾したときの強さ")]
    [SerializeField, Range(0f, 1f)]
    private float _hitIntensityAtFullHp = 0.15f;

    [Tooltip("HP が尽きかけで被弾したときの強さ")]
    [SerializeField, Range(0f, 1f)]
    private float _hitIntensityAtLowHp = 0.6f;

    [Tooltip("HP が満タン近くで被弾したときに消えるまでの秒数")]
    [SerializeField, Min(0.01f)]
    private float _hitSecondsAtFullHp = 0.3f;

    [Tooltip("HP が尽きかけで被弾したときに消えるまでの秒数")]
    [SerializeField, Min(0.01f)]
    private float _hitSecondsAtLowHp = 0.6f;

    [Header("ゲームオーバー")]
    [Tooltip("覆い尽くすまでの秒数。★PhaseManager の GameOver の尺より短くする")]
    [SerializeField, Min(0.01f)]
    private float _gameOverRampSeconds = 2.5f;

    [Tooltip("モノクロにするか。false ならノイズだけ（ポストプロセスを使わない）")]
    [SerializeField]
    private bool _monochrome = true;

    [Header("Dock に戻ったあと")]
    [Tooltip("覆ったまま待つ秒数。この間にステージの作り直しと船の移動が済む")]
    [SerializeField, Min(0f)]
    private float _returnHoldSeconds = 0.3f;

    [SerializeField, Min(0.01f)]
    private float _returnFadeSeconds = 0.8f;

    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");

    private Material _material;
    private MeshRenderer _renderer;

    private Volume _volume;
    private VolumeProfile _profile;
    private UniversalAdditionalCameraData _cameraData;
    private bool _savedPostProcessing;

    /// <summary>被弾ぶん。時間で 0 に戻る。</summary>
    private float _hitLevel;

    /// <summary>直近の被弾で決めた、1 秒あたりの減り方。</summary>
    private float _hitDecayPerSecond;

    /// <summary>ゲームオーバーぶん（0〜1）。</summary>
    private float _gameOverLevel;

    private Coroutine _gameOverRoutine;

    private void Awake()
    {
        if (_camera == null)
        {
            _camera = FindCamera();
        }

        if (_camera == null)
        {
            Debug.LogError("[ScreenNoiseEffect] Camera が見つかりません。", this);
            return;
        }

        if (_shader == null)
        {
            Debug.LogError("[ScreenNoiseEffect] Shader が未設定です。", this);
            return;
        }

        CreateOverlay();

        if (_monochrome)
        {
            CreateMonochromeVolume();
        }

        Apply();
    }

    private void OnEnable()
    {
        PhaseManager.OnPhaseChanged += HandlePhaseChanged;
        HpSystem.OnDamageApplied += HandleDamageApplied;
    }

    private void OnDisable()
    {
        PhaseManager.OnPhaseChanged -= HandlePhaseChanged;
        HpSystem.OnDamageApplied -= HandleDamageApplied;

        // 無効化されたまま視界が塞がれたり、ポストプロセスが付けっぱなしにならないよう必ず戻す。
        StopGameOverRoutine();
        _hitLevel = 0f;
        _gameOverLevel = 0f;
        Apply();
    }

    private void OnDestroy()
    {
        if (_material != null)
        {
            Destroy(_material);
        }

        if (_profile != null)
        {
            Destroy(_profile);
        }
    }

    private void Update()
    {
        if (_hitLevel > 0f)
        {
            _hitLevel = Mathf.MoveTowards(
                _hitLevel,
                0f,
                _hitDecayPerSecond * Time.unscaledDeltaTime
            );
        }

        Apply();
    }

    /// <summary>
    /// ★OnDamageApplied は HP を減らした<b>後</b>に飛ぶので、ここで読む HP は被弾後の値。
    /// </summary>
    private void HandleDamageApplied(float amount)
    {
        float danger = 1f - HpRatio(); // 0 = 満タン / 1 = 尽きかけ
        float intensity = Mathf.Lerp(_hitIntensityAtFullHp, _hitIntensityAtLowHp, danger);
        float seconds = Mathf.Lerp(_hitSecondsAtFullHp, _hitSecondsAtLowHp, danger);

        if (intensity < _hitLevel)
        {
            return; // 今出ているノイズのほうが強いなら、そちらを優先する
        }

        _hitLevel = intensity;
        _hitDecayPerSecond = intensity / seconds;
    }

    /// <summary>残り HP の割合。GameManager が無い Sandbox では満タン扱い。</summary>
    private static float HpRatio()
    {
        GameManager gm = GameManager.Instance;
        if (gm == null || gm.MaxHp <= 0f)
        {
            return 1f;
        }

        return Mathf.Clamp01(gm.Hp / gm.MaxHp);
    }

    private void HandlePhaseChanged(GamePhase prev, GamePhase next)
    {
        if (next == GamePhase.GameOver)
        {
            StopGameOverRoutine();
            _gameOverRoutine = StartCoroutine(RampTo(1f, _gameOverRampSeconds, 0f));
            return;
        }

        if (_gameOverLevel > 0f)
        {
            // ★GameOver から抜けた直後は、覆ったまま少し待ってから晴らす。
            //   Title に入ったフレームでステージの破棄・作り直しと船の Dock への移動が走るので、
            //   それが見えないようにする。
            float hold = prev == GamePhase.GameOver ? _returnHoldSeconds : 0f;
            StopGameOverRoutine();
            _gameOverRoutine = StartCoroutine(RampTo(0f, _returnFadeSeconds, hold));
        }
    }

    /// <summary>★unscaledDeltaTime で進める。timeScale を止める演出が入っても止めない。</summary>
    private IEnumerator RampTo(float target, float seconds, float delay)
    {
        if (delay > 0f)
        {
            yield return new WaitForSecondsRealtime(delay);
        }

        float from = _gameOverLevel;
        float elapsed = 0f;
        while (elapsed < seconds)
        {
            elapsed += Time.unscaledDeltaTime;
            _gameOverLevel = Mathf.Lerp(from, target, Mathf.Clamp01(elapsed / seconds));
            yield return null;
        }

        _gameOverLevel = target;
        _gameOverRoutine = null;
    }

    private void StopGameOverRoutine()
    {
        if (_gameOverRoutine != null)
        {
            StopCoroutine(_gameOverRoutine);
            _gameOverRoutine = null;
        }
    }

    private void Apply()
    {
        float intensity = Mathf.Max(_hitLevel, _gameOverLevel);

        if (_renderer != null)
        {
            _renderer.enabled = intensity > 0.001f;
            _material.SetFloat(IntensityId, intensity);
        }

        ApplyMonochrome(_gameOverLevel);
    }

    /// <summary>
    /// モノクロはノイズより少し先に進める（色が抜けてからノイズが覆いきる順に見せる）。
    /// ★ポストプロセスは必要な間だけ有効にし、0 に戻ったら元の設定に戻す。
    /// </summary>
    private void ApplyMonochrome(float level)
    {
        if (_volume == null || _cameraData == null)
        {
            return;
        }

        float weight = Mathf.Clamp01(level * 1.5f);
        _volume.weight = weight;

        bool needPost = weight > 0f;
        if (needPost && !_volume.enabled)
        {
            _savedPostProcessing = _cameraData.renderPostProcessing;
            _cameraData.renderPostProcessing = true;
            _volume.enabled = true;
        }
        else if (!needPost && _volume.enabled)
        {
            _cameraData.renderPostProcessing = _savedPostProcessing;
            _volume.enabled = false;
        }
    }

    private Camera FindCamera()
    {
        Camera fallback = null;
        foreach (Camera cam in GetComponentsInChildren<Camera>(true))
        {
            if (cam.CompareTag("MainCamera"))
            {
                return cam;
            }

            if (fallback == null && cam.enabled)
            {
                fallback = cam;
            }
        }

        return fallback;
    }

    /// <summary>カメラの子に板を作る。頭に固定され、どこを向いても視界を覆う。</summary>
    private void CreateOverlay()
    {
        GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        quad.name = "ScreenNoise";

        // CreatePrimitive が付ける Collider は要らない（武器や敵の判定に引っかかる）。
        Destroy(quad.GetComponent<Collider>());

        quad.layer = FirstLayerIn(_camera.cullingMask);
        quad.transform.SetParent(_camera.transform, false);
        quad.transform.localPosition = new Vector3(0f, 0f, _distance);
        quad.transform.localRotation = Quaternion.identity;
        quad.transform.localScale = new Vector3(_size, _size, 1f);

        _material = new Material(_shader) { hideFlags = HideFlags.HideAndDontSave };

        _renderer = quad.GetComponent<MeshRenderer>();
        _renderer.sharedMaterial = _material;
        _renderer.shadowCastingMode = ShadowCastingMode.Off;
        _renderer.receiveShadows = false;
        _renderer.enabled = false;
    }

    /// <summary>彩度を 0 にする Volume を実行時に作る。weight 0 のまま待機させる。</summary>
    private void CreateMonochromeVolume()
    {
        _cameraData = _camera.GetUniversalAdditionalCameraData();
        if (_cameraData == null)
        {
            return;
        }

        var go = new GameObject("GameOverMonochrome");
        go.transform.SetParent(transform, false);

        // ★Volume はカメラの Volume Layer Mask に入っている層に置かないと効かない。
        go.layer = FirstLayerIn(_cameraData.volumeLayerMask);

        _profile = ScriptableObject.CreateInstance<VolumeProfile>();
        ColorAdjustments adjustments = _profile.Add<ColorAdjustments>(true);
        adjustments.saturation.Override(-100f);

        _volume = go.AddComponent<Volume>();
        _volume.isGlobal = true;
        _volume.priority = 100f;
        _volume.weight = 0f;
        _volume.sharedProfile = _profile;
        _volume.enabled = false;
    }

    private static int FirstLayerIn(LayerMask mask)
    {
        for (int i = 0; i < 32; i++)
        {
            if ((mask.value & (1 << i)) != 0)
            {
                return i;
            }
        }

        return 0;
    }
}
