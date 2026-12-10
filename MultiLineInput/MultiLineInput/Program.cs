namespace MultiLineInput
{
    using System;
    using System.Text;

    public class Program
    {
        private static void Main(string[] args)
        {
            while (true)
            {
                try
                {
                    Console.ForegroundColor = ConsoleColor.White;

                    string input = ReadInput();

                    if (input is null)
                    {
                        break;
                    }

                    bool quit = string.Equals(input,
                        "/quit", StringComparison.InvariantCultureIgnoreCase);

                    if (quit)
                    {
                        break;
                    }

                    WriteColor(input, ConsoleColor.Yellow);
                }
                catch (Exception e)
                {
                    WriteColor(e.ToString(), ConsoleColor.Red);
                }
            }
        }

        private static string ReadInput()
        {
            if (!Console.IsInputRedirected && !Console.IsOutputRedirected)
            {
                return MultiLineEditor.Read(">> ");
            }

            Console.Write(">> ");

            string line = Console.ReadLine();

            if (line is null)
            {
                return null;
            }

            var builder = new StringBuilder();

            while (line is not null && line.EndsWith('\\'))
            {
                builder.AppendLine(line[..^1]);

                Console.Write(".. ");

                line = Console.ReadLine();
            }

            builder.Append(line);

            return builder.ToString();
        }

        private static void WriteColor(string text, ConsoleColor color)
        {
            ConsoleTranscript.WriteLine(text, color);
        }
    }
}
