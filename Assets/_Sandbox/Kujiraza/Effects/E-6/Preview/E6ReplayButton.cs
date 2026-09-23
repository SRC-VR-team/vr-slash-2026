using UnityEngine;

public sealed class E6ReplayButton : MonoBehaviour
{
    [SerializeField] E6LacerationEffect effect;

    void OnGUI()
    {
        if (GUI.Button(new Rect(20, 20, 140, 44), "Replay E-6"))
            effect.Play();
    }
}
