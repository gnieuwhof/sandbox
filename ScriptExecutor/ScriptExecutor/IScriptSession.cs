namespace ScriptExecutor
{
    using System;
    using System.Threading.Tasks;

    public interface IScriptSession : IDisposable
    {
        string WorkingDirectory { get; }

        Task<(string Output, string Error, int ExitCode)> ExecuteAsync(string script);
    }
}
