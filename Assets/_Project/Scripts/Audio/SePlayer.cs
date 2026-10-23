using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

/// <summary>
/// SE を鳴らす係（#85〜#88）。AudioManager に1つ置く。
///
/// 呼ぶ側は GameManager.RequestSe(SeId, 位置) で「何が・どこで起きたか」だけを伝える。
/// このクラスは SeId から SeData を引き、次をまとめて引き受ける。
///   ・AudioSource の使い回し（毎回 GameObject を作らない）
///   ・2D / 3D の切り替えと距離による減衰
///   ・鳴りすぎ防止（同じ SE の最短間隔・同時発音数）
///   ・ループ SE の開始と停止（レーザー・チャージ）
///
/// ★音源や音量はコードに書かない。SeData を作ってここの一覧に登録する。
/// </summary>
public sealed class SePlayer : MonoBehaviour
{
    private sealed class Voice
    {
        public AudioSource Source;
        public SeId Id;
        public float StartedAt;
        public bool IsLoop;
        public Transform Follow;
        public Object Owner;

        public bool IsFree => !IsLoop && !Source.isPlaying;
    }

    [Header("鳴らせる SE の一覧。SeData の id で引く")]
    [SerializeField]
    private SeData[] _catalog;

    [Header("出力先（任意）。AudioMixer で SE の音量をまとめて扱うときに設定する")]
    [SerializeField]
    private AudioMixerGroup _output;

    [Tooltip("同時に鳴らせる SE の数。Unity 全体の上限（既定 32）から BGM の分を引いた範囲で")]
    [SerializeField, Min(1)]
    private int _voiceCount = 20;

    private readonly Dictionary<SeId, SeData> _byId = new Dictionary<SeId, SeData>();
    private readonly Dictionary<SeId, float> _lastPlayedAt = new Dictionary<SeId, float>();
    private readonly HashSet<SeId> _warnedMissing = new HashSet<SeId>();
    private Voice[] _voices;

    private void Awake()
    {
        BuildCatalog();
        CreateVoices();
    }

    private void OnEnable()
    {
        GameManager.OnSeRequested += Handle;
    }

    private void OnDisable()
    {
        GameManager.OnSeRequested -= Handle;
        StopAll();
    }

    /// <summary>同じ Prefab 内（SeEventBridge）から直接鳴らすための口。</summary>
    public void Handle(SeRequest request)
    {
        switch (request.Kind)
        {
            case SeRequest.RequestKind.OneShot:
                PlayOneShot(in request);
                break;

            case SeRequest.RequestKind.LoopStart:
                StartLoop(in request);
                break;

            case SeRequest.RequestKind.LoopStop:
                StopLoop(request.Id, request.Owner);
                break;
        }
    }

    private void LateUpdate()
    {
        // ループは追従先に付いていく。★持ち主が消えた・無効になったループは止める
        //   （止める依頼を出す前に武器ごと消えると、鳴りっぱなしになるため）。
        foreach (Voice v in _voices)
        {
            if (!v.IsLoop)
            {
                continue;
            }

            if (!IsOwnerAlive(v.Owner))
            {
                Release(v);
                continue;
            }

            if (v.Follow != null)
            {
                v.Source.transform.position = v.Follow.position;
            }
        }
    }

    private void PlayOneShot(in SeRequest request)
    {
        SeData data = Find(request.Id);
        if (data == null)
        {
            return;
        }

        // 鳴りすぎ防止①：同じ SE は最短間隔を空ける。
        float now = Time.unscaledTime;
        if (_lastPlayedAt.TryGetValue(request.Id, out float last) && now - last < data.minInterval)
        {
            return;
        }

        AudioClip clip = data.PickClip();
        if (clip == null)
        {
            return;
        }

        // 鳴りすぎ防止②：同じ SE の同時発音数。超えたら同じ SE の一番古い声を止めて使う。
        //   ★新しい方を諦めると、余韻の長い発砲音が連射で数発おきに抜ける。
        Voice v = TakeOldestSameIdIfFull(request.Id, data.maxVoices) ?? TakeVoice();
        if (v == null)
        {
            return;
        }

        _lastPlayedAt[request.Id] = now;
        Setup(v, data, request.Id, request.HasPosition, request.Position);
        v.Source.clip = clip;
        v.Source.loop = false;
        v.Source.Play();
    }

    private void StartLoop(in SeRequest request)
    {
        if (request.Owner == null)
        {
            Debug.LogWarning(
                $"[SePlayer] ループ {request.Id} に持ち主が指定されていません。",
                this
            );
            return;
        }

        // 同じ持ち主の同じループは二重に鳴らさない。
        if (FindLoop(request.Id, request.Owner) != null)
        {
            return;
        }

        SeData data = Find(request.Id);
        if (data == null)
        {
            return;
        }

        AudioClip clip = data.PickClip();
        if (clip == null)
        {
            return;
        }

        Voice v = TakeVoice();
        if (v == null)
        {
            return;
        }

        Setup(v, data, request.Id, request.HasPosition, request.Position);
        v.IsLoop = true;
        v.Follow = request.Follow;
        v.Owner = request.Owner;
        v.Source.clip = clip;
        v.Source.loop = data.loop;
        v.Source.Play();
    }

