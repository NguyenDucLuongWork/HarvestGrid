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
/// Uses deterministic C# intent routing and compact fact grounding so small local SLMs (350M-1B)
/// answer accurately and fast, especially on low-end mobile devices.
/// </summary>
public class AIChatBox : MonoBehaviour
{
    [Header("Test input")]
    [TextArea(2, 4)] public string question = "Is this level difficult?";
    [TextArea(3, 7)] public string answer;
    [SerializeField] private LLMAgent llmAgent;

    private const int MaxChatHistoryLines = 40;
    private const int MaxMemoryTurns = 2;
    private const int MobileLlmTimeoutMs = 12000;
    private const int DesktopLlmTimeoutMs = 20000;
    private const float StreamUiIntervalSeconds = 0.12f;

    private static bool devModeUnlocked;
    private string developerAccessCode = "150200";
    private bool isSending;
    private bool isDestroyed;

    private VisualElement chatPanelRoot;
    private VisualElement chatTranscript;
    private TextField chatInput;
    private ScrollView chatScroll;
    private Label chatTitle;
    private Label chatStatus;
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

    private enum QueryLanguage
    {
        English,
        Vietnamese
    }

    private sealed class QueryContext
    {
        public string raw;
        public string lower;
        public QueryLanguage language;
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
        ("ca chua", "tomato"),
        ("cà chua", "tomato"),
        ("tomatoes", "tomato"),
        ("tomato", "tomato"),
        ("dua leo", "cucumber"),
        ("dưa leo", "cucumber"),
        ("dua chuot", "cucumber"),
        ("dưa chuột", "cucumber"),
        ("cucumbers", "cucumber"),
        ("cucumber", "cucumber"),
        ("dau", "bean"),
        ("đậu", "bean"),
        ("beans", "bean"),
        ("bean", "bean"),
        ("lua mi", "wheat"),
        ("lúa mì", "wheat"),
        ("lua", "wheat"),
        ("lúa", "wheat"),
        ("wheat", "wheat"),
        ("binh tuoi", "watercan"),
        ("bình tưới", "watercan"),
        ("tuoi nuoc", "water"),
        ("tưới nước", "water"),
        ("watercan", "watercan"),
        ("water can", "watercan"),
        ("phan bon", "fertilizer"),
        ("phân bón", "fertilizer"),
        ("fertilizer", "fertilizer"),
        ("long scythe", "longscythe"),
        ("longscythe", "longscythe"),
        ("dai liem", "longscythe"),
        ("liềm dài", "longscythe"),
        ("scythe", "scythe"),
        ("liem", "scythe"),
        ("liềm", "scythe"),
        ("lantern", "lantern"),
        ("den", "lantern"),
        ("đèn", "lantern"),
        ("lightbuff", "lightbuff"),
        ("light buff", "lightbuff"),
        ("megabuff", "megabuff"),
        ("mega buff", "megabuff"),
        ("growthbuff", "growthbuff"),
        ("growth buff", "growthbuff"),
        ("hat giong", "seed"),
        ("hạt giống", "seed"),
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

        // Legacy scene assets used numPredict = 30, which cuts answers off mid-sentence.
        int minTokens = IsLowPowerDevice() ? 110 : 150;
        if (llmAgent.numPredict > 0 && llmAgent.numPredict < minTokens)
            llmAgent.numPredict = minTokens;

        if (llmAgent.temperature > 0.35f)
            llmAgent.temperature = 0.2f;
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
            if (devModeUnlocked)
                chatStatus.text = "Developer tools enabled";
            else if (IsLlmReady())
                chatStatus.text = IsLowPowerDevice() ? "Online · Fast Mobile AI" : "Online · your cozy farm friend";
            else
                chatStatus.text = "Online · Instant Farm Helper";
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
            preview.StartsWith("{", StringComparison.Ordinal))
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

