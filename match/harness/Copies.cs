using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using HockeyGM.Match.Online;

/// <summary>
/// Writes core/Online/Copies.g.cs: how a game being played is copied into another of the same setup, field by field, which going back
/// and playing on again (Guest) does sixty times a second. Run it again after adding a field to anything a match keeps:
/// OnlineTests.ACopyHasEverything fails until then.
/// </summary>
internal static class Copies
{
    private static IEnumerable<FieldInfo> Fields(Type t) => t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
    private static bool Ours(Type t) => t.Namespace?.StartsWith("HockeyGM.Match", StringComparison.Ordinal) == true && !t.IsEnum && t.Namespace != "HockeyGM.Match.Contract";
    /// <summary>No references in it.</summary>
    private static bool Plain(Type t) => t.IsPrimitive || t.IsEnum || t.IsValueType && Fields(t).All(f => Plain(f.FieldType));
    /// <summary>Nothing in it changes once it's made, so both games can have the same one.</summary>
    private static bool Shared(Type t) => t == typeof(string) || t.Namespace == "HockeyGM.Match.Contract" || t.Name is "Difficulty" or "MatchOptions" or "SkatingLimits" or "SkillSet";
    private static bool Value(Type t) => Plain(t) || Shared(t) || t.IsValueType && Fields(t).All(f => Value(f.FieldType));
    private static bool List(Type t) => t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>);
    private static bool Map(Type t) => t.IsGenericType && t.GetGenericTypeDefinition() == typeof(Dictionary<,>);

    public static string Write()
    {
        var classes = new List<Type>();
        void Find(Type t)
        {
            if (t.IsArray) Find(t.GetElementType()!);
            else if (t.IsGenericType) foreach (var x in t.GetGenericArguments()) Find(x);
            else if (Ours(t) && t.IsClass && !Shared(t) && !(t.Name is "TickInput" or "CallMenu") && !classes.Contains(t))
            {
                classes.Add(t);
                foreach (var f in Fields(t)) Find(f.FieldType);
            }
        }
        Find(typeof(OnlineGame));
        classes.Remove(typeof(OnlineGame));
        var s = new StringBuilder("// Written by `npm run match -- copies match/core/Online/Copies.g.cs` (harness/Copies.cs). Don't edit it.\nusing HockeyGM.Match.Online;\n");
        foreach (var space in classes.GroupBy(t => t.Namespace).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            s.Append($"\nnamespace {space.Key}\n{{\n");
            s.Append(string.Join("\n", space.OrderBy(t => t.Name, StringComparer.Ordinal).Select(One)));
            s.Append("}\n");
        }
        return s.ToString();
    }

    private static string One(Type t)
    {
        var s = new StringBuilder($"    public sealed partial class {t.Name}\n    {{\n        internal void CopyFrom({t.Name} o)\n        {{\n");
        foreach (var f in Fields(t))
        {
            var property = f.Name.StartsWith("<", StringComparison.Ordinal);
            var name = property ? f.Name.Substring(1, f.Name.IndexOf('>') - 1) : f.Name;
            var type = f.FieldType;
            // Fixed, or a way back to whoever has it, or room to work in.
            if (Value(type) && f.IsInitOnly || type.BaseType == typeof(MulticastDelegate) || type.Name is "MemoryStream" or "TickInput" or "CallMenu" or "TeamAI" or "PeopleControl") continue;
            string line;
            if (Value(type)) line = $"{name} = o.{name};";
            else if (type.IsArray && Value(type.GetElementType()!)) line = f.IsInitOnly ? $"Copy.Array(o.{name}, {name});" : $"Copy.Array(o.{name}, ref {name});";
            else if (type.IsArray && type.GetElementType()!.IsArray) line = $"for (var i = 0; i < {name}.Length; i++) Copy.Array(o.{name}[i], ref {name}[i]);";
            else if (type.IsArray && List(type.GetElementType()!)) line = $"for (var i = 0; i < {name}.Length; i++) Copy.List(o.{name}[i], {name}[i]);";
            else if (type.IsArray) line = $"for (var i = 0; i < {name}.Length; i++) {name}[i].CopyFrom(o.{name}[i]);";
            else if (List(type) && type.GetGenericArguments()[0].Name == "PlayerState") line = $"for (var i = 0; i < {name}.Count; i++) {name}[i].CopyFrom(o.{name}[i]);";
            else if (List(type) && Shared(type.GetGenericArguments()[0])) line = $"Copy.Told(o.{name}, {name});";
            else if (List(type) && Value(type.GetGenericArguments()[0])) line = $"Copy.List(o.{name}, {name});";
            else if (List(type)) line = $"Copy.Each(o.{name}, {name}, (a, b) => b.CopyFrom(a));";
            else if (Map(type) && type.GetGenericArguments().All(Value)) line = $"Copy.Map(o.{name}, {name});";
            else if (Ours(type)) line = $"{name}.CopyFrom(o.{name});";
            else throw new NotSupportedException($"{t.Name}.{name} is a {type}: say here how it's copied");
            s.Append("            ").Append(line).Append('\n');
        }
        return s.Append("        }\n    }\n").ToString();
    }
}
