using UnityEngine;

public sealed class SwordChargePreviewControls : MonoBehaviour
{
    SwordChargeEffect[] effects;

    void Awake() => RefreshEffects();

    void OnGUI()
    {
        if (!Application.isPlaying)
            return;

        if (effects == null || effects.Length == 0)
            RefreshEffects();

        if (GUI.Button(new Rect(24f, 24f, 180f, 42f), "Replay Charge"))
            PlayCharge();
        if (GUI.Button(new Rect(24f, 74f, 180f, 42f), "Replay Completion"))
            PlayCompletion();
        if (GUI.Button(new Rect(24f, 124f, 180f, 42f), "Replay Full Sequence"))
            PlayFullSequence();
    }

    void PlayCharge()
    {
        foreach (SwordChargeEffect effect in effects)
            effect.PlayCharge();
    }

    void PlayCompletion()
    {
        foreach (SwordChargeEffect effect in effects)
            effect.PlayCompletion();
    }

    void PlayFullSequence()
    {
        foreach (SwordChargeEffect effect in effects)
            effect.Play();
    }

    void RefreshEffects() => effects = FindObjectsByType<SwordChargeEffect>(FindObjectsInactive.Include, FindObjectsSortMode.None);
}
