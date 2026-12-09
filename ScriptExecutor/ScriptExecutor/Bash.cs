namespace ScriptExecutor
{
    using System;
    using System.Diagnostics;
    using System.IO;
    using System.Linq;
    using System.Threading.Tasks;

    public class Bash
    {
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

            return paths.FirstOrDefault(File.Exists);
        }

        public static async Task<(string Output, string Error, int ExitCode)>
            ExecuteBashAsync(string script) => await ExecuteBashAsync(script, null);

        public static async Task<(string Output, string Error, int ExitCode)>
            ExecuteBashAsync(string script, string path)
        {
            if (path == null)
            {
                path = FindGitBash() ?? "bash";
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
