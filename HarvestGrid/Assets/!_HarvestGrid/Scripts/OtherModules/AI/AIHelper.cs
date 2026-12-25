using HarvestGrid.Services;
using LgTyLib.Core;
using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Local decision tree for the in-level AI Helper.
/// Priority order:
/// 1. Buy missing items: (a) required level seeds -> (b) 3 resource types -> (c) a scythe.
/// 2. Roll the shop if a prioritized item is missing from the shop, player has gold, and bag has space.
/// 3. If bag is full/fragmented and an item is needed, suggest sorting (SimulateRepack) or selling excess items.
/// 4. If setup is stable and on track, advise waiting.
/// 5. If no viable path remains and the level looks impossible, advise upgrading the farm.
/// </summary>
public class AIHelper : BaseSingleton<AIHelper>
{
    private const int DefaultTargetResourceTypes = 3;
    private const int DefaultRerollCost = 5;

    [Header("Decision Settings")]
    [SerializeField, Min(1)] private int targetResourceTypes = DefaultTargetResourceTypes;
    [SerializeField, Min(0)] private int rerollCost = DefaultRerollCost;

    private enum NeedTier
    {
        None = 0,
        Seed = 1,
        Resource = 2,
        Scythe = 3
    }

    private sealed class GoalNeed
    {
        public string cropId;
        public string cropName;
        public int stars;
        public int required;
        public int owned;
        public int pending;
        public int remainingToHarvest;
        public int missingAfterPending;
    }

    private sealed class OwnedItemRecord
    {
        public Item item;
        public StoredObject storedObject;
        public bool inHolder;
        public int sellRefund;
        public Footprint footprint;
    }

    private sealed class ItemEvaluation
    {
        public Item item;
        public NeedTier tier = NeedTier.None;
        public float score;
        public string reason;
        public int missingResourceHits;
    }

    private sealed class DecisionContext
    {
        public int money;
        public int rerollCost;
        public int targetResourceTypes;

        public int activeFarmSlots;
        public int upgradableFarmSlots;
        public int emptyFarmSlots;
        public int growingPlants;
        public int harvestablePlants;
        public int maxAchievableStar = 1;
        public float timeRemaining = float.MaxValue;
        public float timeRemainingRatio = 1f;

        public StoringCellType[,] cells;
        public bool[,] freeGrid;
        public int freeCells;

        public readonly List<GoalNeed> goals = new();
        public readonly List<OwnedItemRecord> placedItems = new();
        public readonly List<OwnedItemRecord> holderItems = new();
        public readonly List<Item> shopItems = new();
        public readonly List<Item> poolItems = new();

        public readonly HashSet<string> missingSeedCropIds = new(StringComparer.OrdinalIgnoreCase);
        public readonly HashSet<string> ownedSeedItemCropIds = new(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, int> ownedSeedCounts = new(StringComparer.OrdinalIgnoreCase);
        public readonly HashSet<Resource> ownedResources = new();
        public readonly Dictionary<Resource, int> ownedResourceCounts = new();
        public readonly Dictionary<Resource, int> farmResourceDemands = new();

        public int scytheCount;
        public bool hasAnyGoal;
        public bool hasRemainingGoal;
        public bool hasUnachievableStarGoal;

        public bool NeedsSeed => missingSeedCropIds.Count > 0;
        public bool NeedsResource => ownedResources.Count < targetResourceTypes;
        public bool NeedsScythe => scytheCount <= 0;
        public bool HasAnyPriorityNeed => NeedsSeed || NeedsResource || NeedsScythe;
    }

    private AIRecommendation recommendation = new();
    public AIRecommendation Recommendation => recommendation;

    // Kept for the existing gameplay scene entry point.
    public void Setup() { }

    [ContextMenu("Analyse")]
    public AIRecommendation Analyse()
    {
        DecisionContext context = BuildContext();
        AIScenario best = EvaluateDecisionTree(context);

        recommendation = new AIRecommendation
        {
            action = best.action,
            summary = best.description,
            scenario = best
        };
        return recommendation;
    }

    private AIScenario EvaluateDecisionTree(DecisionContext context)
    {
        // Rule 5 early check: impossible farm state (no active plots or star requirement exceeds max farm slot star output).
        if (context.hasRemainingGoal && (context.activeFarmSlots == 0 || context.hasUnachievableStarGoal))
            return BuildUpgradeFarmScenario(context, context.activeFarmSlots == 0
                ? "You have no unlocked farm slots — go Home and unlock or upgrade farm slots first."
                : "Your farm slot level cannot produce high enough star crops for this level — upgrade your farm slots at Home.");

        // Check if the player already bought a needed item and left it unplaced in the temporary holder.
        AIScenario holderScenario = EvaluateHolderItems(context);
        if (holderScenario != null)
            return holderScenario;

        // Rule 1: Item buying (1a required seeds -> 1b 3 resource types -> 1c scythe).
        ItemEvaluation bestShopNeed = FindBestShopNeed(context, out ItemEvaluation bestAffordableShopNeed);

        if (bestShopNeed != null)
        {
            bool shouldHoldGoldForMissingSeed = ShouldHoldResourcesForSeed(context, bestShopNeed);
            if (!shouldHoldGoldForMissingSeed)
            {
                AIScenario shopAction = EvaluateCandidateAcquisition(context, bestShopNeed, inShop: true);
                if (shopAction != null)
                    return shopAction;
            }
        }

        // If Rule 1a/1b/1c still has needs that aren't satisfied by the current shop (or we held gold for a missing seed),
        // evaluate Rule 2 (Roll) and Rule 3 (Reorganize / Sell excess to make room).
        if (context.HasAnyPriorityNeed)
        {
            AIScenario poolOrRollAction = EvaluateRollOrSpaceForMissingNeeds(context, bestShopNeed, bestAffordableShopNeed);
            if (poolOrRollAction != null)
                return poolOrRollAction;
        }

        // Rule 4: Setup is stable or waiting on affordable/growing progress.
        if (IsSetupStableAndViable(context, bestShopNeed))
            return BuildWaitScenario(context, bestShopNeed);

        // Rule 5: Nothing works and the level looks unfeasible -> advise upgrading the farm.
        return BuildUpgradeFarmScenario(context, BuildFailureReason(context));
    }

