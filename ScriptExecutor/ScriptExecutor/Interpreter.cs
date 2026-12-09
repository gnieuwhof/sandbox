namespace ScriptExecutor
{
    using System;
    using System.Diagnostics;
    using System.Threading.Tasks;

    public class Interpreter
    {
        public static async Task<string> GetInterpreterVersion(
            string executable, string arguments = null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(executable, nameof(executable));

            string prefix = null;

            if (arguments == null)
            {
                arguments = "--version";

                if (executable.StartsWith("powershell", StringComparison.OrdinalIgnoreCase))
                {
                    arguments =
                        "-NoProfile -NonInteractive -Command \"$PSVersionTable.PSVersion.ToString()\"";

                    prefix = "PowerShell ";
                }
            }

            try
            {
                var startArgs = new ProcessStartInfo
                {
                    FileName = executable,
                    Arguments = arguments,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    CreateNoWindow = true
                };

                using var process = Process.Start(startArgs);

                if (process == null)
                {
                    return null;
                }

                string output = process.StandardOutput.ReadToEnd();

                await process.WaitForExitAsync();

                if (process.ExitCode == 0 && !string.IsNullOrWhiteSpace(output))
                {
                    output = output.Trim();

                    output = $"{prefix}{output}";

                    return output;
                }
            }
            catch { /* Too bad :( */}

            return null;
        }
    }
}
