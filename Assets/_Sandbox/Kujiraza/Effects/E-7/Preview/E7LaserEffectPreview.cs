using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

[ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(E7LaserEffect))]
public sealed class E7LaserEffectPreview : MonoBehaviour
{
    [SerializeField, Min(0.1f)] float previewDuration = 1.2f;

    E7LaserEffect effect;
#if UNITY_EDITOR
    double previewStart;
#endif

    void OnEnable()
    {
        effect = GetComponent<E7LaserEffect>();

#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            previewStart = EditorApplication.timeSinceStartup;
            EditorApplication.update += EditorTick;
            ApplyEditorFrame();
        }
#endif
    }

    void Update()
    {
        if (Application.isPlaying)
            return;

#if UNITY_EDITOR
        ApplyEditorFrame();
#endif
    }

#if UNITY_EDITOR
    void EditorTick()
    {
        if (this == null)
            return;

        ApplyEditorFrame();
    }

    void ApplyEditorFrame()
    {
        if (effect == null)
            effect = GetComponent<E7LaserEffect>();

        if (effect == null)
            return;

        float duration = Mathf.Max(0.1f, previewDuration);
        float progress = Mathf.Repeat((float)(EditorApplication.timeSinceStartup - previewStart) / duration, 1f);
        effect.ApplyEditorPreview(progress);
    }
#endif

    void OnDisable()
    {
#if UNITY_EDITOR
        EditorApplication.update -= EditorTick;
#endif

        if (!Application.isPlaying)
            effect?.ClearGeneratedLayers();
    }

    void OnDestroy()
    {
#if UNITY_EDITOR
        EditorApplication.update -= EditorTick;
#endif

        if (!Application.isPlaying)
            effect?.ClearGeneratedLayers();
    }
}