    private static AIScenario EvaluateHolderItems(DecisionContext context)
    {
        ItemEvaluation bestHolder = null;
        OwnedItemRecord bestRecord = null;

        foreach (OwnedItemRecord record in context.holderItems)
        {
            if (record?.item == null) continue;
            // Evaluate as if checking what priority tier this held item fills.
            ItemEvaluation eval = EvaluateItemForUnplacedCheck(record.item, context);
            if (eval.tier == NeedTier.None) continue;

            if (bestHolder == null || IsBetterNeed(eval, bestHolder))
            {
                bestHolder = eval;
                bestRecord = record;
            }
        }

        if (bestHolder == null || bestRecord == null)
            return null;

        if (CanPlaceDirectly(context.freeGrid, bestRecord.item.Footprint, out _))
        {
            return new AIScenario
            {
                action = AIActionType.ReorganizeThenBuy,
                buyItemId = bestRecord.item.Id,
                buyItem = bestRecord.item.Clone(),
                fits = true,
                requiresReorganize = false,
                score = bestHolder.score,
                description = $"Place {bestRecord.item.Name} from your bag holder into the grid so it starts working ({bestHolder.reason})."
            };
        }

        if (TrySimulateRepack(context, bestRecord.item.Footprint, out RepackResult repack))
        {
            AIScenario scenario = new AIScenario
            {
                action = AIActionType.ReorganizeThenBuy,
                buyItemId = bestRecord.item.Id,
                buyItem = bestRecord.item.Clone(),
                fits = true,
                requiresReorganize = true,
                score = bestHolder.score,
                description = $"Sort your bag to make room, then place {bestRecord.item.Name} from the holder."
            };
            PopulateRepackData(scenario, context, bestRecord.item, repack);
            return scenario;
        }

        if (TryFindExcessItemToSell(context, bestRecord.item, additionalGoldNeeded: 0, out OwnedItemRecord excess, out RepackResult afterSellRepack))
        {
            AIScenario scenario = new AIScenario
            {
                action = AIActionType.SellThenBuy,
                buyItemId = bestRecord.item.Id,
                buyItem = bestRecord.item.Clone(),
                sellItemId = excess.item.Id,
                sellStoredObject = excess.storedObject?.Clone(),
                fits = true,
                requiresReorganize = afterSellRepack != null,
                score = bestHolder.score,
                description = $"Your bag is full — sell extra {excess.item.Name} to make room for {bestRecord.item.Name} in your holder."
            };
            if (afterSellRepack != null)
                PopulateRepackData(scenario, context, bestRecord.item, afterSellRepack, excess);
            return scenario;
        }

        return null;
    }

    private static AIScenario EvaluateCandidateAcquisition(DecisionContext context, ItemEvaluation candidate, bool inShop)
    {
        Item item = candidate.item;
        if (item == null) return null;

        bool canAfford = item.Price <= context.money;
        bool fitsNow = CanPlaceDirectly(context.freeGrid, item.Footprint, out _);

        // 1. Direct Buy (Rule 1)
        if (canAfford && fitsNow)
        {
            return new AIScenario
            {
                action = AIActionType.Buy,
                buyItemId = item.Id,
                buyItem = item.Clone(),
                inShop = inShop,
                fits = true,
                moneyBefore = context.money,
                moneyAfter = context.money - item.Price,
                score = candidate.score,
                description = $"Buy {item.Name} for {item.Price} gold: {candidate.reason}."
            };
        }

        // 3a. Fits after sorting / reorganizing (Rule 3)
        if (canAfford && TrySimulateRepack(context, item.Footprint, out RepackResult repack))
        {
            AIScenario scenario = new AIScenario
            {
                action = AIActionType.ReorganizeThenBuy,
                buyItemId = item.Id,
                buyItem = item.Clone(),
                inShop = inShop,
                fits = true,
                requiresReorganize = true,
                moneyBefore = context.money,
                moneyAfter = context.money - item.Price,
                score = candidate.score * 0.9f,
                description = $"Your bag has scattered space — sort/reorganize it, then buy {item.Name} for {item.Price} gold ({candidate.reason})."
            };
            PopulateRepackData(scenario, context, item, repack);
            return scenario;
        }

        // 3b. Bag full or slightly short on gold -> sell an excess/redundant item (Rule 3)
        int goldNeeded = Mathf.Max(0, item.Price - context.money);
        if (TryFindExcessItemToSell(context, item, goldNeeded, out OwnedItemRecord excess, out RepackResult afterSellRepack))
        {
            AIScenario scenario = new AIScenario
            {
                action = AIActionType.SellThenBuy,
                buyItemId = item.Id,
                buyItem = item.Clone(),
                sellItemId = excess.item.Id,
                sellStoredObject = excess.storedObject?.Clone(),
                inShop = inShop,
                fits = true,
                requiresReorganize = afterSellRepack != null,
                moneyBefore = context.money,
                moneyAfter = context.money + excess.sellRefund - item.Price,
                score = candidate.score * 0.8f,
                description = goldNeeded > 0
                    ? $"Sell extra {excess.item.Name} (+{excess.sellRefund} gold) so you can afford and fit {item.Name}."
                    : $"Your bag is full — sell extra {excess.item.Name} to make room for {item.Name} ({candidate.reason})."
            };
            if (afterSellRepack != null)
                PopulateRepackData(scenario, context, item, afterSellRepack, excess);
            return scenario;
        }

        return null;
    }

