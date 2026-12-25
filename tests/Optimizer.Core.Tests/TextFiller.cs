using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Optimizer.TestSupport;

/// <summary>
/// Puts a text into every text field of an object and of everything inside it, for the tests of what may leave the PC: a
/// field added later is filled as well, without anyone listing it. Lists and records that are empty get one entry, so a
/// value the sample does not have is there too; numbers, dates and enums keep their value, or get one where there is none.
/// Works on a copy: records are shared between tests.
/// </summary>
internal static class TextFiller
{
    private const int MaxDepth = 9;

    /// <param name="text">The new text for a field: its path ("Profile.Gpus.Name", without indexes) and the old text.</param>
    public static T Fill<T>(T root, Func<string, string?, string?> text) where T : class => (T)Value(root.GetType(), root, "", text, 0)!;

    private static object? Value(Type type, object? now, string path, Func<string, string?, string?> text, int depth)
    {
        if (type == typeof(string)) return text(path, (string?)now);
        var plain = Nullable.GetUnderlyingType(type) ?? type;
        if (plain.IsPrimitive || plain.IsEnum || plain == typeof(decimal)) return now ?? (plain.IsEnum ? Enum.GetValues(plain).GetValue(0) : plain == typeof(bool) ? true : Convert.ChangeType(3, plain, null));
        if (plain == typeof(DateTime)) return now ?? new DateTime(2026, 9, 1);
        if (plain == typeof(DateTimeOffset)) return now ?? new DateTimeOffset(new DateTime(2026, 9, 1));
        if (plain.IsValueType && plain.Namespace == "System") return now ?? Activator.CreateInstance(plain);
        if (typeof(Delegate).IsAssignableFrom(type) || type == typeof(Uri) || type == typeof(Version) || type == typeof(object) || type == typeof(byte[]) || depth > MaxDepth) return now;
        if (Interface(type, typeof(IReadOnlyDictionary<,>)) is { } map) return Dictionary(map, now, path, text, depth);
        if (Interface(type, typeof(IEnumerable<>)) is { } list) return List(type, list.GetGenericArguments()[0], now, path, text, depth);
        return Object(type, now, path, text, depth);
    }

    private static Type? Interface(Type type, Type wanted) =>
        type.GetInterfaces().Append(type).FirstOrDefault(t => t.IsGenericType && t.GetGenericTypeDefinition() == wanted);

    private static object Dictionary(Type map, object? now, string path, Func<string, string?, string?> text, int depth)
    {
        var (key, value) = (map.GetGenericArguments()[0], map.GetGenericArguments()[1]);
        var result = (IDictionary)Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(key, value))!;
        if (now is IEnumerable entries)
            foreach (var entry in entries)
            {
                var k = entry.GetType().GetProperty("Key")!.GetValue(entry)!;
                result[k] = Value(value, entry.GetType().GetProperty("Value")!.GetValue(entry), $"{path}[{k}]", text, depth + 1);
            }
        // One more under a name nobody listed.
        if (key == typeof(string) && text(path + ".Key", null) is { } added) result[added] = Value(value, null, $"{path}[?]", text, depth + 1);
        return result;
    }

    private static object? List(Type type, Type element, object? now, string path, Func<string, string?, string?> text, int depth)
    {
        var items = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(element))!;
        if (now is IEnumerable old)
            foreach (var item in old) items.Add(Value(item?.GetType() ?? element, item, path, text, depth + 1));
        if (items.Count == 0 && !element.IsAbstract && Value(element, null, path, text, depth + 1) is { } one) items.Add(one);
        if (type.IsAssignableFrom(items.GetType())) return items;
        if (type.IsArray)
        {
            var array = Array.CreateInstance(element, items.Count);
            items.CopyTo(array, 0);
            return array;
        }
        var set = Activator.CreateInstance(typeof(HashSet<>).MakeGenericType(element), items);
        return type.IsInstanceOfType(set) ? set : now;
    }

    private static object? Object(Type type, object? now, string path, Func<string, string?, string?> text, int depth)
    {
        if (now is null && type.IsAbstract) return null;
        // Without a constructor: every field is set below, and a check in a constructor would refuse the texts.
        var copy = RuntimeHelpers.GetUninitializedObject(now?.GetType() ?? type);
        for (var t = copy.GetType(); t is not null && t != typeof(object); t = t.BaseType)
            foreach (var field in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                var name = field.Name is ['<', ..] ? field.Name[1..field.Name.IndexOf('>')] : field.Name;
                var old = now is null ? null : field.GetValue(now);
                // A private field that is no property is something the object works out by itself.
                field.SetValue(copy, field.Name[0] == '<' ? Value(field.FieldType, old, path.Length == 0 ? name : $"{path}.{name}", text, depth + 1) : old);
            }
        return copy;
    }
}
