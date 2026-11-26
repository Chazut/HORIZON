using Audio.SpatialSystem;
using Horizon;
using UnityEngine;

internal static class AcousticRoomTests
{
    internal static void Run(Action<bool, string> check)
    {
        var bunker = new SpatialAudioRoom(14, "ZB-014", false);
        var woods = new SpatialAudioRoom(20, "Woods exterior", true);
        var house = new SpatialAudioRoom(21, "House", false);
        var yard = new SpatialAudioRoom(22, "Yard", true);
        var empty = new SpatialAudioRoom(-1, "Empty", true, false);
        var storage = new AudioRoomStorage(bunker, woods.ID);
        storage.At = p => p.x switch { < 0 => bunker, < 10 => woods, < 30 => house, < 40 => empty, _ => null };
        storage.OutsideAt = p => p.x < 20 ? woods : yard;
        var rooms = new SpectatorAcousticRooms();
        var messages = new List<string>();
        var transitions = new List<(ISpatialAudioRoom effective, int outdoor)>();
        void Ambient(ISpatialAudioRoom effective, int outdoor)
        {
            check(ReferenceEquals(rooms.Override ?? storage.ListenerCurrentRoom, effective),
                "Ambient subscribers immediately read the announced room");
            transitions.Add((effective, outdoor));
        }
        void Move(float x, float now) => rooms.Observe(storage, new Vector3(x, 0, 0), now, messages.Add, Ambient);

        Move(-5, 0);
        check(rooms.Override == null && transitions.Count == 0 && messages.Count == 1 &&
            messages[0].Contains("native=ZB-014") && messages[0].Contains("camera=ZB-014"), "Initial matching rooms are logged only");
        Move(5, 0.1f);
        check(storage.Lookups == 1 && rooms.Override == null, "No room search on every frame");
        Move(5, 0.25f);
        check(transitions.SequenceEqual(new[] { ((ISpatialAudioRoom)woods, (int)woods.ID) }) &&
            ReferenceEquals(rooms.Override, woods) && messages.Count == 2 && ReferenceEquals(storage.ListenerCurrentRoom, bunker),
            "Leaving the extract changes listener acoustics without moving the body");
        Move(6, 0.5f);
        Move(6, 0.75f);
        check(transitions.Count == 1 && messages.Count == 2 && storage.Lookups == 3, "No repeated ambient event or log within a room");
        Move(15, 1);
        check(transitions[^1] == (house, woods.ID), "Following a bot into a house uses its room and enclosing outdoor volume");
        Move(25, 1.25f);
        check(transitions[^1] == (house, yard.ID), "Only the outer volume changed");
        Move(35, 1.5f);
        check(ReferenceEquals(rooms.Override, empty) && transitions[^1] == (empty, -1), "Unmapped exterior leaves the extract using the game's outdoor sentinel");
        Move(45, 1.75f);
        check(rooms.Override == null && transitions[^1] == (bunker, woods.ID), "Missing lookup restores native acoustics");
        Move(5, 2);
        int lookups = storage.Lookups;
        storage.ListenerCurrentRoom = woods;
        Move(5, 2.25f);
        check(rooms.Override == null && storage.Lookups == lookups && messages[^1].Contains("using=native"),
            "Body catches up while camera is stationary");
        storage.ListenerCurrentRoom = bunker;
        Move(5, 2.5f);
        rooms.Clear(true, Ambient);
        check(rooms.Override == null && transitions[^1] == (bunker, woods.ID), "Exiting restores the native room");
        int published = transitions.Count;
        rooms.Clear(true, Ambient);
        check(published == transitions.Count, "Repeated cleanup is silent");
        Move(25, 0);
        check(ReferenceEquals(rooms.Override, house), "New raid samples immediately even if its clock starts at zero");
        published = transitions.Count;
        rooms.Clear(false, Ambient);
        check(rooms.Override == null && transitions.Count == published, "Unloaded world releases rooms without notifying its subscribers");
    }
}

namespace Audio.SpatialSystem
{
    public interface ISpatialAudioRoom
    {
        short ID { get; }
        string Name { get; }
        string Type { get; }
        bool IsOutdoor { get; }
        bool IsValid { get; }
    }
    public sealed record SpatialAudioRoom(short ID, string Name, bool IsOutdoor, bool IsValid = true) : ISpatialAudioRoom
    {
        public string Type => IsOutdoor ? "Outdoor" : "Indoor";
    }
    public sealed class AudioRoomStorage(ISpatialAudioRoom native, int nativeOutdoor)
    {
        public ISpatialAudioRoom ListenerCurrentRoom { get; set; } = native;
        public int ListenerCurrentOutdoorRoomID { get; } = nativeOutdoor;
        public readonly List<SpatialAudioRoom> _outdoorAudioRooms = new();
        public Func<Vector3, ISpatialAudioRoom?> At = null!, OutsideAt = null!;
        public int Lookups;
        public ISpatialAudioRoom? FindInitialRoomOptimized(Vector3 p) { Lookups++; return At(p); }
        public ISpatialAudioRoom? FindProposedRoom(List<SpatialAudioRoom> outdoors, Vector3 p) => OutsideAt(p);
    }
}
