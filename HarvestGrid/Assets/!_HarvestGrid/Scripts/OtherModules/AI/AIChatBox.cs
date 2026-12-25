using LgTyLib.DebugPanel;
using LgTyLib.Modules.ConsoleCommand;
using LLMUnity;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Scripting;
using UnityEngine.UIElements;

/// <summary>
/// Chat UI + MCP/CLI command provider for HarvestGrid.
/// Supports Quick mode (deterministic intent routing + compact facts) and
/// Deep MCP mode (system prompt + full MCP tool access for autonomous reasoning).
/// </summary>
public class AIChatBox : MonoBehaviour
{
    [Header("Test input")]
    [TextArea(2, 4)] public string question = "Is this level difficult?";
    [TextArea(3, 7)] public string answer;
    [SerializeField] private LLMAgent llmAgent;

    [Header("Mode")]
    [SerializeField] private bool quickMode = true;
    public bool QuickMode
    {
        get => quickMode;
        set => SetQuickMode(value);
    }

    private const int MaxChatHistoryLines = 40;
    private const int MaxMemoryTurns = 2;
    private const int MobileLlmTimeoutMs = 12000;
    private const int DesktopLlmTimeoutMs = 20000;
    private const int DeepMobileLlmTimeoutMs = 25000;
    private const int DeepDesktopLlmTimeoutMs = 45000;
    private const int MaxOpenMcpSteps = 4;
    private const float StreamUiIntervalSeconds = 0.12f;

    private static bool devModeUnlocked;
    private string developerAccessCode = "150200";
    private bool isSending;
    private bool isDestroyed;

    private bool hasCapturedBaseLlmConfig;
    private string baseSystemPrompt;
    private int baseNumPredict;
    private float baseTemperature;

    private VisualElement chatPanelRoot;
    private VisualElement chatTranscript;
    private TextField chatInput;
    private ScrollView chatScroll;
    private Label chatTitle;
    private Label chatStatus;
    private Toggle quickModeToggle;
    private Label pendingBodyLabel;
    private float lastStreamUiTime;

    private readonly List<ChatLine> chatHistory = new();
    private readonly List<(string user, string assistant)> recentTurns = new();
    private string lastEntityHint = string.Empty;
    private int? lastLevelHint;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetDeveloperModeForNewPlaySession()
    {
        devModeUnlocked = false;
    }

    [Serializable]
    private class ChatLine
    {
        public string sender;
        public string body;
        public bool pending;
    }

    private sealed class QueryContext
    {
        public string raw;
        public string lower;
        public int? levelId;
        public string entityQuery;
        public bool wantsLevel;
        public bool wantsDifficulty;
        public bool wantsProgress;
        public bool wantsInventory;
        public bool wantsFarm;
        public bool wantsShop;
        public bool wantsItems;
        public bool wantsPlantOrCrop;
        public bool wantsNextMove;
        public bool wantsTime;
        public bool wantsProfile;
        public bool wantsHowToPlay;
        public bool isGreetingOnly;

        public bool HasGameIntent =>
            wantsLevel || wantsDifficulty || wantsProgress || wantsInventory ||
            wantsFarm || wantsShop || wantsItems || wantsPlantOrCrop ||
            wantsNextMove || wantsTime || wantsProfile;
    }

    private static readonly (string alias, string canonical)[] EntityAliases =
    {
        ("tomatoes", "tomato"),
        ("tomato", "tomato"),
        ("cucumbers", "cucumber"),
        ("cucumber", "cucumber"),
        ("beans", "bean"),
        ("bean", "bean"),
        ("wheat", "wheat"),
        ("watercan", "watercan"),
        ("water can", "watercan"),
        ("water", "water"),
        ("fertilizer", "fertilizer"),
        ("long scythe", "longscythe"),
        ("longscythe", "longscythe"),
        ("scythe", "scythe"),
        ("lantern", "lantern"),
        ("lightbuff", "lightbuff"),
        ("light buff", "lightbuff"),
        ("megabuff", "megabuff"),
        ("mega buff", "megabuff"),
        ("growthbuff", "growthbuff"),
        ("growth buff", "growthbuff"),
        ("seed", "seed"),
    };

    public void SetDeveloperAccessCode(string code)
    {
        developerAccessCode = code?.Trim() ?? string.Empty;
    }

    public void BindChatUI(VisualElement uiRoot)
    {
        if (uiRoot == null) return;

        chatPanelRoot = uiRoot.Q<VisualElement>("root");
        chatTranscript = uiRoot.Q<VisualElement>("chat-transcript");
        chatInput = uiRoot.Q<TextField>("chat-input");
        chatScroll = uiRoot.Q<ScrollView>("chat-scroll");
        chatTitle = uiRoot.Q<Label>("chat-title");
        chatStatus = uiRoot.Q<Label>("chat-status");
        quickModeToggle = uiRoot.Q<Toggle>("toggle-quick-mode");

        if (quickModeToggle != null)
        {
            quickModeToggle.UnregisterValueChangedCallback(OnQuickModeToggleChanged);
            quickModeToggle.SetValueWithoutNotify(quickMode);
            quickModeToggle.RegisterValueChangedCallback(OnQuickModeToggleChanged);
        }

        Button sendButton = uiRoot.Q<Button>("btn-chat-send");
        if (sendButton != null)
        {
            sendButton.clicked -= SubmitChatInput;
            sendButton.clicked += SubmitChatInput;
        }

        Button clearButton = uiRoot.Q<Button>("btn-chat-clear");
        if (clearButton != null)
        {
            clearButton.clicked -= ClearChatHistory;
            clearButton.clicked += ClearChatHistory;
        }

        WireQuickButton(uiRoot.Q<Button>("btn-quick-next"), "What should I do next?");
        WireQuickButton(uiRoot.Q<Button>("btn-quick-goals"), "What are the current level goals?");
        WireQuickButton(uiRoot.Q<Button>("btn-quick-farm"), "What is my farm status?");
        WireQuickButton(uiRoot.Q<Button>("btn-quick-shop"), "What is in the shop?");

        if (chatInput != null)
        {
            chatInput.UnregisterCallback<KeyDownEvent>(OnChatInputKeyDown);
            chatInput.UnregisterCallback<FocusInEvent>(OnChatInputFocusIn);
            chatInput.UnregisterCallback<FocusOutEvent>(OnChatInputFocusOut);
            chatInput.RegisterCallback<KeyDownEvent>(OnChatInputKeyDown);
            chatInput.RegisterCallback<FocusInEvent>(OnChatInputFocusIn);
            chatInput.RegisterCallback<FocusOutEvent>(OnChatInputFocusOut);
        }

        EnsureLlmAgentConfigured();

        if (chatHistory.Count == 0)
            chatHistory.Add(new ChatLine { sender = "Snoozy", body = "Hey! Ask me about your farm, crops, shop, or levels." });
        RefreshChatHeader();
        RenderTranscript();
    }

    // Quick prompt helper for tappable mobile chips.
    private void SendPromptText(string text)
    {
        if (isSending || string.IsNullOrWhiteSpace(text)) return;
        question = text.Trim();
        AddMessage("You", question, pending: false);
        AddMessage("Snoozy", "Thinking...", pending: true);
        Send();
    }

    private void ClearChatHistory()
    {
        if (isSending)
        {
            llmAgent?.CancelRequests();
            isSending = false;
        }
        chatHistory.Clear();
        recentTurns.Clear();
        lastEntityHint = string.Empty;
        lastLevelHint = null;
        chatHistory.Add(new ChatLine { sender = "Snoozy", body = "Chat cleared! Ask me about your farm, crops, shop, or levels." });
        RenderTranscript();
    }

    private void EnsureLlmAgentConfigured()
    {
        if (llmAgent == null)
            llmAgent = FindAnyObjectByType<LLMAgent>();

        if (llmAgent == null) return;

        if (!hasCapturedBaseLlmConfig)
        {
            baseSystemPrompt = llmAgent.systemPrompt;
            baseNumPredict = llmAgent.numPredict;
            baseTemperature = llmAgent.temperature;
            hasCapturedBaseLlmConfig = true;
        }

        ApplyLlmModeConfiguration();
    }

    private void ApplyLlmModeConfiguration()
    {
        if (llmAgent == null) return;

        if (quickMode)
        {
            if (!string.IsNullOrWhiteSpace(baseSystemPrompt))
                llmAgent.systemPrompt = baseSystemPrompt;

            // Legacy scene assets used numPredict = 30, which cuts answers off mid-sentence.
            int minTokens = IsLowPowerDevice() ? 110 : 150;
            int targetTokens = baseNumPredict > 0 && baseNumPredict < minTokens ? minTokens : baseNumPredict;
            if (targetTokens > 0)
                llmAgent.numPredict = targetTokens;

            llmAgent.temperature = baseTemperature > 0.35f ? 0.2f : baseTemperature;
        }
        else
        {
            llmAgent.systemPrompt = BuildOpenMcpSystemPrompt();
            int minDeepTokens = IsLowPowerDevice() ? 220 : 320;
            llmAgent.numPredict = baseNumPredict <= 0 ? minDeepTokens : Mathf.Max(baseNumPredict, minDeepTokens);
            // Keep temperature low so small local models reliably emit ACTION tool calls instead of roleplaying.
            llmAgent.temperature = Mathf.Clamp(baseTemperature > 0f ? Mathf.Min(baseTemperature, 0.25f) : 0.2f, 0.1f, 0.25f);
        }
    }

    private void OnQuickModeToggleChanged(ChangeEvent<bool> evt)
    {
        SetQuickMode(evt.newValue);
    }

    public void SetQuickMode(bool enabled)
    {
        quickMode = enabled;
        if (quickModeToggle != null)
            quickModeToggle.SetValueWithoutNotify(quickMode);
        ApplyLlmModeConfiguration();
        RefreshChatHeader();
    }

    private static bool IsLowPowerDevice() =>
        Application.isMobilePlatform || SystemInfo.systemMemorySize <= 4096 || SystemInfo.processorCount <= 4;

    private bool IsLlmReady()
    {
        if (llmAgent == null) return false;
        if (llmAgent.remote) return true;
        return llmAgent.llm != null && llmAgent.llm.started && !llmAgent.llm.failed;
    }

    private void OnChatInputFocusIn(FocusInEvent evt)
    {
        if (Application.isMobilePlatform && chatPanelRoot != null)
            chatPanelRoot.AddToClassList("chat-composing");
    }

    private void OnChatInputFocusOut(FocusOutEvent evt)
    {
        if (!Application.isMobilePlatform || chatPanelRoot == null || chatInput == null) return;

        // Wait until the focus change completes so tapping Send doesn't move the button mid-click.
        chatInput.schedule.Execute(() =>
        {
            if (chatPanelRoot == null || chatInput == null) return;
            VisualElement focusedElement = chatInput.panel?.focusController.focusedElement as VisualElement;
            if (focusedElement == null || !chatInput.Contains(focusedElement))
                chatPanelRoot.RemoveFromClassList("chat-composing");
        }).ExecuteLater(150);
    }

