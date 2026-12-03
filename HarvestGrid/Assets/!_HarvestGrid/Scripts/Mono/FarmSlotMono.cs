using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class FarmSlotMono : MonoBehaviour
{

    [SerializeField]
    private FarmSlot farmSlot;
    public FarmSlot FarmSlot => farmSlot;

    [SerializeField]
    private UI_SlotUpgradePanel slotUpgradePanel;

    private PlantMono plantMono;
    private Button button;

    private void Awake()
    {
        button = GetComponent<Button>();
        if (button != null)
            button.onClick.AddListener(OnSlotClicked);
    }

    private void OnDestroy()
    {
        if (button != null)
            button.onClick.RemoveListener(OnSlotClicked);
    }

    private void OnSlotClicked()
    {
        if (!GameManager.HasInstance || GameManager.Instance.CurrentPage != GamePage.Home)
            return;

        if (farmSlot == null)
            return;

        if (slotUpgradePanel == null)
            slotUpgradePanel = UIManager.Instance.slotUpgradePanel;

        if (slotUpgradePanel == null)
        {
            Debug.LogWarning("[FarmSlotMono] UI_SlotUpgradePanel not found in scene.", this);
            return;
        }

        slotUpgradePanel.Open(this);
    }

    public void CachePlantMono()
    {
        plantMono = farmSlot.plantGameObject != null
            ? farmSlot.plantGameObject.GetComponent<PlantMono>()
            : null;
    }

    public void SetFarmSlot(FarmSlot farmSlot)
    {
        this.farmSlot = farmSlot;
        int spriteIndex = farmSlot.level >= 1 ? 1 : 0;
        GetComponent<Image>().sprite = AssetManager.Instance.slotSpriteByLevels[spriteIndex];
    }


    public void SetLevel(int level)
    {
        farmSlot.level = level;

        int spriteIndex = level >= 1 ? 1 : 0;
        GetComponent<Image>().sprite = AssetManager.Instance.slotSpriteByLevels[spriteIndex];
    }
}