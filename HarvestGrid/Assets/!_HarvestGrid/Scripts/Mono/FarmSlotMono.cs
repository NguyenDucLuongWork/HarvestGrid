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
        if (farmSlot != null)
            ApplyLevelSprite(farmSlot.level);
    }

    public void SetLevel(int level)
    {
        if (farmSlot != null)
            farmSlot.level = level;

        ApplyLevelSprite(level);
    }

    private void ApplyLevelSprite(int level)
    {
        if (!AssetManager.HasInstance)
            return;

        Sprite[] sprites = AssetManager.Instance.slotSpriteByLevels;
        if (sprites == null || sprites.Length == 0)
            return;

        var img = GetComponent<Image>();
        if (img == null)
            return;

        int spriteIndex = Mathf.Clamp(level >= 1 ? 1 : 0, 0, sprites.Length - 1);
        img.sprite = sprites[spriteIndex];
    }
}