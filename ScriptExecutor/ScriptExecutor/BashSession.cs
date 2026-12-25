namespace ScriptExecutor
{
    using System.Diagnostics;

    public class BashSession(string workingDirectory = null, string bashPath = null)
        : ScriptSession(workingDirectory)
    {
        protected override string Executable { get; } = bashPath ?? Bash.FindBash();

        protected override void Configure(ProcessStartInfo startInfo, string script)
        {
            startInfo.ArgumentList.Add("-c");
            startInfo.ArgumentList.Add(
                $"trap '{{ cygpath -w \"$PWD\" 2>/dev/null || pwd -W 2>/dev/null || pwd; }} >| \"${CwdFileVariable}\"' EXIT; {script}");
        }
    }
}
