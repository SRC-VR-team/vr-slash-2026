using UnityEngine;

public class DebugPassthroughPointer : MonoBehaviour,IPointerTarget
{
    private void OnEnable()
    {
        PhaseManager.OnPhaseChanged += HandlePhaseChanged;
        if(GameManager.Instance != null )
        {
            if( GameManager.Instance.Phase == GamePhase.Passthrough)
            {
                SetActive(true);
            }
            else{
                SetActive(false);
            }
        }
        
    }

    private void OnDisable()
    {
        PhaseManager.OnPhaseChanged -= HandlePhaseChanged;
        SetActive(false);
    }

    private void HandlePhaseChanged(GamePhase prev, GamePhase next)
    {
        Debug.Log($"{prev} ====> {next}");
        if(next == GamePhase.Passthrough)
        {
            SetActive(true);
        }
        else
        {
            SetActive(false);
        }
    }
    public void OnPointerEnter()
    {
        Debug.Log($"{gameObject.name}にポインタが当たりました。");
    }

    public void OnPointerExit()
    {
        Debug.Log($"{gameObject.name}からポインタが外れました。");
    }

    public void OnPointerSelect()
    {
        Debug.Log($"{gameObject.name}が選択されました。");
        GameManager.Instance?.RequestSkipUpgrade();
    }

    private void SetActive(bool isActive)
    {
        MeshRenderer mesh = gameObject.GetComponent<MeshRenderer>();
        Collider collider = gameObject.GetComponent<Collider>();
        if (mesh != null)
        {
            mesh.enabled = isActive;
        }
        if (collider != null)
        {
            collider.enabled = isActive;
        }
    }
}
