using UnityEngine;

public sealed class EffectPreviewReplayButton : MonoBehaviour
{
    E1NormalSlashEffect slashEffect;
    E8MuzzleEffect muzzleEffect;

    void Awake()
    {
        slashEffect = FindAnyObjectByType<E1NormalSlashEffect>(FindObjectsInactive.Include);
        muzzleEffect = FindAnyObjectByType<E8MuzzleEffect>(FindObjectsInactive.Include);
    }

    void OnGUI()
    {
        if (slashEffect != null && GUI.Button(new Rect(24f, 24f, 180f, 52f), "Replay E-1"))
            slashEffect.Play();

        if (muzzleEffect != null && GUI.Button(new Rect(24f, 88f, 180f, 52f), "Replay E-8"))
            muzzleEffect.Play();
    }
}
