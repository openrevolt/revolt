namespace Revolt.Tui;

public sealed class SelectBox(Frame parentFrame) : Element(parentFrame) {
    public string[] options;
    public string placeholder;

    public int index = 0;
    public Action afterChange;
    
    public override void Draw(bool push) {
        (int left, int top, int width, int height) = GetBounding();
        if (width < 6 || height <= 0) return;

        Ansi.Color foreColor = isFocused ? Glyphs.DARKGRAY_COLOR : Glyphs.LIGHT_COLOR;
        Ansi.Color backColor = isFocused ? Glyphs.FOCUS_COLOR : Glyphs.INPUT_COLOR;
        int count = options?.Length ?? 0;
        string selectedString = count == 0 ? placeholder ?? String.Empty : options[Math.Clamp(index, 0, count - 1)];
        int textWidth = width - 6;

        Ansi.SetBgColor(backColor);
        Ansi.SetCursorPosition(left, top);
        Ansi.SetFgColor(count == 0 || index <= 0 ? Glyphs.GRAY_COLOR : foreColor);
        Ansi.Write(' ');
        Ansi.Write(Glyphs.LEFT_TRIANGLE);
        Ansi.Write(' ');

        Ansi.SetFgColor(count == 0 ? Glyphs.GRAY_COLOR : foreColor);
        if (selectedString.Length <= textWidth) {
            Ansi.Write(selectedString);
            Ansi.Write(new string(' ', textWidth - selectedString.Length));
        }
        else if (textWidth > 0) {
            Ansi.Write(selectedString[..(textWidth - 1)]);
            Ansi.Write(Glyphs.ELLIPSIS);
        }

        Ansi.SetFgColor(count == 0 || index >= count - 1 ? Glyphs.GRAY_COLOR : foreColor);
        Ansi.Write(' ');
        Ansi.Write(Glyphs.RIGHT_TRIANGLE);
        Ansi.Write(' ');

        if (push) {
            Ansi.Push();
        }
    }

    public override void HandleKey(ConsoleKeyInfo key) {
        if (options is null || options.Length == 0) return;
        int lastIndex = index;

        switch (key.Key) {
        case ConsoleKey.LeftArrow:
            index = Math.Max(index - 1, 0);
            break;

        case ConsoleKey.RightArrow:
            index = Math.Min(index + 1, options.Length - 1);
            break;
        }

        if (index != lastIndex) {
            Draw(true);
            afterChange?.Invoke();
        }
    }
}
