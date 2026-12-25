using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace LgTyLib.DebugPanel
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PanelRenderer))]
    public sealed class DebugPanelManager : MonoBehaviour
    {
        private const int MaxLogs = 500;
        private const int MaxDetailLength = 5000;
        private const int TopSortingOrder = 32767;
        private const float FpsInterval = 0.5f;

        private sealed class LogEntry
        {
            public string Title;
            public string Message;
            public string StackTrace;
            public LogType Type;
        }

        private static readonly ConcurrentQueue<LogEntry> Pending = new ConcurrentQueue<LogEntry>();
        private static DebugPanelManager _instance;

        private readonly List<LogEntry> _logs = new List<LogEntry>();
        private readonly List<LogEntry> _filtered = new List<LogEntry>();

        private PanelRenderer _panelRenderer;
        private PanelSettings _panelSettings;
        private VisualElement _root;
        private Label _fpsLabel;
        private Label _detailLabel;
        private Button _expandButton;
        private ListView _logList;
        private Toggle _logToggle;
        private Toggle _warningToggle;
        private Toggle _errorToggle;
        private Toggle _autoScrollToggle;

        private int _logCount;
        private int _warningCount;
        private int _errorCount;
        private int _frames;
        private float _elapsed;
        private bool _visible;
        private bool _collapsed;
        private bool _dirty = true;

        public static bool IsVisible => _instance != null && _instance._visible;

        public static void Toggle() => SetVisible(!IsVisible);
        public static void Show() => SetVisible(true);
        public static void Hide() => SetVisible(false);

        public static void SetVisible(bool visible)
        {
            if (_instance == null)
            {
                // Trường hợp được gọi trước khi Awake chạy (GameObject đang tắt).
                var found = FindAnyObjectByType<DebugPanelManager>(FindObjectsInactive.Include);
                if (found == null)
                {
                    if (visible) Debug.LogError("[DebugPanel] Không tìm thấy DebugPanelManager trong scene.");
                    return;
                }

                _instance = found;
                found.gameObject.SetActive(true);
            }

            _instance.ApplyVisible(visible);
        }

        // Bắt log ngay từ khi game khởi động, kể cả khi panel chưa được mở.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Initialize()
        {
            _instance = null;
            ClearPending();
            Application.logMessageReceivedThreaded -= OnLogReceived;
            Application.logMessageReceivedThreaded += OnLogReceived;
        }

        // Có thể được gọi từ thread khác: không đụng vào UI và không gọi Debug.Log ở đây.
        private static void OnLogReceived(string message, string stackTrace, LogType type)
        {
            message = message ?? string.Empty;
            int newLine = message.IndexOf('\n');
            string firstLine = newLine >= 0 ? message.Substring(0, newLine) : message;
            if (firstLine.Length > 200) firstLine = firstLine.Substring(0, 200) + "...";

            Pending.Enqueue(new LogEntry
            {
                Title = $"[{DateTime.Now:HH:mm:ss}] {firstLine}",
                Message = message,
                StackTrace = stackTrace,
                Type = type
            });

            while (Pending.Count > MaxLogs) Pending.TryDequeue(out _);
        }

        private static void ClearPending()
        {
            while (Pending.TryDequeue(out _)) { }
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;
            transform.SetParent(null);
            DontDestroyOnLoad(gameObject);

            _panelRenderer = GetComponent<PanelRenderer>();
            if (_panelRenderer.panelSettings == null)
            {
                Debug.LogError("[DebugPanel] Panel Renderer chưa được gán Panel Settings.", this);
                return;
            }

            // Dùng bản copy để panel khác dùng chung asset không bị đổi sorting order.
            _panelSettings = Instantiate(_panelRenderer.panelSettings);
            _panelSettings.sortingOrder = TopSortingOrder;
            _panelRenderer.panelSettings = _panelSettings;
        }

        private void OnEnable()
        {
            if (_panelRenderer != null) _panelRenderer.RegisterUIReloadCallback(OnUIReload);
        }

        private void OnDisable()
        {
            if (_panelRenderer != null) _panelRenderer.UnregisterUIReloadCallback(OnUIReload);
        }

        private void OnUIReload(PanelRenderer panelRenderer, VisualElement documentRoot, int version)
        {
            var debugRoot = documentRoot.Q("debugRoot");
            if (debugRoot == null)
            {
                Debug.LogError("[DebugPanel] Source Asset của Panel Renderer không phải DebugPanel.uxml.", this);
                return;
            }

            if (debugRoot == _root) return; // đã bind rồi

            // Kéo các container cha ra full màn hình và không chặn input của game.
            for (var e = debugRoot; e != null; e = e.parent)
            {
                e.pickingMode = PickingMode.Ignore;
                e.StretchToParentSize();
                if (e == documentRoot) break;
            }

            Bind(debugRoot);
        }

        private void Bind(VisualElement debugRoot)
        {
            _root = debugRoot;
            _fpsLabel = _root.Q<Label>("fpsLabel");
            _detailLabel = _root.Q<Label>("detailLabel");
            _detailLabel.enableRichText = false; // tránh mất ký tự <T> trong stack trace
            _logList = _root.Q<ListView>("logList");
            _logToggle = _root.Q<Toggle>("logToggle");
            _warningToggle = _root.Q<Toggle>("warningToggle");
            _errorToggle = _root.Q<Toggle>("errorToggle");
            _autoScrollToggle = _root.Q<Toggle>("autoScrollToggle");

            _logList.itemsSource = _filtered;
            _logList.makeItem = () =>
            {
                var label = new Label { enableRichText = false };
                label.AddToClassList("log-item");
                return label;
            };
            _logList.bindItem = (element, index) =>
            {
                var entry = _filtered[index];
                var label = (Label)element;
                label.text = entry.Title;
                label.EnableInClassList("log-item--warning", entry.Type == LogType.Warning);
                label.EnableInClassList("log-item--error", IsError(entry.Type));
            };
            _logList.selectionChanged += OnSelectionChanged;

            _logToggle.RegisterValueChangedCallback(_ => _dirty = true);
            _warningToggle.RegisterValueChangedCallback(_ => _dirty = true);
            _errorToggle.RegisterValueChangedCallback(_ => _dirty = true);

            _root.Q<Button>("clearButton").clicked += Clear;
            _root.Q<Button>("closeButton").clicked += Hide;

            _expandButton = _root.Q<Button>("expandButton");
            _expandButton.clicked += () => SetCollapsed(false);
            _root.Q<Button>("collapseButton").clicked += () => SetCollapsed(true);
            _root.RegisterCallback<GeometryChangedEvent>(_ => ApplySafeArea());

            SetCollapsed(_collapsed);
            ApplyVisible(_visible);
        }

        private void SetCollapsed(bool collapsed)
        {
            _collapsed = collapsed;
            _root.EnableInClassList("debug-root--collapsed", collapsed);
            _dirty = true;
        }

        // Tránh tai thỏ / góc bo trên mobile.
        private void ApplySafeArea()
        {
            float width = _root.resolvedStyle.width;
            if (!(width > 0f)) return;

            float scale = width / Screen.width;
            var area = Screen.safeArea;
            _root.style.paddingLeft = area.xMin * scale + 8f;
            _root.style.paddingRight = (Screen.width - area.xMax) * scale + 8f;
            _root.style.paddingTop = (Screen.height - area.yMax) * scale + 8f;
            _root.style.paddingBottom = area.yMin * scale + 8f;
        }

        private void ApplyVisible(bool visible)
        {
            _visible = visible;
            if (_root != null) _root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            _frames = 0;
            _elapsed = 0f;
            _dirty = true;
        }

        private void Update()
        {
            DrainLogs();
            if (!_visible || _root == null) return;

            UpdateFps();
            if (_dirty && !_collapsed) RefreshList();
        }

        private void DrainLogs()
        {
            while (Pending.TryDequeue(out var entry))
            {
                _logs.Add(entry);
                Count(entry.Type, 1);
                _dirty = true;
            }

            int overflow = _logs.Count - MaxLogs;
            if (overflow <= 0) return;

            for (int i = 0; i < overflow; i++) Count(_logs[i].Type, -1);
            _logs.RemoveRange(0, overflow);
        }

        private void UpdateFps()
        {
            _frames++;
            _elapsed += Time.unscaledDeltaTime;
            if (_elapsed < FpsInterval) return;

            float fps = _frames / _elapsed;
            _fpsLabel.text = $"FPS: {fps:0} ({1000f / fps:0.0} ms)";
            _fpsLabel.EnableInClassList("fps--medium", fps >= 30f && fps < 50f);
            _fpsLabel.EnableInClassList("fps--low", fps < 30f);
            _expandButton.text = $"FPS {fps:0}";
            _frames = 0;
            _elapsed = 0f;
        }

        private void RefreshList()
        {
            _dirty = false;
            _filtered.Clear();
            foreach (var entry in _logs)
            {
                bool show = IsError(entry.Type) ? _errorToggle.value
                    : entry.Type == LogType.Warning ? _warningToggle.value
                    : _logToggle.value;
                if (show) _filtered.Add(entry);
            }

            _logToggle.text = $"Log ({_logCount})";
            _warningToggle.text = $"Warning ({_warningCount})";
            _errorToggle.text = $"Error ({_errorCount})";

            _logList.ClearSelection();
            _logList.RefreshItems();
            if (_autoScrollToggle.value && _filtered.Count > 0) _logList.ScrollToItem(-1);
        }

        private void OnSelectionChanged(IEnumerable<object> selection)
        {
            foreach (var item in selection)
            {
                if (!(item is LogEntry entry)) continue;

                string text = $"{entry.Message}\n\n{entry.StackTrace}";
                _detailLabel.text = text.Length > MaxDetailLength ? text.Substring(0, MaxDetailLength) + "..." : text;
                _autoScrollToggle.value = false;
                return;
            }
        }

        private void Clear()
        {
            ClearPending();
            _logs.Clear();
            _logCount = _warningCount = _errorCount = 0;
            _detailLabel.text = string.Empty;
            _dirty = true;
        }

        private void Count(LogType type, int delta)
        {
            if (IsError(type)) _errorCount += delta;
            else if (type == LogType.Warning) _warningCount += delta;
            else _logCount += delta;
        }

        private static bool IsError(LogType type) =>
            type == LogType.Error || type == LogType.Exception || type == LogType.Assert;

        private void OnDestroy()
        {
            if (_panelSettings != null) Destroy(_panelSettings);
            if (_instance == this) _instance = null;
        }
    }
}