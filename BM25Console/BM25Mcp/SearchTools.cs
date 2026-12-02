using System.ComponentModel;
using BM25Search;
using ModelContextProtocol.Server;

namespace BM25Mcp;

public sealed record Corpus(string[] Lines, BM25 Index);

public sealed record SearchResult(int LineNumber, double Score, string Text);

[McpServerToolType]
public sealed class SearchTools(Corpus corpus)
{
    private const int MaxLimit = 50;

    [McpServerTool(Name = "search", ReadOnly = true)]
    [Description("Searches the corpus with BM25 and returns the best matching lines, highest score first. Each line of the corpus is a separate document.")]
    public IReadOnlyList<SearchResult> Search(
        [Description("Search terms. Case-insensitive; word order and punctuation are ignored.")] string query,
        [Description("Maximum number of results (1-50).")] int limit = 5) =>
        corpus.Index.Search(query, Math.Clamp(limit, 1, MaxLimit))
            .Select(r => new SearchResult(r.Index + 1, Math.Round(r.Score, 4), corpus.Lines[r.Index]))
            .ToList();
}
