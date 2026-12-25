using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using UnityEngine;

namespace LgTyLib.Modules.ConsoleCommand
{
    /// <summary>
    /// Drop on any GameObject (Editor / Development builds only).
    ///   CLI : ucmd heal 10          (launcher written to the project root on Play; or curl -d "heal 10" http://127.0.0.1:8765/run)
    ///   Check: curl http://127.0.0.1:8765/status
    ///   MCP : http://127.0.0.1:8765/mcp   (streamable HTTP, tools = your [Command]s; .mcp.json is written for Claude Code)
    /// Needs System.Text.Json (built into the Unity 6.5+ editor / CoreCLR; older Unity: import the DLL).
    /// </summary>
    public class CommandServer : MonoBehaviour
    {
        [Min(1)] public int port = 8765;
        [Min(0)] public int fallbackPortAttempts = 10;
        public bool writeProjectFiles = true; // Editor only: write ucmd launchers + .mcp.json into the project root

        HttpListener _http;
        readonly ConcurrentQueue<Action> _q = new ConcurrentQueue<Action>();

        void OnEnable()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Application.runInBackground = true;
            int requestedPort = Mathf.Clamp(port, 1, 65535);
            int lastPort = Mathf.Min(65535, requestedPort + Mathf.Max(0, fallbackPortAttempts));
            Exception lastError = null;

            for (int candidatePort = requestedPort; candidatePort <= lastPort; candidatePort++)
            {
                var listener = new HttpListener();
                listener.Prefixes.Add($"http://127.0.0.1:{candidatePort}/"); // localhost only
                try
                {
                    listener.Start();
                    _http = listener;
                    port = candidatePort;
                    break;
                }
                catch (Exception e)
                {
                    lastError = e;
                    try { listener.Close(); } catch { }

                    if (!IsAddressInUse(e))
                    {
                        Debug.LogError($"[CommandServer] cannot listen on port {candidatePort}: {e.Message}");
                        enabled = false;
                        return;
                    }
                }
            }

            if (_http == null)
            {
                Debug.LogError($"[CommandServer] cannot listen on ports {requestedPort}-{lastPort}: {lastError?.Message}");
                enabled = false;
                return;
            }

            var activeListener = _http;
            Task.Run(() => Loop(activeListener));
            if (port != requestedPort)
                Debug.LogWarning($"[CommandServer] port {requestedPort} is already in use; listening on fallback port {port} instead.");
            else
                Debug.Log($"[CommandServer] listening on http://127.0.0.1:{port}/");
#if UNITY_EDITOR
            if (writeProjectFiles) WriteProjectFiles();
#endif
#else
            enabled = false;
#endif
        }

        static bool IsAddressInUse(Exception exception)
        {
            return exception is HttpListenerException listenerException &&
                (listenerException.ErrorCode == 183 || listenerException.ErrorCode == 10048);
        }

