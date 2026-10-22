using System.Collections;
using TMPro;
using UnityEngine;

public sealed class CrtUiTransition
{
    // 潰れるまでを短く、点だけ少し残して消す。
    private const float CollapseTime = 0.3f;
    private const float DotTime = 0.15f;
    public const float Duration = CollapseTime + DotTime;

    // 消灯は「縦に潰れながら光って横線 → 横に縮んで点 → 点が消える」の順。値は開き具合。
    private const float LineStart = 0.45f; // ここから上で縦に潰れる
    private const float DotStart = 0.2f; // LineStart までで横に縮む。ここから下は点が消えるだけ
    private const float LineThickness = 0.04f;
    private const float DotScale = 2.5f; // 点は線の太さより大きく残す
    private const float GlowAlpha = 0.75f; // 中身が透けて「中身が光る」ように見せる
    private const float HaloAlpha = 0.6f;
    private const float HaloMargin = 0.12f; // 滲みの幅。元の高さに対する割合で、潰れても変えない
    private const int HaloBorder = 32;
    private const int HaloTexture = HaloBorder * 2 + 2; // 中央に伸ばす用の列を残す

    private static Sprite s_softSprite;

    private readonly MonoBehaviour _owner;
    private readonly Transform _visual;
    private readonly Vector3 _scale;
    private readonly Vector3 _position;
    private readonly Collider[] _colliders;
    private readonly bool[] _colliderStates;
    private readonly SpriteRenderer _glow;
    private readonly SpriteRenderer _halo;

    private bool _initialized;
    private bool _visible;
    private float _openness;
    private Vector3 _center;
    private Vector2 _size = Vector2.one;
    private Coroutine _animation;

    public bool IsAnimating => _animation != null;

    public CrtUiTransition(MonoBehaviour owner, GameObject visualRoot)
    {
        _owner = owner;
        if (visualRoot == null)
        {
            return;
        }

        _visual = visualRoot.transform;
        _scale = _visual.localScale;
        _position = _visual.localPosition;
        _colliders = visualRoot.GetComponentsInChildren<Collider>(true);
        _colliderStates = new bool[_colliders.Length];
        for (int i = 0; i < _colliders.Length; i++)
        {
            _colliderStates[i] = _colliders[i].enabled;
        }

        // 再生のたびに作ると子が増えるので、最初に一つだけ作って使い回す。
        // 編集時はシーンや Prefab に残さないよう作らない（アニメーションも再生時だけ）。
        if (Application.isPlaying)
        {
            _glow = CreateGlow(_visual);
            _halo = CreateHalo(_visual);
        }
    }

    public void SetVisible(bool visible)
    {
        if (_visual == null || (_initialized && _visible == visible))
        {
            return;
        }

        bool animate = _initialized || visible;
        bool reversing = _animation != null;
        if (reversing)
        {
            _owner.StopCoroutine(_animation);
            _animation = null;
        }

        _initialized = true;
        _visible = visible;

        if (
            !animate
            || !Application.isPlaying
            || !_owner.isActiveAndEnabled
            || _openness == (visible ? 1f : 0f)
        )
        {
            _openness = visible ? 1f : 0f;
            Settle();
            return;
        }

        _visual.gameObject.SetActive(true);
        // 反転中は幅が0付近まで潰れていて逆変換できないので、前回の中心を使い続ける。
        if (!reversing)
        {
            UpdateBounds();
        }

        SetColliders(false);
        SetGlowActive(true);
        ApplyScale();
        _animation = _owner.StartCoroutine(Animate());
    }

    public void Stop()
    {
        if (_animation != null)
        {
            _owner.StopCoroutine(_animation);
            _animation = null;
        }

        if (_visual != null && _initialized)
        {
            _openness = _visible ? 1f : 0f;
            Settle();
        }
    }

