using System.Globalization;
using System.Text.Json;
using BM25Mcp;
using BM25Search;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

const int MaxLimit = 50;
const string Usage = "Type /q to quit. Start a query with /<n> for at most n results (1-50), e.g. /10 deur.";

string[] serverArgs;

try
{
    serverArgs = ResolveCorpusPath(args);
}
catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
{
    Console.Error.WriteLine($"Invalid corpus path: {ex.Message}");
    return 1;
}

string serverPath = Path.Combine(
    AppContext.BaseDirectory,
    OperatingSystem.IsWindows() ? "BM25Mcp.exe" : "BM25Mcp");

var transport = new StdioClientTransport(new StdioClientTransportOptions
{
    Name = "BM25",
    Command = serverPath,
    Arguments = serverArgs,
});

McpClient client;

try
{
    client = await McpClient.CreateAsync(transport);
}
catch (Exception ex)
{
    Console.Error.WriteLine($"Could not start the search server: {ex.Message}");
    return 1;
}

await using var _ = client;

Console.WriteLine(Usage);

int firstColor = 0;

while (true)
{
    Console.WriteLine();
    Console.Write("Query: ");
    string? query = Console.ReadLine();

    if (query is null || query.Trim().Equals("/q", StringComparison.OrdinalIgnoreCase))
    {
        break;
    }

    if (!TryParseQuery(query, out string text, out int? limit))
    {
        Console.WriteLine(Usage);
        continue;
    }

    try
    {
        SearchResult[] results = await SearchAsync(client, text, limit);

        if (results.Length == 0)
        {
            Console.WriteLine("No results.");
            continue;
        }

        string[] terms = [.. BM25.Tokenize(text).Distinct()];

        foreach (var (rank, hit) in results.Index())
        {
            Console.Write($"{rank + 1}) ");
            WriteHighlighted(hit.Text, terms, firstColor);
        }

        firstColor += terms.Length;
    }
    catch (Exception ex) when (ex is McpException or JsonException)
    {
        Console.Error.WriteLine($"Search failed: {ex.Message}");
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"The search server stopped: {ex.Message}");
        return 1;
    }
}

return 0;

static bool TryParseQuery(string query, out string text, out int? limit)
{
    string trimmed = query.TrimStart();
    text = query;
    limit = null;

    if (!trimmed.StartsWith('/'))
    {
        return true;
    }

    string[] parts = trimmed[1..].Split((char[]?)null, 2, StringSplitOptions.TrimEntries);

    if (!int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int n) || n is <= 0 or > MaxLimit
        || parts.Length < 2 || parts[1].Length == 0)
    {
        return false;
    }

    text = parts[1];
    limit = n;
    return true;
}

static void WriteHighlighted(string text, string[] terms, int firstColor)
{
    (ConsoleColor Background, ConsoleColor Foreground)[] palette =
    [
        (ConsoleColor.Yellow, ConsoleColor.Black),
        (ConsoleColor.Cyan, ConsoleColor.Black),
        (ConsoleColor.Green, ConsoleColor.Black),
        (ConsoleColor.Magenta, ConsoleColor.Black),
        (ConsoleColor.Red, ConsoleColor.White),
        (ConsoleColor.Blue, ConsoleColor.White),
        (ConsoleColor.DarkYellow, ConsoleColor.Black),
        (ConsoleColor.DarkCyan, ConsoleColor.White),
    ];

    (ConsoleColor background, ConsoleColor foreground) = (Console.BackgroundColor, Console.ForegroundColor);
    int position = 0;

    foreach (var (start, length, term) in BM25.FindMatches(text, terms.ToHashSet()))
    {
        Console.Write(text[position..start]);

        try
        {
            (Console.BackgroundColor, Console.ForegroundColor) = palette[(firstColor + Array.IndexOf(terms, term)) % palette.Length];
            Console.Write(text.Substring(start, length));
        }
        finally
        {
            (Console.BackgroundColor, Console.ForegroundColor) = (background, foreground);
        }

        position = start + length;
    }

    Console.WriteLine(text[position..]);
}

static async Task<SearchResult[]> SearchAsync(McpClient client, string query, int? limit)
{
    Dictionary<string, object?> arguments = new() { ["query"] = query };

    if (limit is not null)
    {
        arguments["limit"] = limit;
    }

    CallToolResult result = await client.CallToolAsync("search", arguments);

    string? text = result.Content.OfType<TextContentBlock>().FirstOrDefault()?.Text;

    if (result.IsError == true)
    {
        throw new McpException(string.IsNullOrWhiteSpace(text) ? "The server returned an error without details." : text);
    }

    if (string.IsNullOrWhiteSpace(text))
    {
        throw new McpException("The server returned no results text.");
    }

    return JsonSerializer.Deserialize<SearchResult[]>(text, JsonSerializerOptions.Web) ?? [];
}

static string[] ResolveCorpusPath(string[] args)
{
    string[] separateForms = ["--corpus", "/corpus"];
    string[] inlineForms = ["--corpus=", "/corpus=", "corpus="];

    List<string> resolved = [];

    for (int i = 0; i < args.Length; i++)
    {
        string arg = args[i];
        string? value;

        if (separateForms.Any(f => arg.Equals(f, StringComparison.OrdinalIgnoreCase)))
        {
            value = i + 1 < args.Length ? args[++i] : null;
        }
        else if (inlineForms.FirstOrDefault(f => arg.StartsWith(f, StringComparison.OrdinalIgnoreCase)) is { } form)
        {
            value = arg[form.Length..];
        }
        else
        {
            resolved.Add(arg);
            continue;
        }

        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("The --corpus option needs a path.");
        }

        resolved.Add($"--corpus={Path.GetFullPath(value)}");
    }

    return [.. resolved];
}
