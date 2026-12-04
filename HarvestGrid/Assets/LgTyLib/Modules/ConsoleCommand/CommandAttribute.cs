using System;

namespace LgTyLib.Modules.ConsoleCommand
{
    /// <summary>Mark any static/instance method: [Command("Heal player")]. Name defaults to method name.</summary>
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class CommandAttribute : Attribute
    {
        public string Description;
        public string Name; // optional override: [Command("desc", Name = "hp")]
        public CommandAttribute(string description = "") => Description = description;
    }
}