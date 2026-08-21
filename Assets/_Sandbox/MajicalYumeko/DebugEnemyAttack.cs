using UnityEngine;

public sealed class DebugEnemyAttack : MonoBehaviour
{
    [SerializeField]
    private float _damage = 10f;
    [SerializeField]
    private DamageType _type = DamageType.EnemyMelee;
    void OnTriggerEnter(Collider hit)
    {
        IDamageable player = hit.GetComponentInParent<IDamageable>();
        if(player != null)
        {
            Vector3 point = hit.ClosestPoint(transform.position);
            Vector3 normal = (transform.position - point).normalized;
        player.TakeDamage(new DamageInfo(_damage,point,normal,_type));
        }
    }
}