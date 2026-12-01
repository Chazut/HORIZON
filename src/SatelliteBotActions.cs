using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using EFT;
using UnityEngine;

namespace Horizon;

// Read the same client-side sample Satellite uses for a live map marker. All reads
// happen on the AI authority, within BotLabels' normal budget, never from OnGUI.
internal sealed class SatelliteBotActions
{
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private readonly FieldInfo _world, _watched, _off;
    private readonly IDictionary _players;
    private readonly Func<string, string?> _objective, _tactic, _leaving;
    private readonly Func<string, object?> _squad;
    private readonly Func<Player, BotOwner?, string?> _decision;
    private readonly Func<string, bool> _ghost;
    private readonly Func<string[]> _mods;
    private readonly Dictionary<string, (bool hunt, bool ambush)> _hunts = new();
    private readonly Dictionary<(Type, string), FieldInfo?> _fields = new();
    private GameWorld? _huntWorld;
    private float _nextHunts;
    internal Func<object?>? MainObjectives;

    internal SatelliteBotActions(Assembly assembly)
    {
        var world = assembly.GetType("Satellite.Client.World", true)!;
        var brain = assembly.GetType("Satellite.Client.Brains", true)!;
        FieldInfo Field(string name) => world.GetField(name, Static) ?? throw new MissingFieldException(world.FullName, name);
        _world = Field("_world");
        _watched = Field("Watched");
        _off = Field("BrainsOff");
        _players = Field("Players").GetValue(null) as IDictionary ?? throw new InvalidOperationException("Satellite player samples unavailable");
        T Bind<T>(string name) where T : Delegate =>
            (T)(brain.GetMethod(name, Static) ?? throw new MissingMethodException(brain.FullName, name)).CreateDelegate(typeof(T));
        _objective = Bind<Func<string, string?>>("Objective");
        _tactic = Bind<Func<string, string?>>("Tactic");
        _leaving = Bind<Func<string, string?>>("Leaving");
        _ghost = Bind<Func<string, bool>>("Ghost");
        _squad = Bind<Func<string, object?>>("SquadOf");
        _decision = Bind<Func<Player, BotOwner?, string?>>("Decision");
        _mods = Bind<Func<string[]>>("Mods");
    }

    private object? Get(object? obj, string name)
    {
        if (obj == null) return null;
        var key = (obj.GetType(), name);
        if (!_fields.TryGetValue(key, out var field)) _fields[key] = field = key.Item1.GetField(name);
        return field?.GetValue(obj);
    }

