namespace Revolt.Tui;

public sealed class Tabs(Frame parentFrame) : Element(parentFrame) {

    public struct TabItem {
        public string text;
        public string key;
        public string label;
    }

    public TabItem[] items;
    public int index = 0;
    public Action OnChange;
    public Action DrawLabels;

    public override void Draw(bool push) {
        (int left, int top, int width, int height) = GetBounding();
        if (width <= 0 || height < 3) return;

        int offset = 0;

        for (int i = 0; i < items.Length; i++) {
            int length = items[i].text.Length + 3 + (String.IsNullOrEmpty(items[i].label) ? 0 : items[i].label.Length + 1);
            if (offset + length > width) break;

            DrawItem(i, left + offset, top, length - 1, isFocused && i == index);
            offset += length;
        }

        if (offset < width) {
            string blank = new string(' ', width - offset);
            Ansi.SetBgColor(Glyphs.DARK_COLOR);
            Ansi.SetCursorPosition(left + offset, top);
            Ansi.Write(blank);
            Ansi.SetCursorPosition(left + offset, top + 1);
            Ansi.Write(blank);
        }

        Ansi.SetCursorPosition(left, top + 2);
        Ansi.SetBgColor(Glyphs.PANE_COLOR);
        Ansi.Write(new String(' ', width));

        if (DrawLabels is not null) {
            DrawLabels();
        }

        if (push) {
            Ansi.Push();
        }
    }

    private void DrawItem(int i, int offset, int top, int length, bool isFocused) {
        int keyIndex = items[i].text.IndexOf(items[i].key, StringComparison.OrdinalIgnoreCase);

        Ansi.Color backgroundColor = i == index ? Glyphs.PANE_COLOR : Glyphs.DARKGRAY_COLOR;

        Ansi.SetCursorPosition(offset, top);

        Ansi.SetBgColor(Glyphs.DARK_COLOR);
        Ansi.Write(' ');

        Ansi.SetFgColor(isFocused ? Glyphs.FOCUS_COLOR : backgroundColor);
        Ansi.Write(new String(Glyphs.LOWER_1_8TH_BLOCK, length));


        Ansi.SetCursorPosition(offset, top + 1);

        Ansi.SetBgColor(Glyphs.DARK_COLOR);
        Ansi.Write(' ');

        Ansi.SetFgColor(i == index ? Glyphs.WHITE_COLOR : Glyphs.LIGHT_COLOR);
        Ansi.SetBgColor(backgroundColor);

        if (keyIndex == -1) {
            Ansi.Write($" {items[i].text} ");
        }
        else {
            Ansi.Write($" {items[i].text[..keyIndex]}");
            Ansi.SetUnderline(true);
            Ansi.Write(items[i].text[keyIndex]);
            Ansi.SetUnderline(false);
            Ansi.Write($"{items[i].text[(keyIndex+1)..]} ");
        }

        if (!String.IsNullOrEmpty(items[i].label)) {
            Ansi.SetFgColor(Glyphs.RED_COLOR);
            Ansi.Write($"{items[i].label} ");
        }
    }

    public override void HandleKey(ConsoleKeyInfo key) {
        if (items is null || items.Length == 0) return;

        int lastIndex = index;

        switch (key.Key) {
        case ConsoleKey.LeftArrow:
            index = Math.Max(0, index - 1);
            if (lastIndex == index) break;

            if (OnChange is not null) {
                OnChange();
            }

            Draw(true);
            break;

        case ConsoleKey.RightArrow:
            index = Math.Min(items.Length - 1, index + 1);
            if (lastIndex == index) break;

            if (OnChange is not null) {
                OnChange();
            }

            Draw(true);
            break;
        }
    }

    public void SetIndex(int i) {
        if (items is null || items.Length == 0) return;

        int lastIndex = index;

        index = Math.Min(i, items.Length - 1);

        if (lastIndex == index) return;

        if (OnChange is not null) {
            OnChange();
        }

        Draw(true);
    }
}