    private void StopLoop(SeId id, Object owner)
    {
        Voice v = FindLoop(id, owner);
        if (v != null)
        {
            Release(v);
        }
    }

    private void Setup(Voice v, SeData data, SeId id, bool hasPosition, Vector3 position)
    {
        AudioSource s = v.Source;
        s.volume = data.volume;
        s.pitch = 1f + Random.Range(-data.pitchRandom, data.pitchRandom);

        // ★位置が無い依頼（UI・自分の被弾）は 2D。位置付きは 3D で距離減衰させる。
        //   SeData.always2D なら位置付きでも 2D（遠くの命中音が発砲音に埋もれないように）。
        s.spatialBlend = hasPosition && !data.always2D ? 1f : 0f;
        s.minDistance = data.minDistance;
        s.maxDistance = Mathf.Max(data.minDistance, data.maxDistance);
        if (hasPosition)
        {
            s.transform.position = position;
        }

        v.Id = id;
        v.StartedAt = Time.unscaledTime;
        v.IsLoop = false;
        v.Follow = null;
        v.Owner = null;
    }

    /// <summary>
    /// 空いている声を取る。全部埋まっていたら、ループ以外で一番古いものを止めて使う
    /// （新しい音のほうが今の状況を表しているため）。
    /// </summary>
    private Voice TakeVoice()
    {
        Voice oldest = null;
        foreach (Voice v in _voices)
        {
            if (v.IsFree)
            {
                return v;
            }

            if (!v.IsLoop && (oldest == null || v.StartedAt < oldest.StartedAt))
            {
                oldest = v;
            }
        }

        if (oldest != null)
        {
            oldest.Source.Stop();
        }

        return oldest;
    }

    /// <summary>
    /// 同じ SE が上限まで鳴っていたら、その中で一番古い声を止めて返す。上限未満なら null。
    /// </summary>
    private Voice TakeOldestSameIdIfFull(SeId id, int maxVoices)
    {
        int count = 0;
        Voice oldest = null;
        foreach (Voice v in _voices)
        {
            if (v.IsLoop || v.Id != id || !v.Source.isPlaying)
            {
                continue;
            }

            count++;
            if (oldest == null || v.StartedAt < oldest.StartedAt)
            {
                oldest = v;
            }
        }

        if (count < maxVoices || oldest == null)
        {
            return null;
        }

        oldest.Source.Stop();
        return oldest;
    }

    private Voice FindLoop(SeId id, Object owner)
    {
        foreach (Voice v in _voices)
        {
            if (v.IsLoop && v.Id == id && v.Owner == owner)
            {
                return v;
            }
        }

        return null;
    }

    private void Release(Voice v)
    {
        v.Source.Stop();
        v.Source.loop = false;
        v.IsLoop = false;
        v.Follow = null;
        v.Owner = null;
    }

    private void StopAll()
    {
        if (_voices == null)
        {
            return;
        }

        foreach (Voice v in _voices)
        {
            Release(v);
        }
    }

    private static bool IsOwnerAlive(Object owner)
    {
        if (owner == null)
        {
            return false;
        }

        return !(owner is Behaviour b) || b.isActiveAndEnabled;
    }

    private SeData Find(SeId id)
    {
        if (_byId.TryGetValue(id, out SeData data))
        {
            return data;
        }

        // ★音源が揃うまでは未登録が普通なので、SE ごとに1回だけ知らせる。
        if (_warnedMissing.Add(id))
        {
            Debug.LogWarning(
                $"[SePlayer] {id} の SeData が登録されていません。鳴らさずに進めます。",
                this
            );
        }

        return null;
    }

    private void BuildCatalog()
    {
        _byId.Clear();
        if (_catalog == null)
        {
            return;
        }

        foreach (SeData data in _catalog)
        {
            if (data == null || data.id == SeId.None)
            {
                continue;
            }

            if (_byId.ContainsKey(data.id))
            {
                Debug.LogWarning(
                    $"[SePlayer] {data.id} が二重に登録されています。先の方を使います。",
                    data
                );
                continue;
            }

            _byId.Add(data.id, data);
        }
    }

    private void CreateVoices()
    {
        _voices = new Voice[_voiceCount];
        for (int i = 0; i < _voiceCount; i++)
        {
            var child = new GameObject($"SE_{i:00}");
            child.transform.SetParent(transform, false);

            AudioSource source = child.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.outputAudioMixerGroup = _output;
            source.rolloffMode = AudioRolloffMode.Logarithmic;

            // ★ドップラーは切る。船は動き続けているので、付けると全部の SE の音程が揺れる。
            source.dopplerLevel = 0f;

            // BGM（priority 0）より後回しにされてよい。
            source.priority = 128;

            _voices[i] = new Voice { Source = source, Id = SeId.None };
        }
    }
}
