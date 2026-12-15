using LgTyLib.Core;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Fast, local-only decision tree for the help hint. The LLM only rewrites
/// the selected sentence; it never receives the game state.
/// </summary>
public class AIHelper : BaseSingleton<AIHelper>
{
    private sealed class GoalNeed
    {
        public string cropId;
        public int stars;
        public int missing;
    }

    private sealed class DecisionContext
    {
        public int money;
        public int emptyFarmSlots;
        public int harvestablePlants;
        public int freeCells;
        public float timeRemainingRatio = 1f;
        public bool[,] freeGrid;
        public readonly List<GoalNeed> goals = new();
        public readonly Dictionary<Resource, int> resourceShortages = new();
        public readonly Dictionary<string, int> ownedItemCopies = new();
        public readonly HashSet<string> ownedSeedCropIds = new(System.StringComparer.OrdinalIgnoreCase);
    }

    private AIRecommendation recommendation = new();
    public AIRecommendation Recommendation => recommendation;

    // Kept for the existing gameplay scene entry point.
    public void Setup() { }

    [ContextMenu("Analyse")]
    public AIRecommendation Analyse()
    {
        DecisionContext context = BuildContext();
        AIScenario best = null;
        bool sawShopItem = false;
        bool sawAffordableItem = false;
        bool sawPotentiallyUsefulItem = false;

        if (ShopManager.HasInstance && ShopManager.Instance.currentItems != null)
        {
            foreach (Item item in ShopManager.Instance.currentItems)
            {
                if (item == null) continue;
                sawShopItem = true;
                if (item.Price > context.money) continue;
                sawAffordableItem = true;

                bool fitsNow = CanPlace(context.freeGrid, item.Footprint, out int footprintCells);
                // shortcut: checks free area only; use repack simulation if false-positive hints appear.
                bool canReorganize = !fitsNow && footprintCells > 0 && context.freeCells >= footprintCells;
                if (!fitsNow && !canReorganize) continue;

                float score = ScoreItem(item, context, out string reason, out bool useful);
                sawPotentiallyUsefulItem |= useful;
                if (!useful) continue;

                if (canReorganize) score *= 0.75f;
                var candidate = new AIScenario
                {
                    action = fitsNow ? AIActionType.Buy : AIActionType.ReorganizeThenBuy,
                    buyItemId = item.Id,
                    inShop = true,
                    fits = fitsNow,
                    requiresReorganize = canReorganize,
                    score = score,
                    description = fitsNow
                        ? $"Buy {item.Name} for {item.Price} gold: {reason}"
                        : $"Reorganize your backpack, then buy {item.Name} for {item.Price} gold: {reason}"
                };

                if (best == null || candidate.score > best.score)
                    best = candidate;
            }
        }

        if (best == null)
        {
            string message = !sawShopItem ? "Wait for the shop to offer an item." :
                !sawAffordableItem ? "Save your gold; nothing in the shop is affordable yet." :
                sawPotentiallyUsefulItem ? "Reorganize your backpack to make room for a useful shop item." :
                "Wait for a shop item that helps your farm goals.";
            best = new AIScenario { action = AIActionType.Wait, description = message, score = 0f };
        }

        recommendation = new AIRecommendation
        {
            action = best.action,
            summary = best.description,
            scenario = best
        };
        return recommendation;
    }

    private static DecisionContext BuildContext()
    {
        var context = new DecisionContext();
        Inventory inventory = InventoryManager.HasInstance ? InventoryManager.Instance.Inventory : null;
        LevelSO level = GameplayPageController.HasInstance ? GameplayPageController.Instance.LevelSO : null;
        Farm farm = FarmMono.HasInstance ? FarmMono.Instance.Farm : null;
        StoringSpace storingSpace = StoringSpaceManager.HasInstance ? StoringSpaceManager.Instance.StoringSpace : null;

        context.money = inventory != null ? inventory.Money : 0;
        if (GameplayPageController.HasInstance && GameplayPageController.Instance.TimeBudget > 0f)
            context.timeRemainingRatio = Mathf.Clamp01(
                GameplayPageController.Instance.RemainingTime / GameplayPageController.Instance.TimeBudget);

        BuildStorageContext(context, storingSpace);
        BuildInventoryContext(context, inventory);
        BuildFarmContext(context, farm, inventory);
        BuildGoalContext(context, level, inventory, farm);
        return context;
    }

