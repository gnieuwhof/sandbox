namespace MemoryMcp;

public interface IMemoryStore
{
    Task<string> GetVersionAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Memory>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<Memory?> GetAsync(long id, CancellationToken cancellationToken = default);

    Task<Memory> AddAsync(string content, IReadOnlyList<string> tags, DateTime created, CancellationToken cancellationToken = default);

    Task<int> AddRangeAsync(IEnumerable<string> contents, IReadOnlyList<string> tags, DateTime created, CancellationToken cancellationToken = default);

    Task<bool> UpdateAsync(Memory memory, CancellationToken cancellationToken = default);

    Task<bool> DeleteAsync(long id, CancellationToken cancellationToken = default);
}
