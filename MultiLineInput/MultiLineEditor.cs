namespace InputConsole
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Text;
    using System.Threading;

    public sealed class MultiLineEditor
    {
        private const string TabReplacement = "    ";
        private static readonly TimeSpan BurstGracePeriod = TimeSpan.FromMilliseconds(15);

        private static readonly List<string> History = [];

        private readonly string prompt;
        private readonly string continuationPrompt;
        private readonly List<StringBuilder> lines = [new()];
        private int row;
        private int col;
        private int startTop;
        private int renderedRows;
        private int viewTop;
        private int historyIndex = History.Count;
        private string draft = string.Empty;

        private MultiLineEditor(string prompt, string continuationPrompt)
        {
            this.prompt = prompt;
            this.continuationPrompt = continuationPrompt;
        }

        private readonly record struct Row(string Full, int Start, int Length);

        public static string ReadInput(string prompt = ">> ", string continuationPrompt = ".. ")
        {
            if (Console.IsInputRedirected || Console.IsOutputRedirected)
            {
                Console.Write(prompt);
                return Console.ReadLine();
            }

            return new MultiLineEditor(prompt, continuationPrompt).Run();
        }

        private string Run()
        {
            if (Console.CursorLeft != 0)
            {
                Console.WriteLine();
            }

            startTop = Console.CursorTop;
            Render();

            bool inBurst = false;
            bool previousWasCarriageReturn = false;
            bool burstEndsWithNewLine = false;
            int burstNewLines = 0;

            while (true)
            {
                ConsoleKeyInfo key = Console.ReadKey(intercept: true);
                if (!inBurst)
                {
                    burstNewLines = 0;
                }

                if (IsNewLine(key))
                {
                    bool isLineFeedOfCrLf = key.KeyChar == '\n' && previousWasCarriageReturn && inBurst;
                    previousWasCarriageReturn = key.KeyChar == '\r';

                    if (!isLineFeedOfCrLf)
                    {
                        bool pasting = inBurst || IsKeyPending();
                        if (HandleEnter(pasting))
                        {
                            return Submit();
                        }

                        burstEndsWithNewLine = pasting;
                        if (pasting)
                        {
                            burstNewLines++;
                        }
                    }
                }
                else
                {
                    previousWasCarriageReturn = false;
                    burstEndsWithNewLine = false;
                    HandleKey(key);
                }

                inBurst = IsKeyPending();
                if (!inBurst)
                {
                    if (burstEndsWithNewLine && burstNewLines == 1)
                    {
                        MergeWithPreviousLine();

                        if (HandleEnter(pasting: false))
                        {
                            return Submit();
                        }
                    }

                    burstEndsWithNewLine = false;

                    Render();
                }
            }
        }

        private static bool IsKeyPending()
        {
            long start = Stopwatch.GetTimestamp();
            while (!Console.KeyAvailable)
            {
                if (Stopwatch.GetElapsedTime(start) >= BurstGracePeriod)
                {
                    return false;
                }

                Thread.Sleep(1);
            }

            return true;
        }

        private static bool IsNewLine(ConsoleKeyInfo key) =>
            key.Key == ConsoleKey.Enter || key.KeyChar is '\r' or '\n';

        private bool HandleEnter(bool pasting)
        {
            StringBuilder line = lines[row];

            if (pasting)
            {
                SplitLine();
                return false;
            }

            if (col > 0 && line[col - 1] == '\\')
            {
                line.Remove(col - 1, 1);
                col--;
                SplitLine();
                return false;
            }

            return true;
        }

        private void HandleKey(ConsoleKeyInfo key)
        {
            StringBuilder line = lines[row];

            switch (key.Key)
            {
                case ConsoleKey.Backspace:
                    if (col > 0)
                    {
                        line.Remove(--col, 1);
                    }
                    else if (row > 0)
                    {
                        MergeWithPreviousLine();
                    }

                    break;

                case ConsoleKey.Delete:
                    if (col < line.Length)
                    {
                        line.Remove(col, 1);
                    }
                    else if (row < lines.Count - 1)
                    {
                        line.Append(lines[row + 1]);
                        lines.RemoveAt(row + 1);
                    }

                    break;

                case ConsoleKey.LeftArrow:
                    if (col > 0)
                    {
                        col--;
                    }
                    else if (row > 0)
                    {
                        col = lines[--row].Length;
                    }

                    break;

                case ConsoleKey.RightArrow:
                    if (col < line.Length)
                    {
                        col++;
                    }
                    else if (row < lines.Count - 1)
                    {
                        row++;
                        col = 0;
                    }

                    break;

                case ConsoleKey.UpArrow:
                    if (row > 0)
                    {
                        col = Math.Min(col, lines[--row].Length);
                    }
                    else
                    {
                        ShowHistoryEntry(historyIndex - 1);
                    }

                    break;

                case ConsoleKey.DownArrow:
                    if (row < lines.Count - 1)
                    {
                        col = Math.Min(col, lines[++row].Length);
                    }
                    else
                    {
                        ShowHistoryEntry(historyIndex + 1);
                    }

                    break;

                case ConsoleKey.Home:
                    col = 0;
                    break;

                case ConsoleKey.End:
                    col = line.Length;
                    break;

                case ConsoleKey.Escape:
                    SetText(string.Empty);
                    break;

                case ConsoleKey.Tab:
                    Insert(TabReplacement);
                    break;

                default:
                    if (!char.IsControl(key.KeyChar))
                    {
                        Insert(key.KeyChar.ToString());
                    }

                    break;
            }
        }

        private void Insert(string text)
        {
            lines[row].Insert(col, text);
            col += text.Length;
        }

        private void SplitLine()
        {
            StringBuilder current = lines[row];
            string rest = current.ToString(col, current.Length - col);
            current.Remove(col, rest.Length);
            lines.Insert(row + 1, new StringBuilder(rest));
            row++;
            col = 0;
        }

        private void MergeWithPreviousLine()
        {
            col = lines[row - 1].Length;
            lines[row - 1].Append(lines[row]);
            lines.RemoveAt(row--);
        }

        private void ShowHistoryEntry(int index)
        {
            if (index < 0 || index > History.Count)
            {
                return;
            }

            if (historyIndex == History.Count)
            {
                draft = string.Join(Environment.NewLine, lines);
            }

            bool movingUp = index < historyIndex;
            historyIndex = index;
            SetText(index == History.Count ? draft : History[index]);

            row = movingUp ? lines.Count - 1 : 0;
            col = lines[row].Length;
        }

        private void SetText(string text)
        {
            lines.Clear();
            foreach (string part in text.Split(["\r\n", "\n"], StringSplitOptions.None))
            {
                lines.Add(new StringBuilder(part));
            }

            row = lines.Count - 1;
            col = lines[row].Length;
        }

        private string Submit()
        {
            Render();

            for (int i = 0; i < renderedRows; i++)
            {
                WriteRow(new Row(string.Empty, 0, 0), SegmentWidth, startTop + i);
            }

            Console.SetCursorPosition(0, startTop);
            for (int i = 0; i < lines.Count; i++)
            {
                Console.WriteLine(PromptFor(i) + lines[i]);
            }

            string result = string.Join(Environment.NewLine, lines);
            if (!string.IsNullOrWhiteSpace(result) && (History.Count == 0 || History[^1] != result))
            {
                History.Add(result);
            }

            return result;
        }

        private string PromptFor(int lineIndex) => lineIndex == 0 ? prompt : continuationPrompt;

        private static int SegmentWidth => Math.Max(Console.BufferWidth - 1, 1);

        private static int MaxVisibleRows => Math.Max(1, Math.Min(Console.WindowHeight, Console.BufferHeight));

        private List<Row> BuildRows(int width, out int cursorRow, out int cursorX)
        {
            List<Row> rows = [];
            cursorRow = 0;
            cursorX = 0;

            for (int i = 0; i < lines.Count; i++)
            {
                string linePrompt = PromptFor(i);
                string full = linePrompt + lines[i];
                int firstRow = rows.Count;
                int rowCount = Math.Max(1, (full.Length + width - 1) / width);

                for (int r = 0; r < rowCount; r++)
                {
                    int start = r * width;
                    rows.Add(new Row(full, start, Math.Clamp(full.Length - start, 0, width)));
                }

                if (i == row)
                {
                    int offset = linePrompt.Length + col;
                    bool atSegmentEnd = offset > 0 && offset % width == 0;
                    cursorRow = firstRow + (atSegmentEnd ? offset / width - 1 : offset / width);
                    cursorX = atSegmentEnd ? width : offset % width;
                }
            }

            return rows;
        }

        private void Render()
        {
            int width = SegmentWidth;
            List<Row> rows = BuildRows(width, out int cursorRow, out int cursorX);
            int visible = Math.Min(rows.Count, MaxVisibleRows);

            viewTop = Math.Clamp(viewTop, cursorRow - visible + 1, cursorRow);
            viewTop = Math.Clamp(viewTop, 0, rows.Count - visible);

            Console.CursorVisible = false;
            startTop = Math.Clamp(startTop, 0, Console.BufferHeight - 1);
            renderedRows = Math.Min(renderedRows, Console.BufferHeight);
            EnsureRows(Math.Max(visible, renderedRows));

            for (int i = 0; i < visible; i++)
            {
                WriteRow(rows[viewTop + i], width, startTop + i);
            }

            for (int i = visible; i < renderedRows; i++)
            {
                WriteRow(new Row(string.Empty, 0, 0), width, startTop + i);
            }

            renderedRows = visible;
            Console.SetCursorPosition(cursorX, startTop + cursorRow - viewTop);
            Console.CursorVisible = true;
        }

        private void WriteRow(Row segment, int width, int screenRow)
        {
            Console.SetCursorPosition(0, screenRow);
            Console.Write(segment.Full.Substring(segment.Start, segment.Length) + new string(' ', width - segment.Length));
        }

        private void EnsureRows(int needed)
        {
            int overflow = startTop + needed - Console.BufferHeight;
            if (overflow <= 0)
            {
                return;
            }

            Console.SetCursorPosition(0, Console.BufferHeight - 1);
            Console.Write(new string('\n', overflow));
            startTop -= overflow;
        }
    }
}
