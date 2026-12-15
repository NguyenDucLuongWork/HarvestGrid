
using System.Collections.Generic;
using UnityEngine;

namespace LgTyLib.Modules
{
    public class FPSDisplayer : MonoBehaviour
    {
        public enum ScreenAnchor
        {
            TopLeft,
            TopRight,
            BottomLeft,
            BottomRight
        }

        public enum LogTypeFilter
        {
            All,
            WarningsAndErrors,
            ErrorsOnly
        }

        private struct LogEntry
        {
            public string message;
            public string stackTrace;
            public LogType type;
        }

        [Header("Display")]
        public ScreenAnchor anchor = ScreenAnchor.TopRight;
        public Vector2 offset = new Vector2(12, 12);
        public Vector2 size = new Vector2(450, 500);
        public int fontSize = 18;
        public int padding = 10;

        [Header("FPS")]
        public bool showFPS = true;
        public float updateInterval = 0.25f;
        public bool showMilliseconds = true;

        [Header("Console")]
        public bool showConsole = true;
        public int maxLogs = 100;
        public bool collapseDuplicates = true;
        public bool showStackTrace = false;
        public LogTypeFilter logFilter = LogTypeFilter.All;

        [Header("Appearance")]
        public Color textColor = Color.white;
        public Color backgroundColor = new Color(0, 0, 0, 0.8f);
        public Color infoColor = Color.white;
        public Color warningColor = Color.yellow;
        public Color errorColor = new Color(1f, 0.35f, 0.35f);

        private readonly List<LogEntry> logs = new();
        private readonly object logLock = new();

        private float deltaTime;
        private float fps;
        private float updateTimer;

        private Vector2 scrollPosition;
        private GUIStyle labelStyle;
        private GUIStyle logStyle;
        private GUIStyle backgroundStyle;
        private GUIStyle buttonStyle;

        private Texture2D backgroundTexture;
        private int logVersion = -1;
        private int styleFontSize = -1;

        private int errorCount;
        private int warningCount;

        private void OnEnable()
        {
            Application.logMessageReceivedThreaded += HandleLog;
        }

        private void OnDisable()
        {
            Application.logMessageReceivedThreaded -= HandleLog;
        }

        private void Update()
        {
            deltaTime +=
                (Time.unscaledDeltaTime - deltaTime) * 0.1f;

            updateTimer += Time.unscaledDeltaTime;

            if (updateTimer >= updateInterval)
            {
                fps = deltaTime > 0f ? 1f / deltaTime : 0f;
                updateTimer = 0f;
            }
        }

        private void HandleLog(
            string message,
            string stackTrace,
            LogType type)
        {
            lock (logLock)
            {
                if (collapseDuplicates && logs.Count > 0)
                {
                    int last = logs.Count - 1;

                    if (logs[last].message == message &&
                        logs[last].type == type)
                    {
                        // Keep the latest occurrence as a single entry.
                        logVersion++;
                        return;
                    }
                }

                logs.Add(new LogEntry
                {
                    message = message,
                    stackTrace = stackTrace,
                    type = type
                });

                if (type == LogType.Error ||
                    type == LogType.Exception ||
                    type == LogType.Assert)
                    errorCount++;

                if (type == LogType.Warning)
                    warningCount++;

                while (logs.Count > Mathf.Max(1, maxLogs))
                    logs.RemoveAt(0);

                logVersion++;
            }
        }

        private void OnGUI()
        {
            InitializeStyles();

            float x = anchor == ScreenAnchor.TopRight ||
                      anchor == ScreenAnchor.BottomRight
                ? Screen.width - size.x - offset.x
                : offset.x;

            float y = anchor == ScreenAnchor.BottomLeft ||
                      anchor == ScreenAnchor.BottomRight
                ? Screen.height - size.y - offset.y
                : offset.y;

            Rect rect = new Rect(x, y, size.x, size.y);

            GUI.DrawTexture(rect, backgroundTexture);

            GUILayout.BeginArea(
                new Rect(
                    rect.x + padding,
                    rect.y + padding,
                    rect.width - padding * 2,
                    rect.height - padding * 2
                )
            );

            DrawHeader();

            if (showConsole)
                DrawConsole();

            GUILayout.EndArea();
        }

