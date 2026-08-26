using UnityEngine;

public class DebugStartPointer : MonoBehaviour, IPointerTarget
{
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
        GameManager.Instance?.RequestStartGame();
    }
}
