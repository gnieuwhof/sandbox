namespace ScriptExecutor
{
    using System.Diagnostics;

    public class PythonSession(string workingDirectory = null, string executable = "python")
        : ScriptSession(workingDirectory)
    {
        protected override string Executable { get; } = executable;

        protected override void Configure(ProcessStartInfo startInfo, string script)
        {
            startInfo.Environment[ScriptVariable] = script;
            startInfo.Environment["PYTHONUTF8"] = "1";

            startInfo.ArgumentList.Add("-c");
            startInfo.ArgumentList.Add(
                $$"""
                import atexit, linecache, os
                atexit.register(lambda path=os.environ['{{CwdFileVariable}}'], getcwd=os.getcwd: open(path, 'w', encoding='utf-8').write(getcwd()))
                _source = os.environ['{{ScriptVariable}}']
                linecache.cache['<script>'] = (len(_source), None, _source.splitlines(True), '<script>')
                _code = compile(_source, '<script>', 'exec')
                del atexit, linecache, os, _source
                exec(globals().pop('_code'))
                """);
        }
    }
}
