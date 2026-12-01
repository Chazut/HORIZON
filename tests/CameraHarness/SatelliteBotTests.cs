using EFT;
using Horizon;
using System.Text.Json;
using UnityEngine;

namespace Satellite.Client;

// The optional plugin's runtime surface. The regression harness checks these names
// against the installed assembly. Camera tests exercise the production binder.
internal static class World
{
    public static GameWorld? _world;
    public static bool Watched, BrainsOff;
    public static readonly Dictionary<Player, Dot> Players = new();
}

internal sealed class Dot
{
    public string? Layer, Decision, Tactic, Objective, ObjectiveBy, Leaving;
    public bool Ghost;
    public RoleSample? Squad;
}

internal sealed class RoleSample
{
    public bool Applied, Ended;
    public string? Feature, Role, State, Sub, AssaultReason;
}

internal static class Brains
{
    internal static string? Objective(string id) => "Synthetic (Moving)";
    internal static string? Tactic(string id) => null;
    internal static string? Leaving(string id) => null;
    internal static bool Ghost(string id) => false;
    internal static RoleSample? SquadOf(string id) => null;
    internal static string? Decision(Player player, BotOwner? owner) => "SAIN:Reload";
    internal static string[] ActiveMods = ["SAIN", "COMET", "ORBIT"];
    internal static string[] Mods() => ActiveMods;
}

internal sealed class Goal
{
    public string Type = "Kills", CampState = "";
    public bool KillAmbush, Completed;
    public float KillsRoamStartedAt;
}
internal sealed class SquadGoals
{
    public string[] MemberProfileIds = [];
    public Goal[] MainObjectives = [];
}

internal static class SatelliteBotTests
{
    internal static void Run(Action<bool, string> check)
    {
        var world = World._world = new GameWorld();
        var player = new Player { ProfileId = "bot" };
        var dot = World.Players[player] = new Dot { Layer = "SAIN: Combat Layer", Decision = "SAIN:SeekCover", Tactic = "FallBack" };
        World.Watched = true;
        var reader = new SatelliteBotActions(typeof(World).Assembly);
        MapBotLines Read() => reader.Read(player, world, out _);
        check(Read().Action == "Moving to cover", "SAIN's actual decision wins over the selected move");
        var role = dot.Squad = new RoleSample { Feature = "S06", Applied = true, AssaultReason = "reload" };
        check(Read().Tactic == "Squad assault" && Read().Context == "Target is reloading", "Squad plan and execution appear together");
        var host = new OptionalBotData(msg => throw new Exception(msg));
        host.Bind(new[] { typeof(World).Assembly }, false);
        check(host.ReadLabel(player, world, BotLabelFields.Actions).Map?.Tactic == "Squad assault" &&
            host.ReadLabel(player, world, BotLabelFields.Health).Map == null, "F3 binds the optional reader only for action fields");
        Comet.Api.Decisions.Withdrawal = "last-squadmate-down";
        Comet.Api.Decisions.Weaving = true;
        var withdraw = host.ReadLabel(player, world, BotLabelFields.Actions).Map!.Value;
        var remote = MapBotLines.FromWire(withdraw.ToWire())!.Value;
        check(remote.Action == "Breaking contact · Zigzag" && remote.Context == "Last squadmate down" && remote.Tactic == "Squad assault",
            "withdrawal, confirmed movement and current squad role survive the host packet");
        check(host.ReadLabel(player, world, BotLabelFields.SquadTactic).Map?.Context != "Last squadmate down", "action visibility respected");
        dot.Ghost = true;
        check(host.ReadLabel(player, world, BotLabelFields.Actions).Map?.Context != "Last squadmate down", "ghost does not inherit retreat");
        dot.Ghost = false;
        Comet.Api.Decisions.Withdrawal = "";
        Comet.Api.Decisions.Weaving = false;
        role.Sub = "declined";
        check(Read().Tactic == "" && Read().Context == "", "Declined tactic and obsolete assault reason are hidden");
        role.Sub = null;
        role.Feature = "S03"; role.Role = "rear"; role.State = "holding";
        check(Read().Tactic == "Rear", "Active S03 rear role has its own compact label");
        role.Ended = true;
        check(Read().Tactic == "", "Ended role no longer appears on the marker");
        role.Ended = false;
        dot.Layer = "Orbit";
        dot.Objective = "Exfil (Moving)";
        dot.Leaving = "all mains done";
        check(Read().Action == dot.Objective && Read().Context == "All objectives done", "Extraction uses its own reason");
        dot.Ghost = true;
        check(Read().Tactic == "", "Ghost does not present an active squad tactic");
        dot.Ghost = false;
        var goal = new Goal { KillsRoamStartedAt = 10f };
        reader.MainObjectives = () => new[] { new SquadGoals { MemberProfileIds = ["bot"], MainObjectives = [goal] } };
        dot.Objective = "Synthetic (Moving)";
        check(Read().Context == "Looking for kills", "Hunt context belongs to a member of the active squad");
        goal.KillAmbush = true;
        goal.CampState = "holding";
        dot.Objective = "AmbushHotspot (Moving)";
        reader.Clear();
        check(Read().Action == "Ambush · Moving to it" && Read().Context == "Kill ambush", "Next raid rebuilds its ambush context");
        goal.Completed = true;
        reader.Clear();
        check(Read().Context == "", "A completed hunt has no context");
        dot.Layer = "PatrolAssault";
        check(Read().Action == "", "Vanilla layers leave the compact map action blank");
        dot.ObjectiveBy = "QuestingBots";
        dot.Objective = "Go to dorms";
        check(Read().Action == "Go to dorms", "Third-party objective from Satellite's marker is visible");
        player.AIData.BotOwner = new BotOwner();
        player.AIData.BotOwner.Brain.Layer = "SAIN: Combat Layer";
        World.Watched = false;
        check(Read().Action == "Reloading" && Read().Tactic == "", "Idle reporter never reuses a stale marker");
        World.BrainsOff = true;
        check(Read().Action == "" && Read().Tactic == "", "Disabled brain reporting suppresses the map lines");
        World.BrainsOff = false;
        World.Players.Clear();
        World._world = null;
    }

    // Optional parity input generated from Satellite's live renderer and a recorded raid.
    internal sealed class Example
    {
        public Dot Marker = new();
        public string[] Mods = [];
        public Goal[] Goals = [];
        public string[] Expected = [];
    }
    internal static void Compare(string path)
    {
        var options = new JsonSerializerOptions { IncludeFields = true };
        var examples = JsonSerializer.Deserialize<Example[]>(File.ReadAllText(path), options)!;
        var reader = new SatelliteBotActions(typeof(World).Assembly);
        var player = new Player { ProfileId = "bot" };
        var world = World._world = new GameWorld();
        World.Watched = true;
        foreach (var e in examples)
        {
            World.Players[player] = e.Marker;
            Brains.ActiveMods = e.Mods;
            reader.MainObjectives = () => new[] { new SquadGoals { MemberProfileIds = ["bot"], MainObjectives = e.Goals } };
            reader.Clear();
            var actual = reader.Read(player, world, out _);
            if (!e.Expected.SequenceEqual(new[] { actual.Tactic, actual.Action, actual.Context }))
                throw new Exception($"Map label mismatch for {e.Marker.Layer}/{e.Marker.Decision}/{e.Marker.Objective}: expected [{string.Join(" | ", e.Expected)}], got [{actual.Tactic} | {actual.Action} | {actual.Context}]");
        }
        Console.WriteLine($"PASS: {examples.Length} distinct recorded marker states match the live map.");
    }
}