    private static AIScenario EvaluateRollOrSpaceForMissingNeeds(
        DecisionContext context,
        ItemEvaluation bestShopNeed,
        ItemEvaluation bestAffordableShopNeed)
    {
        // Determine the highest-priority tier currently missing.
        NeedTier topMissingTier = GetHighestMissingTier(context);
        List<ItemEvaluation> matchingPoolTargets = FindMissingPoolTargets(context, topMissingTier);

        // If nothing in the pool even exists for the top tier (e.g. level pool has no item for a tier), check any missing tier.
        if (matchingPoolTargets.Count == 0)
            matchingPoolTargets = FindMissingPoolTargets(context, NeedTier.None);

        // Case 1: The prioritized item IS in the shop, but we couldn't buy/fit/sell for it.
        if (bestShopNeed != null && (int)bestShopNeed.tier <= (int)topMissingTier)
        {
            // Can't afford it yet, check if we can earn gold by waiting on existing farm production.
            if (bestShopNeed.item.Price > context.money)
            {
                if (CanEarnGoldOnFarm(context))
                {
                    return new AIScenario
                    {
                        action = AIActionType.Wait,
                        buyItemId = bestShopNeed.item.Id,
                        buyItem = bestShopNeed.item.Clone(),
                        inShop = true,
                        score = 10f,
                        description = $"Wait to harvest and earn {bestShopNeed.item.Price} gold for {bestShopNeed.item.Name}."
                    };
                }

                // If player can't afford the shop item and can't earn gold, fall through to Rule 5.
                return null;
            }

            // Affordable in shop, didn't fit directly, repack failed, and no excess item to sell -> bag truly maxed out!
            return null;
        }

        // Case 2: Prioritized item is NOT in the shop -> check Rule 2 (Roll) vs Rule 3 (Make Space).
        if (matchingPoolTargets.Count == 0)
            return null;

        ItemEvaluation primaryTarget = matchingPoolTargets[0];
        bool anyPoolTargetFitsDirectly = false;
        bool anyPoolTargetFitsAfterSort = false;
        ItemEvaluation bestFittableTarget = null;
        RepackResult bestFittableRepack = null;
        int cheapestTargetPrice = int.MaxValue;

        foreach (ItemEvaluation target in matchingPoolTargets)
        {
            cheapestTargetPrice = Mathf.Min(cheapestTargetPrice, target.item.Price);
            if (CanPlaceDirectly(context.freeGrid, target.item.Footprint, out _))
            {
                anyPoolTargetFitsDirectly = true;
                if (bestFittableTarget == null)
                    bestFittableTarget = target;
            }
            else if (!anyPoolTargetFitsAfterSort && TrySimulateRepack(context, target.item.Footprint, out RepackResult repack))
            {
                anyPoolTargetFitsAfterSort = true;
                if (bestFittableTarget == null)
                {
                    bestFittableTarget = target;
                    bestFittableRepack = repack;
                }
            }
        }

        if (cheapestTargetPrice == int.MaxValue)
            cheapestTargetPrice = 1;

        int holderRefund = CalculateHolderRefund(context);
        int effectiveMoneyAfterRoll = context.money + holderRefund - context.rerollCost;
        bool canAffordRoll = context.money + holderRefund >= context.rerollCost;
        bool canAffordRollAndBuy = effectiveMoneyAfterRoll >= cheapestTargetPrice;

        // Rule 2: Priority item missing from shop + enough money + bag has direct space.
        if (anyPoolTargetFitsDirectly && canAffordRoll)
        {
            if (canAffordRollAndBuy || CanEarnGoldOnFarm(context))
            {
                var rollScenario = new AIScenario
                {
                    action = AIActionType.RollShop,
                    inShop = false,
                    fits = true,
                    moneyBefore = context.money,
                    moneyAfter = context.money - context.rerollCost,
                    score = primaryTarget.score * 0.85f,
                    description = $"Roll the shop ({context.rerollCost} gold) to find {DescribeMissingNeed(context, topMissingTier)}."
                };
                foreach (ItemEvaluation target in matchingPoolTargets)
                    rollScenario.rollTargets.Add(target.item.Clone());
                return rollScenario;
            }
        }

        // Rule 3: Bag is full/fragmented while needing a missing item -> reorganize if SimulateRepack fits, else sell excess.
        if (!anyPoolTargetFitsDirectly)
        {
            if (anyPoolTargetFitsAfterSort && bestFittableTarget != null && canAffordRoll)
            {
                AIScenario sortBeforeRoll = new AIScenario
                {
                    action = AIActionType.ReorganizeThenBuy,
                    buyItemId = bestFittableTarget.item.Id,
                    buyItem = bestFittableTarget.item.Clone(),
                    inShop = false,
                    fits = true,
                    requiresReorganize = true,
                    score = bestFittableTarget.score * 0.75f,
                    description = $"Your bag is crowded — sort/reorganize it to open space, then roll the shop for {DescribeMissingNeed(context, topMissingTier)}."
                };
                PopulateRepackData(sortBeforeRoll, context, bestFittableTarget.item, bestFittableRepack);
                return sortBeforeRoll;
            }

            int goldNeededForRoll = Mathf.Max(0, context.rerollCost + cheapestTargetPrice - (context.money + holderRefund));
            if (TryFindExcessItemToSell(context, primaryTarget.item, goldNeededForRoll, out OwnedItemRecord excess, out RepackResult afterSellRepack))
            {
                AIScenario sellForSpace = new AIScenario
                {
                    action = AIActionType.SellThenBuy,
                    buyItemId = primaryTarget.item.Id,
                    buyItem = primaryTarget.item.Clone(),
                    sellItemId = excess.item.Id,
                    sellStoredObject = excess.storedObject?.Clone(),
                    inShop = false,
                    fits = true,
                    requiresReorganize = afterSellRepack != null,
                    score = primaryTarget.score * 0.7f,
                    description = $"Your bag is full — sell extra {excess.item.Name} (+{excess.sellRefund} gold) to free space for {DescribeMissingNeed(context, topMissingTier)}."
                };
                if (afterSellRepack != null)
                    PopulateRepackData(sellForSpace, context, primaryTarget.item, afterSellRepack, excess);
                return sellForSpace;
            }
        }

        // If a lower-priority shop item (1b/1c) is affordable and fits, and we can't roll for 1a right now, still consider buying it if safe.
        if (bestAffordableShopNeed != null)
        {
            AIScenario fallbackBuy = EvaluateCandidateAcquisition(context, bestAffordableShopNeed, inShop: true);
            if (fallbackBuy != null)
                return fallbackBuy;
        }

        // If we simply don't have enough gold to roll yet, check if the farm can generate income while waiting.
        if (!canAffordRoll && CanEarnGoldOnFarm(context))
        {
            return new AIScenario
            {
                action = AIActionType.Wait,
                score = 8f,
                description = $"Wait and harvest crops to save {context.rerollCost} gold for a shop roll."
            };
        }

        return null;
    }

