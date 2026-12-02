namespace MemoryMcp;

public sealed record Memory(long Id, string Content, IReadOnlyList<string> Tags, DateTime Created, DateTime Modified);
