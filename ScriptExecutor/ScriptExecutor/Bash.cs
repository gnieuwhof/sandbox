namespace ScriptExecutor
{
    using System;
    using System.Diagnostics;
    using System.IO;
    using System.Linq;
    using System.Threading.Tasks;

    public class Bash
    {
        public static string FindBash() =>
            FindGitBash() ?? (OperatingSystem.IsWindows() ? null : "bash");

        public static string FindGitBash()
        {
            string[] paths =
            [
                Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                    @"Git\bin\bash.exe"),

                Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                    @"Git\bin\bash.exe"),

                Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    @"Programs\Git\bin\bash.exe")
            ];

            return paths.FirstOrDefault(File.Exists) ?? FindGitBashOnPath();
        }

        private static string FindGitBashOnPath()
        {
            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

            string[] directories = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
                .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            foreach (string entry in directories)
            {
                string directory = entry.Trim('"');

                bool isWslLauncher =
                    (windows.Length > 0 && directory.StartsWith(windows, StringComparison.OrdinalIgnoreCase)) ||
                    directory.Contains("WindowsApps", StringComparison.OrdinalIgnoreCase);

                if (isWslLauncher)
                {
                    continue;
                }

                string bash = Path.Combine(directory, "bash.exe");

                if (File.Exists(bash))
                {
                    return bash;
                }

                if (File.Exists(Path.Combine(directory, "git.exe")))
                {
                    string gitBash = new[] { @"..\bin\bash.exe", @"..\..\bin\bash.exe" }
                        .Select(relative => Path.GetFullPath(Path.Combine(directory, relative)))
                        .FirstOrDefault(File.Exists);

                    if (gitBash is not null)
                    {
                        return gitBash;
                    }
                }
            }

            return null;
        }

        public static async Task<(string Output, string Error, int ExitCode)>
            ExecuteBashAsync(string script) => await ExecuteBashAsync(script, null);

        public static async Task<(string Output, string Error, int ExitCode)>
            ExecuteBashAsync(string script, string path)
        {
            path ??= FindBash();

            if (path is null)
            {
                return (string.Empty, "Git Bash not found.", -1);
            }

            var startInfo = new ProcessStartInfo
            {
                FileName = path, //@"C:\Program Files\Git\bin\bash.exe",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            startInfo.ArgumentList.Add("-c");
            startInfo.ArgumentList.Add(script);

            using var process = Process.Start(startInfo)!;

            var outputTask = process.StandardOutput.ReadToEndAsync();
            var errorTask = process.StandardError.ReadToEndAsync();

            await process.WaitForExitAsync();

            return (await outputTask, await errorTask, process.ExitCode);
        }
    }
}