    private static bool ShouldHoldResourcesForSeed(DecisionContext context, ItemEvaluation bestShopNeed)
    {
        if (bestShopNeed.tier == NeedTier.Seed)
            return false;

        // If we still need a required seed AND currently have neither any seed item nor growing crops to sustain us,
        // avoid spending gold/space on secondary items if that would stop us from rolling for a seed right now.
        if (!context.NeedsSeed)
            return false;

        bool hasAnyProduction = context.ownedSeedItemCropIds.Count > 0 || context.growingPlants > 0 || context.harvestablePlants > 0;
        if (hasAnyProduction)
            return false;

        bool hasMissingSeedInPool = FindMissingPoolTargets(context, NeedTier.Seed).Count > 0;
        if (!hasMissingSeedInPool)
            return false;

        int remainingAfterBuy = context.money - bestShopNeed.item.Price;
        return context.money >= context.rerollCost && remainingAfterBuy < context.rerollCost + 1;
    }

    private static bool IsSetupStableAndViable(DecisionContext context, ItemEvaluation bestShopNeed)
    {
        if (context.activeFarmSlots <= 0 || context.hasUnachievableStarGoal)
            return false;

        // If all 1a, 1b, 1c core pillars are satisfied -> setup is stable!
        if (!context.HasAnyPriorityNeed)
        {
            // Check severe capacity/time deadlock: still need crops, no empty farm slots, and no plants working toward goal.
            if (context.hasRemainingGoal && context.emptyFarmSlots == 0 && context.growingPlants == 0 && context.harvestablePlants == 0)
                return false;

            if (IsTimeImpossible(context))
                return false;

            return true;
        }

        // Even if something is still missing, if the player is actively progressing on the farm and isn't locked,
        // wait only when they didn't fail a bag-full / no-income check.
        if (bestShopNeed != null && bestShopNeed.item.Price > context.money && CanEarnGoldOnFarm(context))
            return true;

        return false;
    }

    private static bool IsTimeImpossible(DecisionContext context)
    {
        if (!context.hasRemainingGoal)
            return false;

        // If time is almost out (< 10s or < 8% budget) and we still need unplanted crops, current farm capacity isn't enough.
        int totalMissingAfterPending = 0;
        foreach (GoalNeed goal in context.goals)
            totalMissingAfterPending += goal.missingAfterPending;

        if (totalMissingAfterPending > 0 && context.timeRemaining < 10f && context.timeRemainingRatio < 0.08f)
            return true;

        return false;
    }

    private static AIScenario BuildWaitScenario(DecisionContext context, ItemEvaluation bestShopNeed)
    {
        string message;
        if (!context.HasAnyPriorityNeed)
        {
            message = context.harvestablePlants > 0
                ? "Your setup is solid — harvest ready crops and let your items keep working."
                : "Your seeds, resources, and scythe are ready — wait for your crops to grow.";
        }
        else if (bestShopNeed != null && bestShopNeed.item.Price > context.money)
        {
            message = $"Save gold from your farm to buy {bestShopNeed.item.Name} ({bestShopNeed.item.Price} gold).";
        }
        else
        {
            message = "Keep farming and wait for your crops to finish growing.";
        }

        return new AIScenario
        {
            action = AIActionType.Wait,
            score = 1f,
            description = message
        };
    }

    private static AIScenario BuildUpgradeFarmScenario(DecisionContext context, string reason)
    {
        return new AIScenario
        {
            action = AIActionType.BuyFarmSlot,
            score = 0.5f,
            description = reason
        };
    }

    private static string BuildFailureReason(DecisionContext context)
    {
        if (context.activeFarmSlots == 0)
            return "You have no unlocked farm slots — return Home to unlock or upgrade your farm.";

        if (context.hasUnachievableStarGoal)
            return "This level needs higher-star crops than your current farm slots can yield — upgrade your farm slots at Home.";

        if (IsTimeImpossible(context))
            return "Time is nearly up with too few farm slots — consider upgrading your farm slots at Home for faster harvests.";

        if (context.HasAnyPriorityNeed && context.freeCells < 4)
            return "Your bag is packed with essential items and cannot fit what you still need — upgrade your farm at Home to clear this level with fewer items.";

        return "You do not have enough gold or capacity to recover this run — consider upgrading your farm slots at Home.";
    }

    // ------------------------------------------------------------------
    // Evaluation helpers
    // ------------------------------------------------------------------

    private static NeedTier GetHighestMissingTier(DecisionContext context)
    {
        if (context.NeedsSeed) return NeedTier.Seed;
        if (context.NeedsResource) return NeedTier.Resource;
        if (context.NeedsScythe) return NeedTier.Scythe;
        return NeedTier.None;
    }

    private static string DescribeMissingNeed(DecisionContext context, NeedTier tier)
    {
        switch (tier)
        {
            case NeedTier.Seed:
                foreach (GoalNeed goal in context.goals)
                    if (context.missingSeedCropIds.Contains(goal.cropId))
                        return $"{goal.cropName} seed";
                return "a needed seed";
            case NeedTier.Resource:
                return "a missing resource item";
            case NeedTier.Scythe:
                return "a Scythe";
            default:
                return "a useful item";
        }
    }

