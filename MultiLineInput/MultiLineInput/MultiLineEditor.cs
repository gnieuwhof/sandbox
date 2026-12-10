namespace MultiLineInput
{
    using System;
    using System.Collections.Generic;
    using System.Text;
    using System.Threading;

    public sealed class MultiLineEditor
    {
        private const int TabSize = 4;

        private static readonly List<string> history = [];

        private readonly string prompt;
        private readonly List<StringBuilder> lines = [new StringBuilder()];

        private Stack<Snapshot> undo = new();
        private Stack<Snapshot> redo = new();
        private Stack<Snapshot> draftUndo = new();
        private Stack<Snapshot> draftRedo = new();

        private int historyIndex = history.Count;
        private string draft = string.Empty;
        private EditKind lastEdit;
        private bool finishing;
        private int row;
        private int column;
        private int originTop;
        private int renderedRows;
        private int firstVisible;
        private int originWidth;
        private long retryAt;

        private MultiLineEditor(string prompt)
        {
            this.prompt = prompt;
        }

        private enum EditKind
        {
            None,
            Typing,
            Deleting,
            Paste,
            Other,
        }

        public static string Read(string prompt)
        {
            return new MultiLineEditor(prompt).Run();
        }

        private string Run()
        {
            if (Console.CursorLeft > 0)
            {
                Console.WriteLine();
            }

            originTop = Console.CursorTop;
            originWidth = Console.BufferWidth;

            SafeRender();

            while (true)
            {
                bool buffered = Console.KeyAvailable;

                WaitForKey();

                ConsoleKeyInfo key = Console.ReadKey(intercept: true);

                bool pasting = buffered || Console.KeyAvailable;

                if (!buffered && lastEdit == EditKind.Paste)
                {
                    lastEdit = EditKind.None;
                }

                if (IsEndOfInput(key))
                {
                    Finish();

                    return null;
                }

                if (key.Key == ConsoleKey.Enter)
                {
                    bool newLineKey = (key.Modifiers & (ConsoleModifiers.Shift | ConsoleModifiers.Control)) != 0;

                    if (!TryBreakLine(pasting, newLineKey))
                    {
                        Finish();

                        string input = string.Join(Environment.NewLine, lines);

                        AddToHistory(input);

                        return input;
                    }
                }
                else
                {
                    Edit(key, pasting);
                }

                if (!Console.KeyAvailable)
                {
                    SafeRender();
                }
            }
        }

        private void SafeRender()
        {
            Console.CursorVisible = false;

            try
            {
                Render();
            }
            catch (ArgumentOutOfRangeException)
            {
                RenderAfterResize();
            }
            finally
            {
                Console.CursorVisible = true;
            }
        }

        private void WaitForKey()
        {
            while (!Console.KeyAvailable)
            {
                if (Console.BufferWidth != originWidth && Environment.TickCount64 >= retryAt)
                {
                    RenderAfterResize();
                }

                Thread.Sleep(10);
            }
        }

        private void RenderAfterResize()
        {
            try
            {
                ConsoleTranscript.Redraw(RenderFromCursor);
            }
            catch (ArgumentOutOfRangeException)
            {
                originWidth = 0;
                retryAt = Environment.TickCount64 + 500;
            }
        }

        private void RenderFromCursor()
        {
            originTop = Console.CursorTop;
            originWidth = Console.BufferWidth;
            renderedRows = 0;

            Render();
        }

        private bool IsEndOfInput(ConsoleKeyInfo key)
        {
            bool empty = lines.Count == 1 && lines[0].Length == 0;

            return IsControlOnly(key) && empty && key.Key == ConsoleKey.D;
        }

        private static bool IsControlOnly(ConsoleKeyInfo key)
        {
            return key.Modifiers.HasFlag(ConsoleModifiers.Control) && !key.Modifiers.HasFlag(ConsoleModifiers.Alt);
        }

        private void Finish()
        {
            finishing = true;

            row = lines.Count - 1;
            column = lines[row].Length;

            SafeRender();

            Console.SetCursorPosition(0, Math.Clamp(originTop + renderedRows, 0, Console.BufferHeight - 1));

            for (int i = 0; i < lines.Count; i++)
            {
                ConsoleTranscript.Record(Prompt(i) + lines[i] + Environment.NewLine, Console.ForegroundColor);
            }
        }

        private static void AddToHistory(string input)
        {
            if (!string.IsNullOrWhiteSpace(input) && (history.Count == 0 || history[^1] != input))
            {
                history.Add(input);
            }
        }

        private void ShowHistory(int index, bool cursorOnLastLine)
        {
            if (index < 0 || index > history.Count)
            {
                return;
            }

            if (historyIndex == history.Count)
            {
                draft = string.Join(Environment.NewLine, lines);

                (draftUndo, draftRedo) = (undo, redo);
            }

            historyIndex = index;

            SetText(index == history.Count ? draft : history[index], cursorOnLastLine);

            (undo, redo) = index == history.Count ? (draftUndo, draftRedo) : (new(), new());

            lastEdit = EditKind.None;
        }

        private void SetText(string text, bool cursorOnLastLine)
        {
            lines.Clear();

            foreach (string line in text.Split(Environment.NewLine))
            {
                lines.Add(new StringBuilder(line));
            }

            row = cursorOnLastLine ? lines.Count - 1 : 0;
            column = cursorOnLastLine ? lines[row].Length : 0;
        }

        private Snapshot TakeSnapshot() => new(string.Join(Environment.NewLine, lines), row, column);

        private void Restore(Snapshot snapshot)
        {
            SetText(snapshot.Text, cursorOnLastLine: false);

            row = snapshot.Row;
            column = snapshot.Column;
        }

        private void Change(EditKind kind, Action action)
        {
            if (kind != EditKind.Other && kind == lastEdit)
            {
                action();

                return;
            }

            Snapshot before = TakeSnapshot();

            action();

            if (TakeSnapshot() != before)
            {
                undo.Push(before);
                redo.Clear();

                lastEdit = kind;
            }
        }

        private void Move(Action action)
        {
            action();

            lastEdit = EditKind.None;
        }

        private void Undo()
        {
            if (undo.Count > 0)
            {
                redo.Push(TakeSnapshot());
                Restore(undo.Pop());
            }

            lastEdit = EditKind.None;
        }

        private void Redo()
        {
            if (redo.Count > 0)
            {
                undo.Push(TakeSnapshot());
                Restore(redo.Pop());
            }

            lastEdit = EditKind.None;
        }

        private bool TryBreakLine(bool pasting, bool newLineKey)
        {
            bool escaped = column > 0 && lines[row][column - 1] == '\\';

            if (!pasting && !newLineKey && !escaped)
            {
                return false;
            }

            Change(pasting ? EditKind.Paste : EditKind.Other, () =>
            {
                if (!pasting && !newLineKey)
                {
                    lines[row].Remove(--column, 1);
                }

                BreakLine(indent: !pasting);
            });

            return true;
        }

        private void BreakLine(bool indent)
        {
            StringBuilder current = lines[row];

            string indentation = indent ? LeadingWhitespace(current, column) : string.Empty;
            string rest = current.ToString(column, current.Length - column);

            current.Length = column;

            lines.Insert(++row, new StringBuilder(indentation + rest));

            column = indentation.Length;
        }

        private static string LeadingWhitespace(StringBuilder line, int maxLength)
        {
            int length = 0;

            while (length < maxLength && char.IsWhiteSpace(line[length]))
            {
                length++;
            }

            return line.ToString(0, length);
        }

        private void Edit(ConsoleKeyInfo key, bool pasting)
        {
            bool control = IsControlOnly(key);
            bool shift = key.Modifiers.HasFlag(ConsoleModifiers.Shift);
            bool alt = key.Modifiers.HasFlag(ConsoleModifiers.Alt);

            EditKind typing = pasting ? EditKind.Paste : EditKind.Typing;
            EditKind deleting = pasting ? EditKind.Paste : EditKind.Deleting;

            switch (key.Key)
            {
                case ConsoleKey.Z when control:
                    Undo();
                    break;

                case ConsoleKey.Y when control:
                    Redo();
                    break;

                case ConsoleKey.Backspace:
                    Change(deleting, DeleteBackward);
                    break;

                case ConsoleKey.Delete:
                    Change(deleting, DeleteForward);
                    break;

                case ConsoleKey.Tab when shift:
                    if (lines[row].Length > 0 && lines[row][0] == ' ')
                    {
                        Change(EditKind.Other, Dedent);
                    }

                    break;

                case ConsoleKey.Tab:
                    Change(typing, InsertTab);
                    break;

                case ConsoleKey.UpArrow when alt && shift:
                    Change(EditKind.Other, () => DuplicateLine(below: false));
                    break;

                case ConsoleKey.DownArrow when alt && shift:
                    Change(EditKind.Other, () => DuplicateLine(below: true));
                    break;

                case ConsoleKey.UpArrow when alt:
                    if (row > 0)
                    {
                        Change(EditKind.Other, () => SwapLine(-1));
                    }

                    break;

                case ConsoleKey.DownArrow when alt:
                    if (row < lines.Count - 1)
                    {
                        Change(EditKind.Other, () => SwapLine(1));
                    }

                    break;

                case ConsoleKey.UpArrow:
                    Move(MoveUp);
                    break;

                case ConsoleKey.DownArrow:
                    Move(MoveDown);
                    break;

                case ConsoleKey.LeftArrow when control:
                    Move(MoveWordLeft);
                    break;

                case ConsoleKey.LeftArrow:
                    Move(MoveLeft);
                    break;

                case ConsoleKey.RightArrow when control:
                    Move(MoveWordRight);
                    break;

                case ConsoleKey.RightArrow:
                    Move(MoveRight);
                    break;

                case ConsoleKey.Home when control:
                    Move(() => (row, column) = (0, 0));
                    break;

                case ConsoleKey.Home:
                    Move(() => column = 0);
                    break;

                case ConsoleKey.End when control:
                    Move(() => (row, column) = (lines.Count - 1, lines[^1].Length));
                    break;

                case ConsoleKey.End:
                    Move(() => column = lines[row].Length);
                    break;

                case ConsoleKey.PageUp:
                    Move(() => MovePage(-1));
                    break;

                case ConsoleKey.PageDown:
                    Move(() => MovePage(1));
                    break;

                case ConsoleKey.Escape when !pasting:
                    Escape();
                    break;

                default:
                    if (!char.IsControl(key.KeyChar))
                    {
                        Change(typing, () => lines[row].Insert(column++, key.KeyChar));
                    }

                    break;
            }
        }

        private void DeleteBackward()
        {
            if (column > 0)
            {
                lines[row].Remove(--column, 1);
            }
            else if (row > 0)
            {
                row--;
                column = lines[row].Length;
                lines[row].Append(lines[row + 1]);
                lines.RemoveAt(row + 1);
            }
        }

        private void DeleteForward()
        {
            if (column < lines[row].Length)
            {
                lines[row].Remove(column, 1);
            }
            else if (row < lines.Count - 1)
            {
                lines[row].Append(lines[row + 1]);
                lines.RemoveAt(row + 1);
            }
        }

        private void InsertTab()
        {
            int spaces = TabSize - column % TabSize;

            lines[row].Insert(column, " ", spaces);

            column += spaces;
        }

        private void Dedent()
        {
            StringBuilder line = lines[row];
            int spaces = 0;

            while (spaces < TabSize && spaces < line.Length && line[spaces] == ' ')
            {
                spaces++;
            }

            line.Remove(0, spaces);

            column = Math.Max(0, column - spaces);
        }

        private void DuplicateLine(bool below)
        {
            lines.Insert(row + 1, new StringBuilder(lines[row].ToString()));

            if (below)
            {
                row++;
            }
        }

        private void SwapLine(int direction)
        {
            int target = row + direction;

            (lines[row], lines[target]) = (lines[target], lines[row]);

            row = target;
        }

        private void MoveLeft()
        {
            if (column > 0)
            {
                column--;
            }
            else if (row > 0)
            {
                row--;
                column = lines[row].Length;
            }
        }

        private void MoveRight()
        {
            if (column < lines[row].Length)
            {
                column++;
            }
            else if (row < lines.Count - 1)
            {
                row++;
                column = 0;
            }
        }

        private void MoveWordLeft()
        {
            if (column == 0)
            {
                MoveLeft();
                return;
            }

            StringBuilder line = lines[row];

            while (column > 0 && char.IsWhiteSpace(line[column - 1]))
            {
                column--;
            }

            while (column > 0 && !char.IsWhiteSpace(line[column - 1]))
            {
                column--;
            }
        }

        private void MoveWordRight()
        {
            StringBuilder line = lines[row];

            if (column == line.Length)
            {
                MoveRight();
                return;
            }

            while (column < line.Length && !char.IsWhiteSpace(line[column]))
            {
                column++;
            }

            while (column < line.Length && char.IsWhiteSpace(line[column]))
            {
                column++;
            }
        }

        private void MoveUp()
        {
            if (row > 0)
            {
                row--;
                column = Math.Min(column, lines[row].Length);
            }
            else if (column > 0)
            {
                column = 0;
            }
            else
            {
                ShowHistory(historyIndex - 1, cursorOnLastLine: true);
            }
        }

        private void MoveDown()
        {
            if (row < lines.Count - 1)
            {
                row++;
                column = Math.Min(column, lines[row].Length);
            }
            else if (column < lines[row].Length)
            {
                column = lines[row].Length;
            }
            else
            {
                ShowHistory(historyIndex + 1, cursorOnLastLine: false);
            }
        }

        private void MovePage(int direction)
        {
            int page = Math.Max(1, Console.WindowHeight - 2);

            row = Math.Clamp(row + direction * page, 0, lines.Count - 1);
            column = Math.Min(column, lines[row].Length);
        }

        private void Escape()
        {
            if (historyIndex < history.Count)
            {
                ShowHistory(history.Count, cursorOnLastLine: true);
            }
            else if (lines.Count > 1 || lines[0].Length > 0)
            {
                Change(EditKind.Other, () => SetText(string.Empty, cursorOnLastLine: true));
            }
        }

        private void Render()
        {
            int width = Console.BufferWidth;
            int bufferLimit = Math.Max(1, Console.BufferHeight - 1);
            int visibleLimit = Math.Min(Math.Max(1, Console.WindowHeight - 1), bufferLimit);
            var content = new StringBuilder();
            int[] lineTops = new int[lines.Count + 1];
            int cursorTop = 0;
            int cursorLeft = 0;

            for (int i = 0; i < lines.Count; i++)
            {
                string prompt = Prompt(i);
                string text = prompt + lines[i];

                lineTops[i] = content.Length / width;

                if (i == row)
                {
                    int offset = content.Length + prompt.Length + column;

                    cursorTop = offset / width;
                    cursorLeft = offset % width;
                }

                content.Append(text.PadRight((text.Length / width + 1) * width));
            }

            int totalRows = content.Length / width;

            lineTops[lines.Count] = totalRows;

            bool clipped = totalRows > visibleLimit && !finishing;
            int visible = clipped ? Math.Max(1, visibleLimit - 1) : Math.Min(totalRows, visibleLimit);

            firstVisible = Math.Clamp(firstVisible, cursorTop - visible + 1, cursorTop);
            firstVisible = Math.Clamp(firstVisible, 0, totalRows - visible);

            string status = clipped ? Status(lineTops, visible, width) : string.Empty;
            int used = visible + status.Length / width;
            int rows = Math.Min(Math.Max(used, renderedRows), bufferLimit);
            int overflow = originTop + rows - bufferLimit;

            if (overflow > 0)
            {
                Console.SetCursorPosition(0, Console.BufferHeight - 1);

                for (int i = 0; i < overflow; i++)
                {
                    Console.WriteLine();
                }

                originTop = Math.Max(0, originTop - overflow);
            }

            string screen = content.ToString(firstVisible * width, visible * width)
                + status
                + new string(' ', (rows - used) * width);

            Console.SetCursorPosition(0, originTop);
            Console.Write(screen);
            Console.SetCursorPosition(cursorLeft, originTop + cursorTop - firstVisible);

            renderedRows = used;
        }

        private string Status(int[] lineTops, int visible, int width)
        {
            int above = 0;
            int below = 0;

            for (int i = 0; i < lines.Count; i++)
            {
                if (lineTops[i + 1] <= firstVisible)
                {
                    above++;
                }
                else if (lineTops[i] >= firstVisible + visible)
                {
                    below++;
                }
            }

            string text = $"-- {above} {(above == 1 ? "line" : "lines")} above, {below} below --";

            return text.Length >= width ? text[..width] : text.PadRight(width);
        }

        private string Prompt(int index)
        {
            return index == 0 ? prompt : (index + 1).ToString().PadLeft(prompt.Length - 1) + " ";
        }

        private readonly record struct Snapshot(string Text, int Row, int Column);
    }
}
