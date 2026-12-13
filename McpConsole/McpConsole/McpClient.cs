namespace McpConsole
{
    using System;
    using System.Diagnostics;
    using System.IO;
    using System.Diagnostics.CodeAnalysis;
    using System.Text;
    using System.Text.Json;
    using System.Text.Json.Nodes;

    public sealed class McpClient : IDisposable
    {
        private readonly Process process;
        private readonly TimeSpan timeout;
        private int nextId = 1;

        public McpClient(string serverPath, TimeSpan timeout)
        {
            this.timeout = timeout;
            var startInfo = new ProcessStartInfo(serverPath)
            {
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                UseShellExecute = false,
                StandardInputEncoding = new UTF8Encoding(false),
                StandardOutputEncoding = new UTF8Encoding(false),
            };

            process = Process.Start(startInfo) ?? throw new McpException("Could not start MCP server.");
        }

        public void Initialize()
        {
            SendRequest("initialize", new JsonObject
            {
                ["protocolVersion"] = "2025-06-18",
                ["capabilities"] = new JsonObject(),
                ["clientInfo"] = new JsonObject { ["name"] = "mcp-console", ["version"] = "1.0.0" },
            });

            Send(new JsonObject { ["jsonrpc"] = "2.0", ["method"] = "notifications/initialized" });
        }

        public JsonArray ListTools() =>
            SendRequest("tools/list", new JsonObject())["tools"] as JsonArray ?? throw new McpException("MCP response has no tools array.");

        public (string Text, bool IsError) CallTool(string name, JsonObject arguments)
        {
            JsonObject result = SendRequest("tools/call", new JsonObject { ["name"] = name, ["arguments"] = arguments });
            string text = result["content"] is JsonArray { Count: > 0 } content
                && content[0]?["text"] is JsonValue textValue
                && textValue.TryGetValue(out string? value)
                ? value
                : string.Empty;
            bool isError = result["isError"] is JsonValue errorValue && errorValue.TryGetValue(out bool flag) && flag;
            return (text, isError);
        }

        private JsonObject SendRequest(string method, JsonObject parameters)
        {
            int id = nextId++;
            Send(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["method"] = method, ["params"] = parameters });

            var stopwatch = Stopwatch.StartNew();
            while (ReadLine(timeout - stopwatch.Elapsed, method) is { } line)
            {
                if (!TryParseObject(line, out JsonObject? message) || !HasId(message, id))
                {
                    continue;
                }

                if (message["error"] is JsonObject error)
                {
                    throw new McpException($"MCP error {error["code"]}: {error["message"]}");
                }

                return message["result"] as JsonObject ?? throw new McpException("MCP response has no result object.");
            }

            throw new IOException("MCP server closed the connection.");
        }

        private string? ReadLine(TimeSpan remaining, string method)
        {
            try
            {
                return process.StandardOutput.ReadLineAsync()
                    .WaitAsync(remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero)
                    .GetAwaiter()
                    .GetResult();
            }
            catch (TimeoutException)
            {
                try
                {
                    process.Kill();
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                }

                throw new TimeoutException($"MCP server did not answer '{method}' within {timeout.TotalSeconds:0} seconds.");
            }
        }

        private static bool TryParseObject(string line, [NotNullWhen(true)] out JsonObject? message)
        {
            message = null;
            if (string.IsNullOrWhiteSpace(line))
            {
                return false;
            }

            try
            {
                message = JsonNode.Parse(line) as JsonObject;
            }
            catch (JsonException)
            {
            }

            return message is not null;
        }

        private static bool HasId(JsonObject message, int id) =>
            message["id"] is JsonValue value
            && value.GetValueKind() == JsonValueKind.Number
            && value.TryGetValue(out int received)
            && received == id;

        private void Send(JsonObject message)
        {
            process.StandardInput.Write(message.ToJsonString() + "\n");
            process.StandardInput.Flush();
        }

        public void Dispose()
        {
            try
            {
                process.StandardInput.Close();
            }
            catch (IOException)
            {
            }

            try
            {
                if (!process.WaitForExit(2000))
                {
                    process.Kill();
                }
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
            }

            process.Dispose();
        }
    }
}
