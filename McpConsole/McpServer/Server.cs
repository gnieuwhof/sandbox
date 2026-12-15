namespace McpServer
{
    using System;
    using System.Collections.Concurrent;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Linq;
    using System.Text;
    using System.Text.Json;
    using System.Text.Json.Nodes;
    using System.Threading;
    using System.Threading.Tasks;

    public sealed class Server
    {
        private const double MaxDelayMilliseconds = 60_000;

        private static readonly TimeSpan ShutdownGracePeriod = TimeSpan.FromSeconds(1);
        private static readonly string[] SupportedProtocolVersions = ["2025-06-18", "2025-03-26", "2024-11-05"];

        private readonly StreamWriter stdout;
        private readonly SemaphoreSlim writeLock = new(1, 1);
        private readonly ConcurrentDictionary<string, CancellationTokenSource> runningRequests = new();
        private readonly CancellationTokenSource shutdown = new();

        private Server(StreamWriter stdout)
        {
            this.stdout = stdout;
        }

        public static async Task RunAsync()
        {
            using var stdin = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
            using var stdout = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };

            await new Server(stdout).ProcessAsync(stdin);
        }

        private async Task ProcessAsync(StreamReader stdin)
        {
            var pending = new List<Task>();

            while (await stdin.ReadLineAsync() is { } line)
            {
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                pending.RemoveAll(task => task.IsCompleted);
                pending.Add(HandleLineAsync(line));
            }

            shutdown.CancelAfter(ShutdownGracePeriod);
            await Task.WhenAll(pending);
        }

        private async Task HandleLineAsync(string line)
        {
            try
            {
                await HandleLineCoreAsync(line);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Unhandled error while handling a message: {ex}");
            }
        }

        private async Task HandleLineCoreAsync(string line)
        {
            JsonObject? request;
            try
            {
                request = JsonNode.Parse(line) as JsonObject;
            }
            catch (JsonException)
            {
                request = null;
            }

            if (request is null)
            {
                await WriteAsync(Error(null, -32700, "Parse error"));
                return;
            }

            JsonNode? id = request["id"]?.DeepClone();
            string? method = GetString(request["method"]);
            JsonObject? parameters = request["params"] as JsonObject;

            if (id is null)
            {
                HandleNotification(method, parameters);
                return;
            }

            if (method is null)
            {
                await WriteAsync(Error(id, -32600, "Invalid request: 'method' must be a string."));
                return;
            }

            string key = id.ToJsonString();
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(shutdown.Token);
            if (!runningRequests.TryAdd(key, cancellation))
            {
                await WriteAsync(Error(id, -32600, $"Invalid request: id {key} is already in use."));
                return;
            }

            JsonObject? response;
            try
            {
                response = await DispatchAsync(id, method, parameters, cancellation.Token);
            }
            finally
            {
                runningRequests.TryRemove(key, out _);
            }

            if (response is not null)
            {
                await WriteAsync(response);
            }
        }

        private void HandleNotification(string? method, JsonObject? parameters)
        {
            if (method == "notifications/cancelled"
                && parameters?["requestId"] is JsonNode requestId
                && runningRequests.TryGetValue(requestId.ToJsonString(), out CancellationTokenSource? cancellation))
            {
                TryCancel(cancellation);
            }
        }

        private static void TryCancel(CancellationTokenSource cancellation)
        {
            try
            {
                cancellation.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
        }

        private static async Task<JsonObject?> DispatchAsync(JsonNode id, string method, JsonObject? parameters, CancellationToken cancellationToken)
        {
            try
            {
                return method switch
                {
                    "initialize" => Result(id, Initialize(parameters)),
                    "ping" => Result(id, new JsonObject()),
                    "tools/list" => Result(id, ListTools()),
                    "tools/call" => Result(id, await CallToolAsync(parameters, cancellationToken)),
                    _ => Error(id, -32601, $"Method not found: {method}"),
                };
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return null;
            }
            catch (ArgumentException ex)
            {
                return Error(id, -32602, ex.Message);
            }
            catch (Exception ex)
            {
                return Error(id, -32603, $"Internal error: {ex.Message}");
            }
        }

        private async Task WriteAsync(JsonObject message)
        {
            string payload = message.ToJsonString() + "\n";
            await writeLock.WaitAsync();
            try
            {
                await stdout.WriteAsync(payload);
            }
            finally
            {
                writeLock.Release();
            }
        }

        private static string? GetString(JsonNode? node) =>
            node is JsonValue value && value.TryGetValue(out string? text) ? text : null;

        private static JsonObject Initialize(JsonObject? parameters)
        {
            string? requested = GetString(parameters?["protocolVersion"]);
            string version = requested is not null && SupportedProtocolVersions.Contains(requested) ? requested : SupportedProtocolVersions[0];

            return new JsonObject
            {
                ["protocolVersion"] = version,
                ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
                ["serverInfo"] = new JsonObject { ["name"] = "mcp-console", ["version"] = "1.0.0" },
            };
        }

        private static JsonObject ListTools() => new()
        {
            ["tools"] = new JsonArray
            {
                new JsonObject
                {
                    ["name"] = "calculate",
                    ["description"] = "Multiplies or adds two numbers, or negates the first number, and returns the result.",
                    ["inputSchema"] = new JsonObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JsonObject
                        {
                            ["a"] = new JsonObject { ["type"] = "number", ["description"] = "First number" },
                            ["b"] = new JsonObject { ["type"] = "number", ["description"] = "Second number, required for multiply and add, ignored for negate" },
                            ["operation"] = new JsonObject
                            {
                                ["type"] = "string",
                                ["enum"] = new JsonArray("multiply", "add", "negate"),
                                ["description"] = "multiply: a * b, add: a + b, negate: -a",
                            },
                        },
                        ["required"] = new JsonArray("a", "operation"),
                    },
                },
                new JsonObject
                {
                    ["name"] = "sqrt",
                    ["description"] = "Returns the square root of a non-negative number.",
                    ["inputSchema"] = new JsonObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JsonObject
                        {
                            ["value"] = new JsonObject { ["type"] = "number", ["minimum"] = 0, ["description"] = "The number to take the square root of" },
                        },
                        ["required"] = new JsonArray("value"),
                    },
                },
                new JsonObject
                {
                    ["name"] = "delay",
                    ["description"] = "Waits the given number of milliseconds and then reports how long it waited.",
                    ["inputSchema"] = new JsonObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JsonObject
                        {
                            ["milliseconds"] = new JsonObject
                            {
                                ["type"] = "number",
                                ["minimum"] = 0,
                                ["maximum"] = MaxDelayMilliseconds,
                                ["description"] = "How long to wait, in milliseconds",
                            },
                        },
                        ["required"] = new JsonArray("milliseconds"),
                    },
                },
            },
        };

        private static async Task<JsonObject> CallToolAsync(JsonObject? parameters, CancellationToken cancellationToken)
        {
            string? name = GetString(parameters?["name"]);
            JsonObject? arguments = parameters?["arguments"] as JsonObject;

            return name switch
            {
                "calculate" => Calculate(arguments),
                "sqrt" => Sqrt(arguments),
                "delay" => await DelayAsync(arguments, cancellationToken),
                _ => throw new ArgumentException($"Unknown tool: {name}"),
            };
        }

        private static JsonObject Calculate(JsonObject? arguments)
        {
            if (!TryGetNumber(arguments, "a", out double a))
            {
                return ToolResult("'a' must be a number.", isError: true);
            }

            string? operation = GetString(arguments?["operation"]);
            if (operation == "negate")
            {
                return NumberResult(0 - a);
            }

            if (operation is not ("multiply" or "add"))
            {
                return ToolResult("'operation' must be 'multiply', 'add' or 'negate'.", isError: true);
            }

            if (!TryGetNumber(arguments, "b", out double b))
            {
                return ToolResult($"'b' must be a number for '{operation}'.", isError: true);
            }

            return NumberResult(operation == "multiply" ? a * b : a + b);
        }

        private static JsonObject Sqrt(JsonObject? arguments)
        {
            if (!TryGetNumber(arguments, "value", out double value))
            {
                return ToolResult("'value' must be a number.", isError: true);
            }

            if (value < 0)
            {
                return ToolResult("Cannot take the square root of a negative number.", isError: true);
            }

            return NumberResult(Math.Sqrt(value));
        }

        private static async Task<JsonObject> DelayAsync(JsonObject? arguments, CancellationToken cancellationToken)
        {
            if (!TryGetNumber(arguments, "milliseconds", out double milliseconds)
                || milliseconds is < 0 or > MaxDelayMilliseconds)
            {
                return ToolResult($"'milliseconds' must be a number from 0 to {MaxDelayMilliseconds}.", isError: true);
            }

            await Task.Delay(TimeSpan.FromMilliseconds(milliseconds), cancellationToken);
            return ToolResult(string.Create(CultureInfo.InvariantCulture, $"Waited {milliseconds} ms."), isError: false);
        }

        private static JsonObject NumberResult(double value) =>
            ToolResult(value.ToString(CultureInfo.InvariantCulture), isError: false);

        private static bool TryGetNumber(JsonObject? arguments, string key, out double value)
        {
            value = 0;
            return arguments?[key] is JsonValue node
                && node.GetValueKind() == JsonValueKind.Number
                && node.TryGetValue(out value);
        }

        private static JsonObject ToolResult(string text, bool isError) => new()
        {
            ["content"] = new JsonArray { new JsonObject { ["type"] = "text", ["text"] = text } },
            ["isError"] = isError,
        };

        private static JsonObject Result(JsonNode id, JsonObject result) => new()
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id,
            ["result"] = result,
        };

        private static JsonObject Error(JsonNode? id, int code, string message) => new()
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id,
            ["error"] = new JsonObject { ["code"] = code, ["message"] = message },
        };
    }
}
