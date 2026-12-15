using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using UnityEngine;

namespace LgTyLib.Modules.ConsoleCommand
{
    /// <summary>
    /// Core. Cmd.Run("heal 10")  |  Cmd.Call("heal", "10")  |  Cmd.Register(this) for instance commands.
    /// Must be called on the Unity main thread.
    /// </summary>
    public static class Cmd
    {
        public sealed class Info
        {
            public string Name, Description;
            public MethodInfo Method;
            public ParameterInfo[] Params;
        }

#if !UNITY_EDITOR
        static readonly string[] SkipAsm =
            { "System", "mscorlib", "netstandard", "Mono.", "Microsoft", "UnityEngine", "UnityEditor", "Unity.", "nunit" };
#endif

        static Dictionary<string, Info> _map;
        static readonly List<object> _targets = new List<object>();

        static Dictionary<string, Info> Map => _map ??= Scan();
        public static IEnumerable<Info> All => Map.Values.OrderBy(c => c.Name);

        public static bool TryGetInfo(string name, out Info info) =>
            Map.TryGetValue(name ?? "", out info);

        /// <summary>Bind an instance so its [Command] instance methods can run (e.g. in OnEnable). Unregistered MonoBehaviours are auto-found in scene.</summary>
        public static void Register(object target)
        {
            if (target == null) return;
            _targets.RemoveAll(o => o == null || (o is UnityEngine.Object u && !u) || ReferenceEquals(o, target));
            _targets.Add(target);
        }

        public static void Unregister(object target) => _targets.Remove(target);

        /// <summary>Run a text line, e.g. "spawn Orc 3 1,0,2". Never throws; returns result or "error: ...".</summary>
        public static string Run(string line)
        {
            var t = Split(line ?? "");
            if (t.Count == 0) return "";
            try { return Call(t[0], t.Skip(1).ToArray())?.ToString() ?? "ok"; }
            catch (Exception e) { return "error: " + e.Message; }
        }

        /// <summary>Call by name with string args (missing args use C# default values). Throws on failure.</summary>
        public static object Call(string name, params string[] args)
        {
            if (!Map.TryGetValue(name ?? "", out var c)) throw new Exception($"unknown command '{name}' (try: help)");
            var ps = c.Params;
            var v = new object[ps.Length];
            for (int i = 0; i < ps.Length; i++)
            {
                var s = i < args.Length ? args[i] : null;
                if (s != null) v[i] = Parse(s, ps[i].ParameterType);
                else if (ps[i].HasDefaultValue) v[i] = ps[i].DefaultValue;
                else throw new Exception($"missing <{ps[i].Name}>. usage: {Usage(c)}");
            }

            object target = null;
            if (!c.Method.IsStatic && (target = FindTarget(c.Method.DeclaringType)) == null)
                throw new Exception($"no instance of {c.Method.DeclaringType.Name}: call Cmd.Register(this) or add it to the scene");

            try { return c.Method.Invoke(target, v); }
            catch (TargetInvocationException e) { throw e.InnerException ?? e; }
        }

        public static string Usage(Info c) =>
            c.Name + string.Concat(c.Params.Select(p => p.HasDefaultValue ? $" [{p.Name}]" : $" <{p.Name}>"));

        [Command("Connection / game state check")]
        static string Status() =>
            $"ok | {Application.productName} | Unity {Application.unityVersion} | scene {UnityEngine.SceneManagement.SceneManager.GetActiveScene().name} | playing {Application.isPlaying} | {All.Count()} commands";

        [Command("List all commands")]
        static string Help() => string.Join("\n", All.Select(c => $"{Usage(c)}  - {c.Description}"));

        // ---------------------------------------------------------------- internals

        static Dictionary<string, Info> Scan()
        {
            var map = new Dictionary<string, Info>(StringComparer.OrdinalIgnoreCase);
#if UNITY_EDITOR
            foreach (var m in UnityEditor.TypeCache.GetMethodsWithAttribute<CommandAttribute>()) Add(map, m); // Unity-cached, near instant
#else
            const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var an = asm.GetName().Name;
                if (asm.IsDynamic || SkipAsm.Any(an.StartsWith)) continue;
                Type[] types;
                try { types = asm.GetTypes(); }
                catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }
                foreach (var t in types)
                foreach (var m in t.GetMethods(F))
                    if (m.IsDefined(typeof(CommandAttribute), false)) Add(map, m);
            }
#endif
            return map;
        }

        static void Add(Dictionary<string, Info> map, MethodInfo m)
        {
            if (m.IsGenericMethod) return;
            var a = (CommandAttribute)m.GetCustomAttribute(typeof(CommandAttribute), false);
            var name = a.Name ?? m.Name;
            map[name] = new Info { Name = name, Description = a.Description, Method = m, Params = m.GetParameters() };
        }

        static object FindTarget(Type t)
        {
            foreach (var o in _targets)
                if (t.IsInstanceOfType(o) && !(o is UnityEngine.Object u && !u)) return o;
            return typeof(UnityEngine.Object).IsAssignableFrom(t) ? UnityEngine.Object.FindFirstObjectByType(t) : null;
        }

        // Pure System.Text.Json. Any serializable type: numbers, bool, enums, arrays, lists, Vector3, classes...
        static readonly JsonSerializerOptions Opt = new JsonSerializerOptions
        {
            IncludeFields = true,                       // Unity structs (Vector3, Quaternion, Color) use public fields
            PropertyNameCaseInsensitive = true,
            NumberHandling = JsonNumberHandling.AllowReadingFromString,
            Converters = { new JsonStringEnumConverter() }
        };

        static object Parse(string s, Type t)
        {
            if (t == typeof(string)) return s;
            try { return JsonSerializer.Deserialize(s, t, Opt); }                                     // 5, true, [1,2], {"x":1,...}
            catch (JsonException first)
            {
                try { return JsonSerializer.Deserialize(JsonSerializer.Serialize(s), t, Opt); }       // bare text, e.g. enum Orc
                catch (JsonException) { throw new Exception($"bad {t.Name} '{s}': {first.Message}"); } // report the real JSON error
            }
        }

        static List<string> Split(string line) // whitespace split, "quoted strings" / 'single-quoted' / JSON {...} kept together
        {
            var r = new List<string>();
            var sb = new StringBuilder();
            char quote = '\0';
            bool escaped = false;
            int d = 0; // depth inside {...} / [...] : kept verbatim (quotes included) so JSON survives
            foreach (var ch in line)
            {
                if (escaped)
                {
                    sb.Append(ch);
                    escaped = false;
                    continue;
                }
                if (ch == '\\' && d == 0 && quote != '\0')
                {
                    escaped = true;
                    continue;
                }
                if ((ch == '"' || ch == '\'') && d == 0)
                {
                    if (quote == '\0') quote = ch;
                    else if (quote == ch) quote = '\0';
                    else sb.Append(ch);
                }
                else if (quote == '\0' && (ch == '{' || ch == '[')) { d++; sb.Append(ch); }
                else if (quote == '\0' && (ch == '}' || ch == ']')) { d--; sb.Append(ch); }
                else if (char.IsWhiteSpace(ch) && quote == '\0' && d <= 0)
                {
                    if (sb.Length > 0) { r.Add(sb.ToString()); sb.Clear(); }
                }
                else sb.Append(ch);
            }
            if (sb.Length > 0) r.Add(sb.ToString());
            return r;
        }
    }
}