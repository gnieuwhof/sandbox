namespace McpConsole
{
    using System.Linq;
    using System.Text.Json.Nodes;

    public sealed record McpToolResult(JsonArray Content, JsonObject? StructuredContent, bool IsError)
    {
        public string Text => string.Join(
            "\n",
            Content
                .OfType<JsonObject>()
                .Where(item => item["type"].AsString() == "text")
                .Select(item => item["text"].AsString())
                .OfType<string>());
    }
}