    private void RefreshChatHeader()
    {
        if (chatTitle != null)
            chatTitle.text = devModeUnlocked ? "Debug Mode" : "Snoozy";
        if (chatStatus != null)
        {
            string modeLabel = quickMode ? "Quick" : "Deep MCP";
            if (devModeUnlocked)
                chatStatus.text = $"Developer tools enabled · {modeLabel}";
            else if (IsLlmReady())
                chatStatus.text = quickMode
                    ? (IsLowPowerDevice() ? "Online · Quick Mobile AI" : "Online · Quick Mode")
                    : "Online · Deep MCP Mode";
            else
                chatStatus.text = quickMode
                    ? "Online · Instant Farm Helper"
                    : "Loading AI · Turn Quick on for instant help";
        }
    }

    private void SubmitChatInput()
    {
        if (chatInput == null) return;
        if (isSending)
        {
            SetAnswer("Please wait for the current response before sending another message.");
            return;
        }

        string trimmed = (chatInput.value ?? string.Empty).Trim();
        if (trimmed.Length == 0)
            return;

        question = trimmed;
        chatInput.value = string.Empty;
        AddMessage("You", question, pending: false);
        AddMessage("Snoozy", "Thinking...", pending: true);
        Send();
    }

    private void OnChatInputKeyDown(KeyDownEvent evt)
    {
        if (evt.keyCode != KeyCode.Return && evt.keyCode != KeyCode.KeypadEnter) return;
        evt.StopPropagation();
        SubmitChatInput();
    }

    private void AddMessage(string sender, string body, bool pending)
    {
        chatHistory.Add(new ChatLine { sender = sender, body = body, pending = pending });
        while (chatHistory.Count > MaxChatHistoryLines)
            chatHistory.RemoveAt(0);
        RenderTranscript();
    }

    private void UpdatePendingStream(string partial)
    {
        if (isDestroyed || pendingBodyLabel == null || string.IsNullOrWhiteSpace(partial))
            return;

        float now = Time.unscaledTime;
        if (now - lastStreamUiTime < StreamUiIntervalSeconds)
            return;
        lastStreamUiTime = now;

        string preview = partial.Trim();
        if (preview.StartsWith("ACTION:", StringComparison.OrdinalIgnoreCase) ||
            preview.StartsWith("{", StringComparison.Ordinal) ||
            preview.StartsWith("[", StringComparison.Ordinal) ||
            preview.StartsWith("```", StringComparison.Ordinal) ||
            preview.IndexOf("\nACTION:", StringComparison.OrdinalIgnoreCase) >= 0)
            return;

        pendingBodyLabel.text = preview;
        ScrollToBottom();
    }

    private void SetAnswer(string value)
    {
        answer = value;
        ChatLine pending = chatHistory.FindLast(line => line.sender == "Snoozy" && line.pending);
        if (pending != null)
        {
            pending.body = value;
            pending.pending = false;
            if (pendingBodyLabel != null)
            {
                pendingBodyLabel.text = value;
                pendingBodyLabel = null;
                ScrollToBottom();
                return;
            }
            RenderTranscript();
            return;
        }

        if (chatTranscript != null)
            AddMessage("Snoozy", value, pending: false);
    }

    private void RenderTranscript()
    {
        if (chatTranscript == null) return;
        chatTranscript.Clear();
        pendingBodyLabel = null;

        foreach (ChatLine line in chatHistory)
        {
            var message = new VisualElement();
            message.AddToClassList("chat-message");
            bool isUser = line.sender == "You";
            message.AddToClassList(isUser ? "chat-message-user" : "chat-message-assistant");

            VisualElement avatar = new VisualElement();
            avatar.AddToClassList("message-avatar");
            if (isUser)
            {
                avatar.AddToClassList("icon");
                avatar.AddToClassList("icon--smile");
            }
            else
            {
                avatar.AddToClassList("snoozy-avatar");
            }

            var bubble = new VisualElement();
            bubble.AddToClassList("chat-bubble");
            bubble.AddToClassList(isUser ? "chat-bubble-user" : "chat-bubble-assistant");

            var sender = new Label(line.sender);
            sender.AddToClassList("chat-sender");

            var body = new Label(line.body);
            body.AddToClassList("chat-message-body");
            if (!isUser && line.pending)
                pendingBodyLabel = body;

            bubble.Add(sender);
            bubble.Add(body);

            if (isUser)
            {
                message.Add(bubble);
                message.Add(avatar);
            }
            else
            {
                message.Add(avatar);
                message.Add(bubble);
            }
            chatTranscript.Add(message);
        }
        ScrollToBottom();
    }

    private void ScrollToBottom()
    {
        if (chatScroll == null) return;
        chatScroll.schedule.Execute(() =>
        {
            if (chatScroll != null)
                chatScroll.verticalScroller.value = chatScroll.verticalScroller.highValue;
        }).ExecuteLater(0);
    }

    [Serializable] private class LevelCatalog { public List<LevelSummary> levels = new(); }
    [Serializable] private class LevelSummary
    {
        public int id;
        public float timeBudgetSeconds;
        public int startingMoney;
        public int coinReward;
        public int goalCount;
        public int itemCount;
        public bool completed;
    }
    [Serializable] private class LevelInfo
    {
        public int id;
        public float timeBudgetSeconds;
        public int startingMoney;
        public int coinReward;
        public int farmSlots;
        public int storageWidth;
        public int storageHeight;
        public List<GoalInfo> goals = new();
        public List<PoolItemInfo> itemPool = new();
    }
    [Serializable] private class GoalInfo { public string cropId; public string cropName; public int stars; public int amount; }
    [Serializable] private class PoolItemInfo { public string itemId; public string name; public int price; public float chance; }
    [Serializable] private class NameCatalog { public List<string> entries = new(); }
    [Serializable] private class PlantCatalog
    {
        public List<PlantInfo> plants = new();
        public List<string> availablePlants = new();
    }
    [Serializable] private class PlantInfo
    {
        public string plantId;
        public string name;
        public int yieldPerHarvest;
        public string cropId;
        public string cropName;
        public int cropStars;
        public int cropSellPrice;
        public List<GrowthStageInfo> stages = new();
    }
    [Serializable] private class GrowthStageInfo { public int index; public List<ResourceInfo> requiredResources = new(); }
    [Serializable] private class ResourceInfo { public string resource; public int amount; }
    [Serializable] private class CropCatalog
    {
        public List<CropInfo> crops = new();
        public List<string> availableCrops = new();
    }
    [Serializable] private class CropInfo
    {
        public string id;
        public string name;
        public int stars;
        public int baseSellPrice;
        public int sellPrice;
    }
    [Serializable] private class ShopInfo
    {
        public int playerMoney;
        public List<ShopItemInfo> items = new();
    }
    [Serializable] private class ShopItemInfo
    {
        public string id;
        public string name;
        public int price;
        public string size;
        public string effect;
        public bool isBought;
        public bool affordable;
    }
    [Serializable] private class ItemCatalog
    {
        public List<ItemInfo> items = new();
        public List<string> availableItems = new();
    }
    [Serializable] private class ItemInfo
    {
        public string id;
        public string name;
        public string rarity;
        public int price;
        public string size;
        public string effect;
    }
    [Serializable] private class GoalProgressResult
    {
        public int levelId;
        public float remainingTimeSeconds;
        public List<GoalProgressItem> goals = new();
    }
    [Serializable] private class GoalProgressItem
    {
        public string cropId;
        public string cropName;
        public int stars;
        public int target;
        public int harvested;
        public int plantedYield;
        public int remaining;
    }
    [Serializable] private class GameState
    {
        public string currentPage;
        public int accountCoins;
        public int levelId;
        public int money;
        public float remainingTimeSeconds;
        public float timeBudgetSeconds;
        public int freeStorageCells;
        public int totalStorageCells;
        public List<string> storedItems = new();
        public List<string> crops = new();
        public List<string> farmPlants = new();
        public List<string> goals = new();
    }

    private void OnEnable()
    {
        isDestroyed = false;
        Cmd.Register(this);
        BindQuickButtonsIfPresent();
    }

    private void BindQuickButtonsIfPresent()
    {
        if (chatPanelRoot == null) return;
        WireQuickButton(chatPanelRoot.Q<Button>("btn-quick-next"), "What should I do next?");
        WireQuickButton(chatPanelRoot.Q<Button>("btn-quick-goals"), "What are the current level goals?");
        WireQuickButton(chatPanelRoot.Q<Button>("btn-quick-farm"), "What is my farm status?");
        WireQuickButton(chatPanelRoot.Q<Button>("btn-quick-shop"), "What is in the shop?");
    }

    private void WireQuickButton(Button button, string prompt)
    {
        if (button == null) return;
        button.UnregisterCallback<ClickEvent>(OnQuickClickEvent);
        button.userData = prompt;
        button.RegisterCallback<ClickEvent>(OnQuickClickEvent);
    }

    private void OnQuickClickEvent(ClickEvent evt)
    {
        if (evt.currentTarget is Button btn && btn.userData is string prompt)
            SendPromptText(prompt);
    }

    private void OnDisable()
    {
        // Scene teardown during Play Mode exit may already be disposing the native LLM.
        // CancelRequests() calls into that native instance even when no request is active.
        isDestroyed = true;
        isSending = false;
        Cmd.Unregister(this);
    }

    private void OnDestroy()
    {
        isDestroyed = true;
    }

    [ContextMenu("Send")]
    public async void Send()
    {
        string userQuestion = (question ?? string.Empty).Trim();
        if (TryRunCli(userQuestion)) return;
        if (isSending) { SetAnswer("Please wait for the current response."); return; }
        if (userQuestion.Length == 0) { SetAnswer("Please enter a message first."); return; }

        isSending = true;
        EnsureLlmAgentConfigured();
        RefreshChatHeader();

        try
        {
            string reply = await AnswerUserAsync(userQuestion);
            if (isDestroyed) return;
            SetAnswer(reply);
            RecordTurn(userQuestion, reply);
        }
        catch (Exception e)
        {
            if (!isDestroyed)
                SetAnswer("The request failed: " + e.Message);
        }
        finally
        {
            isSending = false;
        }

        Debug.Log($"[AIChatBox] Q: {userQuestion}\nA: {answer}", this);
    }

    private void RecordTurn(string user, string assistant)
    {
        recentTurns.Add((Truncate(user, 100), Truncate(assistant, 140)));
        while (recentTurns.Count > MaxMemoryTurns)
            recentTurns.RemoveAt(0);
    }

    private bool TryRunCli(string text)
    {
        if (!text.Equals("cli", StringComparison.OrdinalIgnoreCase) &&
            !text.StartsWith("cli ", StringComparison.OrdinalIgnoreCase))
            return false;

        if (isSending)
        {
            SetAnswer("Wait for the current response before running a command.");
            return true;
        }

        string commandLine = text.Length > 3 ? text.Substring(3).Trim() : "help";
        SetAnswer(Cmd.Run(string.IsNullOrEmpty(commandLine) ? "help" : commandLine));
        Debug.Log("[AIChatBox CLI] " + answer, this);
        return true;
    }

