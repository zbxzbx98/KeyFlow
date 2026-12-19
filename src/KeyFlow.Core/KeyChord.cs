namespace KeyFlow.Core;

/// <summary>
/// Helpers for keyboard chords. A step keeps its main key in Key and its modifier keys
/// (canonical names LeftCtrl / LeftShift / LeftAlt / LeftWin) in Modifiers.
/// </summary>
public static class KeyChord
{
    public static readonly IReadOnlyList<string> ModifierOrder = new[]
    {
        "LeftCtrl", "LeftShift", "LeftAlt", "LeftWin"
    };

    /// <summary>Normalizes any alias (Ctrl, Control, RightCtrl, …) to the canonical modifier name.</summary>
    public static string? NormalizeModifier(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return null;
        return name.Trim().ToLowerInvariant() switch
        {
            "leftctrl" or "rightctrl" or "ctrl" or "control" or "lctrl" or "rctrl" => "LeftCtrl",
            "leftshift" or "rightshift" or "shift" or "lshift" or "rshift" => "LeftShift",
            "leftalt" or "rightalt" or "alt" or "lalt" or "ralt" => "LeftAlt",
            "leftwin" or "rightwin" or "win" or "lwin" or "rwin" or "windows" => "LeftWin",
            _ => null
        };
    }

    public static bool IsModifier(string? name) => NormalizeModifier(name) is not null;

    public static string FriendlyModifier(string canonical) => canonical switch
    {
        "LeftCtrl" => "Ctrl",
        "LeftShift" => "Shift",
        "LeftAlt" => "Alt",
        "LeftWin" => "Win",
        _ => canonical
    };

    /// <summary>Returns unique canonical modifiers in the stable Ctrl, Shift, Alt, Win order.</summary>
    public static List<string> NormalizeModifiers(IEnumerable<string>? modifiers)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (modifiers is not null)
        {
            foreach (string raw in modifiers)
            {
                string? canonical = NormalizeModifier(raw);
                if (canonical is not null)
                    set.Add(canonical);
            }
        }
        return ModifierOrder.Where(set.Contains).ToList();
    }

    public static string FormatModifiers(IEnumerable<string>? modifiers)
    {
        return string.Join(" + ", NormalizeModifiers(modifiers).Select(FriendlyModifier));
    }

    public static string Format(string? mainKey, IEnumerable<string>? modifiers)
    {
        string mods = FormatModifiers(modifiers);
        string key = mainKey?.Trim() ?? "";
        if (mods.Length == 0) return key;
        if (key.Length == 0) return mods;
        return mods + " + " + key;
    }

    /// <summary>
    /// Returns keys in press order: modifiers first (Ctrl, Shift, Alt, Win), then the main key.
    /// Release order is the reverse. Throws if a modifier or the main key is invalid.
    /// </summary>
    public static IReadOnlyList<KeyDefinition> ResolveSequence(string? mainKey, IEnumerable<string>? modifiers)
    {
        var result = new List<KeyDefinition>();
        var modifierDefinitions = new List<KeyDefinition>();

        if (modifiers is not null)
        {
            foreach (string raw in modifiers)
            {
                var def = KeyCatalog.Find(raw);
                string? canonical = NormalizeModifier(raw);
                if (def is null || canonical is null)
                    throw new ArgumentException($"未知修饰键「{raw}」。", nameof(modifiers));
                if (!modifierDefinitions.Any(m => m.Name == canonical))
                    modifierDefinitions.Add(KeyCatalog.Resolve(canonical));
            }
        }

        modifierDefinitions = modifierDefinitions.OrderBy(m => ModifierOrder.ToList().IndexOf(m.Name)).ToList();
        var main = KeyCatalog.Resolve(mainKey);
        if (modifierDefinitions.Any(m => string.Equals(m.Name, main.Name, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("主键不能同时也是本动作的修饰键。", nameof(mainKey));

        result.AddRange(modifierDefinitions);
        result.Add(main);
        return result;
    }
}
