namespace McpServer
{
    using System.Threading.Tasks;

    public class Program
    {
        private static Task Main() => Server.RunAsync();
    }
}