        void OnDisable()
        {
            HttpListener listener = _http;
            _http = null;
            try { listener?.Stop(); } catch { }
            try { listener?.Close(); } catch { }
            while (_q.TryDequeue(out _)) { }
        }
        void Update() { while (_q.TryDequeue(out var a)) a(); }

#if UNITY_EDITOR
        // Nobody should type the port: write short launchers + MCP config into the project root.
        void WriteProjectFiles()
        {
            var root = Path.GetDirectoryName(Application.dataPath);
            var url = $"http://127.0.0.1:{port}";
            Save(Path.Combine(root, "ucmd.cmd"), $"@echo.%*|curl -s --connect-timeout 2 --data-binary @- {url}/run || (echo ucmd: cannot reach Unity at {url} - is Play mode on and CommandServer enabled? & exit /b 1)\r\n"); // Windows: ucmd status
            Save(Path.Combine(root, "ucmd"), $"#!/bin/sh\ncurl -s --connect-timeout 2 -d \"$*\" {url}/run || {{ echo \"ucmd: cannot reach Unity at {url} - is Play mode on and CommandServer enabled?\" >&2; exit 1; }}\n"); // mac/linux: ./ucmd status

            var file = Path.Combine(root, ".mcp.json"); // Claude Code picks this up automatically
            var cfg = (File.Exists(file) ? JsonNode.Parse(File.ReadAllText(file)) : null) as JsonObject ?? new JsonObject();
            var servers = cfg["mcpServers"] as JsonObject;
            if (servers == null) { servers = new JsonObject(); cfg["mcpServers"] = servers; }
            servers["unity"] = new JsonObject { ["type"] = "http", ["url"] = url + "/mcp" }; // other servers are kept
            Save(file, cfg.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        }

        static void Save(string path, string text)
        {
            if (!File.Exists(path) || File.ReadAllText(path) != text) File.WriteAllText(path, text);
        }
#endif

        async Task Loop(HttpListener listener)
        {
            while (listener.IsListening)
            {
                try { _ = Handle(await listener.GetContextAsync()); }
                catch { if (!listener.IsListening) break; } // stop only when closed on purpose (OnDisable)
            }
        }

        async Task Handle(HttpListenerContext c)
        {
            bool mcp = c.Request.Url.AbsolutePath == "/mcp";
            string res; int code = 200;
            c.Response.Headers["Access-Control-Allow-Origin"] = "*";
            c.Response.Headers["Access-Control-Allow-Methods"] = "GET, POST, OPTIONS";
            c.Response.Headers["Access-Control-Allow-Headers"] = "Content-Type, Accept, Mcp-Session-Id";

            try
            {
                if (c.Request.HttpMethod == "OPTIONS")
                {
                    res = "";
                    code = 204;
                }
                else
                {
                    var body = await new StreamReader(c.Request.InputStream, Encoding.UTF8).ReadToEndAsync();
                    if (mcp && c.Request.HttpMethod != "POST") { res = ""; code = 405; }
                    else if (mcp) { res = await Main(() => Mcp(body)); if (res == null) code = 202; }
                    else
                    {
                        var line = c.Request.Url.AbsolutePath == "/status" ? "status" : body.Length > 0 ? body : c.Request.QueryString["c"] ?? "help";
                        res = await Main(() => Cmd.Run(line));
                    }
                }
            }
            catch (Exception e) { res = mcp ? JsonRpcError(null, -32603, e.Message) : e.Message; code = mcp ? 200 : 500; }

            var buf = Encoding.UTF8.GetBytes(mcp ? res ?? "" : (string.IsNullOrEmpty(res) ? "" : res + "\n"));
            c.Response.StatusCode = code;
            if (code != 204 && code != 202)
                c.Response.ContentType = mcp ? "application/json; charset=utf-8" : "text/plain; charset=utf-8";
            if (buf.Length > 0)
                c.Response.OutputStream.Write(buf, 0, buf.Length);
            c.Response.Close();
        }

        Task<T> Main<T>(Func<T> f) // run on Unity main thread
        {
            var tcs = new TaskCompletionSource<T>();
            _q.Enqueue(() => { try { tcs.SetResult(f()); } catch (Exception e) { tcs.SetException(e); } });
            return tcs.Task;
        }

        // ------------------------------------------------------------ MCP (JSON-RPC 2.0)

        static string Mcp(string body)
        {
            if (string.IsNullOrWhiteSpace(body))
                return JsonRpcError(null, -32700, "Empty JSON-RPC payload");

            JsonNode parsed;
            try { parsed = JsonNode.Parse(body); }
            catch (Exception e) { return JsonRpcError(null, -32700, "Parse error: " + e.Message); }

            if (parsed is JsonArray batch)
            {
                var replies = new JsonArray();
                foreach (var item in batch)
                {
                    var single = HandleRpcObject(item as JsonObject);
                    if (single != null) replies.Add(single);
                }
                return replies.Count > 0 ? replies.ToJsonString() : null;
            }

            if (parsed is not JsonObject req)
                return JsonRpcError(null, -32600, "Invalid Request");

            var response = HandleRpcObject(req);
            return response?.ToJsonString();
        }

        static JsonObject HandleRpcObject(JsonObject req)
        {
            if (req == null)
                return BuildJsonRpcError(null, -32600, "Invalid Request");

            var id = req["id"];
            if (id == null) return null; // notification (e.g. notifications/initialized), no reply

            var method = (string)req["method"];
            if (string.IsNullOrEmpty(method))
                return BuildJsonRpcError(id, -32600, "Invalid Request: missing method");

            JsonNode r = method switch
            {
                "initialize" => new JsonObject
                {
                    ["protocolVersion"] = (string)req["params"]?["protocolVersion"] ?? "2025-03-26",
                    ["capabilities"] = new JsonObject { ["tools"] = new JsonObject { ["listChanged"] = false } },
                    ["serverInfo"] = new JsonObject { ["name"] = "unity-commands", ["version"] = "1.1" }
                },
                "tools/list" => new JsonObject { ["tools"] = new JsonArray(Cmd.All.Select(c => (JsonNode)Tool(c)).ToArray()) },
                "tools/call" => ToolCall(req["params"]),
                "resources/list" => new JsonObject { ["resources"] = new JsonArray() },
                "prompts/list" => new JsonObject { ["prompts"] = new JsonArray() },
                "ping" => new JsonObject(),
                _ => null
            };

            if (r != null)
                return new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id.DeepClone(), ["result"] = r };

            return BuildJsonRpcError(id, -32601, $"Method not found: {method}");
        }