    private static ItemEvaluation FindBestShopNeed(DecisionContext context, out ItemEvaluation bestAffordable)
    {
        ItemEvaluation bestAny = null;
        bestAffordable = null;

        foreach (Item item in context.shopItems)
        {
            if (item == null) continue;
            ItemEvaluation eval = EvaluateShopOrPoolItem(item, context);
            if (eval.tier == NeedTier.None) continue;

            if (bestAny == null || IsBetterNeed(eval, bestAny))
                bestAny = eval;

            if (item.Price <= context.money && (bestAffordable == null || IsBetterNeed(eval, bestAffordable)))
                bestAffordable = eval;
        }

        return bestAny;
    }

    private static List<ItemEvaluation> FindMissingPoolTargets(DecisionContext context, NeedTier filterTier)
    {
        var results = new List<ItemEvaluation>();
        foreach (Item item in context.poolItems)
        {
            if (item == null) continue;
            ItemEvaluation eval = EvaluateShopOrPoolItem(item, context);
            if (eval.tier == NeedTier.None) continue;
            if (filterTier != NeedTier.None && eval.tier != filterTier) continue;
            results.Add(eval);
        }

        results.Sort((a, b) => IsBetterNeed(a, b) ? -1 : IsBetterNeed(b, a) ? 1 : 0);
        return results;
    }

    private static bool IsBetterNeed(ItemEvaluation candidate, ItemEvaluation current)
    {
        if (candidate.tier != current.tier)
            return (int)candidate.tier < (int)current.tier;
        return candidate.score > current.score;
    }

    private static ItemEvaluation EvaluateShopOrPoolItem(Item item, DecisionContext context)
    {
        var eval = new ItemEvaluation { item = item };
        if (item?.Uses == null) return eval;

        bool matchesSeed = false;
        int seedDeficit = 0;
        string seedCropName = null;

        int newResourceCount = 0;
        int demandedNewResourceCount = 0;
        Resource firstNewResource = default;

        bool hasHarvest = false;
        float harvestPower = 0f;

        var seenNewResources = new HashSet<Resource>();

        foreach (ItemUse use in item.Uses)
        {
            if (use is AddPlantUse add && add.PlantToAdd?.Crop != null)
            {
                string cropId = add.PlantToAdd.Crop.CropID;
                if (!string.IsNullOrEmpty(cropId) && context.missingSeedCropIds.Contains(cropId))
                {
                    matchesSeed = true;
                    seedCropName = add.PlantToAdd.Crop.Name;
                    foreach (GoalNeed goal in context.goals)
                        if (string.Equals(goal.cropId, cropId, StringComparison.OrdinalIgnoreCase))
                            seedDeficit += goal.missingAfterPending;
                }
            }
            else if (use is ProviceResourceUse resUse && context.NeedsResource)
            {
                if (!context.ownedResources.Contains(resUse.Resource) && seenNewResources.Add(resUse.Resource))
                {
                    if (newResourceCount == 0)
                        firstNewResource = resUse.Resource;
                    newResourceCount++;
                    if (context.farmResourceDemands.TryGetValue(resUse.Resource, out int demand) && demand > 0)
                        demandedNewResourceCount++;
                }
            }
            else if (use is HarvestUse harvestUse && context.NeedsScythe)
            {
                hasHarvest = true;
                harvestPower = Mathf.Max(harvestPower, harvestUse.Effective);
            }
        }

        if (matchesSeed)
        {
            eval.tier = NeedTier.Seed;
            eval.score = 300f + Mathf.Min(seedDeficit, 10) * 8f - item.Price * 0.5f;
            eval.reason = $"you still need {seedCropName} for the level goal";
        }
        else if (newResourceCount > 0)
        {
            eval.tier = NeedTier.Resource;
            eval.missingResourceHits = newResourceCount;
            eval.score = 200f + newResourceCount * 25f + demandedNewResourceCount * 15f - item.Price * 0.5f;
            eval.reason = newResourceCount > 1
                ? $"it covers {newResourceCount} missing resource types"
                : $"it supplies {firstNewResource}, which you don't have yet";
        }
        else if (hasHarvest)
        {
            eval.tier = NeedTier.Scythe;
            eval.score = 100f + harvestPower * 12f + (context.harvestablePlants > 0 ? 30f : 0f) - item.Price * 0.5f;
            eval.reason = context.harvestablePlants > 0
                ? "you need a scythe to harvest ready crops"
                : "you don't have a scythe yet for harvesting";
        }

        return eval;
    }

    private static ItemEvaluation EvaluateItemForUnplacedCheck(Item item, DecisionContext context)
    {
        // Temporarily build a view excluding this item's own contribution?
        // Instead, check directly if this item satisfies any active level seed need, resource supply, or scythe need
        // where we don't have another placed copy covering it.
        var eval = new ItemEvaluation { item = item };
        if (item?.Uses == null) return eval;

        var placedSeeds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var placedResources = new HashSet<Resource>();
        bool placedHasScythe = false;

        foreach (OwnedItemRecord placed in context.placedItems)
        {
            if (placed.item?.Uses == null) continue;
            foreach (ItemUse use in placed.item.Uses)
            {
                if (use is AddPlantUse add && !string.IsNullOrEmpty(add.PlantToAdd?.Crop?.CropID))
                    placedSeeds.Add(add.PlantToAdd.Crop.CropID);
                else if (use is ProviceResourceUse res)
                    placedResources.Add(res.Resource);
                else if (use is HarvestUse)
                    placedHasScythe = true;
            }
        }

        foreach (ItemUse use in item.Uses)
        {
            if (use is AddPlantUse add && !string.IsNullOrEmpty(add.PlantToAdd?.Crop?.CropID))
            {
                string cropId = add.PlantToAdd.Crop.CropID;
                foreach (GoalNeed g in context.goals)
                {
                    if (g.missingAfterPending > 0 && string.Equals(g.cropId, cropId, StringComparison.OrdinalIgnoreCase) && !placedSeeds.Contains(cropId))
                    {
                        eval.tier = NeedTier.Seed;
                        eval.score = 300f;
                        eval.reason = $"it plants {add.PlantToAdd.Crop.Name}";
                        return eval;
                    }
                }
            }
            else if (use is ProviceResourceUse res && placedResources.Count < context.targetResourceTypes && !placedResources.Contains(res.Resource))
            {
                eval.tier = NeedTier.Resource;
                eval.score = 200f;
                eval.reason = $"it supplies {res.Resource}";
            }
            else if (use is HarvestUse && !placedHasScythe && eval.tier == NeedTier.None)
            {
                eval.tier = NeedTier.Scythe;
                eval.score = 100f;
                eval.reason = "it harvests grown crops";
            }
        }

        return eval;
    }

