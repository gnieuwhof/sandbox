namespace McpServer
{
    using System;
    using System.IO;
    using System.Text;
    using System.Text.Json;
    using System.Text.Json.Nodes;

    public static class Server
    {
        private static readonly string[] SupportedProtocolVersions = ["2025-06-18", "2025-03-26", "2024-11-05"];

        public static void Run()
        {
            using var stdin = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
            using var stdout = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };

            while (stdin.ReadLine() is { } line)
            {
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                JsonObject? response = HandleMessage(line);
                if (response is not null)
                {
                    stdout.Write(response.ToJsonString() + "\n");
                }
            }
        }

        private static JsonObject? HandleMessage(string line)
        {
            JsonObject request;
            try
            {
                request = JsonNode.Parse(line)!.AsObject();
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or NullReferenceException)
            {
                return Error(null, -32700, "Parse error");
            }

            JsonNode? id = request["id"]?.DeepClone();
            string? method = GetString(request["method"]);
            JsonObject? parameters = request["params"] as JsonObject;

            if (id is null)
            {
                return null;
            }

            if (method is null)
            {
                return Error(id, -32600, "Invalid request: 'method' must be a string.");
            }

            try
            {
                return method switch
                {
                    "initialize" => Result(id, Initialize(parameters)),
                    "ping" => Result(id, new JsonObject()),
                    "tools/list" => Result(id, ListTools()),
                    "tools/call" => Result(id, CallTool(parameters)),
                    _ => Error(id, -32601, $"Method not found: {method}"),
                };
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

        private static string? GetString(JsonNode? node) =>
            node is JsonValue value && value.TryGetValue(out string? text) ? text : null;

        private static JsonObject Initialize(JsonObject? parameters)
        {
            string? requested = GetString(parameters?["protocolVersion"]);
            string version = Array.IndexOf(SupportedProtocolVersions, requested) >= 0 ? requested! : SupportedProtocolVersions[0];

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
            },
        };

        private static JsonObject CallTool(JsonObject? parameters)
        {
            string? name = GetString(parameters?["name"]);
            JsonObject? arguments = parameters?["arguments"] as JsonObject;

            return name switch
            {
                "calculate" => Calculate(arguments),
                "sqrt" => Sqrt(arguments),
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

        private static JsonObject NumberResult(double value) =>
            ToolResult(value.ToString(System.Globalization.CultureInfo.InvariantCulture), isError: false);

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
