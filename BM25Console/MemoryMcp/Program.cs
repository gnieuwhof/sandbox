using MemoryMcp;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

IConfiguration options = new ConfigurationBuilder().AddCommandLine(args).Build();
string? importPath = options["import"];

if (importPath is not null && !File.Exists(importPath))
{
    Console.Error.WriteLine($"Import file not found: '{importPath}'.");
    return 1;
}

string databasePath = Path.GetFullPath(
    options["database"]
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MemoryMcp", "memories.db"));

Directory.CreateDirectory(Path.GetDirectoryName(databasePath)!);

await using SqliteMemoryStore store = await SqliteMemoryStore.OpenAsync(databasePath);

if (importPath is not null)
{
    string[] tags = options["tags"]?.Split(',') ?? [];
    ImportResult result = await new MemoryService(store, TimeProvider.System).ImportAsync(File.ReadLines(importPath), tags);

    Console.Error.WriteLine(
        $"Imported {result.Imported} memories from {Path.GetFullPath(importPath)} into {databasePath}. " +
        $"Skipped {result.SkippedDuplicates} duplicates and {result.SkippedNoWords} lines without letters or digits.");
    return 0;
}

var builder = Host.CreateApplicationBuilder(args);

builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);
builder.Logging.SetMinimumLevel(LogLevel.Warning);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IMemoryStore>(store);
builder.Services.AddSingleton<MemoryService>();

builder.Services
    .AddMcpServer()
    .WithStdioServerTransport()
    .WithToolsFromAssembly();

await builder.Build().RunAsync();

return 0;
