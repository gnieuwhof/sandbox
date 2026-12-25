namespace ScriptExecutor
{
    using System.Diagnostics;

    public class PowerShellSession(string workingDirectory = null, string executable = "pwsh")
        : ScriptSession(workingDirectory)
    {
        protected override string Executable { get; } = executable;

        protected override void Configure(ProcessStartInfo startInfo, string script)
        {
            startInfo.Environment[ScriptVariable] = script;

            startInfo.ArgumentList.Add("-NoProfile");
            startInfo.ArgumentList.Add("-NonInteractive");
            startInfo.ArgumentList.Add("-Command");
            startInfo.ArgumentList.Add(
                $$"""
                [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
                $__succeeded = $true
                try { . ([scriptblock]::Create($env:{{ScriptVariable}} + [Environment]::NewLine + '$__succeeded = $?')) }
                finally { [IO.File]::WriteAllText($env:{{CwdFileVariable}}, (Get-Location -PSProvider FileSystem).ProviderPath) }
                if (-not $__succeeded) { if ($LASTEXITCODE) { exit $LASTEXITCODE }; exit 1 }
                """);
        }
    }
}
