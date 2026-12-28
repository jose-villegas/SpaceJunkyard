using System;
using System.Collections.Generic;
using System.Text;

namespace SpaceJunkyard.Presentation.Editor
{
    // Fills a definition from its text by the names of its fields. Whatever the game does not know is refused by name, never
    // skipped.
    internal static class DefinitionFields
    {
        private const string Version = "Version";

        // Says how many entries a list of this type may have. Throws a FormatException that says what is wrong.
        internal static T Read<T>(string text, string what, int version, int mostBytes, Func<Type, int> most) where T : class
        {
            if (Encoding.UTF8.GetByteCount(text) > mostBytes)
            {
                throw TooLong(what, mostBytes);
            }
            var fields = DefinitionText.Read(text) as Dictionary<string, object> ?? throw new FormatException($"A {what} definition starts with a brace.");
            // First, because a newer definition may have fields that this game does not know.
            var given = fields.TryGetValue(Version, out var written) ? written : 0;
            if (given is not int number)
            {
                throw new FormatException("The Version is a whole number.");
            }
            if (number != version)
            {
                throw new FormatException($"This game reads {what} definitions of version {version}, not {number}.");
            }
            return (T)Fill(typeof(T), fields, "", most);
        }

        internal static FormatException TooLong(string what, int mostBytes)
        {
            return new FormatException($"The {what} definition is longer than {mostBytes / 1024} KB.");
        }

        private static object Fill(Type type, Dictionary<string, object> fields, string where, Func<Type, int> most)
        {
            var target = Activator.CreateInstance(type);
            foreach (var (name, value) in fields)
            {
                var field = type.GetField(name) ?? throw new FormatException($"This game does not know the field {where}{name}.");
                field.SetValue(target, Fit(field.FieldType, value, where + name, most));
            }
            return target;
        }

        private static object Fit(Type type, object value, string where, Func<Type, int> most)
        {
            switch (value)
            {
                case List<object> items when type.IsArray:
                    var entry = type.GetElementType()!;
                    if (items.Count > most(entry))
                    {
                        throw new FormatException($"{where} has {items.Count} entries. {most(entry)} is the most.");
                    }
                    var array = Array.CreateInstance(entry, items.Count);
                    for (var i = 0; i < items.Count; i++)
                    {
                        array.SetValue(Fit(entry, items[i], $"{where}[{i}]", most), i);
                    }
                    return array;
                case Dictionary<string, object> fields when type.IsClass && !type.IsArray && type != typeof(string):
                    return Fill(type, fields, where + ".", most);
                case int number when type == typeof(double):
                    return (double)number;
                default:
                    return value.GetType() == type ? value : throw new FormatException($"{where} is not what belongs there.");
            }
        }
    }
}