    private async Task<string> AnswerUserAsync(string userQuestion)
    {
        // 1. Instant local debug command shortcuts (0 LLM calls).
        if (TryHandleNaturalDebugCommand(userQuestion, out string debugReply))
            return debugReply;

        // 2. Non-Quick mode: minimal cover — system prompt + full MCP access, let the LLM reason freely.
        if (!quickMode)
        {
            if (!IsLlmReady())
                return "The local AI model is still loading. Enable Quick mode for instant answers, or wait a moment for the model to finish loading.";

            return await RunOpenMcpAgentFlowAsync(userQuestion);
        }

        // 3. Quick mode: deterministic intent & entity router + compact fact grounding.
        QueryContext ctx = AnalyzeQuery(userQuestion);
        if (ctx.levelId.HasValue) lastLevelHint = ctx.levelId.Value;
        if (!string.IsNullOrEmpty(ctx.entityQuery)) lastEntityHint = ctx.entityQuery;

        string compactFacts = BuildCompactFacts(ctx, out string instantFallback);

        if (!IsLlmReady())
        {
            if (!string.IsNullOrEmpty(instantFallback))
                return instantFallback;

            return "The local AI model is still loading, but I can still answer right away about level goals, your farm, inventory, shop, crops, or next moves!";
        }

        if (ctx.HasGameIntent || ctx.isGreetingOnly || ctx.wantsHowToPlay)
        {
            string prompt = BuildSinglePassPrompt(ctx, compactFacts);
            string llmReply = await InvokeLlmWithTimeoutAsync(prompt, streamToUi: true);
            if (!string.IsNullOrWhiteSpace(llmReply))
                return llmReply;

            return !string.IsNullOrEmpty(instantFallback)
                ? instantFallback
                : DefaultFallbackMessage();
        }

        return await RunLeanFallbackToolFlow(ctx);
    }

    private bool TryHandleNaturalDebugCommand(string text, out string reply)
    {
        reply = null;
        string trimmed = text.Trim();

        Match unlockMatch = Regex.Match(trimmed, @"^(?:unlock\s+debug|debug_mode|debug)\s+(\S+)$", RegexOptions.IgnoreCase);
        if (unlockMatch.Success)
        {
            reply = EnterDebugMode(unlockMatch.Groups[1].Value);
            return true;
        }

        if (Regex.IsMatch(trimmed, @"^(?:lock\s+debug|debug_lock)$", RegexOptions.IgnoreCase))
        {
            reply = LockDebugMode();
            return true;
        }

        if (!devModeUnlocked) return false;

        Match coinMatch = Regex.Match(trimmed, @"(?:add|give|grant)\s+(?:me\s+|us\s+|player\s+)?(\d+)\s*(?:coin|coins|gold)?", RegexOptions.IgnoreCase);
        if (coinMatch.Success && int.TryParse(coinMatch.Groups[1].Value, out int coins))
        {
            reply = DevAddCoins(coins);
            return true;
        }

        Match levelCompleteMatch = Regex.Match(
            trimmed,
            @"^(?:please\s+)?(?:complete|finish)\s+level\s+#?(\d+)\s+(?:in|with|at)?\s*(\d+(?:\.\d+)?)\s*(?:s|sec|secs|second|seconds)?$",
            RegexOptions.IgnoreCase);
        if (levelCompleteMatch.Success &&
            int.TryParse(levelCompleteMatch.Groups[1].Value, out int targetLevelId) &&
            float.TryParse(levelCompleteMatch.Groups[2].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float targetSeconds))
        {
            reply = DevCompleteLevel(targetLevelId, targetSeconds);
            return true;
        }

        if (Regex.IsMatch(trimmed, @"(?:complete|finish|unlock)\s+all\s+levels", RegexOptions.IgnoreCase))
        {
            reply = DevCompleteAllLevels();
            return true;
        }

        return false;
    }

    private QueryContext AnalyzeQuery(string userQuestion)
    {
        string lower = userQuestion.ToLowerInvariant();
        var ctx = new QueryContext
        {
            raw = userQuestion,
            lower = lower
        };

        Match levelMatch = Regex.Match(lower, @"\b(?:level|lv|lvl|stage)\s*#?\s*(\d+)\b");
        if (levelMatch.Success && int.TryParse(levelMatch.Groups[1].Value, out int parsedLevel))
            ctx.levelId = parsedLevel;

        ctx.entityQuery = ExtractCanonicalEntity(lower);

        ctx.wantsDifficulty = ContainsAny(lower, "difficult", "hard", "easy", "tough", "challenging", "difficulty");
        ctx.wantsProgress = ContainsAny(lower, "progress", "how many more", "left to win", "win condition");
        ctx.wantsLevel = ctx.levelId.HasValue || ctx.wantsDifficulty ||
                         ContainsAny(lower, "level", "goal", "objective", "require", "budget");
        ctx.wantsInventory = ContainsAny(lower, "inventory", "bag", "backpack", "coin", "coins", "money", "gold", "storage", "space", "cell", "slot");
        ctx.wantsFarm = ContainsAny(lower, "farm", "planted", "growing", "harvest", "water", "sunlight", "stage", "ready");
        ctx.wantsShop = ContainsAny(lower, "shop", "store", "buy", "purchase", "sell", "offer");
        ctx.wantsItems = ContainsAny(lower, "item", "tool", "scythe", "watercan", "water can", "fertilizer", "lantern", "buff", "equipment");
        ctx.wantsPlantOrCrop = !string.IsNullOrEmpty(ctx.entityQuery) && IsPlantOrCropEntity(ctx.entityQuery) ||
                               ContainsAny(lower, "plant", "crop", "crops", "seed", "seeds", "yield", "star", "stars", "price");
        ctx.wantsNextMove = ContainsAny(lower, "next", "move", "hint", "advice", "recommend", "suggest", "help me", "what should i do", "do now", "strategy");
        ctx.wantsTime = ContainsAny(lower, "time", "timer", "seconds", "remaining", "how long");
        ctx.wantsProfile = ContainsAny(lower, "profile", "account", "finished", "unlocked", "how many levels");
        ctx.wantsHowToPlay = ContainsAny(lower, "how to play", "how do i play", "tutorial", "rules");

        // Resolve pronoun follow-ups ("how much does it sell for?", "what about its stages?", "is it hard?").
        if (!ctx.HasGameIntent && ContainsAny(lower, "sell", "stage", "resource", "price"))
        {
            if (!string.IsNullOrEmpty(lastEntityHint))
            {
                ctx.entityQuery = lastEntityHint;
                if (IsPlantOrCropEntity(lastEntityHint)) ctx.wantsPlantOrCrop = true;
                else ctx.wantsItems = true;
            }
            else if (lastLevelHint.HasValue)
            {
                ctx.levelId = lastLevelHint;
                ctx.wantsLevel = true;
            }
        }
        else if (ctx.wantsDifficulty && !ctx.levelId.HasValue && lastLevelHint.HasValue)
        {
            ctx.levelId = lastLevelHint;
        }

        if (!ctx.HasGameIntent && !ctx.wantsHowToPlay &&
            ContainsAny(lower, "hi", "hello", "hey", "yo", "who are you", "thanks", "thank you"))
        {
            ctx.isGreetingOnly = true;
        }

        return ctx;
    }

    private static string ExtractCanonicalEntity(string lower)
    {
        foreach (var (alias, canonical) in EntityAliases)
            if (lower.Contains(alias))
                return canonical;
        return string.Empty;
    }

    private static bool IsPlantOrCropEntity(string entity) =>
        entity is "tomato" or "cucumber" or "bean" or "wheat";

    private string BuildCompactFacts(QueryContext ctx, out string instantFallback)
    {
        var facts = new StringBuilder();
        var fallbackParts = new List<string>();
        bool inGameplay = IsInGameplay();

        if (ctx.wantsHowToPlay)
        {
            string howTo = "HarvestGrid basics: buy seeds and tools in the shop, fit them in your grid backpack, use seeds on empty farm slots, supply required Water/Fertilizer/Sunlight to grow plants, and harvest required crops before time runs out.";
            facts.AppendLine(howTo);
            fallbackParts.Add(howTo);
        }

        if (ctx.wantsNextMove)
        {
            string smartAdvice = BuildSmartNextMoveSummary();
            facts.AppendLine("Next move: " + smartAdvice);
            fallbackParts.Add(smartAdvice);
        }

        if (ctx.wantsLevel || ctx.wantsDifficulty)
        {
            int targetLevel = ctx.levelId ?? -1;
            string levelFacts = BuildCompactLevelSummary(targetLevel, includeDifficultyAnalysis: ctx.wantsDifficulty);
            facts.AppendLine(levelFacts);
            fallbackParts.Add(levelFacts);
        }

        if (ctx.wantsProgress && inGameplay)
        {
            string progressText = BuildCompactProgressSummary();
            facts.AppendLine(progressText);
            fallbackParts.Add(progressText);
        }

        if (ctx.wantsFarm)
        {
            string farmText = GetFarmStatus();
            facts.AppendLine("Farm: " + farmText);
            fallbackParts.Add(farmText);
        }

        if (ctx.wantsInventory)
        {
            string invText = BuildCompactInventoryAndAccountSummary();
            facts.AppendLine(invText);
            fallbackParts.Add(invText);
        }

        if (ctx.wantsShop)
        {
            string shopText = BuildCompactShopSummary();
            facts.AppendLine(shopText);
            fallbackParts.Add(shopText);
        }

        if (ctx.wantsPlantOrCrop)
        {
            string plantText = BuildCompactPlantOrCropSummary(ctx.entityQuery);
            facts.AppendLine(plantText);
            fallbackParts.Add(plantText);
        }

        if (ctx.wantsItems)
        {
            string itemText = BuildCompactItemSummary(ctx.entityQuery);
            facts.AppendLine(itemText);
            fallbackParts.Add(itemText);
        }

        if (ctx.wantsTime && !ctx.wantsLevel)
        {
            string timeText = GetRemainingTime();
            facts.AppendLine("Time: " + timeText);
            fallbackParts.Add(timeText);
        }

        if (ctx.wantsProfile)
        {
            string profileText = BuildCompactProfileSummary();
            facts.AppendLine(profileText);
            fallbackParts.Add(profileText);
        }

        instantFallback = fallbackParts.Count > 0 ? string.Join(" ", fallbackParts.Distinct()) : string.Empty;
        return facts.ToString().Trim();
    }

    private string BuildSinglePassPrompt(QueryContext ctx, string compactFacts)
    {
        var sb = new StringBuilder();
        sb.AppendLine("You are Snoozy, the HarvestGrid helper. Reply warmly and concisely in English (1-3 short sentences).");
        sb.AppendLine("Use ONLY the Facts below for game numbers/names. Never invent data or show JSON/commands.");

        if (recentTurns.Count > 0)
        {
            sb.AppendLine("Recent chat:");
            foreach (var (u, a) in recentTurns)
            {
                sb.AppendLine($"U: {u}");
                sb.AppendLine($"A: {a}");
            }
        }

        if (!string.IsNullOrWhiteSpace(compactFacts))
            sb.AppendLine($"Facts:\n{Truncate(compactFacts, IsLowPowerDevice() ? 520 : 850)}");

        sb.AppendLine($"User: {ctx.raw}");
        sb.Append("Snoozy:");
        return sb.ToString();
    }

