namespace MultiLineInput
{
    using System;
    using System.Collections.Generic;
    using System.Runtime.InteropServices;
    using System.Text;

    public static class ConsoleTranscript
    {
        private const int MaxEntries = 1000;
        private const int StdOutputHandle = -11;
        private const uint EnableVirtualTerminalProcessing = 0x0004;

        private static readonly List<(string Text, ConsoleColor Color)> entries = [];
        private static readonly Lazy<bool> virtualTerminal = new(EnableVirtualTerminal);

        public static void WriteLine(string text, ConsoleColor color)
        {
            ConsoleColor previous = Console.ForegroundColor;

            Console.ForegroundColor = color;
            Console.WriteLine(text);
            Console.ForegroundColor = previous;

            Record(text + Environment.NewLine, color);
        }

        public static void Record(string text, ConsoleColor color)
        {
            entries.Add((text, color));

            if (entries.Count > MaxEntries)
            {
                entries.RemoveAt(0);
            }
        }

        public static void Redraw(Action drawBelow)
        {
            ConsoleColor previous = Console.ForegroundColor;
            bool synchronized = virtualTerminal.Value;

            Console.CursorVisible = false;

            if (synchronized)
            {
                Console.Write("\x1b[?2026h");
            }

            try
            {
                WriteEntries();

                Console.ForegroundColor = previous;

                drawBelow();
            }
            finally
            {
                Console.ForegroundColor = previous;

                if (synchronized)
                {
                    Console.Write("\x1b[?2026l");
                }

                Console.CursorVisible = true;
            }
        }

        private static void WriteEntries()
        {
            if (virtualTerminal.Value)
            {
                var output = new StringBuilder("\x1b[H\x1b[2J\x1b[3J");

                foreach ((string text, ConsoleColor color) in entries)
                {
                    output.Append($"\x1b[{ToSgr(color)}m").Append(text);
                }

                Console.Write(output.ToString());
            }
            else
            {
                Console.Clear();

                foreach ((string text, ConsoleColor color) in entries)
                {
                    Console.ForegroundColor = color;
                    Console.Write(text);
                }
            }
        }

        private static int ToSgr(ConsoleColor color) => color switch
        {
            ConsoleColor.Black => 30,
            ConsoleColor.DarkBlue => 34,
            ConsoleColor.DarkGreen => 32,
            ConsoleColor.DarkCyan => 36,
            ConsoleColor.DarkRed => 31,
            ConsoleColor.DarkMagenta => 35,
            ConsoleColor.DarkYellow => 33,
            ConsoleColor.Gray => 37,
            ConsoleColor.DarkGray => 90,
            ConsoleColor.Blue => 94,
            ConsoleColor.Green => 92,
            ConsoleColor.Cyan => 96,
            ConsoleColor.Red => 91,
            ConsoleColor.Magenta => 95,
            ConsoleColor.Yellow => 93,
            _ => 97,
        };

        private static bool EnableVirtualTerminal()
        {
            if (!OperatingSystem.IsWindows())
            {
                return true;
            }

            nint handle = GetStdHandle(StdOutputHandle);

            return GetConsoleMode(handle, out uint mode)
                && SetConsoleMode(handle, mode | EnableVirtualTerminalProcessing);
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern nint GetStdHandle(int nStdHandle);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetConsoleMode(nint hConsoleHandle, out uint lpMode);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetConsoleMode(nint hConsoleHandle, uint dwMode);
    }
}