    private static void BuildStorageContext(DecisionContext context, StoringSpace storingSpace)
    {
        StoringCellType[,] cells = storingSpace?.Cells;
        if (cells == null) return;

        int width = cells.GetLength(0);
        int height = cells.GetLength(1);
        context.freeGrid = new bool[width, height];
        for (int x = 0; x < width; x++)
        for (int y = 0; y < height; y++)
        {
            bool free = cells[x, y] == StoringCellType.Available;
            context.freeGrid[x, y] = free;
            if (free) context.freeCells++;
        }
    }

    private static void BuildInventoryContext(DecisionContext context, Inventory inventory)
    {
        if (inventory?.Items == null) return;

        foreach (StoredObject stored in inventory.Items)
        {
            Item item = stored?.Item;
            if (item == null) continue;

            string id = item.Id ?? string.Empty;
            context.ownedItemCopies.TryGetValue(id, out int copies);
            context.ownedItemCopies[id] = copies + 1;

            if (item.Uses == null) continue;
            foreach (ItemUse use in item.Uses)
            {
                if (use is ProviceResourceUse resourceUse)
                    AddValue(context.resourceShortages, resourceUse.Resource, -resourceUse.Amount);
                else if (use is AddPlantUse addPlant && !string.IsNullOrEmpty(addPlant.PlantToAdd?.Crop?.CropID))
                    context.ownedSeedCropIds.Add(addPlant.PlantToAdd.Crop.CropID);
            }
        }
    }

    private static void BuildFarmContext(DecisionContext context, Farm farm, Inventory inventory)
    {
        if (farm?.FarmSlots == null) return;

        foreach (FarmSlot slot in farm.FarmSlots)
        {
            if (slot == null || slot.level <= 0) continue;
            Plant plant = slot.Plant;
            if (plant == null)
            {
                context.emptyFarmSlots++;
                continue;
            }

            if (!string.IsNullOrEmpty(plant.Crop?.CropID))
                context.ownedSeedCropIds.Add(plant.Crop.CropID);

            if (plant.IsFullyGrown)
                context.harvestablePlants++;
            else if (plant.NextStageRequirement != null)
                foreach (var demand in plant.NextStageRequirement)
                    AddValue(context.resourceShortages, demand.Key, demand.Value);
        }
    }

    private static void BuildGoalContext(DecisionContext context, LevelSO level, Inventory inventory, Farm farm)
    {
        if (level?.requiringCrops == null) return;

        foreach (var requirement in level.requiringCrops)
        {
            Crop required = requirement.Key;
            if (required == null) continue;

            int amount = 0;
            if (inventory?.Crops != null)
                foreach (var crop in inventory.Crops)
                    if (crop.Key != null && crop.Key.CropID == required.CropID && crop.Key.Stars >= required.Stars)
                        amount += crop.Value;

                int pending = 0;
            if (farm?.FarmSlots != null)
                foreach (FarmSlot slot in farm.FarmSlots)
                {
                    Crop planted = slot?.Plant?.Crop;
                    if (planted != null && planted.CropID == required.CropID &&
                        (required.Stars <= 2 || planted.Stars >= required.Stars))
                        pending += Mathf.Max(1, slot.Plant.AverageCropCount);
                }

            context.goals.Add(new GoalNeed
            {
                cropId = required.CropID,
                stars = required.Stars,
                missing = Mathf.Max(0, requirement.Value - amount - pending)
            });
        }
    }

