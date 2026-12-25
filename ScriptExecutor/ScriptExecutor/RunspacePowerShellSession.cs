namespace ScriptExecutor
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using System.Management.Automation;
    using System.Management.Automation.Host;
    using System.Management.Automation.Runspaces;
    using System.Threading.Tasks;
    using PS = System.Management.Automation.PowerShell;

    public sealed class RunspacePowerShellSession : IScriptSession
    {
        private readonly ExitCodeHost host = new();
        private readonly Runspace runspace;

        public RunspacePowerShellSession(string workingDirectory = null)
        {
            var state = InitialSessionState.CreateDefault2();
            state.ExecutionPolicy = Microsoft.PowerShell.ExecutionPolicy.Bypass;

            runspace = RunspaceFactory.CreateRunspace(host, state);

            try
            {
                runspace.Open();

                string directory = ScriptSession.GetExistingDirectory(workingDirectory ?? Environment.CurrentDirectory);
                runspace.SessionStateProxy.Path.SetLocation(WildcardPattern.Escape(directory));
            }
            catch
            {
                runspace.Dispose();
                throw;
            }
        }

        public string WorkingDirectory =>
            runspace.SessionStateProxy.Path.CurrentFileSystemLocation.ProviderPath;

        public async Task<(string Output, string Error, int ExitCode)> ExecuteAsync(string script)
        {
            using var ps = PS.Create(runspace);

            runspace.SessionStateProxy.SetVariable("LASTEXITCODE", 0);
            host.ExitCode = null;

            ps.AddScript(script);
            ps.Commands.Commands[0].MergeMyResults(PipelineResultTypes.Warning, PipelineResultTypes.Output);
            ps.Commands.Commands[0].MergeMyResults(PipelineResultTypes.Information, PipelineResultTypes.Output);

            using var input = new PSDataCollection<PSObject>();
            using var results = new PSDataCollection<PSObject>();
            input.Complete();

            string terminatingError = null;

            try
            {
                await ps.InvokeAsync(input, results);
            }
            catch (RuntimeException ex)
            {
                terminatingError = ex.ErrorRecord.ToString();
            }

            string output = Format(results);

            List<string> errors = ps.Streams.Error.Select(error => error.ToString()).ToList();

            if (terminatingError is not null)
            {
                errors.Add(terminatingError);
            }

            int lastExitCode = runspace.SessionStateProxy.GetVariable("LASTEXITCODE") is int code ? code : 0;

            int exitCode =
                host.ExitCode ??
                (terminatingError is not null ? 1 :
                 lastExitCode != 0 ? lastExitCode :
                 ps.HadErrors ? 1 : 0);

            return (output, string.Join(Environment.NewLine, errors), exitCode);
        }

        public void Dispose() => runspace.Dispose();

        private string Format(PSDataCollection<PSObject> results)
        {
            if (results.Count == 0)
            {
                return string.Empty;
            }

            using var formatter = PS.Create(runspace);
            formatter.AddCommand("Out-String");

            return string.Concat(formatter.Invoke(results).Select(result => result.ToString()));
        }

        private sealed class ExitCodeHost : PSHost
        {
            public int? ExitCode { get; set; }

            public override string Name => "ScriptExecutor";

            public override Version Version { get; } = new(1, 0);

            public override Guid InstanceId { get; } = Guid.NewGuid();

            public override PSHostUserInterface UI => null;

            public override CultureInfo CurrentCulture => CultureInfo.CurrentCulture;

            public override CultureInfo CurrentUICulture => CultureInfo.CurrentUICulture;

            public override void SetShouldExit(int exitCode) => ExitCode = exitCode;

            public override void EnterNestedPrompt() => throw new NotSupportedException();

            public override void ExitNestedPrompt() => throw new NotSupportedException();

            public override void NotifyBeginApplication()
            {
            }

            public override void NotifyEndApplication()
            {
            }
        }
    }
}
