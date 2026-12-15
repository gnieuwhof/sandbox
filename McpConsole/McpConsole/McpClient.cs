namespace McpConsole
{
    using System;
    using System.Collections.Generic;
    using System.ComponentModel;
    using System.Diagnostics;
    using System.Diagnostics.CodeAnalysis;
    using System.IO;
    using System.Text;
    using System.Text.Json;
    using System.Text.Json.Nodes;
    using System.Threading;
    using System.Threading.Tasks;

    public sealed class McpClient : IAsyncDisposable
    {
        private static readonly TimeSpan ExitTimeout = TimeSpan.FromSeconds(2);

        private readonly Process process;
        private readonly TimeSpan timeout;
        private readonly SemaphoreSlim requestLock = new(1, 1);
        private Task<string?>? pendingRead;
        private Task? pendingWrite;
        private volatile bool closed;
        private bool disposed;
        private int nextId = 1;

        public McpClient(
            string command,
            TimeSpan timeout,
            IEnumerable<string>? arguments = null,
            IReadOnlyDictionary<string, string>? environment = null)
        {
            this.timeout = timeout;
            var startInfo = new ProcessStartInfo(command)
            {
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                UseShellExecute = false,
                StandardInputEncoding = new UTF8Encoding(false),
                StandardOutputEncoding = new UTF8Encoding(false),
            };

            foreach (string argument in arguments ?? [])
            {
                startInfo.ArgumentList.Add(argument);
            }

            if (environment is not null)
            {
                foreach ((string name, string value) in environment)
                {
                    startInfo.Environment[name] = value;
                }
            }

            process = Process.Start(startInfo) ?? throw new McpException("Could not start MCP server.");
        }

        public async Task InitializeAsync(CancellationToken cancellationToken = default)
        {
            var parameters = new JsonObject
            {
                ["protocolVersion"] = "2025-06-18",
                ["capabilities"] = new JsonObject(),
                ["clientInfo"] = new JsonObject { ["name"] = "mcp-console", ["version"] = "1.0.0" },
            };

            try
            {
                await ExchangeAsync(
                    "initialize",
                    async token =>
                    {
                        JsonObject result = await SendAndReadAsync(nextId++, "initialize", parameters, token);
                        await SendAsync(Notification("notifications/initialized"), token);
                        return result;
                    },
                    cancellationToken);
            }
            catch (OperationCanceledException)
            {
                Kill();
                throw;
            }
        }

        public async Task<JsonArray> ListToolsAsync(CancellationToken cancellationToken = default)
        {
            var tools = new JsonArray();
            var seenCursors = new HashSet<string>();
            string? cursor = null;
            do
            {
                var parameters = new JsonObject();
                if (cursor is not null)
                {
                    parameters["cursor"] = cursor;
                }

                JsonObject result = await SendRequestAsync("tools/list", parameters, cancellationToken);
                if (result["tools"] is not JsonArray page)
                {
                    throw new McpException("MCP response has no tools array.");
                }

                foreach (JsonNode? tool in page)
                {
                    tools.Add(tool?.DeepClone());
                }

                cursor = result["nextCursor"].AsString();
                if (cursor is not null && !seenCursors.Add(cursor))
                {
                    throw new McpException($"MCP server repeated tools/list cursor '{cursor}'.");
                }
            }
            while (!string.IsNullOrEmpty(cursor));

            return tools;
        }

        public async Task<McpToolResult> CallToolAsync(string name, JsonObject arguments, CancellationToken cancellationToken = default)
        {
            JsonObject result = await SendRequestAsync("tools/call", new JsonObject { ["name"] = name, ["arguments"] = arguments }, cancellationToken);
            return new McpToolResult(
                result["content"] as JsonArray ?? [],
                result["structuredContent"] as JsonObject,
                result["isError"] is JsonValue errorValue && errorValue.TryGetValue(out bool flag) && flag);
        }

        private Task<JsonObject> SendRequestAsync(string method, JsonObject parameters, CancellationToken cancellationToken) =>
            ExchangeAsync(
                method,
                async token =>
                {
                    int id = nextId++;
                    try
                    {
                        return await SendAndReadAsync(id, method, parameters, token);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        await TrySendCancelledAsync(id);
                        throw;
                    }
                },
                cancellationToken);

        private async Task<T> ExchangeAsync<T>(string what, Func<CancellationToken, Task<T>> exchange, CancellationToken cancellationToken)
        {
            await requestLock.WaitAsync(cancellationToken);
            try
            {
                using var deadline = CreateDeadline(cancellationToken);
                try
                {
                    return await exchange(deadline.Token);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    Kill();
                    throw new TimeoutException($"MCP server did not answer '{what}' within {timeout.TotalSeconds:0} seconds.");
                }
            }
            finally
            {
                requestLock.Release();
            }
        }

        private CancellationTokenSource CreateDeadline(CancellationToken cancellationToken)
        {
            var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(timeout);
            return deadline;
        }

        private async Task<JsonObject> SendAndReadAsync(int id, string method, JsonObject parameters, CancellationToken cancellationToken)
        {
            await SendAsync(Request(id, method, parameters), cancellationToken);
            return await ReadResponseAsync(id, cancellationToken);
        }

        private async Task TrySendCancelledAsync(int id)
        {
            using var deadline = CreateDeadline(CancellationToken.None);
            try
            {
                await SendAsync(
                    Notification("notifications/cancelled", new JsonObject { ["requestId"] = id, ["reason"] = "Cancelled by the client." }),
                    deadline.Token);
            }
            catch (OperationCanceledException)
            {
                Kill();
            }
            catch (IOException)
            {
            }
        }

        private async Task<JsonObject> ReadResponseAsync(int id, CancellationToken cancellationToken)
        {
            while (await ReadLineAsync(cancellationToken) is { } line)
            {
                if (!TryParseObject(line, out JsonObject? message))
                {
                    continue;
                }

                if (message.ContainsKey("method"))
                {
                    await HandleServerMessageAsync(message, cancellationToken);
                    continue;
                }

                if (!HasId(message, id))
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

        private async Task<string?> ReadLineAsync(CancellationToken cancellationToken)
        {
            Task<string?> read = pendingRead ??= process.StandardOutput.ReadLineAsync();
            await AwaitPendingAsync(read, () => pendingRead = null, cancellationToken);
            return await read;
        }

        private async Task HandleServerMessageAsync(JsonObject message, CancellationToken cancellationToken)
        {
            if (message["id"] is not JsonNode id)
            {
                return;
            }

            string? method = message["method"].AsString();
            await SendAsync(
                method == "ping"
                    ? Result(id.DeepClone(), new JsonObject())
                    : Error(id.DeepClone(), -32601, $"Method not found: {method}"),
                cancellationToken);
        }

        private async Task SendAsync(JsonObject message, CancellationToken cancellationToken)
        {
            if (closed)
            {
                throw new IOException("The connection to the MCP server is closed.");
            }

            string payload = message.ToJsonString() + "\n";
            if (pendingWrite is not null)
            {
                await AwaitPendingAsync(pendingWrite, () => pendingWrite = null, cancellationToken);
            }

            pendingWrite = WriteLineAsync(payload);
            await AwaitPendingAsync(pendingWrite, () => pendingWrite = null, cancellationToken);
        }

        private async Task WriteLineAsync(string payload)
        {
            await process.StandardInput.WriteAsync(payload);
            await process.StandardInput.FlushAsync();
        }

        private static async Task AwaitPendingAsync(Task pending, Action clear, CancellationToken cancellationToken)
        {
            try
            {
                await pending.WaitAsync(cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                clear();
                throw;
            }

            clear();
        }

        private static JsonObject Request(int id, string method, JsonObject parameters) => new()
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id,
            ["method"] = method,
            ["params"] = parameters,
        };

        private static JsonObject Notification(string method, JsonObject? parameters = null)
        {
            var notification = new JsonObject { ["jsonrpc"] = "2.0", ["method"] = method };
            if (parameters is not null)
            {
                notification["params"] = parameters;
            }

            return notification;
        }

        private static JsonObject Result(JsonNode id, JsonObject result) => new()
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id,
            ["result"] = result,
        };

        private static JsonObject Error(JsonNode id, int code, string message) => new()
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id,
            ["error"] = new JsonObject { ["code"] = code, ["message"] = message },
        };

        private static bool TryParseObject(string line, [NotNullWhen(true)] out JsonObject? message)
        {
            try
            {
                message = JsonNode.Parse(line) as JsonObject;
            }
            catch (JsonException)
            {
                message = null;
            }

            return message is not null;
        }

        private static bool HasId(JsonObject message, int id) =>
            message["id"] is JsonValue value
            && value.GetValueKind() == JsonValueKind.Number
            && value.TryGetValue(out int received)
            && received == id;

        private void Kill()
        {
            closed = true;
            try
            {
                process.Kill();
            }
            catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
            {
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            closed = true;

            try
            {
                process.StandardInput.Close();
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or ObjectDisposedException)
            {
            }

            try
            {
                await process.WaitForExitAsync().WaitAsync(ExitTimeout);
            }
            catch (TimeoutException)
            {
                Kill();
            }
            catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
            {
            }

            process.Dispose();
            requestLock.Dispose();
        }
    }
}