    private static float ScoreItem(Item item, DecisionContext context, out string reason, out bool useful)
    {
        float score = 0f;
        bool hasSeed = false;
        bool hasHarvest = false;
        string bestReason = null;

        if (item.Uses != null)
        foreach (ItemUse use in item.Uses)
        {
            if (use is AddPlantUse add && add.PlantToAdd?.Crop != null)
            {
                hasSeed = true;
                Crop crop = add.PlantToAdd.Crop;
                if (context.ownedSeedCropIds.Contains(crop.CropID)) continue;
                int goalDeficit = 0;
                foreach (GoalNeed goal in context.goals)
                    if (goal.cropId == crop.CropID && (goal.stars <= 2 || crop.Stars >= goal.stars))
                        goalDeficit += goal.missing;

                float seedScore = goalDeficit > 0
                    ? 100f + Mathf.Min(goalDeficit, add.PlantToAdd.AverageCropCount) * 12f
                    : 22f;
                if (context.emptyFarmSlots == 0) seedScore *= 0.25f;
                score += seedScore;
                if (goalDeficit > 0)
                    bestReason = $"it grows {crop.Name}, which your level still needs";
                else if (bestReason == null)
                    bestReason = "it adds another crop to your farm";
            }
            else if (use is ProviceResourceUse resourceUse)
            {
                context.resourceShortages.TryGetValue(resourceUse.Resource, out int shortage);
                int usefulAmount = Mathf.Min(resourceUse.Amount, Mathf.Max(0, shortage));
                if (usefulAmount > 0)
                {
                    score += 58f + usefulAmount * 8f;
                    bestReason = $"it supplies {resourceUse.Resource}, which your growing plants need";
                }
            }
            else if (use is HarvestUse harvestUse)
            {
                hasHarvest = true;
                if (context.harvestablePlants > 0)
                {
                    score += 62f + Mathf.Min(context.harvestablePlants, 3) * 12f * Mathf.Max(0.25f, harvestUse.Effective);
                    bestReason = "it can harvest crops that are ready now";
                }
            }
        }

        useful = score >= 20f;
        if (score == 0f) score = 4f;

        float priceRatio = context.money > 0 ? (float)item.Price / context.money : 1f;
        score *= priceRatio > 0.7f ? 0.65f : priceRatio < 0.2f ? 1.15f : 1f;

        context.ownedItemCopies.TryGetValue(item.Id ?? string.Empty, out int copies);
        score *= Mathf.Pow(0.7f, copies);

        if (context.timeRemainingRatio < 0.2f)
        {
            if (hasHarvest) score *= 1.35f;
            if (hasSeed) score *= 0.35f;
        }

        reason = bestReason ?? "it supports your current farm";
        return score;
    }

    private static bool CanPlace(bool[,] free, Footprint footprint, out int requiredCells)
    {
        requiredCells = 1;
        if (free == null || free.GetLength(0) == 0 || free.GetLength(1) == 0)
            return false;

        bool[,] shape = footprint?.Requiring;
        if (shape == null || shape.GetLength(0) == 0 || shape.GetLength(1) == 0)
            return FindShape(free, new[,] { { true } });

        requiredCells = 0;
        foreach (bool cell in shape)
            if (cell) requiredCells++;
        if (requiredCells == 0) requiredCells = 1;

        bool[,] rotated = (bool[,])shape.Clone();
        for (int rotation = 0; rotation < 4; rotation++)
        {
            if (FindShape(free, rotated)) return true;
            rotated = Rotate(rotated);
        }
        return false;
    }

    private static bool FindShape(bool[,] free, bool[,] shape)
    {
        for (int x = 0; x <= free.GetLength(0) - shape.GetLength(0); x++)
        for (int y = 0; y <= free.GetLength(1) - shape.GetLength(1); y++)
        {
            bool fits = true;
            for (int sx = 0; sx < shape.GetLength(0) && fits; sx++)
            for (int sy = 0; sy < shape.GetLength(1); sy++)
                if (shape[sx, sy] && !free[x + sx, y + sy])
                {
                    fits = false;
                    break;
                }
            if (fits) return true;
        }
        return false;
    }

    private static bool[,] Rotate(bool[,] shape)
    {
        int width = shape.GetLength(0);
        int height = shape.GetLength(1);
        var rotated = new bool[height, width];
        for (int x = 0; x < width; x++)
            for (int y = 0; y < height; y++)
                rotated[y, width - 1 - x] = shape[x, y];
        return rotated;
    }

    private static void AddValue(Dictionary<Resource, int> values, Resource key, int amount)
    {
        values.TryGetValue(key, out int current);
        values[key] = current + amount;
    }
}
