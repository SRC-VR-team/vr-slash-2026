using UnityEngine;

public class ShutterController : MonoBehaviour
{
    [SerializeField]
    private Animator _animator;
    private static readonly int CloseTriggerId = Animator.StringToHash("CrossGoal");

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    private void Awake()
    {
        if (_animator == null)
        {
            _animator = GetComponentInParent<Animator>();
        }
    }

    public void Close()
    {
        if (_animator == null)
        {
            Debug.Log("Animatorが見つかりません。");
            return;
        }
        _animator.SetTrigger(CloseTriggerId);
        GameManager.Instance?.RequestSe(SeId.ShutterClose, transform.position);
    }
}