    private static bool CanEarnGoldOnFarm(DecisionContext context)
    {
        // Can earn gold if there are harvestable crops + a scythe, OR growing plants + a scythe (or money to buy a cheap scythe later),
        // OR seeds planted/owned that can produce crops.
        if (context.harvestablePlants > 0 && context.scytheCount > 0)
            return true;

        if (context.growingPlants > 0 && context.scytheCount > 0)
            return true;

        return false;
    }

    private static int CalculateHolderRefund(DecisionContext context)
    {
        int refund = 0;
        foreach (OwnedItemRecord record in context.holderItems)
            refund += record.sellRefund;
        return refund;
    }

    // ------------------------------------------------------------------
    // Repack & Excess Selling Simulation
    // ------------------------------------------------------------------

    private static bool TrySimulateRepack(DecisionContext context, Footprint candidateFootprint, out RepackResult repack)
    {
        repack = null;
        if (context.cells == null || candidateFootprint == null)
            return false;

        var footprints = new List<Footprint>(context.placedItems.Count + 1);
        foreach (OwnedItemRecord placed in context.placedItems)
            footprints.Add(placed.footprint);
        footprints.Add(candidateFootprint);

        repack = InventorySortService.SimulateRepack(footprints, context.cells);
        if (repack != null)
            repack.FocusIndex = footprints.Count - 1;
        return repack != null && repack.Success;
    }

    private static bool TryFindExcessItemToSell(
        DecisionContext context,
        Item targetItem,
        int additionalGoldNeeded,
        out OwnedItemRecord bestExcess,
        out RepackResult bestRepackAfterSell)
    {
        bestExcess = null;
        bestRepackAfterSell = null;

        if (targetItem == null || context.placedItems.Count == 0)
            return false;

        float bestExcessPenalty = float.MaxValue;

        for (int i = 0; i < context.placedItems.Count; i++)
        {
            OwnedItemRecord candidateSell = context.placedItems[i];
            if (candidateSell?.item == null) continue;
            if (candidateSell.sellRefund < additionalGoldNeeded) continue;

            if (!IsItemExcessOrLowerPriority(candidateSell, targetItem, context, out float keepImportance))
                continue;

            // Check if removing candidateSell allows targetItem to fit directly or via SimulateRepack.
            var remainingFootprints = new List<Footprint>(context.placedItems.Count);
            for (int j = 0; j < context.placedItems.Count; j++)
            {
                if (j == i) continue;
                remainingFootprints.Add(context.placedItems[j].footprint);
            }
            remainingFootprints.Add(targetItem.Footprint);

            RepackResult repack = context.cells != null
                ? InventorySortService.SimulateRepack(remainingFootprints, context.cells)
                : null;

            if (repack == null || !repack.Success)
                continue;

            repack.FocusIndex = remainingFootprints.Count - 1;

            if (keepImportance < bestExcessPenalty)
            {
                bestExcessPenalty = keepImportance;
                bestExcess = candidateSell;
                bestRepackAfterSell = repack;
            }
        }

        return bestExcess != null;
    }

    private static bool IsItemExcessOrLowerPriority(
        OwnedItemRecord owned,
        Item targetItem,
        DecisionContext context,
        out float keepImportance)
    {
        keepImportance = 100f;
        if (owned.item?.Uses == null || owned.item.Uses.Count == 0)
        {
            keepImportance = 0f;
            return true;
        }

        bool isDuplicate = true;
        bool isUnneededSeed = true;
        bool hasAnyGoalSeed = false;

        foreach (ItemUse use in owned.item.Uses)
        {
            if (use is AddPlantUse add && add.PlantToAdd?.Crop != null)
            {
                string cropId = add.PlantToAdd.Crop.CropID;
                bool neededByGoal = false;
                foreach (GoalNeed goal in context.goals)
                {
                    if (string.Equals(goal.cropId, cropId, StringComparison.OrdinalIgnoreCase) && goal.remainingToHarvest > 0)
                    {
                        neededByGoal = true;
                        hasAnyGoalSeed = true;
                        break;
                    }
                }

                if (neededByGoal)
                    isUnneededSeed = false;

                context.ownedSeedCounts.TryGetValue(cropId ?? string.Empty, out int copies);
                if (neededByGoal && copies <= 1)
                    isDuplicate = false;
            }
            else if (use is ProviceResourceUse res)
            {
                isUnneededSeed = false;
                context.ownedResourceCounts.TryGetValue(res.Resource, out int copies);
                if (copies <= 1)
                    isDuplicate = false;
            }
            else if (use is HarvestUse)
            {
                isUnneededSeed = false;
                if (context.scytheCount <= 1)
                    isDuplicate = false;
            }
        }

        if (isUnneededSeed && !hasAnyGoalSeed)
        {
            keepImportance = 1f;
            return true;
        }

        if (isDuplicate)
        {
            keepImportance = 5f;
            return true;
        }

        // Only allow sacrificing a non-duplicate item if we desperately need a Tier 1a required seed
        // and the owned item is NOT a required seed itself.
        ItemEvaluation targetEval = EvaluateShopOrPoolItem(targetItem, context);
        if (targetEval.tier == NeedTier.Seed && !hasAnyGoalSeed)
        {
            keepImportance = 50f;
            return true;
        }

        return false;
    }

