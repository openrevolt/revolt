using System.Collections.Concurrent;

namespace Revolt.Tui;

public sealed class ShadowIndexListBox<TKey, TValue>(Frame parentFrame) : Element(parentFrame)
    where TValue : class {

    public int        index           = -1;
    public int        scrollOffset    = 0;
    public Ansi.Color backgroundColor = Glyphs.DARK_COLOR;

    public delegate void DrawItemDelegate(int i, int x, int y, int width);
    public DrawItemDelegate drawItemHandler;

    public IndexedDictionary<TKey, TValue> shadow;

    public void BindDictionary(IndexedDictionary<TKey, TValue> shadow) {
        this.shadow = shadow;
    }

    public int Count => shadow?.Count ?? 0;

    public TValue this[int index] {
        get {
            return shadow?[index] ?? null;
        }
    }

    public override void Draw(bool push) {
        (int left, int top, int width, int height) = GetBounding();
        if (width <= 0 || height <= 0) return;
        int visibleItems = height;
        int count = Count;
        CalculateScrollOffset(visibleItems, count);

        int drawnItems = Math.Min(visibleItems, count - scrollOffset);
        for (int i = scrollOffset; i < scrollOffset + drawnItems; i++) {
            drawItemHandler(i, left, top, width);
        }

        if (drawnItems < height) {
            string blank = new String(' ', width);
            Ansi.SetBgColor(this.backgroundColor);
            for (int i = drawnItems; i < height; i++) {
                Ansi.SetCursorPosition(left, top + i);
                Ansi.Write(blank);
            }
        }

        if (push) {
            Ansi.Push();
        }
    }

    private void CalculateScrollOffset(int visibleItems, int count) {
        int calculatedIndex = Math.Max(index, 0);

        if (count <= visibleItems) {
            scrollOffset = 0;
        }
        else if (calculatedIndex < scrollOffset) {
            scrollOffset = calculatedIndex;
        }
        else if (calculatedIndex >= scrollOffset + visibleItems) {
            scrollOffset = calculatedIndex - visibleItems + 1;
        }

        int maxScrollOffset = Math.Max(0, count - visibleItems);
        scrollOffset = Math.Clamp(scrollOffset, 0, maxScrollOffset);
    }

    public override void HandleKey(ConsoleKeyInfo key) {
        int count = Count;
        if (count == 0) return;

        (int left, int top, int width, int height) = GetBounding();
        if (width <= 0 || height < 1) return;
        int visibleItems = height;
        int lastIndex = index;
        int lastScrollOffset = scrollOffset;

        switch (key.Key) {
        case ConsoleKey.UpArrow:
            index = Math.Max(0, index - 1);
            break;

        case ConsoleKey.DownArrow:
            index = Math.Min(count - 1, index + 1);
            break;

        case ConsoleKey.PageUp:
            index = Math.Clamp(index - Math.Max(1, visibleItems - 1), 0, count - 1);
            break;

        case ConsoleKey.PageDown:
            index = Math.Clamp(index + Math.Max(1, visibleItems - 1), 0, count - 1);
            break;

        case ConsoleKey.Home:
            index = 0;
            break;

        case ConsoleKey.End:
            index = count - 1;
            break;
        
        default:
            return;
        }

        if (index == lastIndex) {
            return;
        }

        CalculateScrollOffset(visibleItems, count);

        if (scrollOffset != lastScrollOffset) {
            Draw(true);
            return;
        }

        if (lastIndex >= scrollOffset && lastIndex < scrollOffset + visibleItems && lastIndex < count) {
            drawItemHandler(lastIndex, left, top, width);
        }
        drawItemHandler(index, left, top, width);
        Ansi.Push();
    }

    public void Clear() {
        shadow?.Clear();
        index = -1;
        Draw(true);
    }

    public override void Focus(bool draw = true) {
        if (index == -1 && Count > 0) {
            index = 0;
        }
        base.Focus(draw);
    }
}