        static string JsonRpcError(JsonNode id, int code, string message) =>
            BuildJsonRpcError(id, code, message).ToJsonString();

        static JsonObject BuildJsonRpcError(JsonNode id, int code, string message) => new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id?.DeepClone(),
            ["error"] = new JsonObject { ["code"] = code, ["message"] = message }
        };

        static JsonObject Tool(Cmd.Info c)
        {
            var props = new JsonObject();
            foreach (var p in c.Params)
                props[p.Name] = BuildParamSchema(p);

            return new JsonObject
            {
                ["name"] = c.Name,
                ["description"] = c.Description,
                ["inputSchema"] = new JsonObject
                {
                    ["type"] = "object",
                    ["properties"] = props,
                    ["required"] = new JsonArray(c.Params.Where(p => !p.HasDefaultValue).Select(p => (JsonNode)p.Name).ToArray()),
                    ["additionalProperties"] = false
                }
            };
        }

        static JsonObject BuildParamSchema(ParameterInfo p)
        {
            var schema = BuildTypeSchema(p.ParameterType);
            if (p.HasDefaultValue && p.DefaultValue != null)
            {
                if (p.ParameterType.IsEnum) schema["default"] = p.DefaultValue.ToString();
                else if (p.DefaultValue is bool b) schema["default"] = b;
                else if (p.DefaultValue is int i) schema["default"] = i;
                else if (p.DefaultValue is long l) schema["default"] = l;
                else if (p.DefaultValue is float f) schema["default"] = f;
                else if (p.DefaultValue is double d) schema["default"] = d;
                else if (p.DefaultValue is string s) schema["default"] = s;
            }
            return schema;
        }

        static JsonObject BuildTypeSchema(Type t)
        {
            var nullable = Nullable.GetUnderlyingType(t);
            if (nullable != null) t = nullable;

            var schema = new JsonObject { ["type"] = JsonType(t) };
            if (t.IsEnum)
            {
                schema["enum"] = new JsonArray(Enum.GetNames(t).Select(n => (JsonNode)n).ToArray());
            }
            else if (t.IsArray)
            {
                schema["items"] = BuildTypeSchema(t.GetElementType());
            }
            else if (t.IsGenericType && typeof(System.Collections.IEnumerable).IsAssignableFrom(t) && t != typeof(string))
            {
                var elemType = t.GetGenericArguments().FirstOrDefault();
                if (elemType != null) schema["items"] = BuildTypeSchema(elemType);
            }
            else if (t == typeof(Vector3) || t == typeof(Vector2) || t == typeof(Quaternion))
            {
                var objProps = new JsonObject
                {
                    ["x"] = new JsonObject { ["type"] = "number" },
                    ["y"] = new JsonObject { ["type"] = "number" }
                };
                if (t == typeof(Vector3) || t == typeof(Quaternion))
                    objProps["z"] = new JsonObject { ["type"] = "number" };
                if (t == typeof(Quaternion))
                    objProps["w"] = new JsonObject { ["type"] = "number" };
                schema["properties"] = objProps;
            }
            return schema;
        }

        static JsonObject ToolCall(JsonNode p)
        {
            var name = (string)p?["name"];
            if (string.IsNullOrWhiteSpace(name))
                return ToolError("Missing tool name.");

            if (!Cmd.TryGetInfo(name, out var info))
                return ToolError($"Unknown tool '{name}'. Call tools/list to see available tools.");

            var a = p["arguments"] as JsonObject;
            var args = info.Params.Select(x => Str(a?[x.Name])).ToArray();

            string text; bool err = false;
            try { text = Cmd.Call(info.Name, args)?.ToString() ?? "ok"; }
            catch (Exception e) { text = e.Message; err = true; }

            return new JsonObject
            {
                ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }),
                ["isError"] = err
            };
        }

        static JsonObject ToolError(string message) => new JsonObject
        {
            ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = message }),
            ["isError"] = true
        };

        // JSON string value -> raw text, anything else (number, bool, object, array) -> its JSON text
        static string Str(JsonNode t) =>
            t == null ? null : t is JsonValue v && v.TryGetValue<string>(out var s) ? s : t.ToJsonString();

        static string JsonType(Type t) =>
            t == typeof(bool) ? "boolean" :
            t == typeof(float) || t == typeof(double) || t == typeof(decimal) ? "number" :
            t.IsPrimitive && t != typeof(char) ? "integer" :
            t == typeof(string) || t.IsEnum ? "string" :
            t.IsArray || typeof(System.Collections.IEnumerable).IsAssignableFrom(t) ? "array" :
            "object"; // Vector3 => {"x":1,"y":2,"z":3}, custom classes => their fields
    }
}