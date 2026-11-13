namespace Revolt.Tui;

public sealed class Toolbar(Frame parentFrame) : Element(parentFrame) {

    public struct ToolbarItem {
        public string     text;
        public string     key;
        public Ansi.Color color;
        public bool       disabled;
        public Action     action;
    }

    public ToolbarItem[] items;
    public int index = 0;

    public Action drawStatus;

    public override void Draw(bool push) {
        (int left, int top, int width, int height) = GetBounding();
        if (width <= 0 || height <= 0) return;

        int y = top + height - 1;
        int offset = 0;

        int count = items?.Length ?? 0;
        for (int i = 0; i < count; i++) {
            if (offset + items[i].key.Length + items[i].text.Length + 4 > width) break;

            offset += DrawItem(i, left + offset, y, isFocused && i == index);
        }

        int gap = width - offset;
        if (gap > 0) {
            Ansi.SetCursorPosition(left + offset, y);
            Ansi.SetBgColor(Glyphs.TOOLBAR_COLOR);
            Ansi.Write(new String(' ', gap));
        }

        if (drawStatus is not null) {
            drawStatus();
        }

        if (push) {
            Ansi.Push();
        }
    }

    private int DrawItem(int i, int offset, int height, bool isFocused) {
        Ansi.SetCursorPosition(offset, height);

        Ansi.SetBgColor(Glyphs.TOOLBAR_COLOR);
        Ansi.Write(' ');

        if (items[i].disabled) {
            Ansi.SetFgColor(Glyphs.INPUT_COLOR);
        }
        else if (items[i].color == default) {
            Ansi.SetFgColor(isFocused ? Glyphs.DARKGRAY_COLOR : Glyphs.LIGHT_COLOR);
        }
        else {
            Ansi.SetFgColor(items[i].color);
        }

        Ansi.SetBgColor(isFocused ? Glyphs.FOCUS_COLOR : Glyphs.TOOLBAR_COLOR);

        Ansi.Write(' ');
        Ansi.SetUnderline(true);
        Ansi.Write(items[i].key);
        Ansi.SetUnderline(false);

        Ansi.Write($":{items[i].text} ");

        return items[i].key.Length + items[i].text.Length + 4;
    }

    public override void HandleKey(ConsoleKeyInfo key) {
        if (items is null || items.Length == 0) return;

        int lastIndex = index;
        switch (key.Key) {
        case ConsoleKey.LeftArrow:
            index = Math.Max(0, index - 1);
            break;

        case ConsoleKey.RightArrow:
            index = Math.Min(items.Length - 1, index + 1);
            break;

        case ConsoleKey.Enter:
        case ConsoleKey.Spacebar:
            if (items[index].disabled) break;
            items[index].action?.Invoke();
            break;
        }

        if (index != lastIndex) Draw(true);
    }
}
