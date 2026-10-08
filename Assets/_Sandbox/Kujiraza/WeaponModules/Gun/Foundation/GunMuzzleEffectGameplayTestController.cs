using System.Linq;
using UnityEngine;

[DefaultExecutionOrder(1000)]
[DisallowMultipleComponent]
public sealed class GunMuzzleEffectGameplayTestController : MonoBehaviour
{
    [SerializeField] private GunWeapon _gun;
    [SerializeField] private PlayerInput _input;
    [SerializeField] private Transform _muzzle;
    [SerializeField] private Camera _previewCamera;
    [SerializeField, Min(0.5f)] private float _cameraDistance = 2.2f;
    [SerializeField] private float _cameraSideOffset = 0.45f;
    [SerializeField] private float _cameraHeightOffset = 0.2f;

    private bool _previousRunInBackground;
    private int _peakEffectInstances;
    private int _peakPlayingEffects;

    private void Start()
    {
        _previousRunInBackground = Application.runInBackground;
        Application.runInBackground = true;
        AlignCamera();
        Debug.Log("[GunMuzzleEffectGameplayTest] READY " + Snapshot(), this);
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.A))
            AlignCamera();

        if (Input.GetKeyDown(KeyCode.F9))
            Debug.Log("[GunMuzzleEffectGameplayTest] SNAPSHOT " + Snapshot(), this);

        GunMuzzleEffect[] effects = Effects();
        int playing = effects.Count(effect => effect != null && effect.IsPlaying);
        _peakEffectInstances = Mathf.Max(_peakEffectInstances, effects.Length);
        _peakPlayingEffects = Mathf.Max(_peakPlayingEffects, playing);
    }

    private void OnDestroy()
    {
        Application.runInBackground = _previousRunInBackground;
    }

    public void AlignCamera()
    {
        if (_previewCamera == null || _muzzle == null)
            return;

        Vector3 target = _muzzle.position + _muzzle.forward * 0.35f;
        Vector3 position = _muzzle.position
            - _muzzle.forward * _cameraDistance
            + _muzzle.right * _cameraSideOffset
            + Vector3.up * _cameraHeightOffset;
        _previewCamera.transform.SetPositionAndRotation(
            position,
            Quaternion.LookRotation(target - position, Vector3.up)
        );
    }

    public string Snapshot()
    {
        GunMuzzleEffect[] effects = Effects();
        int playing = effects.Count(effect => effect != null && effect.IsPlaying);
        string muzzlePosition = _muzzle != null ? _muzzle.position.ToString("F3") : "none";
        return $"gunActive={_gun != null && _gun.gameObject.activeSelf} "
            + $"muzzle={muzzlePosition} instances={effects.Length} playing={playing} "
            + $"peak={_peakEffectInstances}/{_peakPlayingEffects}";
    }

    private static GunMuzzleEffect[] Effects()
    {
        return FindObjectsByType<GunMuzzleEffect>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None
        );
    }

    private void OnGUI()
    {
        if (!Application.isPlaying)
            return;

        GUILayout.BeginArea(new Rect(16f, 16f, 520f, 170f), GUI.skin.box);
        GUILayout.Label("#177 GUN MUZZLE EFFECT GAMEPLAY TEST");
        GUILayout.Label("Left Click / Left Trigger: Fire via PlayerInput");
        GUILayout.Label("A: Re-align camera   F9: Log snapshot");
        GUILayout.Label(Snapshot());
        GUILayout.Label("Expected: one E-8 instance; rapid fire restarts it without overlap.");
        GUILayout.EndArea();
    }
}
