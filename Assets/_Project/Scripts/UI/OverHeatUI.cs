using UnityEngine;
using UnityEngine.UI;

public class OverHeatUI : MonoBehaviour
{
    [SerializeField]
    private Image _circle;

    [SerializeField]
    private Image _cross;

    [SerializeField]
    private Color _safeColor;

    [SerializeField]
    private Color _overheatColor;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        Redraw(GunOverheatRegistry.OverheatPercentage, GunOverheatRegistry.IsOverHeat);
    }

    // Update is called once per frame
    void Update()
    {
        Redraw(GunOverheatRegistry.OverheatPercentage, GunOverheatRegistry.IsOverHeat);
    }

    private void Redraw(float percentage, bool isOverHeat)
    {
        if (_circle == null)
            return;
        _circle.fillAmount = percentage;
        SetColor(percentage);
        SetCrossImage(isOverHeat);
    }

    private void SetColor(float percentage)
    {
        _circle.color = Color.Lerp(_safeColor, _overheatColor, percentage);
    }

    private void SetCrossImage(bool isOverHeat)
    {
        _cross.enabled = isOverHeat;
    }
}