    private static void PopulateRepackData(
        AIScenario scenario,
        DecisionContext context,
        Item targetItem,
        RepackResult repack,
        OwnedItemRecord soldRecord = null)
    {
        if (scenario == null || repack == null)
            return;

        RepackPlacement focusPlacement = repack.Find(repack.FocusIndex);
        if (focusPlacement != null)
        {
            scenario.placementPivot = focusPlacement.Pivot;
            scenario.placementRotations = focusPlacement.Rotation;
            scenario.placementFootprint = focusPlacement.FinalFootprint?.Clone();
            if (targetItem != null)
                scenario.placedBuyObject = new StoredObject(targetItem.Clone(), focusPlacement.Rotation, focusPlacement.Pivot);
        }

        var remainingRecords = new List<OwnedItemRecord>(context.placedItems.Count);
        foreach (OwnedItemRecord rec in context.placedItems)
        {
            if (soldRecord != null && ReferenceEquals(rec, soldRecord))
                continue;
            remainingRecords.Add(rec);
        }

        int moved = 0;
        foreach (RepackPlacement p in repack.Placements)
        {
            if (p.Index == repack.FocusIndex || p.Index < 0 || p.Index >= remainingRecords.Count)
                continue;

            OwnedItemRecord original = remainingRecords[p.Index];
            Vector2Int oldPivot = original.storedObject != null ? original.storedObject.Pivot : Vector2Int.zero;
            int oldRot = original.storedObject != null ? original.storedObject.Rotated : 0;

            var move = new AIRepackMove
            {
                item = original.item?.Clone(),
                wasPlaced = original.storedObject != null,
                oldPivot = oldPivot,
                oldRotation = oldRot,
                newPivot = p.Pivot,
                newRotation = p.Rotation,
                newFootprint = p.FinalFootprint?.Clone()
            };
            scenario.repackMoves.Add(move);
            if (move.Moved)
                moved++;
        }

        scenario.itemsMoved = moved;
    }

    // ------------------------------------------------------------------
    // Context Building
    // ------------------------------------------------------------------

    private DecisionContext BuildContext()
    {
        var context = new DecisionContext
        {
            rerollCost = Mathf.Max(0, rerollCost),
            targetResourceTypes = Mathf.Max(1, targetResourceTypes)
        };

        Inventory inventory = InventoryManager.HasInstance ? InventoryManager.Instance.Inventory : null;
        InventoryViewSO inventorySO = InventoryManager.HasInstance ? InventoryManager.Instance.SO : null;
        LevelSO level = GameplayPageController.HasInstance ? GameplayPageController.Instance.LevelSO : null;
        Farm farm = FarmMono.HasInstance ? FarmMono.Instance.Farm : null;
        StoringSpace storingSpace = StoringSpaceManager.HasInstance ? StoringSpaceManager.Instance.StoringSpace : null;

        context.money = inventory != null ? inventory.Money : (inventorySO?.Data?.Money ?? 0);

        if (GameplayPageController.HasInstance)
        {
            context.timeRemaining = Mathf.Max(0f, GameplayPageController.Instance.RemainingTime);
            if (GameplayPageController.Instance.TimeBudget > 0f)
                context.timeRemainingRatio = Mathf.Clamp01(context.timeRemaining / GameplayPageController.Instance.TimeBudget);
        }

        BuildStorageContext(context, storingSpace);
        BuildInventoryContext(context, inventory, inventorySO);
        BuildFarmContext(context, farm);
        BuildGoalContext(context, level, inventory, farm);
        BuildShopAndPoolContext(context, level, inventorySO);

        return context;
    }

