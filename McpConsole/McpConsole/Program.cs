namespace McpConsole
{
    using System;
    using System.ComponentModel;
    using System.IO;
    using System.Linq;
    using System.Text.Json.Nodes;
    using System.Threading.Tasks;

    public class Program
    {
        private const string CalculateToolName = "calculate";
        private const string SqrtToolName = "sqrt";
        private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

        private static async Task Main()
        {
            if (await StartClientAsync() is var (client, operations))
            {
                await using (client)
                {
                    await RunLoopAsync(client, operations);
                }
            }

            if (!Console.IsInputRedirected)
            {
                Console.WriteLine("Press any key to continue...");
                Console.ReadKey();
            }
        }

        private static async Task<(McpClient Client, string[] Operations)?> StartClientAsync()
        {
            McpClient? client = null;
            try
            {
                client = new McpClient(Path.Combine(AppContext.BaseDirectory, "McpServer.exe"), RequestTimeout);
                await client.InitializeAsync();

                JsonArray tools = await client.ListToolsAsync();
                Console.WriteLine("Tools offered by the MCP server:");
                foreach (JsonObject tool in tools.OfType<JsonObject>())
                {
                    Console.WriteLine($"- {tool["name"]}: {tool["description"]}");
                }

                string[] operations = GetOperations(tools);
                if (FindTool(tools, SqrtToolName) is not null)
                {
                    operations = [.. operations, SqrtToolName];
                }

                return (client, operations);
            }
            catch (Exception ex) when (ex is Win32Exception or IOException or McpException or TimeoutException)
            {
                if (client is not null)
                {
                    await client.DisposeAsync();
                }

                Console.WriteLine($"Could not start MCP server: {ex.Message}");
                return null;
            }
        }

        private static JsonObject? FindTool(JsonArray tools, string toolName) =>
            tools
                .OfType<JsonObject>()
                .FirstOrDefault(t => t["name"].AsString() == toolName);

        private static string[] GetOperations(JsonArray tools)
        {
            string[] operations = FindTool(tools, CalculateToolName)?["inputSchema"] is JsonObject schema
                && schema["properties"] is JsonObject properties
                && properties["operation"] is JsonObject operation
                && operation["enum"] is JsonArray values
                ? values.Select(v => v.AsString()).OfType<string>().ToArray()
                : [];

            return operations.Length > 0
                ? operations
                : throw new McpException($"The MCP server does not offer the '{CalculateToolName}' tool with a list of operations.");
        }

        private static async Task RunLoopAsync(McpClient client, string[] operations)
        {
            while (true)
            {
                Console.WriteLine();
                int? first = ReadNumber("1st input: ", out bool quit);
                if (quit)
                {
                    break;
                }
                if (first is null)
                {
                    continue;
                }
                Console.Write($"Operation ({string.Join('/', operations)}): ");
                string? operation = Console.ReadLine()?.Trim().ToLowerInvariant();
                if (operation is null or "quit")
                {
                    break;
                }
                if (!operations.Contains(operation))
                {
                    Console.WriteLine($"Unknown operation. Choose one of: {string.Join(", ", operations)}.");
                    continue;
                }

                bool isSqrt = operation == SqrtToolName;
                JsonObject arguments = isSqrt
                    ? new JsonObject { ["value"] = first }
                    : new JsonObject { ["a"] = first, ["operation"] = operation };
                if (operation is not (SqrtToolName or "negate"))
                {
                    int? second = ReadNumber("2nd input: ", out quit);
                    if (quit)
                    {
                        break;
                    }
                    if (second is null)
                    {
                        continue;
                    }
                    arguments["b"] = second.Value;
                }

                try
                {
                    McpToolResult result = await client.CallToolAsync(isSqrt ? SqrtToolName : CalculateToolName, arguments);
                    Console.WriteLine(result.IsError ? $"Error: {result.Text}" : $"Result: {result.Text}");
                }
                catch (McpException ex)
                {
                    Console.WriteLine(ex.Message);
                }
                catch (Exception ex) when (ex is IOException or TimeoutException)
                {
                    Console.WriteLine($"Connection to MCP server lost: {ex.Message}");
                    break;
                }
            }
        }

        private static int? ReadNumber(string prompt, out bool quit)
        {
            Console.Write(prompt);
            string? input = Console.ReadLine();
            quit = input is null or "quit";
            if (quit)
            {
                return null;
            }

            if (int.TryParse(input, out int number))
            {
                return number;
            }

            Console.WriteLine("Input is not a number.");
            return null;
        }
    }
}
