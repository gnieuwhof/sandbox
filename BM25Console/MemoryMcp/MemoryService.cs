using BM25Search;

namespace MemoryMcp;

public sealed record MemoryMatch(Memory Memory, double Score);

public sealed record ImportResult(int Imported, int SkippedNoWords, int SkippedDuplicates);

public sealed class MemoryService(IMemoryStore store, TimeProvider timeProvider)
{
    private readonly SemaphoreSlim indexLock = new(1, 1);
    private SearchIndex? index;

    public async Task<Memory> CreateAsync(string content, IEnumerable<string>? tags = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(content);

        return await store.AddAsync(content.Trim(), NormalizeTags(tags), this.Now(), cancellationToken);
    }

    public async Task<ImportResult> ImportAsync(IEnumerable<string> contents, IEnumerable<string>? tags = null, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<Memory> existing = await store.GetAllAsync(cancellationToken);
        HashSet<string> seen = existing.Select(m => m.Content).ToHashSet(StringComparer.Ordinal);
        List<string> toImport = [];
        int skippedNoWords = 0;
        int skippedDuplicates = 0;

        foreach (string content in contents.Select(c => c.Trim()))
        {
            if (BM25.Tokenize(content).Length == 0)
            {
                skippedNoWords++;
            }
            else if (!seen.Add(content))
            {
                skippedDuplicates++;
            }
            else
            {
                toImport.Add(content);
            }
        }

        int imported = await store.AddRangeAsync(toImport, NormalizeTags(tags), this.Now(), cancellationToken);

        return new ImportResult(imported, skippedNoWords, skippedDuplicates);
    }

    public Task<Memory?> GetAsync(long id, CancellationToken cancellationToken = default) =>
        store.GetAsync(id, cancellationToken);

    public async Task<Memory?> UpdateAsync(long id, string? content, IEnumerable<string>? tags, CancellationToken cancellationToken = default)
    {
        if (content is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(content);
        }

        Memory? existing = await store.GetAsync(id, cancellationToken);

        if (existing is null)
        {
            return null;
        }

        Memory updated = existing with
        {
            Content = content?.Trim() ?? existing.Content,
            Tags = tags is null ? existing.Tags : NormalizeTags(tags),
            Modified = this.Now(),
        };

        return await store.UpdateAsync(updated, cancellationToken) ? updated : null;
    }

    public Task<bool> DeleteAsync(long id, CancellationToken cancellationToken = default) =>
        store.DeleteAsync(id, cancellationToken);

    public async Task<IReadOnlyList<MemoryMatch>> SearchAsync(
        string query,
        IEnumerable<string>? tags,
        int limit,
        CancellationToken cancellationToken = default)
    {
        IReadOnlyList<string> requiredTags = NormalizeTags(tags);
        SearchIndex current = await this.GetIndexAsync(cancellationToken);
        Func<int, bool>? filter = requiredTags.Count == 0
            ? null
            : i => requiredTags.All(current.Memories[i].Tags.Contains);

        return current.Index.Search(query, limit, filter)
            .Select(r => new MemoryMatch(current.Memories[r.Index], r.Score))
            .ToList();
    }

    private async Task<SearchIndex> GetIndexAsync(CancellationToken cancellationToken)
    {
        await this.indexLock.WaitAsync(cancellationToken);

        try
        {
            string version = await store.GetVersionAsync(cancellationToken);

            if (this.index?.Version != version)
            {
                IReadOnlyList<Memory> memories = await store.GetAllAsync(cancellationToken);
                var bm25 = new BM25(memories.Select(m => string.Join('\n', [m.Content, .. m.Tags])));
                this.index = new SearchIndex(version, memories, bm25);
            }

            return this.index;
        }
        finally
        {
            this.indexLock.Release();
        }
    }

    public static IReadOnlyList<string> NormalizeTags(IEnumerable<string>? tags) =>
        tags is null
            ? []
            : tags
                .Where(t => !string.IsNullOrWhiteSpace(t))
                .Select(t => t.Trim().ToLowerInvariant())
                .Distinct()
                .Order(StringComparer.Ordinal)
                .ToList();

    private DateTime Now()
    {
        long ticks = timeProvider.GetUtcNow().UtcTicks;

        return new DateTime(ticks - ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc);
    }

    private sealed record SearchIndex(string Version, IReadOnlyList<Memory> Memories, BM25 Index);
}
