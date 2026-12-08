using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Net;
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
        public int port = 8765;
        public bool writeProjectFiles = true; // Editor only: write ucmd launchers + .mcp.json into the project root

        HttpListener _http;
        readonly ConcurrentQueue<Action> _q = new ConcurrentQueue<Action>();

        void OnEnable()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Application.runInBackground = true;
            _http = new HttpListener();
            _http.Prefixes.Add($"http://127.0.0.1:{port}/"); // localhost only
            try { _http.Start(); }
            catch (Exception e) { Debug.LogError($"[CommandServer] cannot listen on port {port}: {e.Message}"); enabled = false; return; }
            Task.Run(Loop);
            Debug.Log($"[CommandServer] listening on http://127.0.0.1:{port}/");
#if UNITY_EDITOR
            if (writeProjectFiles) WriteProjectFiles();
#endif
#else
            enabled = false;
#endif
        }

        void OnDisable() => _http?.Abort(); // drop open connections at once, never wait on a client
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

        async Task Loop()
        {
            while (_http.IsListening)
            {
                try { _ = Handle(await _http.GetContextAsync()); }
                catch { if (!_http.IsListening) break; } // stop only when closed on purpose (OnDisable)
            }
        }

        async Task Handle(HttpListenerContext c)
        {
            bool mcp = c.Request.Url.AbsolutePath == "/mcp";
            string res; int code = 200;
            try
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
            catch (Exception e) { res = e.Message; code = 500; }

            var buf = Encoding.UTF8.GetBytes(mcp ? res ?? "" : res + "\n");
            c.Response.StatusCode = code;
            c.Response.ContentType = mcp ? "application/json" : "text/plain; charset=utf-8";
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
            var req = JsonNode.Parse(body);
            var id = req["id"];
            if (id == null) return null; // notification, no reply

            JsonNode r = (string)req["method"] switch
            {
                "initialize" => new JsonObject
                {
                    ["protocolVersion"] = (string)req["params"]?["protocolVersion"] ?? "2025-03-26",
                    ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
                    ["serverInfo"] = new JsonObject { ["name"] = "unity-commands", ["version"] = "1.0" }
                },
                "tools/list" => new JsonObject { ["tools"] = new JsonArray(Cmd.All.Select(c => (JsonNode)Tool(c)).ToArray()) },
                "tools/call" => ToolCall(req["params"]),
                "ping" => new JsonObject(),
                _ => null
            };

            var res = new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id.DeepClone() };
            if (r != null) res["result"] = r;
            else res["error"] = new JsonObject { ["code"] = -32601, ["message"] = "method not found" };
            return res.ToJsonString();
        }

        static JsonObject Tool(Cmd.Info c)
        {
            var props = new JsonObject();
            foreach (var p in c.Params) props[p.Name] = new JsonObject { ["type"] = JsonType(p.ParameterType) };
            return new JsonObject
            {
                ["name"] = c.Name,
                ["description"] = c.Description,
                ["inputSchema"] = new JsonObject
                {
                    ["type"] = "object",
                    ["properties"] = props,
                    ["required"] = new JsonArray(c.Params.Where(p => !p.HasDefaultValue).Select(p => (JsonNode)p.Name).ToArray())
                }
            };
        }

        static JsonObject ToolCall(JsonNode p)
        {
            var name = (string)p["name"];
            var a = p["arguments"] as JsonObject;
            var info = Cmd.All.FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            var args = info?.Params.Select(x => Str(a?[x.Name])).ToArray() ?? new string[0];

            string text; bool err = false;
            try { text = Cmd.Call(name, args)?.ToString() ?? "ok"; }
            catch (Exception e) { text = e.Message; err = true; }

            return new JsonObject
            {
                ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }),
                ["isError"] = err
            };
        }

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