using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

[ExecuteAlways, DisallowMultipleComponent]
public sealed class GunLaserEffectPreview : MonoBehaviour
{
    [SerializeField, Min(0.1f)] float previewDuration = 1.2f;
    [SerializeField] GunLaserEffect effectPrefab;

    GunLaserEffect effect;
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

        if (effectPrefab == null)
        {
            Debug.LogError("[GunLaserEffectPreview] effectPrefab が未設定です。", this);
            return;
        }

        effect = Instantiate(effectPrefab);
        effect.gameObject.hideFlags = HideFlags.HideAndDontSave;
        effect.transform.SetPositionAndRotation(transform.position, transform.rotation);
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
