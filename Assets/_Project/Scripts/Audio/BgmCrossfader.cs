using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Audio;

/// <summary>
/// BGM のクロスフェード（#239）。通常曲（A）と戦闘曲（B）を<b>常に両方再生したまま</b>、
/// 音量とローパスフィルタの Cutoff だけで入れ替える。
///
/// 切り替えの3段階（from → to）
///   1. to の音量を 0 → 最大へ。to はこもった音（Cutoff 1000Hz）のまま。from は触らない
///   2. from の Cutoff を 1000Hz へ下げ、to の Cutoff を 20000Hz へ上げる
///   3. from の音量を 0 へ
///
/// フェーズごとの曲
///   Title / Intermission … 通常曲
///   InStage              … 戦闘曲
///   GameOver / Cleared   … 今の曲のまま
///   Passthrough          … 無音。抜けたら通常曲を最初から再生し直す
///
/// ★音量 0 でも止めない。止めると再開時に頭から鳴り、2曲の位置がずれる。
///   いつ切り替えても違和感なくつながるよう、両方を同じ時刻から鳴らし続ける。
///
/// 音量 = BGM 全体（_maxVolume）× 曲ごとの倍率（_normalVolume / _battleVolume）。
/// 再生中に Inspector で動かすと、今鳴っている曲にすぐ反映する。
/// </summary>
public sealed class BgmCrossfader : MonoBehaviour
{
    private enum Track
    {
        Normal,
        Battle,
    }

    /// <summary>1曲ぶんの AudioSource とローパスフィルタ。フィルタは同じ GameObject に付ける必要がある。</summary>
    private sealed class Channel
    {
        public AudioSource Source;
        public AudioLowPassFilter Filter;
    }

    [Header("曲")]
    [Tooltip("A：タイトル・休憩区間で流す通常曲")]
    [SerializeField]
    private AudioClip _normalClip;

    [Tooltip("B：ステージ中に流す戦闘曲")]
    [SerializeField]
    private AudioClip _battleClip;

    [Header("出力先（任意）。AudioMixer で BGM の音量をまとめて扱うときに設定する")]
    [SerializeField]
    private AudioMixerGroup _output;

    [Header("音量・フィルタ")]
    [Tooltip("BGM 全体の音量")]
    [SerializeField, Range(0f, 1f)]
    private float _maxVolume = 1f;

    [Tooltip("通常曲（A）の音量の倍率。2曲の大きさの差はここでそろえる")]
    [SerializeField, Range(0f, 1f)]
    private float _normalVolume = 1f;

    [Tooltip("戦闘曲（B）の音量の倍率。2曲の大きさの差はここでそろえる")]
    [SerializeField, Range(0f, 1f)]
    private float _battleVolume = 1f;

    [Tooltip("こもった状態の Cutoff（Hz）")]
    [SerializeField]
    private float _muffledCutoff = 1000f;

    [Tooltip("フィルタを開ききった状態の Cutoff（Hz）")]
    [SerializeField]
    private float _openCutoff = 20000f;

    [Tooltip("3段階それぞれの秒数")]
    [SerializeField, Min(0f)]
    private float _stepSeconds = 0.5f;

    [Tooltip("再生開始を少し先に予約して、2曲を同じサンプルから鳴らし始める（秒）")]
    [SerializeField, Min(0f)]
    private float _scheduleLeadSeconds = 0.1f;

    private Channel _normal;
    private Channel _battle;

    /// <summary>今「主役」として鳴っている（または切り替え中の行き先の）曲。</summary>
    private Track _current = Track.Normal;

    private Coroutine _fade;

    /// <summary>Passthrough で止めている間。</summary>
    private bool _silenced;

    private void Awake()
    {
        _normal = CreateChannel("BGM_Normal", _normalClip);
        _battle = CreateChannel("BGM_Battle", _battleClip);
    }

