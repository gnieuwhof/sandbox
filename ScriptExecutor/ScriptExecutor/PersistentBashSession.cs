namespace ScriptExecutor
{
    using System;
    using System.Diagnostics;
    using System.IO;
    using System.Text;
    using System.Threading.Tasks;

    public sealed class PersistentBashSession : IScriptSession
    {
        private const int MarkerOutputFd = 98;
        private const int MarkerErrorFd = 99;

        private readonly string bashPath;
        private readonly TimeSpan timeout;
        private readonly string marker = $"__SCRIPTEXECUTOR_END_{Guid.NewGuid():N}__";
        private readonly StringBuilder outputBuffer = new();
        private readonly StringBuilder errorBuffer = new();

        private Process process;
        private JobObject job;

        public PersistentBashSession(string workingDirectory = null, string bashPath = null, TimeSpan? timeout = null)
        {
            this.bashPath = bashPath ?? Bash.FindBash();
            this.timeout = timeout ?? TimeSpan.FromMinutes(5);
            WorkingDirectory = workingDirectory ?? Environment.CurrentDirectory;
        }

        public string WorkingDirectory { get; private set; }

        public async Task<(string Output, string Error, int ExitCode)> ExecuteAsync(string script)
        {
            if (bashPath is null)
            {
                return (string.Empty, "Git Bash not found.", -1);
            }

            string sendError = await SendAsync(BuildCommand(script));

            if (sendError is not null)
            {
                return (string.Empty, sendError, -1);
            }

            var outputTask = ReadUntilAsync(process.StandardOutput, outputBuffer, marker);
            var errorTask = ReadUntilAsync(process.StandardError, errorBuffer, marker);
            Task reads = Task.WhenAll(outputTask, errorTask);

            if (await Task.WhenAny(reads, Task.Delay(timeout)) != reads)
            {
                KillAll();
                await reads;
                StopProcess();

                return (
                    (await outputTask).Text,
                    AppendLine((await errorTask).Text, $"Timed out after {timeout}; the next command starts a new shell."),
                    -1);
            }

            (string output, bool outputCompleted) = await outputTask;
            (string error, _) = await errorTask;

            if (!outputCompleted)
            {
                await process.WaitForExitAsync();
                int exitCode = process.ExitCode;
                StopProcess();

                return (output, AppendLine(error, "Bash exited; the next command starts a new shell."), exitCode);
            }

            (string trailer, _) = await ReadUntilAsync(process.StandardOutput, outputBuffer, "\n");
            string[] parts = trailer.Trim().Split(' ', 2);

            if (parts.Length == 2 && Directory.Exists(parts[1]))
            {
                WorkingDirectory = Path.GetFullPath(parts[1]);
            }

            int lastExitCode = int.TryParse(parts[0], out int code) ? code : -1;

            return (StripMarkerNewline(output), StripMarkerNewline(error), lastExitCode);
        }

        public void Dispose()
        {
            if (process is { HasExited: false })
            {
                try
                {
                    process.StandardInput.Close();
                }
                catch (IOException)
                {
                }

                process.WaitForExit(1000);
            }

            StopProcess();
        }

        private string BuildCommand(string script)
        {
            string encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(script));

            return
                $"eval \"$(printf %s '{encoded}' | base64 -d)\" < /dev/null\n" +
                $"printf '\\n{marker} %d %s\\n' \"$?\" \"$(cygpath -w \"$PWD\" 2>/dev/null || pwd -W 2>/dev/null || pwd)\" >&{MarkerOutputFd}; " +
                $"printf '\\n{marker}' >&{MarkerErrorFd}\n";
        }

        private async Task<string> SendAsync(string command)
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                string text = command;

                if (process is null || process.HasExited)
                {
                    StopProcess();

                    string startError = Start();

                    if (startError is not null)
                    {
                        return startError;
                    }

                    text = $"exec {MarkerOutputFd}>&1 {MarkerErrorFd}>&2\n{command}";
                }

                try
                {
                    await process.StandardInput.WriteAsync(text);
                    await process.StandardInput.FlushAsync();
                    return null;
                }
                catch (IOException)
                {
                    StopProcess();
                }
            }

            return "Cannot send the command to bash.";
        }

        private string Start()
        {
            WorkingDirectory = ScriptSession.GetExistingDirectory(WorkingDirectory);

            var startInfo = new ProcessStartInfo
            {
                FileName = bashPath,
                WorkingDirectory = WorkingDirectory,
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardInputEncoding = new UTF8Encoding(false),
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                CreateNoWindow = true
            };

            startInfo.ArgumentList.Add("--noprofile");
            startInfo.ArgumentList.Add("--norc");
            startInfo.ArgumentList.Add("-s");

            outputBuffer.Clear();
            errorBuffer.Clear();

            process = ScriptSession.TryStart(startInfo, out string error);

            if (process is not null && OperatingSystem.IsWindows())
            {
                job = new JobObject();
                job.Assign(process);
            }

            return error;
        }

        private void KillAll()
        {
            job?.Dispose();
            job = null;

            try
            {
                if (process is { HasExited: false })
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch (InvalidOperationException)
            {
            }
        }

        private void StopProcess()
        {
            if (process is null)
            {
                return;
            }

            KillAll();
            process.Dispose();
            process = null;
        }

        private static async Task<(string Text, bool Found)> ReadUntilAsync(
            StreamReader reader, StringBuilder buffer, string terminator)
        {
            char[] chunk = new char[4096];

            while (true)
            {
                int index = buffer.ToString().IndexOf(terminator, StringComparison.Ordinal);

                if (index >= 0)
                {
                    string text = buffer.ToString(0, index);
                    buffer.Remove(0, index + terminator.Length);
                    return (text, true);
                }

                int read = await reader.ReadAsync(chunk);

                if (read == 0)
                {
                    string rest = buffer.ToString();
                    buffer.Clear();
                    return (rest, false);
                }

                buffer.Append(chunk, 0, read);
            }
        }

        private static string StripMarkerNewline(string text) =>
            text.EndsWith('\n') ? text[..^1] : text;

        private static string AppendLine(string text, string line) =>
            string.IsNullOrEmpty(text) ? line : $"{text.TrimEnd()}{Environment.NewLine}{line}";
    }
}
