using UnityEngine;

public class DebugDamageDriver : MonoBehaviour
{
    public DebugDamageTarget _target;

    public bool _takeDamageToTarget = false;
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {

    }

    // Update is called once per frame
    void Update()
    {
        if (_takeDamageToTarget && _target != null)
        {
            _target.TakeDamage(new DamageInfo(9999f,Vector3.zero,Vector3.forward,DamageType.Sword));

            _takeDamageToTarget = false;
        }
    }


}
