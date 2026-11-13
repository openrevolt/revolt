namespace Revolt.Tui;

public sealed class Button(Frame parentFrame, string text) : Element(parentFrame) {
    public string text = text;
    public Action action;

    public override void Draw(bool push) {
        (int left, int top, int width, int height) = GetBounding();
        if (left < 1 || top < 1 || width <= 0 || height <= 0) return;

        int length = Math.Min(width, text.Length);

        Ansi.Color foreColor = isFocused ? Glyphs.DARKGRAY_COLOR : Glyphs.LIGHT_COLOR;
        Ansi.Color backColor = isFocused ? Glyphs.FOCUS_COLOR : Glyphs.CONTROL_COLOR;

        Ansi.SetFgColor(foreColor);
        Ansi.SetBgColor(backColor);
        Ansi.SetCursorPosition(left, top);

        Ansi.Write(text[..length]);

        if (height > 1) {
            Ansi.SetFgColor(backColor);
            Ansi.SetBgColor(Glyphs.DIALOG_COLOR);
            Ansi.SetCursorPosition(left, top + 1);
            Ansi.Write(new string(Glyphs.UPPER_1_8TH_BLOCK, length));
        }

        if (push) {
            Ansi.Push();
        }
    }

    public override void HandleKey(ConsoleKeyInfo key) {
        if (key.Key == ConsoleKey.LeftArrow || key.Key == ConsoleKey.UpArrow) {
            parentFrame.FocusPrevious();
        }
        else if (key.Key == ConsoleKey.RightArrow || key.Key == ConsoleKey.DownArrow) {
            parentFrame.FocusNext();
        }
        else if ((key.Key == ConsoleKey.Enter || key.Key == ConsoleKey.Spacebar) && action is not null) {
            action();
        }
    }
}
