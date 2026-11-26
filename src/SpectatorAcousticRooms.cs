using System;
using Audio.SpatialSystem;
using UnityEngine;

namespace Horizon;

internal sealed class SpectatorAcousticRooms
{
    private AudioRoomStorage? _storage;
    private ISpatialAudioRoom? _cameraRoom, _lastNative;
    private int _cameraOutdoor, _lastNativeOutdoor;
    private Vector3 _position;
    private float _nextSample, _refreshAt;

    public ISpatialAudioRoom? Override { get; private set; }
    public int Outdoor => _cameraOutdoor;

    public void Observe(AudioRoomStorage storage, Vector3 position, float now, Action<string> log,
        Action<ISpatialAudioRoom, int> announce)
    {
        bool first = !ReferenceEquals(storage, _storage);
        if (!first && now < _nextSample) return;
        _nextSample = now + 0.2f;
        var native = storage.ListenerCurrentRoom;
        int nativeOutdoor = storage.ListenerCurrentOutdoorRoomID;
        var previousCamera = _cameraRoom;
        int previousOutdoor = _cameraOutdoor;
        if (first || (position - _position).sqrMagnitude > 0f || now >= _refreshAt)
        {
            _position = position;
            _refreshAt = now + 2f;
            _cameraRoom = storage.FindInitialRoomOptimized(position);
            _cameraOutdoor = -1;
            if (_cameraRoom?.IsValid == true)
            {
                _cameraOutdoor = _cameraRoom.IsOutdoor ? _cameraRoom.ID :
                    storage.FindProposedRoom(storage._outdoorAudioRooms, position)?.ID ?? -1;
            }
        }
        bool nativeChanged = !ReferenceEquals(native, _lastNative) || nativeOutdoor != _lastNativeOutdoor;
        bool cameraChanged = !ReferenceEquals(previousCamera, _cameraRoom) || previousOutdoor != _cameraOutdoor;
        bool wasOverridden = !first && Override != null;
        _storage = storage;
        _lastNative = native;
        _lastNativeOutdoor = nativeOutdoor;
        // Tarkov returns its outdoor room with ID -1 when a position is outside all
        // mapped volumes. Keeping the body room there would leave a bunker audible outside.
        bool resolved = _cameraRoom != null && (_cameraRoom.IsValid || (_cameraRoom.ID == -1 && _cameraRoom.IsOutdoor));
        Override = resolved && (_cameraRoom!.ID != native?.ID || _cameraOutdoor != nativeOutdoor)
            ? _cameraRoom : null;
        if (!first && !nativeChanged && !cameraChanged && wasOverridden == (Override != null)) return;

        log($"Spectator acoustics: native={Describe(native)} outdoor={nativeOutdoor}, camera={Describe(_cameraRoom)} outdoor={_cameraOutdoor}, position={position}, using={(Override != null ? "camera" : "native")}.");
        // Set the getters first: ambient subscribers can read the listener during this event.
        if (Override != null) announce(Override, _cameraOutdoor);
        else if (wasOverridden && native != null) announce(native, nativeOutdoor);
    }

    public void Clear(bool restoreAmbient, Action<ISpatialAudioRoom, int> announce)
    {
        var storage = _storage;
        bool restore = restoreAmbient && Override != null && storage != null;
        Override = null;
        _storage = null;
        _cameraRoom = _lastNative = null;
        if (restore && storage!.ListenerCurrentRoom is { } native)
            announce(native, storage.ListenerCurrentOutdoorRoomID);
    }

    private static string Describe(ISpatialAudioRoom? room) =>
        room == null ? "none" : $"{room.Name}[id={room.ID}, type={room.Type}, valid={room.IsValid}]";
}
