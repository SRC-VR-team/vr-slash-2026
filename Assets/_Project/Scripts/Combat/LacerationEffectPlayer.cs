using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 裂傷（DoT）付与時に E-6 を再生する。
/// 命中点は標的の内部にあることが多く、そのまま置くと標的自身の面で深度により隠れる。
/// そのため視点から命中点への視線上で、標的の最前面より手前へ出し、視点へ向けて置く（画面上の位置は命中点のまま）。
/// </summary>
[DisallowMultipleComponent]
public sealed class LacerationEffectPlayer : MonoBehaviour
{
    private const float SurfaceOffset = 0.02f;
    private const float EffectScale = 0.4f;
    private const float MinimumViewerDistance = 0.1f;

    private static readonly List<Collider> ColliderBuffer = new List<Collider>();
    private static readonly List<Renderer> RendererBuffer = new List<Renderer>();

    [SerializeField] private LacerationEffect _lacerationEffectPrefab;
    [SerializeField, Min(1)] private int _instanceCount = 4;

    private LacerationEffect[] _instances;
    private int _nextIndex;

    public int InstanceCount => _instances != null ? _instances.Length : 0;
    public int PlayingCount
    {
        get
        {
            if (_instances == null)
                return 0;

            int count = 0;
            for (int i = 0; i < _instances.Length; i++)
            {
                if (_instances[i] != null && _instances[i].IsPlaying)
                    count++;
            }

            return count;
        }
    }

    private void Awake()
    {
        CreateInstances();
    }

    private void Update()
    {
        RestoreStoppedInstances();
    }

    private void OnEnable()
    {
        EnemyHealth.DamageOverTimeApplied += HandleDamageOverTimeApplied;
    }

    private void OnDisable()
    {
        EnemyHealth.DamageOverTimeApplied -= HandleDamageOverTimeApplied;
        StopAll();
    }

    private void OnDestroy()
    {
        EnemyHealth.DamageOverTimeApplied -= HandleDamageOverTimeApplied;
        StopAll();
        if (_instances == null)
            return;

        for (int i = 0; i < _instances.Length; i++)
        {
            if (_instances[i] != null)
                Destroy(_instances[i].gameObject);
        }

        _instances = null;
    }

    private void CreateInstances()
    {
        if (_lacerationEffectPrefab == null)
        {
            Debug.LogError("[LacerationEffectPlayer] 裂傷エフェクトのPrefabが未設定です。", this);
            return;
        }

        int count = Mathf.Max(1, _instanceCount);
        _instances = new LacerationEffect[count];
        for (int i = 0; i < count; i++)
        {
            LacerationEffect instance = Instantiate(_lacerationEffectPrefab, transform);
            instance.name = _lacerationEffectPrefab.name + " (" + i + ")";
            instance.Stop();
            _instances[i] = instance;
        }
    }

    private void HandleDamageOverTimeApplied(
        EnemyHealth enemy,
        Vector3 point,
        Vector3 normal)
    {
        if (enemy == null)
            return;

        Play(enemy.transform, point, normal);
    }

    /// <summary>対象へ裂傷エフェクトを1つ再生する。EnemyHealth 以外の受け手（検証用標的など）からも呼べる。</summary>
    public void Play(Transform target, Vector3 point, Vector3 normal)
    {
        if (target == null || _instances == null || _instances.Length == 0)
            return;

        LacerationEffect instance = TakeInstance();
        if (instance == null)
            return;

        instance.transform.SetParent(target, true);
        PlaceInFrontOfTarget(instance.transform, target, point, normal);

        Vector3 parentScale = target.lossyScale;
        instance.transform.localScale = new Vector3(
            EffectScale / SafeScale(parentScale.x),
            EffectScale / SafeScale(parentScale.y),
            EffectScale / SafeScale(parentScale.z));
        instance.Play();
    }

