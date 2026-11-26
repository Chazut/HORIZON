using System;
using Audio.SpatialSystem;
using Audio.SpatialSystem.Data;
using Comfort.Common;
using EFT.GlobalEvents;
using EFT.GlobalEvents.AudioEvents;
using HarmonyLib;
using UnityEngine;

namespace Horizon;

public sealed partial class Plugin
{
    private readonly SpectatorAcousticRooms _acousticRooms = new();
    private SpatialAudioSystem? _acousticSystem;
    private AccessTools.FieldRef<SpatialAudioSystem, AudioRoomStorage>? _roomStorage;
    private bool _acousticsFailed, _waitingForRooms;

    private void InstallSpectatorAcoustics()
    {
        try
        {
            var type = typeof(SpatialAudioSystem);
            var storage = AccessTools.FieldRefAccess<SpatialAudioSystem, AudioRoomStorage>("_audioRoomStorage");
            _harmony.Patch(AccessTools.PropertyGetter(type, nameof(SpatialAudioSystem.ListenerCurrentRoom)),
                postfix: new HarmonyMethod(typeof(Plugin), nameof(ListenerRoomPostfix)));
            _harmony.Patch(AccessTools.PropertyGetter(type, nameof(SpatialAudioSystem.ListenerCurrentOutdoorRoomID)),
                postfix: new HarmonyMethod(typeof(Plugin), nameof(ListenerOutdoorPostfix)));
            _roomStorage = storage;
        }
        catch (Exception e) { Logger.LogWarning($"Spectator acoustics unavailable: {e.GetBaseException().Message}"); }
    }

    private static void ListenerRoomPostfix(SpatialAudioSystem __instance, ref ISpatialAudioRoom __result)
    {
        var plugin = _instance;
        if (ReferenceEquals(plugin?._acousticSystem, __instance) && plugin!._acousticRooms.Override is { } room)
            __result = room;
    }

    private static void ListenerOutdoorPostfix(SpatialAudioSystem __instance, ref int __result)
    {
        var plugin = _instance;
        if (ReferenceEquals(plugin?._acousticSystem, __instance) && plugin!._acousticRooms.Override != null)
            __result = plugin._acousticRooms.Outdoor;
    }

    private void UpdateSpectatorAcoustics()
    {
        if (_roomStorage == null || _acousticsFailed) return;
        var camera = _camera.Camera;
        if ((!_session.Extracted && !_fikaExtracted) || _preparedEnd || _quitting || camera == null || !camera.isActiveAndEnabled)
        {
            if (!ReferenceEquals(_acousticSystem, null)) ClearSpectatorAcoustics();
            return;
        }
        try
        {
            var system = SpatialAudioSystem.Initialized && MonoBehaviourSingleton<SpatialAudioSystem>.Instantiated
                ? MonoBehaviourSingleton<SpatialAudioSystem>.Instance : null;
            if (!ReferenceEquals(system, _acousticSystem))
            {
                _acousticRooms.Clear(false, AnnounceRoom);
                _acousticSystem = system;
            }
            if (system == null || _roomStorage(system) is not { } storage)
            {
                _acousticRooms.Clear(false, AnnounceRoom);
                if (!_waitingForRooms) Logger.LogInfo("Spectator acoustics: waiting for Tarkov's room storage.");
                _waitingForRooms = true;
                return;
            }
            _waitingForRooms = false;
            _acousticRooms.Observe(storage, camera.transform.position, Time.unscaledTime, _physicsInfo, AnnounceRoom);
        }
        catch (Exception e)
        {
            ClearSpectatorAcoustics();
            _acousticsFailed = true;
            Logger.LogWarning($"Spectator acoustics stopped for this session: {e.GetBaseException().Message}");
        }
    }

    private void ClearSpectatorAcoustics()
    {
        var system = _acousticSystem;
        _acousticSystem = null;
        _acousticsFailed = _waitingForRooms = false;
        try
        {
            bool restore = !_quitting && system != null && SpatialAudioSystem.Initialized &&
                MonoBehaviourSingleton<SpatialAudioSystem>.Instantiated && ReferenceEquals(system, MonoBehaviourSingleton<SpatialAudioSystem>.Instance);
            _acousticRooms.Clear(restore, AnnounceRoom);
        }
        catch (Exception e) { Logger.LogWarning($"Spectator ambient restoration: {e.GetBaseException().Message}"); }
    }

    private static void AnnounceRoom(ISpatialAudioRoom room, int outdoor)
    {
        GlobalEventsController.CreateEvent<MyPlayerRoomChangedEvent>().Invoke(room, room.ID, room.Type, outdoor,
            room.IsValid ? EPlayerRoomInteractionState.Enter : EPlayerRoomInteractionState.Exit);
    }
}
