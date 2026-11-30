using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace Horizon;

// All messages go to ODT's private minimap WebView. Neither the Satellite reporter
// nor its server sees a spectator pose, including when a Fika client watches a bot.
internal sealed class SatelliteMinimap : IDisposable
{
    internal const string PluginId = "com.odt.satelliteoverlay";
    private const string Channel = "horizon.camera";
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private readonly Harmony _hooks = new("com.chazut.horizon.satelliteoverlay");
    private readonly BaseUnityPlugin _plugin;
    private readonly FieldInfo _minimap, _hud;
    private readonly MethodInfo _postMethod;
    private readonly ConfigEntry<Vector2> _position;
    private readonly ConfigEntry<int> _size;
    private readonly ConfigEntry<bool> _shown;
    private readonly Action<string> _warn;
    private readonly DraggablePanel _drag = new();
    private Action<string, string>? _post;
    private object? _boundHud;
    private bool _active;
    private float _next;
    private float _refresh;
    private Vector3 _lastPoint;
    private Vector2 _lastOffset;
    private float _lastYaw;
    private string? _lastLocation;
    private static SatelliteMinimap? _owner;
    private static string _tag = "";

    internal SatelliteMinimap(BaseUnityPlugin plugin, ConfigEntry<Vector2> position, Action<string> warn)
    {
        _plugin = plugin;
        _position = position;
        _warn = warn;
        if (!plugin.Config.TryGetEntry("1. Minimap", "Size (px)", out _size) ||
            !plugin.Config.TryGetEntry("1. Minimap", "Show the minimap", out _shown))
            throw new MissingMemberException("SatelliteOverlay minimap settings");
        var type = plugin.GetType();
        _minimap = type.GetField("minimap", Instance) ?? throw new MissingFieldException(type.Name, "minimap");
        _hud = _minimap.FieldType.GetField("hud", Instance) ?? throw new MissingFieldException("Minimap.hud");
        _postMethod = _hud.FieldType.GetMethod("Post", new[] { typeof(string), typeof(string) })
            ?? throw new MissingMethodException("IWebOverlay.Post");
        if (_postMethod.ReturnType != typeof(void)) throw new MissingMethodException("void IWebOverlay.Post");
        var proxy = type.Assembly.GetType("SatelliteOverlay.Client.Proxy.SatelliteProxy", true)!;
        var inject = proxy.GetMethod("Inject", Instance, null, new[] { typeof(string), typeof(string) }, null);
        var update = _minimap.FieldType.GetMethod("Update", Instance, null, Type.EmptyTypes, null);
        if (inject?.ReturnType != typeof(string) || update?.ReturnType != typeof(void))
            throw new MissingMethodException("SatelliteOverlay page or visibility hook");
        using var js = typeof(SatelliteMinimap).Assembly.GetManifestResourceStream("Horizon.SatelliteMinimap.js")
            ?? throw new InvalidDataException("HORIZON's Satellite minimap adapter is missing.");
        using var reader = new StreamReader(js);
        _tag = "<script>" + reader.ReadToEnd() + "</script>";
        try
        {
            _hooks.Patch(update, transpiler: new HarmonyMethod(typeof(SatelliteMinimap), nameof(MinimapVisibility)));
            _hooks.Patch(inject, postfix: new HarmonyMethod(typeof(SatelliteMinimap), nameof(AddAdapter)));
            _owner = this;
        }
        catch { _hooks.UnpatchSelf(); throw; }
    }

    // ODT also uses GameplayVisible for the interactive flyout and its input handling.
    // Extend only the one call inside Minimap.Update, retaining ODT's toggle and hide rules.
    private static IEnumerable<CodeInstruction> MinimapVisibility(IEnumerable<CodeInstruction> instructions)
    {
        int matches = 0;
        foreach (var instruction in instructions)
        {
            yield return instruction;
            if (instruction.opcode == OpCodes.Call && instruction.operand is MethodInfo m &&
                m.DeclaringType?.FullName == "SatelliteOverlay.Client.Game.RaidState" && m.IsStatic &&
                m.Name == "get_GameplayVisible" && m.ReturnType == typeof(bool) && m.GetParameters().Length == 0)
            {
                matches++;
                yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(SatelliteMinimap), nameof(Visible)));
            }
        }
        if (matches != 1) throw new MissingMethodException("SatelliteOverlay minimap visibility check");
    }

    private static bool Visible(bool native) => native || _owner?._active == true;

    private static void AddAdapter(string __1, ref string __result)
    {
        if (__1 != "mini") return;
        int end = __result.IndexOf("</head>", StringComparison.OrdinalIgnoreCase);
        if (end >= 0) __result = __result.Insert(end, _tag);
    }

    internal bool Due(float now)
    {
        if (!_shown.Value) { Restore(); return false; }
        if (now < _next) return false;
        _next = now + .1f;
        return true;
    }

    internal void Track(Vector3 point, float yaw, string location)
    {
        var minimap = _minimap.GetValue(_plugin);
        var hud = minimap == null ? null : _hud.GetValue(minimap);
        if (hud == null) { Restore(); return; }
        bool newHud = !ReferenceEquals(hud, _boundHud);
        if (newHud)
        {
            _post = (Action<string, string>)_postMethod.CreateDelegate(typeof(Action<string, string>), hud);
            _boundHud = hud;
        }
        var anchor = _drag.Position(_position);
        float left = SpectatorInterface.Position(anchor.x, SpectatorInterface.Available(Screen.width, _size.Value, 0), 0);
        float top = SpectatorInterface.Position(1f - anchor.y, SpectatorInterface.Available(Screen.height, _size.Value, 0), 0);
        var offset = new Vector2(left, top);
        float now = Time.unscaledTime;
        // A periodic refresh also initializes a reloaded WebView while the camera stands still.
        if (_active && !newHud && now < _refresh && point == _lastPoint && yaw == _lastYaw &&
            offset == _lastOffset && location == _lastLocation) return;
        _post!(Channel, FormattableString.Invariant($"{point.x:F2}|{point.z:F2}|{point.y:F2}|{yaw:F1}|{left:F0}|{top:F0}|{location}"));
        _lastPoint = point;
        _lastYaw = yaw;
        _lastOffset = offset;
        _lastLocation = location;
        _refresh = now + 1f;
        _active = true;
    }

    internal void HandleDrag(bool interactive)
    {
        if (!_active) return;
        _drag.Place(82145, _size.Value, _size.Value, 1, _position, interactive, minimap: true);
    }

    internal void CancelDrag() => _drag.Reset();
    internal void Restore()
    {
        if (!_active) return;
        _active = false;
        _next = 0;
        _drag.Reset();
        try { _post?.Invoke(Channel, ""); }
        catch (Exception e) { _warn("Could not reset the SatelliteOverlay minimap: " + e.GetBaseException().Message); }
    }

    public void Dispose()
    {
        Restore();
        _owner = null;
        _hooks.UnpatchSelf();
    }
}
