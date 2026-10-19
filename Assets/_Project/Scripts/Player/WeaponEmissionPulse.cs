using UnityEngine;

[DisallowMultipleComponent]
public sealed class WeaponEmissionPulse : MonoBehaviour
{
    [SerializeField] private Renderer _renderer;
    [SerializeField] private int _materialIndex;
    [SerializeField, ColorUsage(false, true)] private Color _color = new Color(1f, 0.796f, 0.012f) * 2f;
    [SerializeField, Min(0.01f)] private float _cycleSeconds = 2f;

    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
    private MaterialPropertyBlock _properties;

    private void OnEnable()
    {
        _properties ??= new MaterialPropertyBlock();
        Update();
    }

    private void Update()
    {
        if (_renderer == null)
            return;

        float intensity = 0.65f + 0.35f * Mathf.Sin(Time.time * Mathf.PI * 2f / _cycleSeconds);
        _renderer.GetPropertyBlock(_properties, _materialIndex);
        _properties.SetColor(EmissionColorId, _color * intensity);
        _renderer.SetPropertyBlock(_properties, _materialIndex);
    }

    private void OnDisable()
    {
        if (_renderer != null)
            _renderer.SetPropertyBlock(null, _materialIndex);
    }
}
