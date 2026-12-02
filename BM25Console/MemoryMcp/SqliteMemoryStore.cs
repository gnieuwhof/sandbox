using System.Text.Json;
using SQLite;

namespace MemoryMcp;

public sealed class SqliteMemoryStore : IMemoryStore, IAsyncDisposable
{
    private static readonly TimeSpan BusyTimeout = TimeSpan.FromSeconds(5);

    private readonly SQLiteAsyncConnection connection;
    private long localWrites;

    private SqliteMemoryStore(SQLiteAsyncConnection connection) => this.connection = connection;

    public static async Task<SqliteMemoryStore> OpenAsync(string databasePath)
    {
        var connection = new SQLiteAsyncConnection(databasePath);
        await connection.SetBusyTimeoutAsync(BusyTimeout);
        await connection.EnableWriteAheadLoggingAsync();
        await connection.CreateTableAsync<MemoryRecord>();

        return new SqliteMemoryStore(connection);
    }

    public async ValueTask DisposeAsync() => await this.connection.CloseAsync();

    public async Task<string> GetVersionAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        long dataVersion = await this.connection.ExecuteScalarAsync<long>("PRAGMA data_version");

        return $"{dataVersion}:{Interlocked.Read(ref this.localWrites)}";
    }

    public async Task<IReadOnlyList<Memory>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        List<MemoryRecord> records = await this.connection.Table<MemoryRecord>()
            .OrderBy(r => r.Id)
            .ToListAsync();

        return records.Select(ToMemory).ToList();
    }

    public async Task<Memory?> GetAsync(long id, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        MemoryRecord? record = await this.connection.FindAsync<MemoryRecord>(id);

        return record is null ? null : ToMemory(record);
    }

    public async Task<Memory> AddAsync(string content, IReadOnlyList<string> tags, DateTime created, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var record = new MemoryRecord { Content = content, Tags = SerializeTags(tags), Created = created, Modified = created };
        await this.connection.InsertAsync(record);
        Interlocked.Increment(ref this.localWrites);

        return ToMemory(record);
    }

    public async Task<int> AddRangeAsync(IEnumerable<string> contents, IReadOnlyList<string> tags, DateTime created, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        string? serializedTags = SerializeTags(tags);
        List<MemoryRecord> records = contents
            .Select(c => new MemoryRecord { Content = c, Tags = serializedTags, Created = created, Modified = created })
            .ToList();

        int inserted = await this.connection.InsertAllAsync(records, runInTransaction: true);
        this.RecordWrite(inserted);

        return inserted;
    }

    public async Task<bool> UpdateAsync(Memory memory, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        int updated = await this.connection.UpdateAsync(ToRecord(memory));
        this.RecordWrite(updated);

        return updated > 0;
    }

    public async Task<bool> DeleteAsync(long id, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        int deleted = await this.connection.DeleteAsync<MemoryRecord>(id);
        this.RecordWrite(deleted);

        return deleted > 0;
    }

    private void RecordWrite(int affectedRows)
    {
        if (affectedRows > 0)
        {
            Interlocked.Increment(ref this.localWrites);
        }
    }

    private static Memory ToMemory(MemoryRecord record) => new(
        record.Id,
        record.Content,
        record.Tags is null ? [] : JsonSerializer.Deserialize<string[]>(record.Tags) ?? [],
        DateTime.SpecifyKind(record.Created, DateTimeKind.Utc),
        DateTime.SpecifyKind(record.Modified, DateTimeKind.Utc));

    private static MemoryRecord ToRecord(Memory memory) => new()
    {
        Id = memory.Id,
        Content = memory.Content,
        Tags = SerializeTags(memory.Tags),
        Created = memory.Created,
        Modified = memory.Modified,
    };

    private static string? SerializeTags(IReadOnlyList<string> tags) =>
        tags.Count == 0 ? null : JsonSerializer.Serialize(tags);

    [Table("Memories")]
    private sealed class MemoryRecord
    {
        [PrimaryKey, AutoIncrement]
        public long Id { get; set; }

        [NotNull]
        public string Content { get; set; } = "";

        public string? Tags { get; set; }

        public DateTime Created { get; set; }

        public DateTime Modified { get; set; }
    }
}
