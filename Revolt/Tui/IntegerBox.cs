namespace Revolt.Tui;

public sealed class IntegerBox(Frame parentFrame) : Element(parentFrame) {
    const int scrollInterval = 16;

    public Ansi.Color backColor = Glyphs.DARK_COLOR;
    public string placeholder = String.Empty;
    public Action action;

    private int index = 0;
    private int offset = 0;

    public int min = 0;
    public int max = int.MaxValue;
    public bool enableHistory = false;
    public List<string> history = [];
    private int historyIndex = -1;

    private string _value = String.Empty;
    public string Value {
        get {
            return _value;
        }
        set {
            _value = value;
            index = value.Length;
            DrawValue();
        }
    }

    public override void Draw(bool push) {
        (int left, int top, int width, _) = GetBounding();
        if (width <= 0 || top > Renderer.LastHeight) return;

        if (top < Renderer.LastHeight) {
            Ansi.SetFgColor(isFocused ? Glyphs.FOCUS_COLOR : Glyphs.INPUT_COLOR);
            Ansi.SetBgColor(backColor);
            Ansi.SetCursorPosition(left, top + 1);
            Ansi.Write(new string(Glyphs.UPPER_1_8TH_BLOCK, width));
        }

        DrawValue(push);
    }

    private void DrawValue(bool push = true) {
        (int left, int top, int width, _) = GetBounding();
        if (width <= 0 || top > Renderer.LastHeight) return;

        int usableWidth = Math.Max(width - 1, 0);

        Ansi.SetFgColor(Glyphs.LIGHT_COLOR);
        Ansi.SetBgColor(Glyphs.INPUT_COLOR);
        Ansi.SetCursorPosition(left, top);

        if (!String.IsNullOrEmpty(placeholder) && _value.Length == 0) {
            Ansi.SetFgColor(Glyphs.DIMGRAY_COLOR);
            int length = Math.Min(placeholder.Length, usableWidth);
            Ansi.Write(placeholder[..length]);
            Ansi.Write(new string(' ', width - length));
            Ansi.SetCursorPosition(left, top);
        }
        else if (_value.Length <= usableWidth) {
            offset = 0;
            Ansi.Write(_value);
            Ansi.Write(new string(' ', width - _value.Length));
            Ansi.SetCursorPosition(left + index, top);
        }
        else {
            if (index < offset) {
                offset = Math.Max(0, index - Math.Min(scrollInterval, usableWidth));
            }
            else if (index >= offset + usableWidth) {
                offset = index - Math.Max(0, usableWidth - scrollInterval);
            }

            if (_value.Length - offset < usableWidth) {
                offset = Math.Max(0, _value.Length - usableWidth);
            }

            string visible = _value.Substring(offset, Math.Min(usableWidth, _value.Length - offset));
            Ansi.Write(visible);

            Ansi.SetCursorPosition(left + usableWidth, top);
            Ansi.Write(' ');

            Ansi.SetCursorPosition(left + (index - offset), top);
        }

        if (push) Ansi.Push();
    }

    public override void HandleKey(ConsoleKeyInfo key) {
        (int left, int top, _, _) = GetBounding();

        switch (key.Key) {
        case ConsoleKey.LeftArrow:
            if (key.Modifiers == ConsoleModifiers.Control) {
                while (index > 0 && _value[index - 1] == ' ') index--;
                int spaceIndex = _value.LastIndexOf(' ', Math.Max(index - 1, 0));
                if (spaceIndex == index - 1) {
                    spaceIndex = _value.LastIndexOf(' ', Math.Max(spaceIndex - 1, 0));
                }
                index = Math.Clamp(spaceIndex + 1, 0, _value.Length);
            }
            else {
                index = Math.Clamp(index - 1, 0, _value.Length);
            }
            break;

        case ConsoleKey.RightArrow:
            if (key.Modifiers == ConsoleModifiers.Control) {
                int spaceIndex = _value.IndexOf(' ', Math.Min(index + 1, _value.Length));
                while (spaceIndex < _value.Length - 1 && _value[spaceIndex + 1] == ' ') spaceIndex++;
                if (spaceIndex == -1) {
                    spaceIndex = _value.Length;
                }
                index = Math.Clamp(spaceIndex + 1, 0, _value.Length);
            }
            else {
                index = Math.Clamp(index + 1, 0, _value.Length);
            }
            break;

        case ConsoleKey.Home:
            index = 0;
            break;

        case ConsoleKey.End:
            index = _value.Length;
            break;

        case ConsoleKey.UpArrow:
            if (!enableHistory) break;
            if (history.Count > 0) {
                if (historyIndex == -1) {
                    historyIndex = history.Count - 1;
                }
                else if (historyIndex > 0) {
                    historyIndex--;
                }
                _value = history[historyIndex];
                index = _value.Length;
            }
            break;

        case ConsoleKey.DownArrow:
            if (!enableHistory) break;
            if (historyIndex >= 0) {
                historyIndex++;
                if (historyIndex >= history.Count) {
                    historyIndex = -1;
                    _value = String.Empty;
                }
                else {
                    _value = history[historyIndex];
                }
                index = _value.Length;
            }
            break;

        case ConsoleKey.Backspace:
            if (index == 0) {
                Ansi.SetCursorPosition(left + index, top);
                Ansi.Push();
                break;
            }

            if (key.Modifiers == ConsoleModifiers.Control) {
                int spaceIndex = Math.Max(_value.LastIndexOf(' ', Math.Max(index - 1, 0)), 0);
                while (spaceIndex > 0 && _value[spaceIndex - 1] == ' ') spaceIndex--;

                _value = _value[..spaceIndex] + _value[index..];
                index = spaceIndex;
            }
            else {
                _value = _value[..(Math.Max(index - 1, 0))] + _value[index..];
                index--;
            }
            break;

        case ConsoleKey.Delete:
            if (key.Modifiers == ConsoleModifiers.Control) {
                int spaceIndex = _value.IndexOf(' ', Math.Min(index + 1, _value.Length));

                if (spaceIndex == -1) {
                    spaceIndex = _value.Length;
                }
                _value = _value[..index] + _value[spaceIndex..];
            }
            else if (index < _value.Length) {
                _value = _value[..index] + _value[(index + 1)..];
            }
            break;

        case ConsoleKey.Enter:
            if (enableHistory && !String.IsNullOrWhiteSpace(_value)) {
                history.Add(_value);
                historyIndex = -1;
            }

            if (action is not null) {
                action();
            }

            break;

        default:
            if (key.KeyChar is >= '0' and <= '9') {
                _value = _value[..index] + key.KeyChar + _value[index..];
                index++;
            }

            if (_value.Length > max.ToString().Length) {
                _value = max.ToString();
                index = _value.Length;
            }
            else if (_value.Length == 0) {
                _value = "0";
                index = 1;
            }

            break;
        }

        DrawValue();
    }

    public override void Focus(bool draw = true) {
        base.Focus(false);
        if (!draw) return;
        Ansi.ShowCursor();
        Draw(true);
    }

    public override void Blur(bool draw = true) {
        base.Blur(false);

        if (int.TryParse(_value, out int number)) {
            _value = Math.Clamp(number, min, max).ToString();
        }
        else {
            _value = min.ToString();
        }
        index = Math.Min(index, _value.Length);

        if (!draw) return;
        Ansi.HideCursor();
        Draw(true);
    }
}
