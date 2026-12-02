using System.ComponentModel;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using BM25Search;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace MemoryMcp;

public sealed record MemorySearchResult(long Id, double Score, IReadOnlyList<string>? Tags, DateTime Modified, string Content);

public sealed record MemoryResult(long Id, IReadOnlyList<string>? Tags, DateTime Created, DateTime Modified, string Content);

[McpServerToolType]
public sealed class MemoryTools(MemoryService memories)
{
    private const int MaxLimit = 50;
    private const string NoMatches = "No memories matched. Try other keywords, word variants or synonyms, or fewer tags.";
    private const string TagsDescription = "Optional labels, such as the kind of memory (preference, fact, decision) or a project name. Stored in lowercase.";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerOptions.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    [McpServerTool(Name = "search_memories", ReadOnly = true)]
    [Description("""
        Searches stored memories with BM25 and returns the best matches, highest score first.
        Use this before answering questions about the user, earlier decisions or preferences, and before creating a memory, to avoid duplicates.
        Both the content and the tags of a memory are searched.
        Matching is on literal words: no stemming or synonyms, so 'door' does not find 'doors'.
        Only letters and digits count; punctuation splits words, so 'C#' matches as 'c' and '.NET' as 'net'.
        Use specific keywords. If nothing or too little is found, retry with word variants or synonyms.
        When memories contradict each other, the one with the latest 'modified' is the current state.
        """)]
    public async Task<string> SearchMemories(
        [Description("Search terms. Case-insensitive; word order and punctuation are ignored.")] string query,
        [Description("Only return memories that have all of these tags. Case-insensitive.")] string[]? tags = null,
        [Description("Maximum number of results (1-50).")] int limit = 5,
        CancellationToken cancellationToken = default)
    {
        IReadOnlyList<MemoryMatch> matches = await memories.SearchAsync(query, tags, Math.Clamp(limit, 1, MaxLimit), cancellationToken);

        if (matches.Count == 0)
        {
            return NoMatches;
        }

        IEnumerable<MemorySearchResult> results = matches.Select(m => new MemorySearchResult(
            m.Memory.Id,
            Math.Round(m.Score, 4),
            NullIfEmpty(m.Memory.Tags),
            m.Memory.Modified,
            m.Memory.Content));

        return JsonSerializer.Serialize(results, JsonOptions);
    }

    [McpServerTool(Name = "create_memory")]
    [Description("""
        Stores a new memory. Search first: if a related memory exists, update it instead of creating a duplicate.
        Memories are found by their words, so include the keywords someone would search for. Punctuation is ignored in search.
        """)]
    public async Task<string> CreateMemory(
        [Description("The memory text. May span multiple lines.")] string content,
        [Description(TagsDescription)] string[]? tags = null,
        CancellationToken cancellationToken = default)
    {
        EnsureContent(content);

        return Serialize(await memories.CreateAsync(content, tags, cancellationToken));
    }

    [McpServerTool(Name = "update_memory", Idempotent = true)]
    [Description("""
        Changes an existing memory, for example when it is outdated or contradicted by new information.
        Pass content, tags or both; what is left out stays unchanged.
        """)]
    public async Task<string> UpdateMemory(
        [Description("The id of the memory, as returned by search_memories or create_memory.")] long id,
        [Description("The new memory text, replacing the old text completely. May span multiple lines.")] string? content = null,
        [Description("The new tags, replacing the old tags completely. Pass an empty list to remove all tags.")] string[]? tags = null,
        CancellationToken cancellationToken = default)
    {
        if (content is null && tags is null)
        {
            throw new McpException("Pass content, tags or both.");
        }

        if (content is not null)
        {
            EnsureContent(content);
        }

        Memory updated = await memories.UpdateAsync(id, content, tags, cancellationToken)
            ?? throw new McpException($"Memory {id} not found.");

        return Serialize(updated);
    }

    [McpServerTool(Name = "delete_memory", Destructive = true)]
    [Description("Permanently deletes a memory that is wrong or no longer relevant.")]
    public async Task<string> DeleteMemory(
        [Description("The id of the memory, as returned by search_memories or create_memory.")] long id,
        CancellationToken cancellationToken = default) =>
        await memories.DeleteAsync(id, cancellationToken)
            ? $"Memory {id} deleted."
            : throw new McpException($"Memory {id} not found.");

    private static string Serialize(Memory memory) =>
        JsonSerializer.Serialize(
            new MemoryResult(memory.Id, NullIfEmpty(memory.Tags), memory.Created, memory.Modified, memory.Content),
            JsonOptions);

    private static IReadOnlyList<string>? NullIfEmpty(IReadOnlyList<string> tags) => tags.Count == 0 ? null : tags;

    private static void EnsureContent(string content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            throw new McpException("Content must not be empty.");
        }

        if (BM25.Tokenize(content).Length == 0)
        {
            throw new McpException("Content must contain at least one letter or digit, otherwise it can never be found.");
        }
    }
}
