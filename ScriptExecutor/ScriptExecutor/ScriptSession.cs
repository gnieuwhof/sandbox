namespace ScriptExecutor
{
    using System;
    using System.ComponentModel;
    using System.Diagnostics;
    using System.IO;
    using System.Text;
    using System.Threading.Tasks;

    public abstract class ScriptSession(string workingDirectory = null) : IScriptSession
    {
        protected const string CwdFileVariable = "SCRIPTEXECUTOR_CWD_FILE";

        protected const string ScriptVariable = "SCRIPTEXECUTOR_SCRIPT";

        public string WorkingDirectory { get; private set; } =
            workingDirectory ?? Environment.CurrentDirectory;

        protected abstract string Executable { get; }

        protected abstract void Configure(ProcessStartInfo startInfo, string script);

        public async Task<(string Output, string Error, int ExitCode)> ExecuteAsync(string script)
        {
            if (Executable is null)
            {
                return (string.Empty, $"No executable found for {GetType().Name}.", -1);
            }

            WorkingDirectory = GetExistingDirectory(WorkingDirectory);

            string cwdFile = Path.GetTempFileName();

            try
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = Executable,
                    WorkingDirectory = WorkingDirectory,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8,
                    CreateNoWindow = true
                };

                startInfo.Environment[CwdFileVariable] = cwdFile;

                Configure(startInfo, script);

                using Process process = TryStart(startInfo, out string startError);

                if (process is null)
                {
                    return (string.Empty, startError, -1);
                }

                var outputTask = process.StandardOutput.ReadToEndAsync();
                var errorTask = process.StandardError.ReadToEndAsync();

                await process.WaitForExitAsync();

                string output = await outputTask;
                string error = await errorTask;
                string newDirectory = (await File.ReadAllTextAsync(cwdFile)).Trim();

                if (Directory.Exists(newDirectory))
                {
                    WorkingDirectory = Path.GetFullPath(newDirectory);
                }
                else if (newDirectory.Length > 0)
                {
                    string warning = $"Working directory '{newDirectory}' does not exist; keeping '{WorkingDirectory}'.";
                    error = error.Length > 0 ? $"{error.TrimEnd()}{Environment.NewLine}{warning}" : warning;
                }

                return (output, error, process.ExitCode);
            }
            finally
            {
                File.Delete(cwdFile);
            }
        }

        public void Dispose()
        {
        }

        internal static Process TryStart(ProcessStartInfo startInfo, out string error)
        {
            try
            {
                error = null;
                return Process.Start(startInfo);
            }
            catch (Win32Exception ex)
            {
                error = $"Cannot start '{startInfo.FileName}' in '{startInfo.WorkingDirectory}': {ex.Message}";
                return null;
            }
        }

        internal static string GetExistingDirectory(string path)
        {
            for (var directory = new DirectoryInfo(path); directory is not null; directory = directory.Parent)
            {
                if (directory.Exists)
                {
                    return directory.FullName;
                }
            }

            return Environment.CurrentDirectory;
        }
    }
}