    private static void BuildStorageContext(DecisionContext context, StoringSpace storingSpace)
    {
        StoringCellType[,] cells = storingSpace?.Cells;
        if (cells == null) return;

        context.cells = cells;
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

    private static void BuildInventoryContext(DecisionContext context, Inventory inventory, InventoryViewSO inventorySO)
    {
        if (inventory?.Items != null)
        {
            foreach (StoredObject stored in inventory.Items)
            {
                Item item = stored?.Item;
                if (item == null) continue;

                var record = new OwnedItemRecord
                {
                    item = item,
                    storedObject = stored,
                    inHolder = false,
                    sellRefund = Mathf.Max(0, item.Price / 2),
                    footprint = item.Footprint
                };
                context.placedItems.Add(record);
                RegisterOwnedItemCapabilities(context, item);
            }
        }

        if (inventorySO?.Data?.BagItems != null)
        {
            foreach (InventoryItemData bagData in inventorySO.Data.BagItems)
            {
                Item item = bagData?.Item;
                if (item == null) continue;

                var record = new OwnedItemRecord
                {
                    item = item,
                    storedObject = bagData.StoredObject,
                    inHolder = true,
                    sellRefund = Mathf.Max(0, bagData.ResolvedPrice / 2),
                    footprint = bagData.ResolvedFootprint
                };
                context.holderItems.Add(record);
                RegisterOwnedItemCapabilities(context, item);
            }
        }
    }

    private static void RegisterOwnedItemCapabilities(DecisionContext context, Item item)
    {
        if (item?.Uses == null) return;

        var itemSeeds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var itemResources = new HashSet<Resource>();
        bool itemHasHarvest = false;

        foreach (ItemUse use in item.Uses)
        {
            if (use is AddPlantUse add && !string.IsNullOrEmpty(add.PlantToAdd?.Crop?.CropID))
            {
                string cropId = add.PlantToAdd.Crop.CropID;
                context.ownedSeedItemCropIds.Add(cropId);
                if (itemSeeds.Add(cropId))
                {
                    context.ownedSeedCounts.TryGetValue(cropId, out int count);
                    context.ownedSeedCounts[cropId] = count + 1;
                }
            }
            else if (use is ProviceResourceUse res)
            {
                context.ownedResources.Add(res.Resource);
                if (itemResources.Add(res.Resource))
                {
                    context.ownedResourceCounts.TryGetValue(res.Resource, out int count);
                    context.ownedResourceCounts[res.Resource] = count + 1;
                }
            }
            else if (use is HarvestUse)
            {
                itemHasHarvest = true;
            }
        }

        if (itemHasHarvest)
            context.scytheCount++;
    }

    private static void BuildFarmContext(DecisionContext context, Farm farm)
    {
        if (farm?.FarmSlots == null) return;

        float maxEfficiency = 0f;

        foreach (FarmSlot slot in farm.FarmSlots)
        {
            if (slot == null) continue;
            if (slot.level <= 0) continue;

            context.activeFarmSlots++;
            if (slot.level < 5)
                context.upgradableFarmSlots++;

            maxEfficiency = Mathf.Max(maxEfficiency, slot.GetEfficiencyMultiplier());

            Plant plant = slot.Plant;
            if (plant == null)
            {
                context.emptyFarmSlots++;
                continue;
            }

            if (plant.IsFullyGrown)
            {
                context.harvestablePlants++;
            }
            else
            {
                context.growingPlants++;
                if (plant.NextStageRequirement != null)
                {
                    foreach (var demand in plant.NextStageRequirement)
                    {
                        context.farmResourceDemands.TryGetValue(demand.Key, out int current);
                        context.farmResourceDemands[demand.Key] = current + Mathf.Max(0, demand.Value);
                    }
                }
            }
        }

        if (context.activeFarmSlots > 0)
        {
            int baseStar = Mathf.Clamp(Mathf.FloorToInt(maxEfficiency * 2f), 1, 5);
            context.maxAchievableStar = baseStar < 5 ? baseStar + 1 : 5;
        }
        else
        {
            context.maxAchievableStar = 0;
        }
    }

    private static void BuildGoalContext(DecisionContext context, LevelSO level, Inventory inventory, Farm farm)
    {
        if (level?.requiringCrops == null) return;

        foreach (var requirement in level.requiringCrops)
        {
            Crop required = requirement.Key;
            if (required == null || requirement.Value <= 0) continue;

            context.hasAnyGoal = true;

            int owned = 0;
            if (inventory?.Crops != null)
                foreach (var crop in inventory.Crops)
                    if (crop.Key != null &&
                        string.Equals(crop.Key.CropID, required.CropID, StringComparison.OrdinalIgnoreCase) &&
                        crop.Key.Stars >= required.Stars)
                    {
                        owned += crop.Value;
                    }

            int pending = 0;
            if (farm?.FarmSlots != null)
                foreach (FarmSlot slot in farm.FarmSlots)
                {
                    Crop planted = slot?.Plant?.Crop;
                    if (planted != null &&
                        string.Equals(planted.CropID, required.CropID, StringComparison.OrdinalIgnoreCase) &&
                        (required.Stars <= 2 || planted.Stars >= required.Stars))
                    {
                        pending += Mathf.Max(1, slot.Plant.AverageCropCount);
                    }
                }

            int remainingToHarvest = Mathf.Max(0, requirement.Value - owned);
            int missingAfterPending = Mathf.Max(0, requirement.Value - owned - pending);

            if (remainingToHarvest > 0)
            {
                context.hasRemainingGoal = true;
                if (context.activeFarmSlots == 0 || context.maxAchievableStar < required.Stars)
                    context.hasUnachievableStarGoal = true;
            }

            if (missingAfterPending > 0 && !context.ownedSeedItemCropIds.Contains(required.CropID))
                context.missingSeedCropIds.Add(required.CropID);

            context.goals.Add(new GoalNeed
            {
                cropId = required.CropID,
                cropName = string.IsNullOrEmpty(required.Name) ? required.CropID : required.Name,
                stars = required.Stars,
                required = requirement.Value,
                owned = owned,
                pending = pending,
                remainingToHarvest = remainingToHarvest,
                missingAfterPending = missingAfterPending
            });
        }
    }

    private static void BuildShopAndPoolContext(DecisionContext context, LevelSO level, InventoryViewSO inventorySO)
    {
        if (inventorySO?.Data?.ShopItems != null && inventorySO.Data.ShopItems.Count > 0)
        {
            for (int i = 0; i < inventorySO.Data.ShopItems.Count; i++)
            {
                ShopInventoryItemData shopData = inventorySO.Data.ShopItems[i];
                if (shopData == null || shopData.IsOwned) continue;
                if (ShopManager.HasInstance && ShopManager.Instance.IsItemBought(i)) continue;
                if (shopData.Item != null)
                    context.shopItems.Add(shopData.Item);
            }
        }
        else if (ShopManager.HasInstance && ShopManager.Instance.currentItems != null)
        {
            for (int i = 0; i < ShopManager.Instance.currentItems.Count; i++)
            {
                if (ShopManager.Instance.IsItemBought(i)) continue;
                Item item = ShopManager.Instance.currentItems[i];
                if (item != null)
                    context.shopItems.Add(item);
            }
        }

        if (level?.itemAndChancePool != null)
        {
            var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in level.itemAndChancePool)
            {
                if (entry.Value <= 0f || entry.Key?.item == null) continue;
                string key = string.IsNullOrEmpty(entry.Key.item.Id) ? entry.Key.item.Name : entry.Key.item.Id;
                if (seenIds.Add(key))
                    context.poolItems.Add(entry.Key.item);
            }
        }
    }

    // ------------------------------------------------------------------
    // Footprint placement helpers
    // ------------------------------------------------------------------

    private static bool CanPlaceDirectly(bool[,] free, Footprint footprint, out int requiredCells)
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
}
