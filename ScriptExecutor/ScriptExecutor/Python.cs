namespace ScriptExecutor
{
    using System.Diagnostics;
    using System.Threading.Tasks;

    public class Python
    {
        public static async Task<(string Output, string Error, int ExitCode)>
            ExecutePythonAsync(string script)
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "python",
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
