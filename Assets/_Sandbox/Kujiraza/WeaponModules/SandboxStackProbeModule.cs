using UnityEngine;

public sealed class SandboxStackProbeModule : MonoBehaviour, IWeaponModule
{
    [SerializeField]
    private float _damagePerAdditionalStack = 1f;

    public int StackCount { get; private set; }

    public void OnAttach(IWeaponHost host)
    {
        StackCount = 1;
        Debug.Log($"[SandboxStackProbe] OnAttach stack={StackCount}", this);
    }

    public void OnStack(int stackCount)
    {
        StackCount = stackCount;
        Debug.Log($"[SandboxStackProbe] OnStack stack={StackCount}", this);
    }

    public void ModifyDamage(ref float damage)
    {
        damage += _damagePerAdditionalStack * Mathf.Max(0, StackCount - 1);
    }
}