            VisualElement avatar = isUser ? new Label("🙂") : new VisualElement();
            avatar.AddToClassList("message-avatar");
            if (!isUser)
                avatar.AddToClassList("snoozy-avatar");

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
        Cmd.Unregister(this);
        llmAgent?.CancelRequests();
    }

    private void OnDestroy()
    {
        isDestroyed = true;
        llmAgent?.CancelRequests();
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

        // 2. Deterministic smart intent & entity router.
        QueryContext ctx = AnalyzeQuery(userQuestion);
        if (ctx.levelId.HasValue) lastLevelHint = ctx.levelId.Value;
        if (!string.IsNullOrEmpty(ctx.entityQuery)) lastEntityHint = ctx.entityQuery;

        // 3. Build compact, accurate game facts + instant fallback answer in <1 ms.
        string compactFacts = BuildCompactFacts(ctx, out string instantFallback);

        // 4. If LLM is unavailable/loading or query is purely deterministic without needing prose,
        //    we can still use LLM for natural phrasing when ready, or return instantFallback immediately.
        if (!IsLlmReady())
        {
            if (!string.IsNullOrEmpty(instantFallback))
                return instantFallback;

            return ctx.language == QueryLanguage.Vietnamese
                ? "Trợ lý AI đang khởi động. Bạn có thể hỏi về mục tiêu màn chơi, vườn cây, túi đồ, cửa hàng hoặc gợi ý bước tiếp theo nhé!"
                : "The local AI model is still loading, but I can still answer right away about level goals, your farm, inventory, shop, crops, or next moves!";
        }

        // 5. If query has clear game facts (or is a greeting / how-to-play), run ONE fast LLM pass.
        if (ctx.HasGameIntent || ctx.isGreetingOnly || ctx.wantsHowToPlay)
        {
            string prompt = BuildSinglePassPrompt(ctx, compactFacts);
            string llmReply = await InvokeLlmWithTimeoutAsync(prompt, streamToUi: true);
            if (!string.IsNullOrWhiteSpace(llmReply))
                return llmReply;

            return !string.IsNullOrEmpty(instantFallback)
                ? instantFallback
                : DefaultFallbackMessage(ctx.language);
        }

        // 6. Unmatched query: allow at most ONE lean tool selection, then ONE grounded summary.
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

        Match coinMatch = Regex.Match(trimmed, @"(?:add|give|grant|thêm|cộng)\s+(\d+)\s*(?:coin|coins|gold|xu|vàng)?", RegexOptions.IgnoreCase);
        if (coinMatch.Success && int.TryParse(coinMatch.Groups[1].Value, out int coins))
        {
            reply = DevAddCoins(coins);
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
            lower = lower,
            language = DetectLanguage(userQuestion)
        };

        Match levelMatch = Regex.Match(lower, @"\b(?:level|lv|lvl|man|màn|stage)\s*#?\s*(\d+)\b");
        if (levelMatch.Success && int.TryParse(levelMatch.Groups[1].Value, out int parsedLevel))
            ctx.levelId = parsedLevel;

        ctx.entityQuery = ExtractCanonicalEntity(lower);

        ctx.wantsDifficulty = ContainsAny(lower, "difficult", "hard", "easy", "tough", "challenging", "difficulty", "khó", "dễ");
        ctx.wantsProgress = ContainsAny(lower, "progress", "how many more", "left to win", "win condition", "tiến độ", "còn thiếu");
        ctx.wantsLevel = ctx.levelId.HasValue || ctx.wantsDifficulty ||
                         ContainsAny(lower, "level", "goal", "objective", "require", "budget", "màn", "mục tiêu", "yêu cầu");
        ctx.wantsInventory = ContainsAny(lower, "inventory", "bag", "backpack", "coin", "coins", "money", "gold", "storage", "space", "cell", "slot", "túi", "kho", "tiền", "vàng", "xu");
        ctx.wantsFarm = ContainsAny(lower, "farm", "planted", "growing", "harvest", "water", "sunlight", "stage", "ready", "vườn", "trồng", "thu hoạch", "tưới", "chín");
        ctx.wantsShop = ContainsAny(lower, "shop", "store", "buy", "purchase", "sell", "offer", "cửa hàng", "mua");
        ctx.wantsItems = ContainsAny(lower, "item", "tool", "scythe", "watercan", "water can", "fertilizer", "lantern", "buff", "equipment", "vật phẩm", "liềm", "bình tưới", "phân bón", "đèn");
        ctx.wantsPlantOrCrop = !string.IsNullOrEmpty(ctx.entityQuery) && IsPlantOrCropEntity(ctx.entityQuery) ||
                               ContainsAny(lower, "plant", "crop", "crops", "seed", "seeds", "yield", "star", "stars", "price", "cây", "nông sản", "hạt", "giá bán", "sao");
        ctx.wantsNextMove = ContainsAny(lower, "next", "move", "hint", "advice", "recommend", "suggest", "help me", "what should i do", "do now", "strategy", "gợi ý", "nên làm", "làm gì", "tiếp theo", "tư vấn");
        ctx.wantsTime = ContainsAny(lower, "time", "timer", "seconds", "remaining", "how long", "thời gian", "bao lâu", "giây");
        ctx.wantsProfile = ContainsAny(lower, "profile", "account", "finished", "unlocked", "how many levels", "tài khoản", "đã qua");
        ctx.wantsHowToPlay = ContainsAny(lower, "how to play", "how do i play", "tutorial", "rules", "cách chơi", "hướng dẫn");

        // Resolve pronoun follow-ups ("how much does it sell for?", "what about its stages?", "is it hard?").
        if (!ctx.HasGameIntent && ContainsAny(lower, "sell", "stage", "resource", "price", "giá", "giai đoạn", "cần gì"))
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
            ContainsAny(lower, "hi", "hello", "hey", "yo", "chào", "xin chào", "who are you", "thanks", "thank you", "cảm ơn", "bạn là ai"))
        {
            ctx.isGreetingOnly = true;
        }

        return ctx;
    }

    private static QueryLanguage DetectLanguage(string text)
    {
        if (Regex.IsMatch(text, "[àáảãạăằắẳẵặâầấẩẫậđèéẻẽẹêềếểễệìíỉĩịòóỏõọôồốổỗộơờớởỡợùúủũụưừứửữựỳýỷỹỵ]", RegexOptions.IgnoreCase))
            return QueryLanguage.Vietnamese;

        string lower = " " + text.ToLowerInvariant() + " ";
        string[] viMarkers = { " ban ", " toi ", " man ", " trong ", " cay ", " cua hang ", " goi y ", " lam gi ", " bao nhieu ", " kho ", " tien ", " vang ", " chao " };
        foreach (string marker in viMarkers)
            if (lower.Contains(marker))
                return QueryLanguage.Vietnamese;

        return QueryLanguage.English;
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
            fallbackParts.Add(ctx.language == QueryLanguage.Vietnamese
                ? "Cách chơi: mua hạt giống và dụng cụ ở cửa hàng, xếp vừa vào balo ô lưới, trồng hạt vào ô đất trống, tưới nước/bón phân để cây lớn rồi thu hoạch đủ mục tiêu trước khi hết giờ."
                : howTo);
        }

        if (ctx.wantsNextMove)
        {
            string smartAdvice = BuildSmartNextMoveSummary(ctx.language);
            facts.AppendLine("Next move: " + smartAdvice);
            fallbackParts.Add(smartAdvice);
        }

        if (ctx.wantsLevel || ctx.wantsDifficulty)
        {
            int targetLevel = ctx.levelId ?? -1;
            string levelFacts = BuildCompactLevelSummary(targetLevel, includeDifficultyAnalysis: ctx.wantsDifficulty, ctx.language);
            facts.AppendLine(levelFacts);
            fallbackParts.Add(levelFacts);
        }

        if (ctx.wantsProgress && inGameplay)
        {
            string progressText = BuildCompactProgressSummary(ctx.language);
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
        string langRule = ctx.language == QueryLanguage.Vietnamese
            ? "Reply warmly and concisely in Vietnamese (1-3 short sentences)."
            : "Reply warmly and concisely in English (1-3 short sentences).";

        sb.AppendLine($"You are Snoozy, the HarvestGrid helper. {langRule}");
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

    private async Task<string> InvokeLlmWithTimeoutAsync(string prompt, bool streamToUi)
    {
        if (!IsLlmReady()) return null;

        int timeoutMs = IsLowPowerDevice() ? MobileLlmTimeoutMs : DesktopLlmTimeoutMs;
        Action<string> callback = streamToUi ? UpdatePendingStream : null;

        Task<string> chatTask = llmAgent.Chat(prompt, callback, null, addToHistory: false);
        Task completed = await Task.WhenAny(chatTask, Task.Delay(timeoutMs));
        if (completed != chatTask)
        {
            llmAgent.CancelRequests();
            return null;
        }

        string raw = await chatTask;
        return CleanLlmResponse(raw);
    }

    private async Task<string> RunLeanFallbackToolFlow(QueryContext ctx)
    {
        const string compactTools =
            "level_goals(id), inventory, farm_status, next_move, get_shop_info, get_plant_info(name), get_item_catalog(name), player_profile";

        string langHint = ctx.language == QueryLanguage.Vietnamese ? "Vietnamese" : "English";
        string selectPrompt =
            $"You are Snoozy for HarvestGrid. Answer in {langHint} in 1-2 short sentences.\n" +
            $"If current game data is needed, output ONE line: ACTION: <command> [arg]\n" +
            $"Tools: {compactTools}\n" +
            $"User: {ctx.raw}\nSnoozy:";

        string firstResponse = await InvokeLlmWithTimeoutAsync(selectPrompt, streamToUi: false);
        if (string.IsNullOrWhiteSpace(firstResponse))
            return DefaultFallbackMessage(ctx.language);

        if (!TryParseAction(firstResponse, out string commandLine))
            return firstResponse;

        string commandName = commandLine.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        if (string.IsNullOrWhiteSpace(commandName) || IsProtectedCommand(commandName) || !Cmd.TryGetInfo(commandName, out Cmd.Info toolInfo) || toolInfo.Method.DeclaringType != typeof(AIChatBox))
            return DefaultFallbackMessage(ctx.language);

        string toolOutput = Cmd.Run(commandLine);
        string summaryPrompt =
            $"You are Snoozy. Reply warmly in {langHint} (1-2 short sentences) using only these facts:\n" +
            $"{Truncate(toolOutput, 450)}\nUser: {ctx.raw}\nSnoozy:";

        string finalReply = await InvokeLlmWithTimeoutAsync(summaryPrompt, streamToUi: true);
        return !string.IsNullOrWhiteSpace(finalReply) ? finalReply : GetUserFacingResponse(toolOutput);
    }

    private static string CleanLlmResponse(string response)
    {
        if (string.IsNullOrWhiteSpace(response))
            return null;

        string cleaned = response.Trim();
        if (cleaned.StartsWith("```", StringComparison.Ordinal))
        {
            int firstLineEnd = cleaned.IndexOf('\n');
            int closingFence = cleaned.LastIndexOf("```", StringComparison.Ordinal);
            if (firstLineEnd >= 0 && closingFence > firstLineEnd)
                cleaned = cleaned.Substring(firstLineEnd + 1, closingFence - firstLineEnd - 1).Trim();
        }

        if ((cleaned.StartsWith("{", StringComparison.Ordinal) && cleaned.EndsWith("}", StringComparison.Ordinal)) ||
            (cleaned.StartsWith("[", StringComparison.Ordinal) && cleaned.EndsWith("]", StringComparison.Ordinal)))
            return null;

        return cleaned;
    }

    private static string DefaultFallbackMessage(QueryLanguage lang) =>
        lang == QueryLanguage.Vietnamese
            ? "Mình chưa có dữ liệu chính xác cho câu hỏi này. Bạn thử hỏi về mục tiêu màn chơi, vườn cây, túi đồ, cửa hàng hoặc gợi ý bước tiếp theo nhé!"
            : "I'm not sure about that yet. Try asking about level goals, farm status, inventory, shop items, crops, or your next move!";

    private static string GetUserFacingResponse(string response)
    {
        string cleaned = CleanLlmResponse(response);
        return !string.IsNullOrWhiteSpace(cleaned)
            ? cleaned
            : "I found the game data, but couldn't summarize it clearly. Please ask about a specific crop, item, or level.";
    }

    private string BuildSmartNextMoveSummary(QueryLanguage lang)
    {
        if (!IsInGameplay())
        {
            LevelSO nextLevel = ResolveLevel(-1);
            int coins = UserManager.HasInstance ? UserManager.Instance.CurrentCoins : 0;
            if (nextLevel != null)
            {
                return lang == QueryLanguage.Vietnamese
                    ? $"Bạn đang ở màn hình chính ({coins} xu). Hãy vào Level {nextLevel.levelID} ({Mathf.CeilToInt(nextLevel.timeBudget)}s) để bắt đầu trồng trọt!"
                    : $"You are on the Home screen with {coins} account coins. Start Level {nextLevel.levelID} ({Mathf.CeilToInt(nextLevel.timeBudget)}s budget) to begin farming!";
            }
            return lang == QueryLanguage.Vietnamese
                ? $"Bạn đang ở màn hình chính ({coins} xu). Hãy chọn một màn chơi để bắt đầu!"
                : $"You are on the Home screen with {coins} account coins. Pick a level to play!";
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
            notes.Add(lang == QueryLanguage.Vietnamese ? $"Thu hoạch ngay {ready} cây đã chín" : $"Harvest {ready} ready crop(s) now");
        if (neededResources.Count > 0)
            notes.Add(lang == QueryLanguage.Vietnamese
                ? $"Cung cấp {string.Join(", ", neededResources.Distinct().Take(3))} cho cây đang lớn"
                : $"Supply {string.Join(", ", neededResources.Distinct().Take(3))} to growing plants");
        if (empty > 0)
            notes.Add(lang == QueryLanguage.Vietnamese ? $"Còn {empty} ô đất trống có thể trồng thêm" : $"{empty} empty farm slot(s) available");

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

    private string BuildCompactLevelSummary(int levelId, bool includeDifficultyAnalysis, QueryLanguage lang)
    {
        LevelSO level = ResolveLevel(levelId);
        if (level == null)
            return levelId >= 0 ? $"Level {levelId} was not found." : "No level data is available.";

        List<GoalInfo> goals = ExtractGoals(level);
        string goalText = goals.Count == 0
            ? "none"
            : string.Join(", ", goals.Select(g => $"{g.amount} {g.cropName} ({g.stars}★)"));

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
            ? (lang == QueryLanguage.Vietnamese ? "Khá căng thẳng (ít thời gian cho mỗi cây)" : "Challenging (tight time per crop)")
            : secPerCrop < 15f
                ? (lang == QueryLanguage.Vietnamese ? "Trung bình (cần quản lý túi đồ và tưới cây hợp lý)" : "Moderate (balanced time and gold)")
                : (lang == QueryLanguage.Vietnamese ? "Dễ thở (nhiều thời gian để hoàn thành)" : "Comfortable (generous time budget)");

        return $"{baseSummary} Difficulty assessment: {rating} (~{secPerCrop:F1}s per required crop).";
    }

    private string BuildCompactProgressSummary(QueryLanguage lang)
    {
        if (!IsInGameplay())
            return "You are not currently inside a level.";

        LevelSO level = ResolveLevel(-1);
        if (level == null) return "Active level data is unavailable.";

        List<GoalProgressItem> progress = ComputeGoalProgress(level);
        if (progress.Count == 0) return $"Level {level.levelID} has no crop goals configured.";

        int remainingSeconds = GameplayPageController.HasInstance ? Mathf.CeilToInt(Mathf.Max(0f, GameplayPageController.Instance.RemainingTime)) : 0;
        var parts = progress.Select(g => $"{g.cropName} ({g.stars}★): {g.harvested}/{g.target} harvested, {g.plantedYield} planted, {g.remaining} still needed");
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
                    ? $"yields ~{plant.AverageCropCount} {DisplayCrop(plant.Crop)} ({plant.Crop.Stars}★, sells {plant.Crop.GetSellPrice()}g)"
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
                entries.Add($"{crop.Name} ({crop.Stars}★): base {crop.BaseSellPrice}g, sell price {crop.GetSellPrice()}g");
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

    private static bool TryParseAction(string response, out string commandLine)
    {
        commandLine = null;
        if (string.IsNullOrWhiteSpace(response)) return false;

        string text = response.Trim();
        if (text.StartsWith("```", StringComparison.Ordinal))
        {
            int firstLineEnd = text.IndexOf('\n');
            int closingFence = text.LastIndexOf("```", StringComparison.Ordinal);
            if (firstLineEnd >= 0 && closingFence > firstLineEnd)
                text = text.Substring(firstLineEnd + 1, closingFence - firstLineEnd - 1).Trim();
        }

        string firstLine = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim();
        const string actionPrefix = "ACTION:";
        if (firstLine == null || !firstLine.StartsWith(actionPrefix, StringComparison.OrdinalIgnoreCase))
            return false;

        commandLine = firstLine.Substring(actionPrefix.Length).Trim();
        return commandLine.Length > 0;
    }

    private static bool IsProtectedCommand(string commandName) =>
        commandName != null && (commandName.StartsWith("dev_", StringComparison.OrdinalIgnoreCase) ||
                                commandName.StartsWith("debug_", StringComparison.OrdinalIgnoreCase));

    // ============================================================
    // MCP & CLI COMMANDS
    // ============================================================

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
                result.goals.Add($"{g.amount} {g.cropName} ({g.stars}★)");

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
    private string GetLevelGoals(int levelId = -1) => BuildCompactLevelSummary(levelId, includeDifficultyAnalysis: false, QueryLanguage.English);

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
                if (entry.Key != null) crops.Add($"{entry.Value} {DisplayCrop(entry.Key)} ({entry.Key.Stars}★)");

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
    private string GetNextMove() => BuildSmartNextMoveSummary(QueryLanguage.English);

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

    [Preserve, Command("Complete every configured level; requires debug mode", Name = "dev_complete_all_levels")]
    private string DevCompleteAllLevels()
    {
        if (!devModeUnlocked)
            return "Debug mode is locked. Enter it with cli debug_mode <code>.";
        if (!LevelsManager.HasInstance)
            return "LevelsManager is unavailable.";

        int completed = LevelsManager.Instance.CompleteAllLevelsForDevelopment();
        return completed > 0
            ? $"Completed {completed} remaining levels."
            : "No remaining levels to complete.";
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
