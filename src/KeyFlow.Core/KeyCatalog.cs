namespace KeyFlow.Core;

public sealed record KeyDefinition(
    string Name,
    int VirtualKey,
    int ScanCode,
    bool Extended,
    string Group,
    string[] Aliases);

public static class KeyCatalog
{
    private static readonly List<KeyDefinition> Keys = new();
    private static readonly Dictionary<string, KeyDefinition> Lookup = new(StringComparer.OrdinalIgnoreCase);

    static KeyCatalog()
    {
        // Letters
        Add("Q", 0x51, 0x10, false, "字母");
        Add("W", 0x57, 0x11, false, "字母");
        Add("E", 0x45, 0x12, false, "字母");
        Add("R", 0x52, 0x13, false, "字母");
        Add("T", 0x54, 0x14, false, "字母");
        Add("Y", 0x59, 0x15, false, "字母");
        Add("U", 0x55, 0x16, false, "字母");
        Add("I", 0x49, 0x17, false, "字母");
        Add("O", 0x4F, 0x18, false, "字母");
        Add("P", 0x50, 0x19, false, "字母");
        Add("A", 0x41, 0x1E, false, "字母");
        Add("S", 0x53, 0x1F, false, "字母");
        Add("D", 0x44, 0x20, false, "字母");
        Add("F", 0x46, 0x21, false, "字母");
        Add("G", 0x47, 0x22, false, "字母");
        Add("H", 0x48, 0x23, false, "字母");
        Add("J", 0x4A, 0x24, false, "字母");
        Add("K", 0x4B, 0x25, false, "字母");
        Add("L", 0x4C, 0x26, false, "字母");
        Add("Z", 0x5A, 0x2C, false, "字母");
        Add("X", 0x58, 0x2D, false, "字母");
        Add("C", 0x43, 0x2E, false, "字母");
        Add("V", 0x56, 0x2F, false, "字母");
        Add("B", 0x42, 0x30, false, "字母");
        Add("N", 0x4E, 0x31, false, "字母");
        Add("M", 0x4D, 0x32, false, "字母");

        // Number row
        Add("1", 0x31, 0x02, false, "数字");
        Add("2", 0x32, 0x03, false, "数字");
        Add("3", 0x33, 0x04, false, "数字");
        Add("4", 0x34, 0x05, false, "数字");
        Add("5", 0x35, 0x06, false, "数字");
        Add("6", 0x36, 0x07, false, "数字");
        Add("7", 0x37, 0x08, false, "数字");
        Add("8", 0x38, 0x09, false, "数字");
        Add("9", 0x39, 0x0A, false, "数字");
        Add("0", 0x30, 0x0B, false, "数字");

        // Function keys
        Add("F1", 0x70, 0x3B, false, "功能键");
        Add("F2", 0x71, 0x3C, false, "功能键");
        Add("F3", 0x72, 0x3D, false, "功能键");
        Add("F4", 0x73, 0x3E, false, "功能键");
        Add("F5", 0x74, 0x3F, false, "功能键");
        Add("F6", 0x75, 0x40, false, "功能键");
        Add("F7", 0x76, 0x41, false, "功能键");
        Add("F8", 0x77, 0x42, false, "功能键");
        Add("F9", 0x78, 0x43, false, "功能键");
        Add("F10", 0x79, 0x44, false, "功能键");
        Add("F11", 0x7A, 0x57, false, "功能键");
        Add("F12", 0x7B, 0x58, false, "功能键");

        // Navigation and modifiers
        Add("Esc", 0x1B, 0x01, false, "控制键", "Escape");
        Add("Tab", 0x09, 0x0F, false, "控制键");
        Add("Backspace", 0x08, 0x0E, false, "控制键", "Back", "BS");
        Add("Enter", 0x0D, 0x1C, false, "控制键", "Return");
        Add("Space", 0x20, 0x39, false, "控制键", "Spacebar");
        Add("CapsLock", 0x14, 0x3A, false, "控制键", "Caps");
        Add("LeftShift", 0xA0, 0x2A, false, "控制键", "Shift", "LShift");
        Add("RightShift", 0xA1, 0x36, false, "控制键", "RShift");
        Add("LeftCtrl", 0xA2, 0x1D, false, "控制键", "Ctrl", "Control", "LCtrl");
        Add("RightCtrl", 0xA3, 0x1D, true, "控制键", "RCtrl");
        Add("LeftAlt", 0xA4, 0x38, false, "控制键", "Alt", "LAlt");
        Add("RightAlt", 0xA5, 0x38, true, "控制键", "RAlt");
        Add("LeftWin", 0x5B, 0x5B, true, "控制键", "Win", "LWin");
        Add("RightWin", 0x5C, 0x5C, true, "控制键", "RWin");
        Add("Apps", 0x5D, 0x5D, true, "控制键", "Menu");
        Add("PrintScreen", 0x2C, 0x37, true, "控制键", "PrtSc");
        Add("Insert", 0x2D, 0x52, true, "控制键", "Ins");
        Add("Delete", 0x2E, 0x53, true, "控制键", "Del");
        Add("Home", 0x24, 0x47, true, "控制键");
        Add("End", 0x23, 0x4F, true, "控制键");
        Add("PageUp", 0x21, 0x49, true, "控制键", "PgUp");
        Add("PageDown", 0x22, 0x51, true, "控制键", "PgDn");
        Add("Up", 0x26, 0x48, true, "控制键", "ArrowUp");
        Add("Down", 0x28, 0x50, true, "控制键", "ArrowDown");
        Add("Left", 0x25, 0x4B, true, "控制键", "ArrowLeft");
        Add("Right", 0x27, 0x4D, true, "控制键", "ArrowRight");

        // Punctuation (US layout positions; games normally use physical scan codes)
        Add("`", 0xC0, 0x29, false, "符号", "Backquote", "Tilde");
        Add("-", 0xBD, 0x0C, false, "符号", "Minus");
        Add("=", 0xBB, 0x0D, false, "符号", "Equals", "Plus");
        Add("[", 0xDB, 0x1A, false, "符号", "LeftBracket");
        Add("]", 0xDD, 0x1B, false, "符号", "RightBracket");
        Add("\\", 0xDC, 0x2B, false, "符号", "Backslash");
        Add(";", 0xBA, 0x27, false, "符号", "Semicolon");
        Add("'", 0xDE, 0x28, false, "符号", "Quote", "Apostrophe");
        Add(",", 0xBC, 0x33, false, "符号", "Comma");
        Add(".", 0xBE, 0x34, false, "符号", "Period", "Dot");
        Add("/", 0xBF, 0x35, false, "符号", "Slash");

        // Numpad
        Add("NumLock", 0x90, 0x45, false, "小键盘");
        Add("Numpad0", 0x60, 0x52, false, "小键盘", "Num0");
        Add("Numpad1", 0x61, 0x4F, false, "小键盘", "Num1");
        Add("Numpad2", 0x62, 0x50, false, "小键盘", "Num2");
        Add("Numpad3", 0x63, 0x51, false, "小键盘", "Num3");
        Add("Numpad4", 0x64, 0x4B, false, "小键盘", "Num4");
        Add("Numpad5", 0x65, 0x4C, false, "小键盘", "Num5");
        Add("Numpad6", 0x66, 0x4D, false, "小键盘", "Num6");
        Add("Numpad7", 0x67, 0x47, false, "小键盘", "Num7");
        Add("Numpad8", 0x68, 0x48, false, "小键盘", "Num8");
        Add("Numpad9", 0x69, 0x49, false, "小键盘", "Num9");
        Add("NumpadMultiply", 0x6A, 0x37, false, "小键盘", "NumMultiply");
        Add("NumpadAdd", 0x6B, 0x4E, false, "小键盘", "NumAdd");
        Add("NumpadSubtract", 0x6D, 0x4A, false, "小键盘", "NumSubtract");
        Add("NumpadDecimal", 0x6E, 0x53, false, "小键盘", "NumDecimal");
        Add("NumpadDivide", 0x6F, 0x35, true, "小键盘", "NumDivide");
        Add("NumpadEnter", 0x0D, 0x1C, true, "小键盘", "NumEnter");
    }

