namespace McpConsole
{
    using System;

    public sealed class McpException(string message) : Exception(message);
}
