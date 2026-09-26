using UnityEngine;
using System.Collections.Generic;

public sealed class EffectPreviewReplayButton : MonoBehaviour
{
    readonly List<IPlayableEffect> effects = new List<IPlayableEffect>();
    E8MuzzleEffect muzzleEffect;

    void Awake()
    {
        RefreshEffects();
        muzzleEffect = FindAnyObjectByType<E8MuzzleEffect>(FindObjectsInactive.Include);
    }

    void OnGUI()
    {
        RefreshEffects();
        for (int i = 0; i < effects.Count; i++)
        {
            IPlayableEffect effect = effects[i];
            if (effect != null
                && GUI.Button(
                    new Rect(24f, 24f + 64f * i, 180f, 52f),
                    "Replay " + effect.GetType().Name))
            {
                effect.Play();
            }
        }

        float muzzleButtonTop = 24f + 64f * effects.Count;
        if (muzzleEffect != null
            && GUI.Button(new Rect(24f, muzzleButtonTop, 180f, 52f), "Replay E-8"))
            muzzleEffect.Play();
    }

    void RefreshEffects()
    {
        effects.Clear();
        foreach (MonoBehaviour component in FindObjectsByType<MonoBehaviour>(
            FindObjectsInactive.Include))
        {
            if (component is IPlayableEffect playableEffect && !effects.Contains(playableEffect))
                effects.Add(playableEffect);
        }
    }
}
