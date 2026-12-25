namespace ScriptExecutor
{
    using System;
    using System.Threading.Tasks;

    /*
     
Functie                 Bash	    Python	            PowerShell
===================================================================================
Tekst weergeven	        echo	    print()	            Write-Output
Bestand lezen	        cat	        open()	            Get-Content
Tekst zoeken	        grep	    re.search()	        Select-String
Tekst vervangen	        sed	        re.sub()	        -replace
Directory wijzigen	    cd	        os.chdir()	        Set-Location
Directory tonen	        pwd	        os.getcwd()	        Get-Location
Bestanden tonen	        ls	        os.listdir()	    Get-ChildItem
Bestand verwijderen	    rm	        os.remove()	        Remove-Item
Directory aanmaken	    mkdir	    os.mkdir()	        New-Item -ItemType Directory
Bestand kopiëren	    cp	        shutil.copy()	    Copy-Item
Wachten	                sleep	    time.sleep()	    Start-Sleep
Processen tonen	        ps	        psutil (extern)	    Get-Process

     */

    public class Program
    {
        private static async Task Main(string[] args)
        {
            IScriptSession session = new BashSession();

            while (true)
            {
                Console.Write($"[{session.GetType().Name}] {session.WorkingDirectory} $ ");
                string input = Console.ReadLine();
                if (input is null or "quit")
                {
                    break;
                }

                (string Output, string Error, int ExitCode) res;

                try
                {
                    IScriptSession switched = input switch
                    {
                        ":bash" => new BashSession(session.WorkingDirectory),
                        ":pwsh" => new PowerShellSession(session.WorkingDirectory),
                        ":python" => new PythonSession(session.WorkingDirectory),
                        ":pbash" => new PersistentBashSession(session.WorkingDirectory),
                        ":rpwsh" => new RunspacePowerShellSession(session.WorkingDirectory),
                        _ => null
                    };

                    if (switched is not null)
                    {
                        IScriptSession previous = session;
                        session = switched;
                        previous.Dispose();
                        continue;
                    }

                    res = await session.ExecuteAsync(input);
                }
                catch (Exception ex)
                {
                    res = (string.Empty, ex.Message, -1);
                }

                Console.WriteLine(res.Output);

                if (!string.IsNullOrWhiteSpace(res.Error))
                {
                    Console.ForegroundColor = ConsoleColor.Red;
                    Console.WriteLine(res.Error);
                    Console.ResetColor();
                }
            }

            session.Dispose();

            //await ExecPowerShell2();
            //await ExecPython();
            //await ExecBash();
            //await ExecPowerShell();

            if (!Console.IsInputRedirected)
            {
                Console.WriteLine("Press any key to close...");
                Console.ReadKey();
            }
        }

        private static async Task ExecPowerShell2()
        {
            var f = await PowerShell.ExecutePowerShellAsync("""
                @{
                    Naam = "Jan"
                    Leeftijd = 30
                } | ConvertTo-Json
                """);
            Print(f);

            var e = await PowerShell.ExecutePowerShellAsync("Get-Service | Where-Object Status -eq \"Running\"");
            Print(e);

            var d = await PowerShell.ExecutePowerShellAsync("(Get-Content \"C:\\DATA\\Sandbox\\2026-06-17.log\") -replace 'toolu_01EAmvf69evJsWGF7tPxVnYx', 'Sjaan-Billy'");
            Print(d);

            var c = await PowerShell.ExecutePowerShellAsync("Select-String -Path \"C:\\DATA\\Sandbox\\2026-06-17.log\" -Pattern \"toolu_01EAmvf69evJsWGF7tPxVnYx\"");
            Print(c);

            var a = await PowerShell.ExecutePowerShellAsync("Write-Output \"Hallo wereld\"");
            Print(a);

            var b = await PowerShell.ExecutePowerShellAsync("Get-Content \"C:\\DATA\\Sandbox\\2026-06-17.log\"");
            Print(b);

        }

        private static async Task ExecPython()
        {
            var a = await Python.ExecutePythonAsync(
                """
                import json

                data = {"naam": "Jan", "leeftijd": 30}
                print(json.dumps(data, indent=4))
                """
                );
            Print(a);

            var b = await Python.ExecutePythonAsync(
                            """
                import platform

                print(platform.system())
                print(platform.machine())
                print(platform.python_version())
                """
                );
            Print(b);
        }

        private static async Task ExecPowerShell()
        {
            string version1 = await Interpreter.GetInterpreterVersion("python");
            string version2 = await Interpreter.GetInterpreterVersion("Python");
            string version3 = await Interpreter.GetInterpreterVersion("powershell");
            string version4 = await Interpreter.GetInterpreterVersion("powershell.exe");
            string version5 = await Interpreter.GetInterpreterVersion("PowerShell");
            string version6 = await Interpreter.GetInterpreterVersion("PowerShell.exe");
            string version7 = await Interpreter.GetInterpreterVersion("pwsh");
            string version8 = await Interpreter.GetInterpreterVersion("bash");
            string bash = await Interpreter.GetInterpreterVersion(
                @"C:\Program Files\Git\bin\bash.exe");

            string powerShell5Version = PowerShell.GetPowerShellVersion("powershell");
            string powerShell7Version = PowerShell.GetPowerShellVersion("pwsh");

            string inter5 = await Interpreter.GetInterpreterVersion("powershell");
            string inter7 = await Interpreter.GetInterpreterVersion("pwsh");
        }

        private static async Task ExecBash()
        {
            // Bestand uitlezen
            await Go(Bash.ExecuteBashAsync, "cat /C/DATA/Sandbox/2026-06-17.log");

            // Zoeken met grep
            await Go(Bash.ExecuteBashAsync, "grep -i 'Nmdor' /C/DATA/Sandbox/2026-06-17.log");

            // Tekst vervangen met sed
            await Go(Bash.ExecuteBashAsync, "sed 's/high/xHigh/g' /C/DATA/Sandbox/2026-06-17.log");

            // Directory wijzigen
            await Go(Bash.ExecuteBashAsync, "cd /c/temp && ls -la");

            // Meerdere commands
            await Go(Bash.ExecuteBashAsync, """
                cd /c/temp || exit 1
                cat log.txt | grep -i 'error' | sort | uniq
                """);
        }

        private static async Task Go(Func<string, Task<(string, string, int)>> func, string arg)
        {
            (string Output, string Error, int ExitCode) result = await func.Invoke(arg);

            Console.Write(result.Output);
            Console.WriteLine(result.Error);
        }

        private static void Print((string Output, string Error, int ExitCode) result)
        {
            Console.Write(result.Output);
            Console.WriteLine(result.Error);
        }
    }
}
