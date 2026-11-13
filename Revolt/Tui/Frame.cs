namespace Revolt.Tui;

public abstract class Frame {
    public List<Element> elements = [];
    public Element focusedElement;
    protected Element defaultElement;

    public virtual void Show(bool draw = true) {
        Renderer.ActiveFrame = this;

        if (defaultElement is not null && focusedElement is null) {
            focusedElement = defaultElement;
            focusedElement.Focus(false);
        }
        
        if (draw) {
            Renderer.Redraw();
        }
    }

    public virtual void Draw(int width, int height) {
        string blank = new string(' ', width);

        Ansi.SetBgColor(Glyphs.DARK_COLOR);
        for (int y = 1; y <= height; y++) {
            Ansi.SetCursorPosition(1, y);
            Ansi.Write(blank);
        }

        if (elements is not null) {
            for (int i = 0; i < elements.Count; i++) {
                elements[i].Draw(false);
            }
        }

        Ansi.Push();
    }

    public void FocusPrevious() {
        if (elements is null || elements.Count == 0) return;

        if (focusedElement is null && defaultElement is not null) {
            focusedElement = defaultElement;
            focusedElement.Focus();
            return;
        }

        int index = elements.IndexOf(focusedElement);
        if (index < 0) return;

        focusedElement.Blur();

        index--;
        if (index < 0) {
            index = elements.Count - 1;
        }

        focusedElement = elements[index];
        focusedElement.Focus();
    }

    public void FocusNext() {
        if (elements is null || elements.Count == 0) return;

        if (focusedElement is null && defaultElement is not null) {
            focusedElement = defaultElement;
            focusedElement.Focus();
            return;
        }

        int index = elements.IndexOf(focusedElement);
        if (index < 0) return;

        focusedElement.Blur();

        index = (index + 1) % elements.Count;
        focusedElement = elements[index];
        focusedElement.Focus();
    }

    public static void WriteLabel(string text, int x, int y, int width, bool alignCenter = false) {
        if (text is null || width <= 0 || x < 1 || x > Renderer.LastWidth || y < 1 || y > Renderer.LastHeight) return;

        width = Math.Min(width, Renderer.LastWidth - x + 1);
        int length = Math.Min(text.Length, width);
        int padding = alignCenter ? (width - length) / 2 : Math.Min(width - length, 1);

        Ansi.SetCursorPosition(x, y);

        if (padding > 0) Ansi.Write(new string(' ', padding));
        Ansi.Write(text[..length]);
        if (width > length + padding) Ansi.Write(new string(' ', width - length - padding));
    }

    public abstract bool HandleKey(ConsoleKeyInfo key);

    public abstract string[][] GetKeyShortcuts();

}