    private void OnEnable()
    {
        PhaseManager.OnPhaseChanged += HandlePhaseChanged;

        // 購読は「これから起きる変化」しか受け取れないので、今の状態をここで1回同期する。
        GamePhase now = GameManager.Instance != null ? GameManager.Instance.Phase : GamePhase.Title;
        if (now == GamePhase.Passthrough)
        {
            Silence();
            return;
        }

        Restart(TrackFor(now) ?? Track.Normal);
    }

    private void OnDisable()
    {
        PhaseManager.OnPhaseChanged -= HandlePhaseChanged;
        StopFade();
    }

    /// <summary>
    /// 再生中に Inspector で音量を変えたとき、今鳴っている曲にすぐ反映する。
    /// ★音量は切り替え・鳴らし直しのときにしか読まないので、これが無いと次の切り替えまで変わらない。
    /// </summary>
    private void OnValidate()
    {
        if (!Application.isPlaying || _normal == null)
        {
            return; // 再生していない（Awake 前・Prefab アセットの編集）なら何もしない
        }

        ApplyVolume();
    }

    private void HandlePhaseChanged(GamePhase prev, GamePhase next)
    {
        if (next == GamePhase.Passthrough)
        {
            Silence();
            return;
        }

        // GameOver / Cleared は今の曲を続ける。
        Track? target = TrackFor(next);
        if (target == null)
        {
            return;
        }

        // ★Passthrough から戻ってきたときはフェードではなく、頭から鳴らし直す。
        if (_silenced)
        {
            Restart(target.Value);
            return;
        }

        CrossfadeTo(target.Value);
    }

    private static Track? TrackFor(GamePhase phase)
    {
        switch (phase)
        {
            case GamePhase.Title:
            case GamePhase.Intermission:
                return Track.Normal;

            case GamePhase.InStage:
                return Track.Battle;

            default:
                return null;
        }
    }

    private void CrossfadeTo(Track target)
    {
        // 同じ曲へ向かっている途中なら、やり直さずにそのまま進める。
        if (target == _current)
        {
            return;
        }

        _current = target;
        StopFade();

        Channel to = ChannelOf(target);
        Channel from = target == Track.Normal ? _battle : _normal;
        _fade = StartCoroutine(Crossfade(from, to));
    }

    /// <summary>
    /// ★開始値は「0 や 20000 の決め打ち」ではなく、その時点の値から補間する。
    ///   切り替えの途中で逆向きの切り替えが来ても、音が跳ねずにつながる。
    /// </summary>
    private IEnumerator Crossfade(Channel from, Channel to)
    {
        // 1. to をこもった音のまま上げる。from は触らない。
        //    ★to の Cutoff はここでは触らない。前の切り替えが最後まで終わっていれば
        //      こもった状態（_muffledCutoff）で止まっている。途中で折り返したときに
        //      一度下げてまた上げる、という余計な揺れを起こさないため。
        //    ★行き先の音量は毎フレーム読み直す（切り替え中に Inspector で変えても追従する）。
        float toVolume = to.Source.volume;
        yield return Tween(t => to.Source.volume = Mathf.Lerp(toVolume, VolumeOf(_current), t));

        // 2. from をこもらせ、to を開く。
        float fromCutoff = from.Filter.cutoffFrequency;
        float toCutoff = to.Filter.cutoffFrequency;
        yield return Tween(t =>
        {
            from.Filter.cutoffFrequency = LerpCutoff(fromCutoff, _muffledCutoff, t);
            to.Filter.cutoffFrequency = LerpCutoff(toCutoff, _openCutoff, t);
        });

        // 3. from を消す（★止めない。音量 0 で鳴らし続ける）。
        float fromVolume = from.Source.volume;
        yield return Tween(t => from.Source.volume = Mathf.Lerp(fromVolume, 0f, t));

        _fade = null;

        // 2・3 の間に音量を変えられていたら、ここでそろえる。
        ApplyVolume();
    }

