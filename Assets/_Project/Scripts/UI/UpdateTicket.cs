using TMPro;
using UnityEngine;

public class UpdateTicket : MonoBehaviour
{
    [SerializeField]
    private TextMeshPro _ticketLabel;
    private int _upgradeticket = 0;

    private void OnEnable()
    {
        LevelSystem.OnUpgradeChoicesChanged += HandleUpgradeChoiseChanged;
        Redraw();
    }

    private void OnDisable()
    {
        LevelSystem.OnUpgradeChoicesChanged -= HandleUpgradeChoiseChanged;
        Redraw();
    }

    private void HandleUpgradeChoiseChanged(int pendingUpgradeChoices)
    {
        _upgradeticket = pendingUpgradeChoices;
        Redraw();
    }

    private void Redraw()
    {
        if (_ticketLabel == null)
        {
            Debug.Log("labelがセットされていません");
            return;
        }
        _ticketLabel.SetText($"Upgrade ticket {_upgradeticket}");
    }
}
