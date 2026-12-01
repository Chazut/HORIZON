namespace Horizon;

internal readonly struct MapBotLines
{
    internal readonly string Tactic, Action, Context;
    internal MapBotLines(string tactic, string action, string context)
    {
        Tactic = Clip(tactic, 40);
        Action = Clip(action, 30);
        Context = context == action ? "" : Clip(context, 40);
    }

    private static string Clip(string text, int limit)
    {
        text = text.Replace('\r', ' ').Replace('\n', ' ');
        return text.Length > limit ? text.Substring(0, limit - 1) + "…" : text;
    }

    // Keep the existing Fika v2 packet readable for old clients and hosts. The
    // three bounded display lines fit in its 180-character action field.
    internal string ToWire()
    {
        if (Action.Length == 0 && Tactic.Length == 0 && Context.Length == 0) return "";
        return "Action: " + Action + (Tactic.Length > 0 ? "\nTactic: " + Tactic : "") +
            (Context.Length > 0 ? "\nContext: " + Context : "");
    }

    internal static MapBotLines? FromWire(string? text)
    {
        if (text?.StartsWith("Action: ", System.StringComparison.Ordinal) != true) return null;
        string[] lines = text!.Split('\n');
        string tactic = "", context = "";
        for (int i = 1; i < lines.Length; i++)
        {
            if (lines[i].StartsWith("Tactic: ", System.StringComparison.Ordinal)) tactic = lines[i].Substring(8);
            else if (lines[i].StartsWith("Context: ", System.StringComparison.Ordinal)) context = lines[i].Substring(9);
        }
        return new MapBotLines(tactic, lines[0].Substring(8), context);
    }
}

internal readonly struct BotLabelSample
{
    internal readonly (string personality, string action, bool ghost) Behavior;
    internal readonly bool FromHost;
    internal readonly (float current, float maximum)? Health;
    internal readonly double? Value;
    internal readonly MapBotLines? Map;

    internal BotLabelSample((string, string, bool) behavior, bool fromHost = false,
        (float, float)? health = null, double? value = null, MapBotLines? map = null)
    {
        Behavior = behavior;
        FromHost = fromHost;
        Health = health;
        Value = value;
        Map = map;
    }
}
