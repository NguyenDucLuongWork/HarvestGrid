using System.Collections.Generic;
using LgTyLib.Core;
using UnityEngine;
using UnityEngine.UI;

public class StoringSpaceManager : BaseSingleton<StoringSpaceManager>
{
    [Header("Grid Size")]
    [SerializeField] private int width = 4;
    [SerializeField] private int height = 4;

    [SerializeField]
    private StoringSpace storingSpace;
    public StoringSpace StoringSpace => storingSpace;

    [Header("Legacy Cell Prefabs (Optional)")]
    public GameObject availableCellPrefab;
    public GameObject unavailableCellPrefab;
    public GameObject occupiedCellPrefab;

    private GridLayoutGroup gridLayoutGroup;
    private RectTransform rectTransform;
    private readonly List<GameObject> spawnedCells = new();
    public GridLayoutGroupHelper gridLayoutGroupHelper { get; private set; }

    protected override void Awake()
    {
        base.Awake();

        gridLayoutGroup = GetComponent<GridLayoutGroup>();
        rectTransform = GetComponent<RectTransform>();

        if (storingSpace == null || storingSpace.Cells == null || storingSpace.Cells.GetLength(0) == 0)
            storingSpace = new StoringSpace(width, height);

        gridLayoutGroupHelper = GetComponent<GridLayoutGroupHelper>();
        RefreshVisuals();
    }

    public bool TryGetCellUnderScreenPoint(
        Vector2 screenPosition,
        Camera eventCamera,
        out Vector2Int cell)
    {
        cell = default;

        if (rectTransform == null || gridLayoutGroup == null)
            return false;

        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                rectTransform, screenPosition, eventCamera, out Vector2 localPoint))
        {
            return false;
        }

        Rect rect = rectTransform.rect;
        float xFromLeft = localPoint.x - rect.xMin;
        float yFromBottom = localPoint.y - rect.yMin;

        float cellStepX = gridLayoutGroup.cellSize.x + gridLayoutGroup.spacing.x;
        float cellStepY = gridLayoutGroup.cellSize.y + gridLayoutGroup.spacing.y;

        int x = Mathf.FloorToInt(xFromLeft / cellStepX);
        int y = Mathf.FloorToInt(yFromBottom / cellStepY);

        int gridWidth = storingSpace.Cells.GetLength(0);
        int gridHeight = storingSpace.Cells.GetLength(1);

        if (x < 0 || y < 0 || x >= gridWidth || y >= gridHeight)
            return false;

        cell = new Vector2Int(x, y);
        return true;
    }

    public bool TryPlaceFootprint(Footprint footprint, Vector2Int bottomLeftPivot)
    {
        bool placed = storingSpace.TryAddFootprint(footprint, bottomLeftPivot);

        if (placed)
            RefreshVisuals();

        return placed;
    }

    public bool TryPlaceFootprint(ItemWithFootprintMono footprintMono, Vector2Int bottomLeftPivot)
    {
        return TryPlaceFootprint(footprintMono.Item.Footprint, bottomLeftPivot);
    }

    public void RemoveFootprint(Footprint footprint)
    {
        storingSpace.RemoveFootprint(footprint);
        RefreshVisuals();
    }

    public bool CheckIfRotatable(Footprint footprint)
    {
        return storingSpace.CheckIfRotatable(footprint);
    }

    public void RefreshVisuals()
    {
        ClearCells();

        if (storingSpace == null || gridLayoutGroup == null)
            return;

        StoringCellType[,] cells = storingSpace.Cells;
        int gridWidth = cells.GetLength(0);
        int gridHeight = cells.GetLength(1);

        gridLayoutGroup.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        gridLayoutGroup.constraintCount = gridWidth;

        for (int y = 0; y < gridHeight; y++)
        {
            for (int x = 0; x < gridWidth; x++)
            {
                GameObject prefab = GetPrefabFor(cells[x, y]);
                GameObject cell;

                if (prefab != null)
                {
                    cell = Instantiate(prefab, transform);
                }
                else
                {
                    cell = new GameObject($"Cell_{x}_{y}", typeof(RectTransform));
                    cell.transform.SetParent(transform, false);
                }

                spawnedCells.Add(cell);
            }
        }
    }

    private GameObject GetPrefabFor(StoringCellType cellType)
    {
        switch (cellType)
        {
            case StoringCellType.Occupied:
                return occupiedCellPrefab != null ? occupiedCellPrefab : availableCellPrefab;
            case StoringCellType.Unavailable:
                return unavailableCellPrefab;
            default:
                return availableCellPrefab;
        }
    }

    private void ClearCells()
    {
        for (int i = 0; i < spawnedCells.Count; i++)
        {
            if (spawnedCells[i] != null)
                Destroy(spawnedCells[i]);
        }

        spawnedCells.Clear();
    }

    public void SetData(StoringSpace storingSpace)
    {
        this.storingSpace = storingSpace;
        RefreshVisuals();
    }

    public void AutoUpdateDataAndRefreshUI()
    {
        if (InventoryManager.HasInstance && InventoryManager.Instance.Inventory != null)
            storingSpace.UpdateOccupiedDataFully(InventoryManager.Instance.Inventory.Items);
        RefreshVisuals();
    }
}
