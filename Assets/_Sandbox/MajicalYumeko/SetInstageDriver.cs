using UnityEngine;

public class SetInstageDriver : MonoBehaviour
{
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        if(GameManager.Instance == null) return;
        GameManager gm = GameManager.Instance;
        gm.RequestStartGame();
    }

    // Update is called once per frame

}