    internal MapBotLines Read(Player player, GameWorld world, out bool ghost)
    {
        ghost = false;
        if (_off.GetValue(null) is true) return new MapBotLines("", "", "");
        var dot = ReferenceEquals(_world.GetValue(null), world) && _watched.GetValue(null) is true ? _players[player] : null;
        var owner = player.AIData?.BotOwner;
        string id = player.ProfileId;
        // The reporter can go idle after the local player dies. Its old dot must
        // never outlive its report. Read current bot APIs while the camera continues.
        string layer = (dot != null ? Get(dot, "Layer") as string : owner?.Brain?.Agent != null ? owner.Brain.ActiveLayerName() : "") ?? "";
        ghost = dot != null ? Get(dot, "Ghost") is true : _ghost(id);
        string objective = (dot != null ? Get(dot, "Objective") as string : _objective(id)) ?? "";
        var role = dot != null ? Get(dot, "Squad") : _squad(id);
        var mods = _mods();
        bool combat = layer.StartsWith("SAIN", StringComparison.OrdinalIgnoreCase) || layer.StartsWith("COMET", StringComparison.OrdinalIgnoreCase);
        string top = "", why = "";
        if (!ghost && role != null && Array.IndexOf(mods, "COMET") >= 0 && Get(role, "Applied") is true &&
            Get(role, "Ended") is not true && Get(role, "State") as string != "ended" &&
            Get(role, "Sub") as string is not ("declined" or "interrupted" or "ended"))
        {
            string? feature = Get(role, "Feature") as string;
            top = Role(feature, Get(role, "Role") as string, Get(role, "State") as string);
            if (feature == "S06" && combat) why = AssaultReason(Get(role, "AssaultReason") as string);
        }
        bool orbit = ghost || layer.StartsWith("Orbit", StringComparison.OrdinalIgnoreCase) && Array.IndexOf(mods, "ORBIT") >= 0;
        string action;
        if (orbit)
        {
            action = objective switch {
                "Synthetic (Moving)" => "Moving", "AmbushHotspot (Moving)" => "Ambush · Moving to it",
                "" => ghost ? "Ghost" : "Going about the map", _ => objective
            };
            if (ObjectiveNamed(objective, "Exfil"))
            {
                why = (dot != null ? Get(dot, "Leaving") as string : _leaving(id)) ?? "";
                if (why.Equals("all mains done", StringComparison.OrdinalIgnoreCase)) why = "All objectives done";
            }
            else if (Array.IndexOf(mods, "ORBIT") >= 0 && (objective == "Synthetic (Moving)" || ObjectiveNamed(objective, "AmbushHotspot")))
                why = Hunt(world, id, objective != "Synthetic (Moving)");
        }
        else if (combat)
        {
            string? decision = dot != null ? Get(dot, "Decision") as string : _decision(player, owner);
            string? move = dot != null ? Get(dot, "Tactic") as string : _tactic(id);
            action = Combat(layer, decision, move, Array.IndexOf(mods, "SAIN") >= 0, Array.IndexOf(mods, "COMET") >= 0);
            if (action.Length == 0) why = "";
        }
        else action = !layer.StartsWith("Orbit", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(Get(dot, "ObjectiveBy") as string)
            ? objective : "";
        return new MapBotLines(top, action, why);
    }

    private static bool ObjectiveNamed(string objective, string name) =>
        objective.StartsWith(name, StringComparison.Ordinal) && (objective.Length == name.Length ||
        (!char.IsLetterOrDigit(objective[name.Length]) && objective[name.Length] != '_'));

    internal static string Combat(string layer, string? decision, string? move, bool sain, bool comet)
    {
        bool cometLayer = layer.StartsWith("COMET", StringComparison.OrdinalIgnoreCase);
        if (cometLayer && !comet || !cometLayer && !sain && string.IsNullOrEmpty(move)) return "";
        if (sain && decision?.StartsWith("SAIN:", StringComparison.Ordinal) == true && decision.Length > 5 &&
            decision is not ("SAIN:None" or "SAIN:Peace"))
            return decision switch { "SAIN:Reload" => "Reloading", "SAIN:SeekCover" => "Moving to cover",
                "SAIN:RushEnemy" => "Pushing", _ => Move(decision.Substring(5)) };
        if (!string.IsNullOrEmpty(move))
        {
            if (move == "Storm") return "Squad assault";
            return move.StartsWith("PostCombat", StringComparison.Ordinal) && move.Length > 10
                ? Move(move.Substring(10)) : Move(move);
        }
        string prefixRemoved = layer.Substring(cometLayer ? 5 : 4).TrimStart();
        string name = prefixRemoved.StartsWith(":", StringComparison.Ordinal) ? prefixRemoved.Substring(1).TrimStart() : layer;
        if (cometLayer) return name;
        return name switch { "Combat Layer" or "Squad Layer" => "SAIN · Combat", "Extract" => "Leaving the raid",
            "Avoid Threat" => "Getting away from a threat", "Flashed" => "Blinded", "SAIN Debug" => "Debug", _ => name };
    }

    private static string Move(string value)
    {
        if (value.StartsWith("Crossfire", StringComparison.Ordinal) && value.Length > 9)
            return "Crossfire · " + BotPresentation.Words(value.Substring(9)).ToLowerInvariant();
        if (value.StartsWith("PostCombat", StringComparison.Ordinal) && value.Length > 10)
            return "After the fight · " + BotPresentation.Words(value.Substring(10)).ToLowerInvariant();
        return value switch { "Push" => "Pushing", "Hold" => "Holding", "KeepAngle" => "Holding an angle",
            "Search" => "Searching", "FallBack" => "Falling back", "Cover" => "Moving to cover", "Shoot" => "Shooting",
            "Flank" => "Flanking", "PostCombat" => "After the fight", _ => Sentence(value) };
    }

    private static string Sentence(string value)
    {
        string words = BotPresentation.Words(value).ToLowerInvariant();
        return char.ToUpperInvariant(words[0]) + words.Substring(1);
    }

    internal static string Role(string? feature, string? role, string? state) => feature switch {
        "S01" => "Crossfire", "S02" => "Second way", "S03" => role switch { "rear" => "Rear", "support" => "Support", _ => "Flank" },
        "S04" => "Cover mate", "S05" => role == "push" ? "Pushing the killer" : state == "moving" ? "Moving to watch" : "Watching where they fell",
        "S06" => "Squad assault", "S10" => role == "throw" ? "Grenade" : "Hold angle", "S11" => "Siege", _ => "Squad tactic" };

    private static string AssaultReason(string? reason) => reason switch {
        "hurt" => "Target looks badly hurt", "extract" => "Target is extracting", "reload" => "Target is reloading",
        "heal" => "Target is healing", "loot" => "Target is looting", "grenade" => "Target has a grenade out",
        "alone" => "Target appears isolated", "vulnerable" => "Target looks vulnerable", _ => "" };

    private string Hunt(GameWorld world, string id, bool ambush)
    {
        float now = Time.unscaledTime;
        if (!ReferenceEquals(world, _huntWorld) || now >= _nextHunts)
        {
            _huntWorld = world;
            _nextHunts = now + 10f;
            _hunts.Clear();
            if (MainObjectives?.Invoke() is IEnumerable squads)
                foreach (var squad in squads)
                {
                    if (Get(squad, "MemberProfileIds") is not IEnumerable members || Get(squad, "MainObjectives") is not IEnumerable objectives) continue;
                    bool roaming = false, camping = false;
                    foreach (var goal in objectives)
                    {
                        if (Get(goal, "Type") as string != "Kills" || Get(goal, "Completed") is true) continue;
                        if (Get(goal, "KillAmbush") is true) camping |= Get(goal, "CampState") as string is "approach" or "holding";
                        else roaming |= Get(goal, "KillsRoamStartedAt") is float since && since > 0;
                    }
                    if (roaming || camping)
                        foreach (var member in members) if (member is string profile) _hunts[profile] = (roaming, camping);
                }
        }
        if (!_hunts.TryGetValue(id, out var active)) return "";
        return ambush ? (active.ambush ? "Kill ambush" : "") : (active.hunt ? "Looking for kills" : "");
    }

    internal void Clear()
    {
        _huntWorld = null;
        _hunts.Clear();
        _nextHunts = 0;
    }
}