    /// <summary>
    /// 視点→命中点の視線上で、標的の最前面（境界箱の視点側の端）より手前に置き、ローカル +Z を視点へ向ける。
    /// 視点が取れない場合は従来どおり法線方向へ少し浮かせる。
    /// </summary>
    private static void PlaceInFrontOfTarget(Transform effect, Transform target, Vector3 point, Vector3 normal)
    {
        Vector3 fallbackNormal = normal.sqrMagnitude > 0.000001f ? normal.normalized : Vector3.up;
        Camera viewer = Camera.main;
        Vector3 toViewer = viewer != null ? viewer.transform.position - point : Vector3.zero;
        float viewerDistance = toViewer.magnitude;
        if (viewerDistance <= MinimumViewerDistance)
        {
            effect.position = point + fallbackNormal * SurfaceOffset;
            effect.rotation = Quaternion.FromToRotation(Vector3.forward, fallbackNormal);
            return;
        }

        toViewer /= viewerDistance;
        float depth = SurfaceOffset;
        if (TryGetTargetBounds(target, out Bounds bounds))
            depth = Mathf.Max(0f, FrontDepth(bounds, point, toViewer)) + SurfaceOffset;

        // 視点の目の前まで出すと近距離で画面を覆うので、視点との間に最低距離を残す。
        depth = Mathf.Min(depth, viewerDistance - MinimumViewerDistance);
        effect.position = point + toViewer * depth;

        // 斬った向き（法線）を画面内の回転として残す。視線と平行なら世界の上方向を使う。
        Vector3 up = Vector3.ProjectOnPlane(fallbackNormal, toViewer);
        if (up.sqrMagnitude <= 0.000001f)
            up = Vector3.ProjectOnPlane(Vector3.up, toViewer);
        effect.rotation = up.sqrMagnitude > 0.000001f
            ? Quaternion.LookRotation(toViewer, up)
            : Quaternion.LookRotation(toViewer);
    }

    /// <summary>命中点から見て、境界箱が視点方向へどこまで張り出しているか。</summary>
    private static float FrontDepth(Bounds bounds, Vector3 point, Vector3 toViewer)
    {
        Vector3 extents = bounds.extents;
        Vector3 center = bounds.center - point;
        return Vector3.Dot(center, toViewer)
            + Mathf.Abs(extents.x * toViewer.x)
            + Mathf.Abs(extents.y * toViewer.y)
            + Mathf.Abs(extents.z * toViewer.z);
    }

    /// <summary>標的の見た目の範囲。コライダーを優先し、無ければ E-6 自身を除いたレンダラーを使う。</summary>
    private static bool TryGetTargetBounds(Transform target, out Bounds bounds)
    {
        bounds = default;
        bool found = false;
        target.GetComponentsInChildren(false, ColliderBuffer);
        for (int i = 0; i < ColliderBuffer.Count; i++)
        {
            Collider collider = ColliderBuffer[i];
            if (!collider.enabled || collider.isTrigger)
                continue;

            Encapsulate(ref bounds, ref found, collider.bounds);
        }

        ColliderBuffer.Clear();
        if (found)
            return true;

        target.GetComponentsInChildren(false, RendererBuffer);
        for (int i = 0; i < RendererBuffer.Count; i++)
        {
            Renderer renderer = RendererBuffer[i];
            if (!renderer.enabled || renderer.GetComponentInParent<LacerationEffect>(true) != null)
                continue;

            Encapsulate(ref bounds, ref found, renderer.bounds);
        }

        RendererBuffer.Clear();
        return found;
    }

    private static void Encapsulate(ref Bounds bounds, ref bool found, Bounds add)
    {
        if (found)
        {
            bounds.Encapsulate(add);
            return;
        }

        bounds = add;
        found = true;
    }

    private LacerationEffect TakeInstance()
    {
        RemoveDestroyedInstances();
        if (_instances == null || _instances.Length == 0)
            return null;

        if (_nextIndex >= _instances.Length)
            _nextIndex = 0;

        for (int i = 0; i < _instances.Length; i++)
        {
            int index = (_nextIndex + i) % _instances.Length;
            LacerationEffect candidate = _instances[index];
            if (candidate != null && !candidate.IsPlaying)
            {
                _nextIndex = (index + 1) % _instances.Length;
                return candidate;
            }
        }

        LacerationEffect instance = _instances[_nextIndex];
        _nextIndex = (_nextIndex + 1) % _instances.Length;
        return instance;
    }

    private void RemoveDestroyedInstances()
    {
        if (_instances == null)
            return;

        for (int i = 0; i < _instances.Length; i++)
        {
            if (_instances[i] != null)
                continue;

            LacerationEffect replacement = Instantiate(_lacerationEffectPrefab, transform);
            replacement.name = _lacerationEffectPrefab.name + " (" + i + ")";
            replacement.Stop();
            _instances[i] = replacement;
        }
    }

    private void RestoreStoppedInstances()
    {
        if (_instances == null)
            return;

        for (int i = 0; i < _instances.Length; i++)
        {
            LacerationEffect instance = _instances[i];
            if (instance == null || instance.IsPlaying || instance.transform.parent == transform)
                continue;

            instance.transform.SetParent(transform, true);
        }
    }

    private void StopAll()
    {
        if (_instances == null)
            return;

        for (int i = 0; i < _instances.Length; i++)
        {
            if (_instances[i] != null)
                _instances[i].Stop();
        }
    }

    private static float SafeScale(float value)
    {
        return Mathf.Abs(value) < 0.0001f ? 1f : value;
    }
}
