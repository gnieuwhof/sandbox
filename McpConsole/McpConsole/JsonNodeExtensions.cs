namespace McpConsole
{
    using System.Text.Json.Nodes;

    internal static class JsonNodeExtensions
    {
        public static string? AsString(this JsonNode? node) =>
            node is JsonValue value && value.TryGetValue(out string? text) ? text : null;
    }
}