    private string BuildOpenMcpSystemPrompt()
    {
        var sb = new StringBuilder();
        sb.AppendLine("You are Snoozy, the HarvestGrid AI assistant.");
        sb.AppendLine("Think carefully and use MCP tools whenever the user asks about game data OR asks you to perform an action (such as adding coins or completing levels).");
        sb.AppendLine("To run an MCP tool, output a line in this exact format:");
        sb.AppendLine("ACTION: <command_name> [arg]");
        sb.AppendLine("Examples:");
        sb.AppendLine("ACTION: get_shop_info");
        sb.AppendLine("ACTION: dev_add_coin 10");
        sb.AppendLine("Rules:");
        sb.AppendLine("- NEVER claim you added coins, completed levels, or know live game numbers unless an [MCP ...] result in this turn confirmed it.");
        sb.AppendLine("- If a tool is needed, output ACTION: <command_name> [arg] instead of guessing.");
        sb.AppendLine("- Never output raw JSON objects/arrays or raw tool output to the user. Answer in natural English.");
        return sb.ToString().TrimEnd();
    }

    private string BuildFullMcpToolCatalog()
    {
        var sb = new StringBuilder();
        foreach (Cmd.Info info in Cmd.All)
        {
            if (info?.Method == null || info.Method.DeclaringType != typeof(AIChatBox))
                continue;

            if (string.Equals(info.Name, "debug_mode", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(info.Name, "debug_lock", StringComparison.OrdinalIgnoreCase))
                continue;

            sb.Append("- ").Append(Cmd.Usage(info));
            if (!string.IsNullOrWhiteSpace(info.Description))
                sb.Append(" : ").Append(info.Description);
            if (IsProtectedCommand(info.Name))
                sb.Append(devModeUnlocked ? " [debug unlocked]" : " [debug locked]");
            sb.AppendLine();
        }
        return sb.ToString().TrimEnd();
    }

    private async Task<string> RunOpenMcpAgentFlowAsync(string userQuestion)
    {
        string toolCatalog = BuildFullMcpToolCatalog();
        string pageName = GameManager.HasInstance ? GameManager.Instance.CurrentPage.ToString() : "Gameplay";
        LevelSO activeOrNext = ResolveLevel(-1);
        string contextHint = activeOrNext != null
            ? $"Current screen: {pageName}, active/selected level: {activeOrNext.levelID}, debug mode: {(devModeUnlocked ? "unlocked" : "locked")}."
            : $"Current screen: {pageName}, debug mode: {(devModeUnlocked ? "unlocked" : "locked")}.";

        var observations = new List<string>();
        var executedCommands = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int timeoutMs = IsLowPowerDevice() ? DeepMobileLlmTimeoutMs : DeepDesktopLlmTimeoutMs;

        for (int step = 0; step < MaxOpenMcpSteps; step++)
        {
            string prompt = BuildOpenMcpStepPrompt(userQuestion, contextHint, toolCatalog, observations);
            string rawResponse = await InvokeLlmRawWithTimeoutAsync(prompt, streamToUi: false, timeoutMs);
            if (string.IsNullOrWhiteSpace(rawResponse))
                break;

            List<string> actions = TryParseActions(rawResponse);
            if (actions.Count == 0)
                return await EnsureNonJsonReplyAsync(rawResponse, userQuestion, observations, timeoutMs);

            bool executedAny = false;
            foreach (string commandLine in actions)
            {
                if (!executedCommands.Add(commandLine))
                    continue;

                string commandName = commandLine.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
                if (!IsAllowedMcpCommand(commandName))
                {
                    observations.Add($"[MCP {commandLine}] -> error: command '{commandName}' is unavailable.");
                    executedAny = true;
                    continue;
                }

                string result = Cmd.Run(commandLine);
                observations.Add($"[MCP {commandLine}] -> {Truncate(result, 1400)}");
                executedAny = true;
            }

            if (!executedAny)
                break;
        }

        if (observations.Count > 0)
        {
            var finalSb = new StringBuilder();
            finalSb.AppendLine(contextHint);
            finalSb.AppendLine("MCP tool results:");
            foreach (string obs in observations)
                finalSb.AppendLine(obs);
            finalSb.AppendLine($"User: {userQuestion}");
            finalSb.AppendLine("Give your final helpful answer in natural English based on the MCP results above. Do NOT output JSON or ACTION lines.");
            finalSb.Append("Snoozy:");

            string finalRaw = await InvokeLlmRawWithTimeoutAsync(finalSb.ToString(), streamToUi: true, timeoutMs);
            if (!string.IsNullOrWhiteSpace(finalRaw))
                return await EnsureNonJsonReplyAsync(finalRaw, userQuestion, observations, timeoutMs);
        }

        return DefaultFallbackMessage();
    }

    private string BuildOpenMcpStepPrompt(
        string userQuestion,
        string contextHint,
        string toolCatalog,
        List<string> observations)
    {
        var sb = new StringBuilder();
        sb.AppendLine(contextHint);
        sb.AppendLine("Available MCP tools:");
        sb.AppendLine(toolCatalog);

        if (recentTurns.Count > 0)
        {
            sb.AppendLine("Recent conversation:");
            foreach (var (u, a) in recentTurns)
            {
                sb.AppendLine($"User: {u}");
                sb.AppendLine($"Snoozy: {a}");
            }
        }

        if (observations.Count > 0)
        {
            sb.AppendLine("MCP observations so far:");
            foreach (string obs in observations)
                sb.AppendLine(obs);
        }

        sb.AppendLine($"User: {userQuestion}");
        sb.AppendLine("If an MCP tool applies (for data lookup OR an action like dev_add_coin / dev_complete_level / dev_complete_all_levels), reply ONLY with `ACTION: <command_name> [args]`. Otherwise, answer the user directly in natural English (never raw JSON, and never claim an action succeeded without an MCP observation).");
        sb.Append("Snoozy:");
        return sb.ToString();
    }

    private bool IsAllowedMcpCommand(string commandName)
    {
        if (string.IsNullOrWhiteSpace(commandName))
            return false;
        if (!Cmd.TryGetInfo(commandName, out Cmd.Info toolInfo) || toolInfo.Method.DeclaringType != typeof(AIChatBox))
            return false;
        if (string.Equals(commandName, "debug_mode", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(commandName, "debug_lock", StringComparison.OrdinalIgnoreCase))
            return false;
        return true;
    }

    private async Task<string> EnsureNonJsonReplyAsync(
        string rawResponse,
        string userQuestion,
        List<string> observations,
        int timeoutMs)
    {
        string cleaned = CleanLlmResponse(rawResponse);
        if (!string.IsNullOrWhiteSpace(cleaned))
            return cleaned;

        string stripped = StripCodeFences(rawResponse);
        if (LooksLikeRawJson(stripped))
        {
            string rewritePrompt =
                $"Convert the following game data into a friendly, clear English answer for the player's question.\n" +
                $"Question: {userQuestion}\n" +
                $"Data:\n{Truncate(stripped, 1400)}\n" +
                $"Reply in natural English sentences only (no JSON, no braces, no brackets).\nSnoozy:";
            string rewritten = await InvokeLlmRawWithTimeoutAsync(rewritePrompt, streamToUi: true, timeoutMs);
            string rewrittenClean = CleanLlmResponse(rewritten);
            if (!string.IsNullOrWhiteSpace(rewrittenClean))
                return rewrittenClean;
        }

        if (observations != null && observations.Count > 0)
        {
            string lastObs = observations[observations.Count - 1];
            int arrowIndex = lastObs.IndexOf("-> ", StringComparison.Ordinal);
            if (arrowIndex >= 0)
            {
                string payload = lastObs.Substring(arrowIndex + 3).Trim();
                if (!LooksLikeRawJson(payload) && !string.IsNullOrWhiteSpace(payload))
                    return payload;
            }
        }

        return DefaultFallbackMessage();
    }

    private async Task<string> InvokeLlmWithTimeoutAsync(string prompt, bool streamToUi)
    {
        int timeoutMs = IsLowPowerDevice() ? MobileLlmTimeoutMs : DesktopLlmTimeoutMs;
        string raw = await InvokeLlmRawWithTimeoutAsync(prompt, streamToUi, timeoutMs);
        return CleanLlmResponse(raw);
    }

    private async Task<string> InvokeLlmRawWithTimeoutAsync(string prompt, bool streamToUi, int timeoutMs)
    {
        if (!IsLlmReady()) return null;

        Action<string> callback = streamToUi ? UpdatePendingStream : null;

        Task<string> chatTask = llmAgent.Chat(prompt, callback, null, addToHistory: false);
        Task completed = await Task.WhenAny(chatTask, Task.Delay(timeoutMs));
        if (completed != chatTask)
        {
            llmAgent.CancelRequests();
            return null;
        }

        return await chatTask;
    }

    private async Task<string> RunLeanFallbackToolFlow(QueryContext ctx)
    {
        const string compactTools =
            "level_goals(id), inventory, farm_status, next_move, get_shop_info, get_plant_info(name), get_item_catalog(name), player_profile";

        string selectPrompt =
            $"You are Snoozy for HarvestGrid. Answer in English in 1-2 short sentences.\n" +
            $"If current game data is needed, output ONE line: ACTION: <command> [arg]\n" +
            $"Tools: {compactTools}\n" +
            $"User: {ctx.raw}\nSnoozy:";

        string firstResponse = await InvokeLlmWithTimeoutAsync(selectPrompt, streamToUi: false);
        if (string.IsNullOrWhiteSpace(firstResponse))
            return DefaultFallbackMessage();

        if (!TryParseAction(firstResponse, out string commandLine))
            return firstResponse;

        string commandName = commandLine.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        if (string.IsNullOrWhiteSpace(commandName) || IsProtectedCommand(commandName) || !Cmd.TryGetInfo(commandName, out Cmd.Info toolInfo) || toolInfo.Method.DeclaringType != typeof(AIChatBox))
            return DefaultFallbackMessage();

        string toolOutput = Cmd.Run(commandLine);
        string summaryPrompt =
            $"You are Snoozy. Reply warmly in English (1-2 short sentences) using only these facts:\n" +
            $"{Truncate(toolOutput, 450)}\nUser: {ctx.raw}\nSnoozy:";

        string finalReply = await InvokeLlmWithTimeoutAsync(summaryPrompt, streamToUi: true);
        return !string.IsNullOrWhiteSpace(finalReply) ? finalReply : GetUserFacingResponse(toolOutput);
    }

    private static string StripCodeFences(string response)
    {
        if (string.IsNullOrWhiteSpace(response))
            return string.Empty;

        string cleaned = response.Trim();
        if (cleaned.StartsWith("```", StringComparison.Ordinal))
        {
            int firstLineEnd = cleaned.IndexOf('\n');
            int closingFence = cleaned.LastIndexOf("```", StringComparison.Ordinal);
            if (firstLineEnd >= 0 && closingFence > firstLineEnd)
                cleaned = cleaned.Substring(firstLineEnd + 1, closingFence - firstLineEnd - 1).Trim();
        }
        return cleaned;
    }

    private static bool LooksLikeRawJson(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return false;

        string trimmed = text.Trim();
        return (trimmed.StartsWith("{", StringComparison.Ordinal) && trimmed.EndsWith("}", StringComparison.Ordinal)) ||
               (trimmed.StartsWith("[", StringComparison.Ordinal) && trimmed.EndsWith("]", StringComparison.Ordinal));
    }

    private static string CleanLlmResponse(string response)
    {
        if (string.IsNullOrWhiteSpace(response))
            return null;

        string cleaned = StripCodeFences(response);
        if (LooksLikeRawJson(cleaned))
            return null;

        return cleaned;
    }

    private static string DefaultFallbackMessage() =>
        "I'm not sure about that yet. Try asking about level goals, farm status, inventory, shop items, crops, or your next move!";

    private static string GetUserFacingResponse(string response)
    {
        string cleaned = CleanLlmResponse(response);
        return !string.IsNullOrWhiteSpace(cleaned)
            ? cleaned
            : "I found the game data, but couldn't summarize it clearly. Please ask about a specific crop, item, or level.";
    }

    private string BuildSmartNextMoveSummary()
    {
        if (!IsInGameplay())
        {
            LevelSO nextLevel = ResolveLevel(-1);
            int coins = UserManager.HasInstance ? UserManager.Instance.CurrentCoins : 0;
            if (nextLevel != null)
                return $"You are on the Home screen with {coins} account coins. Start Level {nextLevel.levelID} ({Mathf.CeilToInt(nextLevel.timeBudget)}s budget) to begin farming!";

            return $"You are on the Home screen with {coins} account coins. Pick a level to play!";
        }

        var notes = new List<string>();
        Farm farm = FarmMono.HasInstance ? FarmMono.Instance.Farm : null;
        int ready = 0;
        int empty = 0;
        var neededResources = new List<string>();

        if (farm?.FarmSlots != null)
        {
            foreach (FarmSlot slot in farm.FarmSlots)
            {
                if (slot == null || slot.level <= 0) continue;
                if (slot.Plant == null) empty++;
                else if (slot.Plant.IsFullyGrown) ready++;
                else if (slot.Plant.NextStageRequirement != null)
                {
                    foreach (var req in slot.Plant.NextStageRequirement)
                        neededResources.Add($"{req.Value} {req.Key}");
                }
            }
        }

        if (ready > 0)
            notes.Add($"Harvest {ready} ready crop(s) now");
        if (neededResources.Count > 0)
            notes.Add($"Supply {string.Join(", ", neededResources.Distinct().Take(3))} to growing plants");
        if (empty > 0)
            notes.Add($"{empty} empty farm slot(s) available");

        if (AIHelper.HasInstance)
        {
            AIRecommendation rec = AIHelper.Instance.Analyse();
            if (!string.IsNullOrWhiteSpace(rec?.summary))
                notes.Add(rec.summary);
        }

        return notes.Count > 0
            ? string.Join(". ", notes) + "."
            : "Keep tending your crops and check the shop for useful tools.";
    }

    private string BuildCompactLevelSummary(int levelId, bool includeDifficultyAnalysis)
    {
        LevelSO level = ResolveLevel(levelId);
        if (level == null)
            return levelId >= 0 ? $"Level {levelId} was not found." : "No level data is available.";

        List<GoalInfo> goals = ExtractGoals(level);
        string goalText = goals.Count == 0
            ? "none"
            : string.Join(", ", goals.Select(g => $"{g.amount} {g.cropName} ({g.stars}-star)"));

        int totalGoalCrops = goals.Sum(g => g.amount);
        int farmSlots = CountActiveFarmSlots(level.farmMono?.Farm);
        string storageText = level.storingSpaceSO != null ? $"{level.storingSpaceSO.width}x{level.storingSpaceSO.height} bag" : "standard bag";

        string baseSummary = $"Level {level.levelID}: {Mathf.CeilToInt(level.timeBudget)}s time limit, {level.startingMoney} starting gold, {level.coinReward} coin reward, {storageText}" +
                             (farmSlots > 0 ? $", {farmSlots} farm slots" : "") +
                             $". Goals: {goalText}.";

        if (!includeDifficultyAnalysis)
            return baseSummary;

        float secPerCrop = totalGoalCrops > 0 ? level.timeBudget / totalGoalCrops : level.timeBudget;
        string rating = secPerCrop < 9f || totalGoalCrops >= 10
            ? "Challenging (tight time per crop)"
            : secPerCrop < 15f
                ? "Moderate (balanced time and gold)"
                : "Comfortable (generous time budget)";

        return $"{baseSummary} Difficulty assessment: {rating} (~{secPerCrop:F1}s per required crop).";
    }

    private string BuildCompactProgressSummary()
    {
        if (!IsInGameplay())
            return "You are not currently inside a level.";

        LevelSO level = ResolveLevel(-1);
        if (level == null) return "Active level data is unavailable.";

        List<GoalProgressItem> progress = ComputeGoalProgress(level);
        if (progress.Count == 0) return $"Level {level.levelID} has no crop goals configured.";

        int remainingSeconds = GameplayPageController.HasInstance ? Mathf.CeilToInt(Mathf.Max(0f, GameplayPageController.Instance.RemainingTime)) : 0;
        var parts = progress.Select(g => $"{g.cropName} ({g.stars}-star): {g.harvested}/{g.target} harvested, {g.plantedYield} planted, {g.remaining} still needed");
        return $"Level {level.levelID} ({remainingSeconds}s left): {string.Join("; ", parts)}.";
    }

    private string BuildCompactInventoryAndAccountSummary()
    {
        int accountCoins = UserManager.HasInstance ? UserManager.Instance.CurrentCoins : 0;
        if (!IsInGameplay())
            return $"Account balance: {accountCoins} coins. (You are on the Home screen; in-level gold and backpack items appear once a level starts.)";

        string inv = GetInventorySummary();
        if (StoringSpaceManager.HasInstance && StoringSpaceManager.Instance.StoringSpace?.Cells != null)
        {
            CountStorageCells(StoringSpaceManager.Instance.StoringSpace, out int freeCells, out int totalCells);
            return $"Account coins: {accountCoins}. Bag space: {freeCells}/{totalCells} free cells. {inv}";
        }
        return $"Account coins: {accountCoins}. {inv}";
    }

    private string BuildCompactShopSummary()
    {
        if (!IsInGameplay())
        {
            LevelSO next = ResolveLevel(-1);
            if (next != null && next.itemAndChancePool != null && next.itemAndChancePool.Count > 0)
            {
                var poolNames = next.itemAndChancePool
                    .Where(p => p.Key?.item != null)
                    .Select(p => $"{p.Key.item.Name} ({p.Key.item.Price}g)")
                    .Distinct();
                return $"On Home screen. Level {next.levelID} shop pool: {string.Join(", ", poolNames)}.";
            }
            return "Open a level to view the live shop.";
        }

        int money = InventoryManager.HasInstance && InventoryManager.Instance.Inventory != null ? InventoryManager.Instance.Inventory.Money : 0;
        if (ShopManager.HasInstance && ShopManager.Instance.currentItems != null && ShopManager.Instance.currentItems.Count > 0)
        {
            var lines = new List<string>();
            var viewItems = ShopManager.Instance.SO?.Data?.ShopItems;
            for (int i = 0; i < ShopManager.Instance.currentItems.Count; i++)
            {
                Item item = ShopManager.Instance.currentItems[i];
                if (item == null) continue;
                bool bought = viewItems != null && i < viewItems.Count && viewItems[i] != null && viewItems[i].IsOwned;
                string status = bought ? "bought" : (item.Price <= money ? "affordable" : "too expensive");
                lines.Add($"{item.Name} ({item.Price}g, {DescribeFootprint(item.Footprint)}, {DescribeItemEffect(item)}, {status})");
            }
            return $"Current gold: {money}. Shop offers: {string.Join("; ", lines)}.";
        }

        return $"Current gold: {money}. Shop currently has no listed items.";
    }

    private string BuildCompactPlantOrCropSummary(string query)
    {
        if (!AssetManager.HasInstance)
            return "Plant and crop catalogs are unavailable.";

        var entries = new List<string>();
        if (AssetManager.Instance.plantPrototypes != null)
        {
            foreach (PlantPrototype proto in AssetManager.Instance.plantPrototypes)
            {
                Plant plant = proto?.plant;
                if (plant == null) continue;
                if (!Matches(query, plant.PlantID, plant.Name, plant.Crop?.CropID, plant.Crop?.Name)) continue;

                string stageText = "instant";
                if (plant.Stages != null && plant.Stages.Count > 0)
                {
                    var stageNeeds = new List<string>();
                    for (int i = 0; i < plant.Stages.Count; i++)
                    {
                        var reqs = plant.Stages[i]?.RequiredResources;
                        if (reqs == null || reqs.Count == 0) continue;
                        stageNeeds.Add($"S{i + 1}: {string.Join("+", reqs.Select(r => $"{r.Value} {r.Key}"))}");
                    }
                    stageText = $"{plant.Stages.Count} stages ({string.Join(", ", stageNeeds)})";
                }

                string cropSummary = plant.Crop != null
                    ? $"yields ~{plant.AverageCropCount} {DisplayCrop(plant.Crop)} ({plant.Crop.Stars}-star, sells {plant.Crop.GetSellPrice()}g)"
                    : $"yields ~{plant.AverageCropCount}";

                entries.Add($"{plant.Name}: {cropSummary}; growth: {stageText}");
            }
        }

        if (entries.Count == 0 && AssetManager.Instance.cropAssets != null)
        {
            foreach (CropSO asset in AssetManager.Instance.cropAssets)
            {
                Crop crop = asset?.crop;
                if (crop == null || !Matches(query, crop.CropID, crop.Name)) continue;
                entries.Add($"{crop.Name} ({crop.Stars}-star): base {crop.BaseSellPrice}g, sell price {crop.GetSellPrice()}g");
            }
        }

        if (entries.Count > 0)
            return string.Join(" | ", entries);

        return GetPlantCatalog("");
    }

    private string BuildCompactItemSummary(string query)
    {
        List<Item> items = CollectKnownItems();
        if (items.Count == 0) return "No item definitions were found in the active level or inventory.";

        var matched = items.Where(i => Matches(query, i.Id, i.Name, DescribeItemEffect(i))).ToList();
        if (matched.Count == 0) matched = items;

        return string.Join(" | ", matched.Take(8).Select(i =>
            $"{i.Name}: {i.Price}g, {DescribeFootprint(i.Footprint)}, {DescribeItemEffect(i)}"));
    }

    private string BuildCompactProfileSummary()
    {
        int coins = UserManager.HasInstance ? UserManager.Instance.CurrentCoins : 0;
        int totalLevels = LevelsManager.HasInstance && LevelsManager.Instance.Levels != null ? LevelsManager.Instance.Levels.Length : 0;
        int finished = 0;
        if (LevelsManager.HasInstance && LevelsManager.Instance.Levels != null)
            foreach (LevelSO lvl in LevelsManager.Instance.Levels)
                if (lvl != null && LevelsManager.Instance.IsLevelFinished(lvl.levelID)) finished++;

        LevelSO next = ResolveLevel(-1);
        string page = GameManager.HasInstance ? GameManager.Instance.CurrentPage.ToString() : "Unknown";
        return $"Page: {page}. Account coins: {coins}. Completed levels: {finished}/{totalLevels}." +
               (next != null ? $" Active/next level: Level {next.levelID}." : "");
    }

    private static bool IsInGameplay() =>
        !GameManager.HasInstance || GameManager.Instance.CurrentPage == GamePage.Gameplay;

    private static bool ContainsAny(string text, params string[] tokens)
    {
        foreach (string token in tokens)
            if (text.Contains(token, StringComparison.Ordinal))
                return true;
        return false;
    }

    private static string Truncate(string text, int maxChars)
    {
        if (string.IsNullOrEmpty(text) || text.Length <= maxChars) return text;
        return text.Substring(0, maxChars - 3) + "...";
    }

    private static string DescribeFootprint(Footprint footprint)
    {
        bool[,] req = footprint?.Requiring;
        if (req == null || req.GetLength(0) == 0 || req.GetLength(1) == 0) return "1x1";
        return $"{req.GetLength(0)}x{req.GetLength(1)}";
    }

    private static string DescribeItemEffect(Item item)
    {
        if (item?.Uses == null || item.Uses.Count == 0) return "utility item";
        var parts = new List<string>();
        foreach (ItemUse use in item.Uses)
        {
            if (use is AddPlantUse add && add.PlantToAdd != null)
                parts.Add($"plants {add.PlantToAdd.Name}");
            else if (use is ProviceResourceUse res)
                parts.Add($"provides {res.Amount} {res.Resource}");
            else if (use is HarvestUse harvest)
                parts.Add($"harvests crops (power {harvest.Effective:0.##})");
        }
        return parts.Count > 0 ? string.Join(", ", parts) : "utility item";
    }

    private List<Item> CollectKnownItems()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var items = new List<Item>();

        void AddItem(Item item)
        {
            if (item == null) return;
            string key = !string.IsNullOrEmpty(item.Id) ? item.Id : item.Name;
            if (!string.IsNullOrEmpty(key) && seen.Add(key))
                items.Add(item);
        }

        if (ShopManager.HasInstance && ShopManager.Instance.currentItems != null)
            foreach (Item item in ShopManager.Instance.currentItems) AddItem(item);

        if (InventoryManager.HasInstance && InventoryManager.Instance.Inventory?.Items != null)
            foreach (StoredObject stored in InventoryManager.Instance.Inventory.Items) AddItem(stored?.Item);

        if (LevelsManager.HasInstance && LevelsManager.Instance.Levels != null)
            foreach (LevelSO level in LevelsManager.Instance.Levels)
                if (level?.itemAndChancePool != null)
                    foreach (var entry in level.itemAndChancePool)
                        AddItem(entry.Key?.item);

        return items;
    }

    private List<GoalInfo> ExtractGoals(LevelSO level)
    {
        var goals = new List<GoalInfo>();
        if (level == null) return goals;

        if (level.requiringCrops != null && level.requiringCrops.Count > 0)
        {
            foreach (var pair in level.requiringCrops)
                if (pair.Key != null)
                    goals.Add(new GoalInfo
                    {
                        cropId = pair.Key.CropID,
                        cropName = DisplayCrop(pair.Key),
                        stars = pair.Key.Stars,
                        amount = pair.Value
                    });
        }
        else if (level.requiredCrops != null)
        {
            foreach (CropRequirement goal in level.requiredCrops)
                if (goal != null)
                    goals.Add(new GoalInfo
                    {
                        cropId = goal.CropID,
                        cropName = ResolveCropName(goal.CropID),
                        stars = goal.stars,
                        amount = goal.amount
                    });
        }
        return goals;
    }

    private List<GoalProgressItem> ComputeGoalProgress(LevelSO level)
    {
        var list = new List<GoalProgressItem>();
        List<GoalInfo> goals = ExtractGoals(level);
        Inventory inventory = InventoryManager.HasInstance ? InventoryManager.Instance.Inventory : null;
        Farm farm = FarmMono.HasInstance ? FarmMono.Instance.Farm : null;

        foreach (GoalInfo goal in goals)
        {
            int harvested = 0;
            if (inventory?.Crops != null)
                foreach (var crop in inventory.Crops)
                    if (crop.Key != null && string.Equals(crop.Key.CropID, goal.cropId, StringComparison.OrdinalIgnoreCase) && crop.Key.Stars >= goal.stars)
                        harvested += crop.Value;

            int plantedYield = 0;
            if (farm?.FarmSlots != null)
                foreach (FarmSlot slot in farm.FarmSlots)
                {
                    Crop planted = slot?.Plant?.Crop;
                    if (planted != null && string.Equals(planted.CropID, goal.cropId, StringComparison.OrdinalIgnoreCase) &&
                        (goal.stars <= 2 || planted.Stars >= goal.stars))
                        plantedYield += Mathf.Max(1, slot.Plant.AverageCropCount);
                }

            list.Add(new GoalProgressItem
            {
                cropId = goal.cropId,
                cropName = goal.cropName,
                stars = goal.stars,
                target = goal.amount,
                harvested = harvested,
                plantedYield = plantedYield,
                remaining = Mathf.Max(0, goal.amount - harvested)
            });
        }

        return list;
    }

    private static void CountStorageCells(StoringSpace space, out int free, out int total)
    {
        free = 0;
        total = 0;
        StoringCellType[,] cells = space?.Cells;
        if (cells == null) return;

        int w = cells.GetLength(0);
        int h = cells.GetLength(1);
        for (int x = 0; x < w; x++)
        for (int y = 0; y < h; y++)
        {
            StoringCellType cell = cells[x, y];
            if (cell == StoringCellType.Unavailable) continue;
            total++;
            if (cell == StoringCellType.Available) free++;
        }
    }

    private static List<string> TryParseActions(string response)
    {
        var actions = new List<string>();
        if (string.IsNullOrWhiteSpace(response))
            return actions;

        string text = StripCodeFences(response);
        const string actionPrefix = "ACTION:";
        string[] lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        foreach (string rawLine in lines)
        {
            string line = rawLine.Trim();
            int actionIdx = line.IndexOf(actionPrefix, StringComparison.OrdinalIgnoreCase);
            if (actionIdx >= 0)
            {
                string cmd = NormalizeActionCommandLine(line.Substring(actionIdx + actionPrefix.Length));
                if (!string.IsNullOrEmpty(cmd))
                    actions.Add(cmd);
                continue;
            }

            // Also accept a bare MCP command line such as `dev_add_coin 10` or `get_level_info(1)`.
            string bareNormalized = NormalizeActionCommandLine(line);
            string firstToken = bareNormalized.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            if (!string.IsNullOrEmpty(firstToken) &&
                Cmd.TryGetInfo(firstToken, out Cmd.Info info) &&
                info.Method.DeclaringType == typeof(AIChatBox))
            {
                actions.Add(bareNormalized);
            }
        }

        if (actions.Count == 0 && LooksLikeRawJson(text))
        {
            string jsonAction = TryExtractJsonToolCall(text);
            if (!string.IsNullOrEmpty(jsonAction))
                actions.Add(jsonAction);
        }

        return actions;
    }

    private static string NormalizeActionCommandLine(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;

        string cmd = raw.Trim().Trim('`');
        Match callMatch = Regex.Match(cmd, @"^([A-Za-z0-9_]+)\s*\((.*)\)\s*;?$");
        if (callMatch.Success)
        {
            string name = callMatch.Groups[1].Value;
            string argsRaw = callMatch.Groups[2].Value.Trim();
            if (string.IsNullOrEmpty(argsRaw))
                return name;

            string[] parts = argsRaw.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(p => p.Trim().Trim('"', '\''))
                .Where(p => p.Length > 0)
                .ToArray();
            return parts.Length > 0 ? $"{name} {string.Join(" ", parts)}" : name;
        }

        return cmd;
    }

    private static string TryExtractJsonToolCall(string json)
    {
        Match nameMatch = Regex.Match(json, @"""(?:name|command|tool|action)""\s*:\s*""([A-Za-z0-9_]+)""", RegexOptions.IgnoreCase);
        if (!nameMatch.Success)
            return null;

        string toolName = nameMatch.Groups[1].Value;
        if (!Cmd.TryGetInfo(toolName, out Cmd.Info info) || info.Method.DeclaringType != typeof(AIChatBox))
            return null;

        var args = new List<string>();
        if (info.Params != null)
        {
            foreach (var param in info.Params)
            {
                string pName = Regex.Escape(param.Name);
                Match numMatch = Regex.Match(json, $@"""{pName}""\s*:\s*(-?\d+(?:\.\d+)?)", RegexOptions.IgnoreCase);
                if (numMatch.Success)
                {
                    args.Add(numMatch.Groups[1].Value);
                    continue;
                }

                Match strMatch = Regex.Match(json, $@"""{pName}""\s*:\s*""([^""]+)""", RegexOptions.IgnoreCase);
                if (strMatch.Success)
                    args.Add(strMatch.Groups[1].Value);
            }
        }

        if (args.Count > 0)
            return $"{toolName} {string.Join(" ", args)}";

        Match numArg = Regex.Match(json, @"""(?:amount|levelId|seconds|id|arg|args)""\s*:\s*(-?\d+(?:\.\d+)?)", RegexOptions.IgnoreCase);
        if (numArg.Success)
            return $"{toolName} {numArg.Groups[1].Value}";

        Match strArg = Regex.Match(json, @"""(?:query|name|code|arg|args)""\s*:\s*""([^""]+)""", RegexOptions.IgnoreCase);
        if (strArg.Success && !string.Equals(strArg.Groups[1].Value, toolName, StringComparison.OrdinalIgnoreCase))
            return $"{toolName} {strArg.Groups[1].Value}";

        return toolName;
    }

    private static bool TryParseAction(string response, out string commandLine)
    {
        List<string> actions = TryParseActions(response);
        commandLine = actions.Count > 0 ? actions[0] : null;
        return commandLine != null;
    }

    private static bool IsProtectedCommand(string commandName) =>
        commandName != null && (commandName.StartsWith("dev_", StringComparison.OrdinalIgnoreCase) ||
                                commandName.StartsWith("debug_", StringComparison.OrdinalIgnoreCase));

    // ============================================================
    // MCP & CLI COMMANDS
    // ============================================================
    [Preserve, Command("Toggle debug panel", Name = "toggle_debug_panel")]

    private string ToggleDebugPanel()
    {
        DebugPanelManager.Toggle();
        return "Toggled debug panel";

    }

    [Preserve, Command("List every configured level with rewards, time budget, and completion status", Name = "get_levels")]
    private string GetLevels()
    {
        var result = new LevelCatalog();
        if (!LevelsManager.HasInstance || LevelsManager.Instance.Levels == null)
            return "{\"error\":\"LevelsManager or level list is unavailable.\"}";

        foreach (LevelSO level in LevelsManager.Instance.Levels)
        {
            if (level == null) continue;
            result.levels.Add(new LevelSummary
            {
                id = level.levelID,
                timeBudgetSeconds = level.timeBudget,
                startingMoney = level.startingMoney,
                coinReward = level.coinReward,
                goalCount = level.requiredCrops != null && level.requiredCrops.Count > 0
                    ? level.requiredCrops.Count : level.requiringCrops?.Count ?? 0,
                itemCount = level.itemPool != null && level.itemPool.Count > 0
                    ? level.itemPool.Count : level.itemAndChancePool?.Count ?? 0,
                completed = LevelsManager.Instance.IsLevelFinished(level.levelID)
            });
        }
        return JsonUtility.ToJson(result);
    }

    [Preserve, Command("Get a level by ID; omit ID for the active or next unlocked level", Name = "get_level_info")]
    private string GetLevelInfo(int levelId = -1)
    {
        LevelSO level = ResolveLevel(levelId);
        if (level == null) return "{\"error\":\"No matching level is available through LevelsManager.\"}";

        var result = new LevelInfo
        {
            id = level.levelID,
            timeBudgetSeconds = level.timeBudget,
            startingMoney = level.startingMoney,
            coinReward = level.coinReward,
            farmSlots = CountActiveFarmSlots(level.farmMono?.Farm),
            storageWidth = level.storingSpaceSO?.width ?? 0,
            storageHeight = level.storingSpaceSO?.height ?? 0,
            goals = ExtractGoals(level)
        };

        if (level.itemAndChancePool != null && level.itemAndChancePool.Count > 0)
        {
            foreach (var entry in level.itemAndChancePool)
                if (entry.Key?.item != null)
                    result.itemPool.Add(new PoolItemInfo
                    {
                        itemId = entry.Key.item.Id,
                        name = entry.Key.item.Name,
                        price = entry.Key.item.Price,
                        chance = entry.Value
                    });
        }
        else if (level.itemPool != null)
        {
            foreach (ItemChanceEntry item in level.itemPool)
                if (item != null)
                    result.itemPool.Add(new PoolItemInfo { itemId = item.ItemID, chance = item.chance });
        }

        return JsonUtility.ToJson(result);
    }

    [Preserve, Command("List all plants registered in AssetManager (optional filter query)", Name = "get_plant_catalog")]
    private string GetPlantCatalog(string query = "")
    {
        var result = new NameCatalog();
        if (!AssetManager.HasInstance || AssetManager.Instance.plantPrototypes == null || AssetManager.Instance.plantPrototypes.Count == 0)
            return "{\"error\":\"Plant catalog is empty. Select AssetManager and run Refresh AI Catalogs From Project Assets.\"}";

        foreach (PlantPrototype prototype in AssetManager.Instance.plantPrototypes)
            if (prototype?.plant != null && Matches(query, prototype.plant.PlantID, prototype.plant.Name, prototype.plant.Crop?.Name))
                result.entries.Add($"{prototype.plant.PlantID}: {prototype.plant.Name}");
        return JsonUtility.ToJson(result);
    }

    [Preserve, Command("Get detailed plant growth stages and resource requirements from AssetManager", Name = "get_plant_info")]
    private string GetPlantInfo(string query = "")
    {
        var result = new PlantCatalog();
        if (!AssetManager.HasInstance || AssetManager.Instance.plantPrototypes == null || AssetManager.Instance.plantPrototypes.Count == 0)
            return "{\"error\":\"Plant catalog is empty. Select AssetManager and run Refresh AI Catalogs From Project Assets.\"}";

        var available = new List<string>();
        foreach (PlantPrototype prototype in AssetManager.Instance.plantPrototypes)
        {
            Plant plant = prototype?.plant;
            if (plant == null) continue;
            available.Add($"{plant.PlantID}: {plant.Name}");
            if (!Matches(query, plant.PlantID, plant.Name, plant.Crop?.CropID, plant.Crop?.Name)) continue;

            var info = new PlantInfo
            {
                plantId = plant.PlantID,
                name = plant.Name,
                yieldPerHarvest = plant.AverageCropCount,
                cropId = plant.Crop?.CropID,
                cropName = plant.Crop?.Name,
                cropStars = plant.Crop != null ? plant.Crop.Stars : 0,
                cropSellPrice = plant.Crop != null ? plant.Crop.GetSellPrice() : 0
            };
            if (plant.Stages != null)
                for (int i = 0; i < plant.Stages.Count; i++)
                {
                    var stageInfo = new GrowthStageInfo { index = i + 1 };
                    if (plant.Stages[i]?.RequiredResources != null)
                        foreach (var resource in plant.Stages[i].RequiredResources)
                            stageInfo.requiredResources.Add(new ResourceInfo { resource = resource.Key.ToString(), amount = resource.Value });
                    info.stages.Add(stageInfo);
                }
            result.plants.Add(info);
        }
        if (result.plants.Count == 0) result.availablePlants = available;
        return JsonUtility.ToJson(result);
    }

    [Preserve, Command("List crops registered in AssetManager (optional filter query)", Name = "get_crop_catalog")]
    private string GetCropCatalog(string query = "")
    {
        var result = new CropCatalog();
        if (!AssetManager.HasInstance || AssetManager.Instance.cropAssets == null || AssetManager.Instance.cropAssets.Count == 0)
            return "{\"error\":\"Crop catalog is empty. Select AssetManager and run Refresh AI Catalogs From Project Assets.\"}";

        var available = new List<string>();
        foreach (CropSO asset in AssetManager.Instance.cropAssets)
        {
            Crop crop = asset?.crop;
            if (crop == null) continue;
            available.Add($"{crop.CropID}: {crop.Name}");
            if (!Matches(query, crop.CropID, crop.Name)) continue;
            result.crops.Add(new CropInfo
            {
                id = crop.CropID,
                name = crop.Name,
                stars = crop.Stars,
                baseSellPrice = crop.BaseSellPrice,
                sellPrice = crop.GetSellPrice()
            });
        }
        if (result.crops.Count == 0) result.availableCrops = available;
        return JsonUtility.ToJson(result);
    }

    [Preserve, Command("List known tools, buffs, and seeds across levels, shop, and inventory", Name = "get_item_catalog")]
    private string GetItemCatalog(string query = "")
    {
        var result = new ItemCatalog();
        List<Item> items = CollectKnownItems();
        if (items.Count == 0)
            return "{\"error\":\"No item definitions are loaded yet.\"}";

        foreach (Item item in items)
        {
            result.availableItems.Add($"{item.Id}: {item.Name}");
            string effect = DescribeItemEffect(item);
            if (!Matches(query, item.Id, item.Name, effect)) continue;
            result.items.Add(new ItemInfo
            {
                id = item.Id,
                name = item.Name,
                rarity = item.Rarity.ToString(),
                price = item.Price,
                size = DescribeFootprint(item.Footprint),
                effect = effect
            });
        }
        return JsonUtility.ToJson(result);
    }

    [Preserve, Command("List current shop items, prices, effects, and affordability", Name = "get_shop_info")]
    private string GetShopInfo()
    {
        var result = new ShopInfo();
        int money = InventoryManager.HasInstance && InventoryManager.Instance.Inventory != null ? InventoryManager.Instance.Inventory.Money : 0;
        result.playerMoney = money;

        if (IsInGameplay() && ShopManager.HasInstance && ShopManager.Instance.currentItems != null && ShopManager.Instance.currentItems.Count > 0)
        {
            var viewItems = ShopManager.Instance.SO?.Data?.ShopItems;
            for (int i = 0; i < ShopManager.Instance.currentItems.Count; i++)
            {
                Item item = ShopManager.Instance.currentItems[i];
                if (item == null) continue;
                bool bought = viewItems != null && i < viewItems.Count && viewItems[i] != null && viewItems[i].IsOwned;
                result.items.Add(new ShopItemInfo
                {
                    id = item.Id,
                    name = item.Name,
                    price = item.Price,
                    size = DescribeFootprint(item.Footprint),
                    effect = DescribeItemEffect(item),
                    isBought = bought,
                    affordable = item.Price <= money
                });
            }
        }
        else
        {
            LevelSO level = ResolveLevel(-1);
            if (level?.itemAndChancePool != null)
                foreach (var entry in level.itemAndChancePool)
                {
                    Item item = entry.Key?.item;
                    if (item == null) continue;
                    result.items.Add(new ShopItemInfo
                    {
                        id = item.Id,
                        name = item.Name,
                        price = item.Price,
                        size = DescribeFootprint(item.Footprint),
                        effect = DescribeItemEffect(item),
                        isBought = false,
                        affordable = item.Price <= money
                    });
                }
        }
        return JsonUtility.ToJson(result);
    }

    [Preserve, Command("Get full snapshot of active page, coins, level, bag space, crops, farm plants, and goals", Name = "get_game_state")]
    private string GetGameState()
    {
        var result = new GameState();
        result.currentPage = GameManager.HasInstance ? GameManager.Instance.CurrentPage.ToString() : "Unknown";
        result.accountCoins = UserManager.HasInstance ? UserManager.Instance.CurrentCoins : 0;

        LevelSO level = ResolveLevel(-1);
        result.levelId = level != null ? level.levelID : -1;
        result.timeBudgetSeconds = level != null ? level.timeBudget : 0f;
        result.remainingTimeSeconds = IsInGameplay() && GameplayPageController.HasInstance ? GameplayPageController.Instance.RemainingTime : 0f;

        if (level != null)
            foreach (GoalInfo g in ExtractGoals(level))
                result.goals.Add($"{g.amount} {g.cropName} ({g.stars}-star)");

        if (StoringSpaceManager.HasInstance && StoringSpaceManager.Instance.StoringSpace != null)
        {
            CountStorageCells(StoringSpaceManager.Instance.StoringSpace, out int freeCells, out int totalCells);
            result.freeStorageCells = freeCells;
            result.totalStorageCells = totalCells;
        }

        if (IsInGameplay() && InventoryManager.HasInstance && InventoryManager.Instance.Inventory != null)
        {
            Inventory inventory = InventoryManager.Instance.Inventory;
            result.money = inventory.Money;
            if (inventory.Items != null)
                foreach (StoredObject stored in inventory.Items)
                    if (stored?.Item != null) result.storedItems.Add($"{stored.Item.Id}: {stored.Item.Name}");
            if (inventory.Crops != null)
                foreach (var crop in inventory.Crops)
                    if (crop.Key != null) result.crops.Add($"{DisplayCrop(crop.Key)}, stars {crop.Key.Stars}: {crop.Value}");
        }

        if (IsInGameplay() && FarmMono.HasInstance && FarmMono.Instance.Farm?.FarmSlots != null)
            foreach (FarmSlot slot in FarmMono.Instance.Farm.FarmSlots)
                if (slot?.Plant != null)
                {
                    Plant plant = slot.Plant;
                    string status = plant.IsFullyGrown
                        ? "ready to harvest"
                        : $"{plant.Stages?.Count ?? 0} stages left, next: {FormatStageRequirement(plant.NextStageRequirement)}";
                    result.farmPlants.Add($"{plant.Name} ({status})");
                }
        return JsonUtility.ToJson(result);
    }

    [Preserve, Command("Compare current harvested and planted crops against the active level's goals", Name = "goal_progress")]
    private string GetGoalProgress()
    {
        LevelSO level = ResolveLevel(-1);
        if (level == null)
            return "{\"error\":\"No active or upcoming level found.\"}";

        var result = new GoalProgressResult
        {
            levelId = level.levelID,
            remainingTimeSeconds = IsInGameplay() && GameplayPageController.HasInstance ? GameplayPageController.Instance.RemainingTime : level.timeBudget,
            goals = ComputeGoalProgress(level)
        };
        return JsonUtility.ToJson(result);
    }

    [Preserve, Command("Get player account coins, current page, and level completion summary", Name = "player_profile")]
    private string GetPlayerProfile() => BuildCompactProfileSummary();

    [Preserve, Command("Summarize a level's crop goals, starting gold, and time limit; omit ID for active/next level", Name = "level_goals")]
    private string GetLevelGoals(int levelId = -1) => BuildCompactLevelSummary(levelId, includeDifficultyAnalysis: false);

    [Preserve, Command("Summarize the player's coins, stored items, and harvested crops", Name = "inventory")]
    private string GetInventorySummary()
    {
        if (!IsInGameplay())
        {
            int accountCoins = UserManager.HasInstance ? UserManager.Instance.CurrentCoins : 0;
            return $"Account coins: {accountCoins}. In-level bag is only active during gameplay.";
        }

        if (!InventoryManager.HasInstance || InventoryManager.Instance.Inventory == null)
            return "Player inventory is unavailable.";

        Inventory inventory = InventoryManager.Instance.Inventory;
        var items = new List<string>();
        var crops = new List<string>();
        if (inventory.Items != null)
            foreach (StoredObject stored in inventory.Items)
                if (stored?.Item != null) items.Add(stored.Item.Name);
        if (inventory.Crops != null)
            foreach (var entry in inventory.Crops)
                if (entry.Key != null) crops.Add($"{entry.Value} {DisplayCrop(entry.Key)} ({entry.Key.Stars}-star)");

        return $"Gold: {inventory.Money}. Stored items: {(items.Count > 0 ? string.Join(", ", items) : "none")}. " +
               $"Harvested crops: {(crops.Count > 0 ? string.Join(", ", crops) : "none")}.";
    }

    [Preserve, Command("Show planted crops, next-stage resource needs, empty slots, and crops ready to harvest", Name = "farm_status")]
    private string GetFarmStatus()
    {
        if (!IsInGameplay())
            return "You are on the Home screen. Start a level to view live farm slots.";

        Farm farm = FarmMono.HasInstance ? FarmMono.Instance.Farm : null;
        if (farm?.FarmSlots == null) return "Farm data is unavailable.";

        var plants = new List<string>();
        int empty = 0;
        int harvestable = 0;
        foreach (FarmSlot slot in farm.FarmSlots)
        {
            if (slot == null || slot.level <= 0) continue;
            Plant plant = slot.Plant;
            if (plant == null)
            {
                empty++;
                continue;
            }

            bool ready = plant.IsFullyGrown;
            if (ready)
            {
                harvestable++;
                plants.Add($"{plant.Name} ({DisplayCrop(plant.Crop)}) ready to harvest");
            }
            else
            {
                string needs = FormatStageRequirement(plant.NextStageRequirement);
                plants.Add($"{plant.Name} ({plant.Stages?.Count ?? 0} stages left, needs {needs})");
            }
        }

        return $"Planted: {(plants.Count > 0 ? string.Join("; ", plants) : "none")}. " +
               $"Empty farm slots: {empty}. Ready to harvest: {harvestable}.";
    }

    [Preserve, Command("Give a next-step recommendation from the current farm and shop state", Name = "next_move")]
    private string GetNextMove() => BuildSmartNextMoveSummary();

    [Preserve, Command("Report the active level's remaining time in seconds", Name = "remaining_time")]
    private string GetRemainingTime()
    {
        if (!IsInGameplay())
        {
            LevelSO next = ResolveLevel(-1);
            return next != null
                ? $"Not in a level yet. Level {next.levelID} has a {Mathf.CeilToInt(next.timeBudget)}s time budget."
                : "Not in an active level.";
        }
        if (!GameplayPageController.HasInstance) return "The active level timer is unavailable.";
        return $"{Mathf.CeilToInt(Mathf.Max(0f, GameplayPageController.Instance.RemainingTime))} seconds remain.";
    }

    private static string FormatStageRequirement(IReadOnlyDictionary<Resource, int> reqs)
    {
        if (reqs == null || reqs.Count == 0) return "none";
        return string.Join(", ", reqs.Select(r => $"{r.Value} {r.Key}"));
    }

    private static string DisplayCrop(Crop crop) =>
        crop == null ? "unknown crop" : string.IsNullOrWhiteSpace(crop.Name) ? crop.CropID : crop.Name;

    private string ResolveCropName(string cropId)
    {
        if (string.IsNullOrWhiteSpace(cropId)) return "unknown crop";
        if (AssetManager.HasInstance && AssetManager.Instance.cropAssets != null)
            foreach (CropSO asset in AssetManager.Instance.cropAssets)
                if (asset?.crop != null && string.Equals(asset.crop.CropID, cropId, StringComparison.OrdinalIgnoreCase))
                    return DisplayCrop(asset.crop);
        return cropId;
    }

    [Preserve, Command("Unlock debug commands for this play session", Name = "debug_mode")]
    private string EnterDebugMode(string code)
    {
        if (string.IsNullOrWhiteSpace(developerAccessCode) ||
            !string.Equals(code, developerAccessCode, StringComparison.Ordinal))
            return "Invalid developer access code.";

        devModeUnlocked = true;
        RefreshChatHeader();
        return "Debug mode enabled for this play session. You can now run supported debug actions.";
    }

    [Preserve, Command("Lock debug commands", Name = "debug_lock")]
    private string LockDebugMode()
    {
        devModeUnlocked = false;
        RefreshChatHeader();
        return "Debug mode locked.";
    }

    [Preserve, Command("Add coins to the saved user account; requires debug mode", Name = "dev_add_coin")]
    private string DevAddCoins(int amount = 1000)
    {
        if (!devModeUnlocked)
            return "Debug mode is locked. Enter it with cli debug_mode <code>.";
        if (amount <= 0)
            return "Amount must be greater than zero.";
        if (amount > 1000000)
            return "Amount cannot exceed 1000000.";
        if (!UserManager.HasInstance)
            return "UserManager is unavailable.";

        UserManager.Instance.AddMoney(amount);
        UserManager.Instance.Save();

        UIMetricsPanel metricsPanel = FindAnyObjectByType<UIMetricsPanel>();
        if (metricsPanel != null && metricsPanel.so != null)
        {
            metricsPanel.so.SetData(UserManager.Instance.userData);
            metricsPanel.Refresh();
        }

        return $"Added {amount} coins. User balance: {UserManager.Instance.userData.coin}.";
    }

    [Preserve, Command("Complete every configured level with random times, save, and sync to PlayFab leaderboard; requires debug mode", Name = "dev_complete_all_levels")]
    private string DevCompleteAllLevels()
    {
        if (!devModeUnlocked)
            return "Debug mode is locked. Enter it with cli debug_mode <code>.";
        if (!LevelsManager.HasInstance)
            return "LevelsManager is unavailable.";

        int completed = LevelsManager.Instance.CompleteAllLevelsForDevelopment(
            out bool isPlayFabAuth,
            out int syncQueuedCount,
            out string summary);

        string syncNote = isPlayFabAuth
            ? $"Queued PlayFab rank sync for {syncQueuedCount} level(s)."
            : "PlayFab rank sync skipped (not signed in with PlayFab).";

        return completed > 0
            ? $"Completed {completed} level(s) ({summary}) and saved locally. {syncNote}"
            : $"No new levels needed local completion ({summary}). {syncNote}";
    }

    [Preserve, Command("Complete a specific level with a given completion time in seconds, save, and sync to PlayFab leaderboard; requires debug mode", Name = "dev_complete_level")]
    private string DevCompleteLevel(int levelId, float seconds)
    {
        if (!devModeUnlocked)
            return "Debug mode is locked. Enter it with cli debug_mode <code>.";
        if (!LevelsManager.HasInstance)
            return "LevelsManager is unavailable.";

        LevelsManager.Instance.CompleteLevelForDevelopment(levelId, seconds, out string statusMessage);
        return statusMessage;
    }

    private LevelSO ResolveLevel(int levelId)
    {
        if (!LevelsManager.HasInstance) return null;
        LevelsManager manager = LevelsManager.Instance;
        if (levelId >= 0) return manager.GetLevelById(levelId);

        if (IsInGameplay() && GameplayPageController.HasInstance && GameplayPageController.Instance.LevelSO != null)
            return GameplayPageController.Instance.LevelSO;

        LevelSO selected = manager.SelectedLevel;
        if (selected != null)
            return manager.GetLevelById(selected.levelID) ?? selected;

        int nextIndex = manager.GetNextLevelIndex();
        return manager.Levels != null && nextIndex >= 0 && nextIndex < manager.Levels.Length
            ? manager.Levels[nextIndex]
            : null;
    }

    private static bool Matches(string query, params string[] values)
    {
        if (string.IsNullOrWhiteSpace(query)) return true;

        string normalizedQuery = query.Trim();
        foreach (string value in values)
        {
            if (string.IsNullOrEmpty(value)) continue;
            if (value.IndexOf(normalizedQuery, StringComparison.OrdinalIgnoreCase) >= 0 ||
                normalizedQuery.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        }

        string[] words = normalizedQuery.Split(new[] { ' ', '\t', ',', '.', '?', '!' }, StringSplitOptions.RemoveEmptyEntries);
        foreach (string word in words)
        {
            if (word.Length < 3) continue;
            foreach (string value in values)
            {
                if (!string.IsNullOrEmpty(value) &&
                    (value.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0 ||
                     word.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0))
                    return true;
            }
        }
        return false;
    }

    private static int CountActiveFarmSlots(Farm farm)
    {
        if (farm?.FarmSlots == null) return 0;
        int count = 0;
        foreach (FarmSlot slot in farm.FarmSlots)
            if (slot != null && slot.level > 0) count++;
        return count;
    }
}