    private IEnumerator Animate()
    {
        float target = _visible ? 1f : 0f;
        while (_openness != target)
        {
            yield return null;
            // 点の区間だけ別の速さにして、点が少し残るようにする。
            // 区間をまたいだ残り時間は次の速さで進め、全体が Duration に収まるようにする。
            float time = Time.unscaledDeltaTime;
            while (_openness != target)
            {
                bool dot = _visible ? _openness < DotStart : _openness <= DotStart;
                float speed = dot ? DotStart / DotTime : (1f - DotStart) / CollapseTime;
                float edge = dot == _visible ? DotStart : target;
                float distance = Mathf.Abs(edge - _openness);
                if (time * speed < distance)
                {
                    _openness = Mathf.MoveTowards(_openness, edge, time * speed);
                    break;
                }

                _openness = edge;
                time -= distance / speed;
            }

            ApplyScale();
        }

        _animation = null;
        Settle();
    }

    private static SpriteRenderer CreateGlow(Transform visual)
    {
        return CreateSoft(visual, "CrtGlow", 1000);
    }

    /// <summary>光の周りの滲み。</summary>
    private static SpriteRenderer CreateHalo(Transform visual)
    {
        return CreateSoft(visual, "CrtHalo", 999);
    }

    /// <summary>
    /// 縁だけぼかした Sliced スプライト。潰れてもぼかしの幅を保つ。
    /// 光も同じ柔らかい縁にして、中身の縁で光と滲みの境目が段になって見えないようにする。
    /// </summary>
    private static SpriteRenderer CreateSoft(Transform visual, string name, int order)
    {
        if (s_softSprite == null)
        {
            var texture = new Texture2D(HaloTexture, HaloTexture, TextureFormat.RGBA32, false);
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;
            float border = HaloBorder;
            for (int y = 0; y < HaloTexture; y++)
            {
                for (int x = 0; x < HaloTexture; x++)
                {
                    // 内側の矩形からの直線距離で減衰させ、角も丸くぼかす（縦横の近い方で測ると角に筋が出る）。
                    float dx = Mathf.Max(border - (x + 0.5f), x + 0.5f - (HaloTexture - border), 0f);
                    float dy = Mathf.Max(border - (y + 0.5f), y + 0.5f - (HaloTexture - border), 0f);
                    float t = 1f - Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy) / border);
                    float alpha = Mathf.SmoothStep(0f, 1f, t);
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha * alpha));
                }
            }

            texture.Apply(false, true);
            // 1単位 = 縁の幅。Sliced の縁は size に関わらずこの幅で描かれる。
            s_softSprite = Sprite.Create(
                texture,
                new Rect(0f, 0f, HaloTexture, HaloTexture),
                new Vector2(0.5f, 0.5f),
                border,
                0,
                SpriteMeshType.FullRect,
                new Vector4(border, border, border, border)
            );
        }

        var soft = new GameObject(name);
        soft.layer = visual.gameObject.layer;
        soft.transform.SetParent(visual, false);
        soft.SetActive(false);

        var renderer = soft.AddComponent<SpriteRenderer>();
        renderer.sprite = s_softSprite;
        renderer.drawMode = SpriteDrawMode.Sliced;
        renderer.sortingOrder = order;
        return renderer;
    }

    /// <summary>
    /// 非アクティブな Renderer の bounds は空で原点を指すため、表示してから測る。
    /// 実行時に増える子（スコアボードの行など）も含めるよう、開閉のたびに測り直す。
    /// 傾いた板でも外接箱が膨らまないよう、各 Renderer の localBounds を親の座標へ写す。
    /// </summary>
    private void UpdateBounds()
    {
        _center = Vector3.zero;
        _size = Vector2.one;
        bool found = false;
        Bounds bounds = default;
        foreach (Renderer renderer in _visual.GetComponentsInChildren<Renderer>())
        {
            if (!renderer.enabled || renderer == _glow || renderer == _halo)
            {
                continue;
            }

            Bounds local = renderer.localBounds;
            // 文字のメッシュ範囲は見た目より大きく残ることがあるので、文字の範囲で測る。
            if (renderer.TryGetComponent(out TMP_Text text))
            {
                if (text.textInfo == null || text.textInfo.characterCount == 0 || text.textBounds.size.x < 0f)
                {
                    continue;
                }

                local = text.textBounds;
            }
            else if (renderer is SpriteRenderer)
            {
                // スプライトは平らでも前後に厚みのある範囲を返す。そのまま使うと光が手前に浮き、
                // 視界の端の HUD では視差で中身からずれて見える。
                local.extents = new Vector3(local.extents.x, local.extents.y, 0f);
            }

            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = local.center + Vector3.Scale(
                    local.extents,
                    new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f)
                );
                Vector3 point = _visual.InverseTransformPoint(renderer.transform.TransformPoint(corner));
                if (found)
                {
                    bounds.Encapsulate(point);
                }
                else
                {
                    bounds = new Bounds(point, Vector3.zero);
                    found = true;
                }
            }
        }

        if (!found)
        {
            return;
        }

        _center = bounds.center;
        _size = new Vector2(Mathf.Max(bounds.size.x, 1e-4f), Mathf.Max(bounds.size.y, 1e-4f));
        if (_glow == null)
        {
            return;
        }

        // 光は見ている側の面へ少し浮かせ、厚みのあるボタンにも埋もれないようにする。
        float side = -1f;
        Camera viewer = Camera.main;
        if (viewer != null && _visual.InverseTransformPoint(viewer.transform.position).z > _center.z)
        {
            side = 1f;
        }

        float lift = 0.002f / Mathf.Max(Mathf.Abs(_visual.lossyScale.z), 1e-4f);
        Transform glow = _glow.transform;
        glow.localPosition = new Vector3(_center.x, _center.y, _center.z + side * (bounds.extents.z + lift));
        glow.localRotation = Quaternion.identity;
        if (_halo != null)
        {
            _halo.transform.localPosition = glow.localPosition;
            _halo.transform.localRotation = Quaternion.identity;
        }
    }

    private void ApplyScale()
    {
        float dotWidth = Mathf.Min(1f, DotScale * LineThickness * _size.y / _size.x);
        float height = Mathf.Lerp(LineThickness, 1f, Ease(LineStart, 1f));
        float width = Mathf.Lerp(dotWidth, 1f, Ease(DotStart, LineStart));
        Vector3 scale = Vector3.Scale(_scale, new Vector3(width, height, 1f));
        _visual.localScale = scale;
        // 原点が板の中央でないUIも、見た目の中央へ収束させる。
        _visual.localPosition =
            _position + _visual.localRotation * Vector3.Scale(_scale - scale, _center);

        if (_glow != null)
        {
            // 細るほど明るくする。板の形のうちはほぼ光らせず中身を読めるままにし、線と点だけを光らせる。
            float thin = Mathf.InverseLerp(1f, LineThickness, height);
            float alpha = thin * thin * SmoothEase(0f, DotStart);
            // 親の縮小を打ち消し、ぼかしの幅を元の大きさ基準で一定にする。
            // 光は中身の縁から滲みの半分の幅で、滲みは縁から外へぼかす。
            float margin = HaloMargin * _size.y;
            var content = new Vector2(_size.x * width, _size.y * height);
            var unscale = new Vector3(margin / width, margin / height, 1f);
            _glow.transform.localScale = unscale * 0.5f;
            _glow.size = (content + Vector2.one * margin) / (margin * 0.5f);
            _glow.color = new Color(1f, 1f, 1f, alpha * GlowAlpha);
            if (_halo != null)
            {
                _halo.transform.localScale = unscale;
                _halo.size = (content + Vector2.one * (2f * margin)) / margin;
                _halo.color = new Color(1f, 1f, 1f, alpha * HaloAlpha);
            }
        }
    }

    /// <summary>
    /// 消灯では最初ゆっくり、終わりにかけて加速して潰れる（点灯はその逆再生）。
    /// </summary>
    private float Ease(float from, float to)
    {
        float t = Mathf.InverseLerp(from, to, _openness);
        return 1f - Mathf.Pow(1f - t, 2.2f);
    }

    private float SmoothEase(float from, float to)
    {
        return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, _openness));
    }

    private void SetGlowActive(bool active)
    {
        if (_glow != null)
        {
            _glow.gameObject.SetActive(active);
        }

        if (_halo != null)
        {
            _halo.gameObject.SetActive(active);
        }
    }

    private void Settle()
    {
        _visual.localScale = _scale;
        _visual.localPosition = _position;
        SetGlowActive(false);
        _visual.gameObject.SetActive(_visible);
        SetColliders(_visible);
    }

    private void SetColliders(bool interactive)
    {
        for (int i = 0; i < _colliders.Length; i++)
        {
            if (_colliders[i] != null)
            {
                _colliders[i].enabled = interactive && _colliderStates[i];
            }
        }
    }
}