    /// <summary>
    /// _stepSeconds かけて t を 0 → 1 に進め、毎フレーム apply に渡す。
    /// ★unscaledDeltaTime を使う。timeScale を止める演出が入っても BGM の切り替えは止めない。
    /// </summary>
    private IEnumerator Tween(Action<float> apply)
    {
        if (_stepSeconds <= 0f)
        {
            apply(1f);
            yield break;
        }

        float elapsed = 0f;
        while (elapsed < _stepSeconds)
        {
            elapsed += Time.unscaledDeltaTime;
            apply(Mathf.Clamp01(elapsed / _stepSeconds));
            yield return null;
        }
    }

    /// <summary>
    /// Cutoff は対数で補間する。耳は周波数を比で感じるので、直線で補間すると
    /// 1000→20000Hz の前半で一気に開いて、後半はほとんど変わらなく聞こえる。
    /// </summary>
    private static float LerpCutoff(float a, float b, float t)
    {
        a = Mathf.Max(a, 10f);
        b = Mathf.Max(b, 10f);
        return Mathf.Exp(Mathf.Lerp(Mathf.Log(a), Mathf.Log(b), t));
    }

    /// <summary>Passthrough 用。両方を止める。</summary>
    private void Silence()
    {
        StopFade();
        _normal.Source.Stop();
        _battle.Source.Stop();
        _silenced = true;
    }

    /// <summary>
    /// 両方を頭から鳴らし直す。target だけを最大音量・フィルタ全開にし、もう一方は音量 0・こもらせておく。
    /// ★PlayScheduled で同じ DSP 時刻に予約し、2曲の再生位置をサンプル単位でそろえる。
    /// </summary>
    private void Restart(Track target)
    {
        StopFade();
        _current = target;
        _silenced = false;

        Channel main = ChannelOf(target);
        Channel sub = target == Track.Normal ? _battle : _normal;

        main.Source.volume = VolumeOf(target);
        main.Filter.cutoffFrequency = _openCutoff;
        sub.Source.volume = 0f;
        sub.Filter.cutoffFrequency = _muffledCutoff;

        double startAt = AudioSettings.dspTime + _scheduleLeadSeconds;
        _normal.Source.Stop();
        _battle.Source.Stop();
        _normal.Source.PlayScheduled(startAt);
        _battle.Source.PlayScheduled(startAt);
    }

    private void StopFade()
    {
        if (_fade != null)
        {
            StopCoroutine(_fade);
            _fade = null;
        }
    }

    private Channel ChannelOf(Track track)
    {
        return track == Track.Normal ? _normal : _battle;
    }

    /// <summary>その曲を主役として鳴らすときの音量。</summary>
    private float VolumeOf(Track track)
    {
        return _maxVolume * (track == Track.Normal ? _normalVolume : _battleVolume);
    }

    /// <summary>
    /// 主役の曲を今の設定の音量にそろえる。もう一方は 0 のまま触らない。
    /// ★切り替え中はフェードが音量を動かしているので任せる。止めている間（Passthrough）も触らない。
    /// </summary>
    private void ApplyVolume()
    {
        if (_fade != null || _silenced)
        {
            return;
        }

        ChannelOf(_current).Source.volume = VolumeOf(_current);
    }

    /// <summary>
    /// 子に AudioSource ＋ AudioLowPassFilter を作る。
    /// ★フィルタは「同じ GameObject の AudioSource」にしか効かないので、曲ごとに GameObject を分ける。
    /// </summary>
    private Channel CreateChannel(string childName, AudioClip clip)
    {
        if (clip == null)
        {
            Debug.LogWarning($"[BgmCrossfader] {childName} の AudioClip が未設定です。", this);
        }

        var child = new GameObject(childName);
        child.transform.SetParent(transform, false);

        AudioSource source = child.AddComponent<AudioSource>();
        source.clip = clip;
        source.loop = true;
        source.playOnAwake = false;
        source.spatialBlend = 0f; // BGM は頭の中で鳴らす（2D）
        source.priority = 0; // 発音数が足りなくなっても BGM は削られないように
        source.volume = 0f;
        source.outputAudioMixerGroup = _output;

        AudioLowPassFilter filter = child.AddComponent<AudioLowPassFilter>();
        filter.cutoffFrequency = _muffledCutoff;

        return new Channel { Source = source, Filter = filter };
    }
}
