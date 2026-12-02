using System.Text.RegularExpressions;

namespace BM25Search;

public sealed partial class BM25
{
    private const double K1 = 1.2;
    private const double B = 0.75;

    private readonly List<Document> documents = [];
    private readonly Dictionary<string, int> documentFrequencies = [];
    private readonly double avgDocumentLength;

    public BM25(IEnumerable<string> documents)
    {
        ArgumentNullException.ThrowIfNull(documents);

        int index = 0;

        foreach (string text in documents)
        {
            string[] words = Tokenize(text);

            if (words.Length > 0)
            {
                Dictionary<string, int> frequencies = words.CountBy(w => w).ToDictionary();

                this.documents.Add(new Document(index, words.Length, frequencies));

                foreach (string word in frequencies.Keys)
                {
                    this.documentFrequencies[word] = this.documentFrequencies.GetValueOrDefault(word) + 1;
                }
            }

            index++;
        }

        this.avgDocumentLength = this.documents.Count == 0
            ? 0
            : this.documents.Average(d => d.Length);
    }

    public IEnumerable<(int Index, double Score)> Search(string? query, int limit = 5, Func<int, bool>? filter = null)
    {
        if (string.IsNullOrWhiteSpace(query) || limit <= 0)
        {
            return [];
        }

        string[] terms = Tokenize(query).Distinct().ToArray();

        return this.documents
            .Where(d => filter is null || filter(d.Index))
            .Select(d => (d.Index, Score: this.Score(d, terms)))
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score)
            .Take(limit);
    }

    private double Score(Document document, string[] terms)
    {
        int documentCount = this.documents.Count;
        double normalization = K1 * (1 - B + B * document.Length / this.avgDocumentLength);
        double score = 0;

        foreach (string term in terms)
        {
            if (!document.Frequencies.TryGetValue(term, out int tf))
            {
                continue;
            }

            int df = this.documentFrequencies[term];
            double idf = Math.Log(1.0 + (documentCount - df + 0.5) / (df + 0.5));

            score += idf * (tf * (K1 + 1) / (tf + normalization));
        }

        return score;
    }

    public static IEnumerable<(int Start, int Length, string Term)> FindMatches(string text, IReadOnlySet<string> terms) =>
        WordRegex().Matches(text)
            .Select(m => (m.Index, m.Length, Term: m.Value.ToLowerInvariant()))
            .Where(m => terms.Contains(m.Term));

    public static string[] Tokenize(string? text) =>
        string.IsNullOrEmpty(text)
            ? []
            : WordRegex().Matches(text.ToLowerInvariant()).Select(m => m.Value).ToArray();

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex WordRegex();

    private sealed record Document(int Index, int Length, Dictionary<string, int> Frequencies);
}