        private void DrawHeader()
        {
            GUILayout.BeginHorizontal();

            if (showFPS)
            {
                string fpsText = $"FPS: {Mathf.RoundToInt(fps)}";

                if (showMilliseconds)
                    fpsText += $" | {deltaTime * 1000f:F1} ms";

                GUILayout.Label(fpsText, labelStyle);
            }

            GUILayout.FlexibleSpace();

            if (showConsole)
            {
                GUILayout.Label(
                    $"<color=#FFFFFF>Logs: {GetLogCount()}</color>",
                    labelStyle
                );
            }

            GUILayout.EndHorizontal();

            if (showConsole)
                GUILayout.Space(8);
        }

        private void DrawConsole()
        {
            GUILayout.BeginHorizontal();

            logFilter = (LogTypeFilter)GUILayout.Toolbar(
                (int)logFilter,
                new[] { "All", "Warn+", "Errors" }
            );

            if (GUILayout.Button("Clear", buttonStyle, GUILayout.Width(65)))
                ClearLogs();

            GUILayout.EndHorizontal();

            GUILayout.Space(5);

            lock (logLock)
            {
                scrollPosition = GUILayout.BeginScrollView(
                    scrollPosition,
                    false,
                    true,
                    GUILayout.ExpandHeight(true)
                );

                for (int i = 0; i < logs.Count; i++)
                {
                    LogEntry entry = logs[i];

                    if (!MatchesFilter(entry.type))
                        continue;

                    string color = GetLogColor(entry.type);

                    string prefix = entry.type switch
                    {
                        LogType.Warning => "[WARN]",
                        LogType.Error => "[ERROR]",
                        LogType.Exception => "[EXCEPTION]",
                        LogType.Assert => "[ASSERT]",
                        _ => "[INFO]"
                    };

                    GUILayout.BeginVertical(
                        GUI.skin.box,
                        GUILayout.ExpandWidth(true)
                    );

                    GUILayout.Label(
                        $"<color={color}>{prefix}</color> {EscapeRichText(entry.message)}",
                        logStyle
                    );

                    if (showStackTrace &&
                        entry.type != LogType.Log &&
                        !string.IsNullOrEmpty(entry.stackTrace))
                    {
                        GUILayout.Label(
                            EscapeRichText(entry.stackTrace),
                            logStyle
                        );
                    }

                    GUILayout.EndVertical();
                }

                GUILayout.EndScrollView();
            }
        }

        private bool MatchesFilter(LogType type)
        {
            return logFilter switch
            {
                LogTypeFilter.All => true,

                LogTypeFilter.WarningsAndErrors =>
                    type != LogType.Log,

                LogTypeFilter.ErrorsOnly =>
                    type == LogType.Error ||
                    type == LogType.Exception ||
                    type == LogType.Assert,

                _ => true
            };
        }

        private string GetLogColor(LogType type)
        {
            Color color = type switch
            {
                LogType.Warning => warningColor,
                LogType.Error => errorColor,
                LogType.Exception => errorColor,
                LogType.Assert => errorColor,
                _ => infoColor
            };

            return ColorUtility.ToHtmlStringRGBA(color);
        }

        private string EscapeRichText(string value)
        {
            return value
                .Replace("&", "&amp;")
                .Replace("<", "&lt;")
                .Replace(">", "&gt;");
        }

        private int GetLogCount()
        {
            lock (logLock)
                return logs.Count;
        }

        private void ClearLogs()
        {
            lock (logLock)
            {
                logs.Clear();
                errorCount = 0;
                warningCount = 0;
                logVersion++;
            }

            scrollPosition = Vector2.zero;
        }

        private void InitializeStyles()
        {
            if (labelStyle != null &&
                styleFontSize == fontSize)
                return;

            styleFontSize = fontSize;

            labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = fontSize,
                fontStyle = FontStyle.Bold,
                richText = true,
                wordWrap = true,
                normal = { textColor = textColor }
            };

            logStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.Max(10, fontSize - 2),
                richText = true,
                wordWrap = true,
                normal = { textColor = textColor },
                padding = new RectOffset(5, 5, 4, 4)
            };

            buttonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = Mathf.Max(10, fontSize - 2)
            };

            backgroundStyle = GUI.skin.box;

            if (backgroundTexture != null)
                Destroy(backgroundTexture);

            backgroundTexture = new Texture2D(1, 1);
            backgroundTexture.SetPixel(0, 0, backgroundColor);
            backgroundTexture.Apply();
        }

        private void OnDestroy()
        {
            if (backgroundTexture != null)
                Destroy(backgroundTexture);
        }
    }
}
