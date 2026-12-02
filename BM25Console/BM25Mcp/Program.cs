using BM25Mcp;
using BM25Search;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

var builder = Host.CreateApplicationBuilder(args);

builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);
builder.Logging.SetMinimumLevel(LogLevel.Warning);

string corpusPath = Path.GetFullPath(
    builder.Configuration["corpus"] ?? "GEN.txt",
    AppContext.BaseDirectory);

if (!File.Exists(corpusPath))
{
    Console.Error.WriteLine($"Corpus not found: {corpusPath}. Pass --corpus <path>.");
    return 1;
}

string[] lines = File.ReadAllLines(corpusPath);

builder.Services.AddSingleton(new Corpus(lines, new BM25(lines)));

builder.Services
    .AddMcpServer()
    .WithStdioServerTransport()
    .WithToolsFromAssembly();

await builder.Build().RunAsync();

return 0;
