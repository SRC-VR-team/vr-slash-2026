using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

[ExecuteAlways, DisallowMultipleComponent]
public sealed class E7LaserEffectPreview : MonoBehaviour
{
    [SerializeField, Min(0.1f)] float previewDuration = 1.2f;

    E7LaserEffect effect;
#if UNITY_EDITOR
    double previewStart;
#endif

    void OnEnable()
    {
        if (Application.isPlaying)
            Application.runInBackground = true;

        EnsureEffect();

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
        {
            EnsureEffect();
        }

        if (effect == null)
            return;

        float duration = Mathf.Max(0.1f, previewDuration);
        float progress = Mathf.Repeat((float)(EditorApplication.timeSinceStartup - previewStart) / duration, 1f);
        effect.ApplyEditorPreview(progress);
    }
#endif

    public void Replay()
    {
        EnsureEffect();
        if (effect == null)
            return;

        effect.transform.SetPositionAndRotation(transform.position, transform.rotation);
        effect.Play();
    }

    void EnsureEffect()
    {
        if (effect != null)
            return;

        var effectObject = new GameObject("E7 Laser Effect (Runtime)")
        {
            hideFlags = HideFlags.HideAndDontSave
        };
        effectObject.transform.SetPositionAndRotation(transform.position, transform.rotation);
        effect = effectObject.AddComponent<E7LaserEffect>();
    }

    void DestroyEffect()
    {
        if (effect == null)
            return;

        GameObject effectObject = effect.gameObject;
        effect = null;
        if (Application.isPlaying)
            Destroy(effectObject);
        else
            DestroyImmediate(effectObject);
    }

    void OnDisable()
    {
#if UNITY_EDITOR
        EditorApplication.update -= EditorTick;
#endif

        DestroyEffect();
    }

    void OnDestroy()
    {
#if UNITY_EDITOR
        EditorApplication.update -= EditorTick;
#endif

        DestroyEffect();
    }
}
