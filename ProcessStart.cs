using var ps = PowerShell.Create();

ps.AddScript("""
    param([string]$naam)
    Write-Output "Hallo $naam"
    """)
    .AddParameter("naam", "Jan");

var results = ps.Invoke();

///

using System.Diagnostics;

string script = """
    echo "Hallo vanuit Bash"
    ls -la
    """;

var startInfo = new ProcessStartInfo
{
    FileName = "bash",
    UseShellExecute = false,
    RedirectStandardOutput = true,
    RedirectStandardError = true,
    CreateNoWindow = true
};

startInfo.ArgumentList.Add("-c");
startInfo.ArgumentList.Add(script);

///

using var process = Process.Start(startInfo)!;

var outputTask = process.StandardOutput.ReadToEndAsync();
var errorTask = process.StandardError.ReadToEndAsync();

await process.WaitForExitAsync();

Console.WriteLine(await outputTask);
Console.WriteLine(await errorTask);
Console.WriteLine(process.ExitCode);

using System.Diagnostics;

string script = """
    import sys

    print("Hallo vanuit Python")
    print(sys.version)
    """;

var startInfo = new ProcessStartInfo
{
    FileName = OperatingSystem.IsWindows() ? "python" : "python3",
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

Console.WriteLine(await outputTask);
Console.WriteLine(await errorTask);
Console.WriteLine(process.ExitCode);

///

startInfo.FileName = "python"; // python3 op Linux
startInfo.ArgumentList.Add("-c");
startInfo.ArgumentList.Add("print('Hallo')");

startInfo.FileName = "bash";
startInfo.ArgumentList.Add("-c");
startInfo.ArgumentList.Add("echo 'Hallo'");

startInfo.FileName = "pwsh";
startInfo.ArgumentList.Add("-Command");
startInfo.ArgumentList.Add("Write-Output 'Hallo'");
