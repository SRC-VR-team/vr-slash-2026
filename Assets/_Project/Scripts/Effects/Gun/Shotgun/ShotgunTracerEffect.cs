using UnityEngine;

/// <summary>ショットガンの実射Rayを短時間表示する。命中判定は持たない。</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(LineRenderer))]
public sealed class ShotgunTracerEffect : MonoBehaviour, IPlayableEffect
{
    [SerializeField] private LineRenderer _line;
    [SerializeField] private Material _material;
    [SerializeField, Min(0.01f)] private float _duration = 0.24f;
    [SerializeField, Min(0.001f)] private float _size = 0.016f;
    [SerializeField] private Color _coreColor = new Color(1f, 0.92f, 0.68f, 1f);
    [SerializeField] private Color _trailColor = new Color(1f, 0.48f, 0.12f, 0.85f);

    private float _elapsed;
    private bool _reportedMissingReference;

    public bool IsPlaying { get; private set; }

    public void Play(Vector3 origin, Vector3 endpoint)
    {
        if (!HasReferences())
            return;

        _line.useWorldSpace = true;
        _line.positionCount = 2;
        _line.SetPosition(0, origin);
        _line.SetPosition(1, endpoint);
        Play();
    }

    public void Play()
    {
        if (!HasReferences())
            return;

        gameObject.SetActive(true);
        _elapsed = 0f;
        IsPlaying = true;
        ApplyFrame(0f);
    }

    public void Stop()
    {
        IsPlaying = false;
        _elapsed = 0f;
        if (_line != null)
            _line.enabled = false;
        gameObject.SetActive(false);
    }

    private void OnDisable()
    {
        IsPlaying = false;
        _elapsed = 0f;
        if (_line != null)
            _line.enabled = false;
    }

    private void Update()
    {
        if (!IsPlaying)
            return;

        _elapsed += Time.deltaTime;
        float progress = _elapsed / Mathf.Max(0.01f, _duration);
        if (progress >= 1f)
            Stop();
        else
            ApplyFrame(progress);
    }

    internal void ApplyEditorPreview(float progress)
    {
        if (!Application.isPlaying && HasReferences())
            ApplyFrame(Mathf.Clamp01(progress));
    }

    private void ApplyFrame(float progress)
    {
        _line.sharedMaterial = _material;
        float flash = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.22f, progress));
        float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 1f, progress));
        _line.widthMultiplier = _size * Mathf.Lerp(0.75f, 1f, flash);
        Color startColor = Color.Lerp(_trailColor, _coreColor, flash);
        Color endColor = Color.Lerp(_trailColor, _coreColor, flash * 0.5f);
        startColor.a *= fade;
        endColor.a *= fade;
        _line.startColor = startColor;
        _line.endColor = endColor;
        _line.enabled = progress < 1f;
    }

    private bool HasReferences()
    {
        if (_line != null && _material != null)
            return true;

        if (!_reportedMissingReference)
        {
            _reportedMissingReference = true;
            Debug.LogError("[ShotgunTracerEffect] LineRenderer / Material の参照が未設定です。", this);
        }
        return false;
    }
}
