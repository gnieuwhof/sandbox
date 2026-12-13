namespace McpConsole
{
    using System;
    using System.ComponentModel;
    using System.IO;
    using System.Linq;
    using System.Text.Json.Nodes;

    public class Program
    {
        private const string CalculateToolName = "calculate";
        private const string SqrtToolName = "sqrt";
        private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

        private static void Main()
        {
            if (StartClient() is var (client, operations))
            {
                using (client)
                {
                    RunLoop(client, operations);
                }
            }

            if (!Console.IsInputRedirected)
            {
                Console.WriteLine("Press any key to continue...");
                Console.ReadKey();
            }
        }

        private static (McpClient Client, string[] Operations)? StartClient()
        {
            McpClient? client = null;
            try
            {
                client = new McpClient(Path.Combine(AppContext.BaseDirectory, "McpServer.exe"), RequestTimeout);
                client.Initialize();

                JsonArray tools = client.ListTools();
                Console.WriteLine("Tools offered by the MCP server:");
                foreach (JsonNode? tool in tools)
                {
                    Console.WriteLine($"- {tool?["name"]}: {tool?["description"]}");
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
                client?.Dispose();
                Console.WriteLine($"Could not start MCP server: {ex.Message}");
                return null;
            }
        }

        private static JsonObject? FindTool(JsonArray tools, string toolName) =>
            tools
                .OfType<JsonObject>()
                .FirstOrDefault(t => t["name"] is JsonValue name && name.TryGetValue(out string? value) && value == toolName);

        private static string[] GetOperations(JsonArray tools)
        {
            string[] operations = FindTool(tools, CalculateToolName)?["inputSchema"] is JsonObject schema
                && schema["properties"] is JsonObject properties
                && properties["operation"] is JsonObject operation
                && operation["enum"] is JsonArray values
                ? values
                    .OfType<JsonValue>()
                    .Select(v => v.TryGetValue(out string? text) ? text : null)
                    .OfType<string>()
                    .ToArray()
                : [];

            return operations.Length > 0
                ? operations
                : throw new McpException($"The MCP server does not offer the '{CalculateToolName}' tool with a list of operations.");
        }

        private static void RunLoop(McpClient client, string[] operations)
        {
            while (true)
            {
                Console.WriteLine();
                Console.Write("1st input: ");
                string? input1 = Console.ReadLine();
                if (input1 is null or "quit")
                {
                    break;
                }
                if (!int.TryParse(input1, out int first))
                {
                    Console.WriteLine("Input is not a number.");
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

                string toolName = operation == SqrtToolName ? SqrtToolName : CalculateToolName;
                var arguments = toolName == SqrtToolName
                    ? new JsonObject { ["value"] = first }
                    : new JsonObject { ["a"] = first, ["operation"] = operation };
                if (toolName == CalculateToolName && operation != "negate")
                {
                    Console.Write("2nd input: ");
                    string? input2 = Console.ReadLine();
                    if (input2 is null or "quit")
                    {
                        break;
                    }
                    if (!int.TryParse(input2, out int second))
                    {
                        Console.WriteLine("Input is not a number.");
                        continue;
                    }
                    arguments["b"] = second;
                }

                try
                {
                    (string text, bool isError) = client.CallTool(toolName, arguments);
                    Console.WriteLine(isError ? $"Error: {text}" : $"Result: {text}");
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
    }
}
