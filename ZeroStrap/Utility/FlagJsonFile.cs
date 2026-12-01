using System.Text.Encodings.Web;

namespace ZeroStrap.Utility
{
    /// <summary>The flags read from a JSON file, in file order, and the entries that could not be used.</summary>
    public sealed record FlagJsonParseResult(IReadOnlyList<KeyValuePair<string, string>> Flags, IReadOnlyList<string> Errors);

    /// <summary>Reads and writes a flag file: one JSON object of flag names to string values.</summary>
    public static class FlagJsonFile
    {
        private static readonly JsonSerializerOptions StringOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

        /// <summary>An indented (2 spaces) JSON object, keys in the given order, every value a string, ending in a newline.</summary>
        public static string Serialize(IEnumerable<KeyValuePair<string, string>> flags)
        {
            var builder = new StringBuilder("{");
            bool first = true;

            foreach (var (key, value) in flags)
            {
                builder.Append(first ? "\n" : ",\n");
                builder.Append("  ")
                    .Append(JsonSerializer.Serialize(key, StringOptions))
                    .Append(": ")
                    .Append(JsonSerializer.Serialize(value ?? "", StringOptions));
                first = false;
            }

            builder.Append(first ? "}\n" : "\n}\n");
            return builder.ToString();
        }

        /// <summary>
        /// Keeps file order. Strings are taken as they are, true/false become "True"/"False", numbers keep their text;
        /// null, objects and arrays are reported in Errors. A text that is not a JSON object gives no flags and one error.
        /// </summary>
        public static FlagJsonParseResult Parse(string json)
        {
            var flags = new List<KeyValuePair<string, string>>();
            var errors = new List<string>();

            try
            {
                using var document = JsonDocument.Parse(json.TrimStart('﻿'));

                if (document.RootElement.ValueKind != JsonValueKind.Object)
                {
                    errors.Add("The JSON root must be an object of flag names and values.");
                    return new FlagJsonParseResult(flags, errors);
                }

                foreach (var property in document.RootElement.EnumerateObject())
                {
                    switch (property.Value.ValueKind)
                    {
                        case JsonValueKind.String:
                            flags.Add(new(property.Name, property.Value.GetString() ?? ""));
                            break;
                        case JsonValueKind.Number:
                            flags.Add(new(property.Name, property.Value.GetRawText()));
                            break;
                        case JsonValueKind.True:
                            flags.Add(new(property.Name, "True"));
                            break;
                        case JsonValueKind.False:
                            flags.Add(new(property.Name, "False"));
                            break;
                        default:
                            string kind = property.Value.ValueKind switch
                            {
                                JsonValueKind.Null => "null",
                                JsonValueKind.Object => "an object",
                                _ => "an array"
                            };
                            errors.Add($"{property.Name}: a value cannot be {kind}");
                            break;
                    }
                }
            }
            catch (JsonException ex)
            {
                flags.Clear();
                errors.Clear();
                errors.Add("The file is not valid JSON: " + ex.Message);
            }

            return new FlagJsonParseResult(flags, errors);
        }
    }
}