    private static void Add(string name, int vk, int scan, bool extended, string group, params string[] aliases)
    {
        var def = new KeyDefinition(name, vk, scan, extended, group, aliases);
        Keys.Add(def);
        Lookup[name] = def;
        foreach (string alias in aliases)
            Lookup[alias] = def;
    }

    public static IReadOnlyList<KeyDefinition> All => Keys;

    public static IReadOnlyList<string> Names => Keys.Select(k => k.Name).ToList();

    public static KeyDefinition? Find(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return null;
        return Lookup.TryGetValue(name.Trim(), out var def) ? def : null;
    }

    public static KeyDefinition Resolve(string? name) =>
        Find(name) ?? throw new ArgumentException($"未知按键「{name}」。", nameof(name));

    public static bool IsValid(string? name) => Find(name) is not null;

    /// <summary>Maps a physical key press (from a low-level hook) to the canonical catalog entry.</summary>
    public static KeyDefinition? FindByVirtualKey(int virtualKey, int scanCode, bool extended)
    {
        // Enter and NumpadEnter share VK_RETURN; the extended flag distinguishes them.
        if (virtualKey == 0x0D && extended)
            return Find("NumpadEnter");
        return Keys.FirstOrDefault(k => k.VirtualKey == virtualKey && !string.Equals(k.Name, "NumpadEnter", StringComparison.Ordinal));
    }
}
