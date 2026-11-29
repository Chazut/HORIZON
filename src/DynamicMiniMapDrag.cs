using System;
using System.Reflection;
using BepInEx.Configuration;
using UnityEngine;

namespace Horizon;

// Move the peek container only while it hosts the spectator minimap. DynamicMaps
// keeps full ownership of its viewport, animation, and normal raid settings.
internal sealed class DynamicMiniMapDrag
{
    private readonly object _plugin;
    private readonly FieldInfo _map, _mask;
    private readonly PropertyInfo _mode;
    private readonly object _miniMode;
    private readonly Type _peekType;
    private readonly ConfigEntry<Vector2> _position;
    private readonly Vector3[] _corners = new Vector3[4];
    private RectTransform? _host, _viewport, _canvasParent;
    private Canvas? _canvas;
    private Camera? EventCamera => _canvas != null && _canvas.renderMode != RenderMode.ScreenSpaceOverlay ? _canvas.worldCamera : null;
    private Vector2 _origin, _bottomLeft, _available, _grab, _preview;
    private int _control;
    private bool _moved;

    private readonly FieldInfo? _peek;
    private readonly PropertyInfo? _positionHotkey;
    private readonly MethodInfo? _cancelRaidEdit;
    private readonly FieldInfo? _configuredHotkey;
    private Component? _shortcutOwner;
    private Func<KeyboardShortcut>? _getShortcut;
    private Action<KeyboardShortcut>? _setShortcut;

    internal DynamicMiniMapDrag(object plugin, Type peekType, ConfigEntry<Vector2> position, bool nativeMarker)
    {
        _plugin = plugin;
        _peekType = peekType;
        _position = position;
        const BindingFlags instance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        _map = plugin.GetType().GetField("Map", instance) ?? throw new MissingFieldException("DynamicMaps.Map");
        _mask = _map.FieldType.GetField("_scrollMask", instance) ?? throw new MissingFieldException("_scrollMask");
        if (!typeof(Component).IsAssignableFrom(_map.FieldType) || !typeof(Component).IsAssignableFrom(_mask.FieldType))
            throw new InvalidOperationException("DynamicMaps viewport is no longer a Unity component.");
        var mode = _map.FieldType.GetProperty("DisplayMode", instance);
        _mode = mode ?? _map.FieldType.GetProperty("ShowingMiniMap", instance) ?? throw new MissingMemberException("Minimap visibility");
        if (!_mode.CanRead || _mode.GetIndexParameters().Length != 0 || (mode == null && _mode.PropertyType != typeof(bool)))
            throw new InvalidOperationException("Unexpected DynamicMaps minimap visibility property.");
        _miniMode = mode == null ? true : Enum.Parse(mode.PropertyType, "Mini");
        if (nativeMarker)
        {
            _peek = _map.FieldType.GetField("_peekComponent", instance);
            _positionHotkey = peekType.GetProperty("PositionHotkey", instance);
            _cancelRaidEdit = peekType.GetMethod("CancelMiniMapPositionEdit", instance, null, Type.EmptyTypes, null);
            _configuredHotkey = peekType.Assembly.GetType("DynamicMaps.Config.Settings")?.GetField("MiniMapPositionHotkey");
            if (_peek?.FieldType != peekType || _positionHotkey?.PropertyType != typeof(KeyboardShortcut) ||
                !_positionHotkey.CanRead || !_positionHotkey.CanWrite || _cancelRaidEdit?.ReturnType != typeof(void) ||
                _configuredHotkey?.FieldType != typeof(ConfigEntry<KeyboardShortcut>) || !_configuredHotkey.IsStatic)
                throw new MissingMemberException("DynamicMaps minimap position editor");
        }
    }

    internal void Update()
    {
        var map = _map.GetValue(_plugin) as Component;
        if (_peek != null) HoldRaidShortcut(map == null ? null : _peek.GetValue(map) as Component);
        if (map == null || !map.gameObject.activeInHierarchy || !_miniMode.Equals(_mode.GetValue(map)) ||
            map.transform.parent is not RectTransform host)
        {
            RestoreViewport();
            return;
        }
        if (_host != host || _viewport == null)
        {
            RestoreViewport();
            if (host.GetComponent(_peekType) == null || (_mask.GetValue(map) as Component)?.transform is not RectTransform viewport) return;
            _host = host;
            _viewport = viewport;
            _origin = host.anchoredPosition;
        }
        if (host.parent is not RectTransform parent) { RestoreViewport(); return; }
        if (_canvasParent != parent)
        {
            _canvasParent = parent;
            _canvas = host.GetComponentInParent<Canvas>()?.rootCanvas;
        }
        var camera = EventCamera;
        _viewport.GetWorldCorners(_corners);
        var min = RectTransformUtility.WorldToScreenPoint(camera, _corners[0]);
        var max = RectTransformUtility.WorldToScreenPoint(camera, _corners[2]);
        _available = new Vector2(SpectatorInterface.Available(Screen.width, max.x - min.x, 0),
            SpectatorInterface.Available(Screen.height, max.y - min.y, 0));
        var position = _moved ? _preview : _position.Value;
        _bottomLeft = new Vector2(SpectatorInterface.Position(position.x, _available.x, 0),
            SpectatorInterface.Position(position.y, _available.y, 0));
        if ((_bottomLeft - min).sqrMagnitude > .01f &&
            RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, min, camera, out var from) &&
            RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, _bottomLeft, camera, out var to))
            host.anchoredPosition += to - from;
    }

    internal void Handle(bool interactive, bool panelUnderMouse)
    {
        int id = GUIUtility.GetControlID(82144, FocusType.Passive);
        if (!interactive || _host == null || _viewport == null || !_viewport.gameObject.activeInHierarchy ||
            (_control != 0 && GUIUtility.hotControl != _control))
        { Cancel(); return; }
        var ev = Event.current;
        var mouse = new Vector2(ev.mousePosition.x, Screen.height - ev.mousePosition.y);
        if (ev.type == EventType.MouseDown && ev.button == 0 && !panelUnderMouse && GUIUtility.hotControl == 0)
        {
            if (!RectTransformUtility.RectangleContainsScreenPoint(_viewport, mouse, EventCamera)) return;
            _grab = mouse - _bottomLeft;
            _control = GUIUtility.hotControl = id;
        }
        else if (_control != 0 && (ev.type == EventType.MouseDrag || ev.rawType == EventType.MouseUp))
        {
            _moved |= ev.type == EventType.MouseDrag;
            if (_moved)
            {
                var min = mouse - _grab;
                _preview = new Vector2(SpectatorInterface.Normalize(min.x, _available.x, 0),
                    SpectatorInterface.Normalize(min.y, _available.y, 0));
                if (ev.rawType == EventType.MouseUp) _position.Value = _preview;
            }
            if (ev.rawType == EventType.MouseUp) Cancel();
        }
        else return;
        ev.Use();
    }

    internal void Cancel()
    {
        if (_control != 0 && GUIUtility.hotControl == _control) GUIUtility.hotControl = 0;
        _control = 0;
        _moved = false;
    }

    // The native editor saves to the normal raid profile. While spectating only
    // HORIZON's drag handles the minimap. Leave the BepInEx binding itself alone.
    private void HoldRaidShortcut(Component? peek)
    {
        if (_shortcutOwner != peek)
        {
            ReleaseRaidShortcut();
            if (peek == null) return;
            _cancelRaidEdit!.Invoke(peek, null);
            _getShortcut = (Func<KeyboardShortcut>)_positionHotkey!.GetMethod!.CreateDelegate(typeof(Func<KeyboardShortcut>), peek);
            _setShortcut = (Action<KeyboardShortcut>)_positionHotkey.SetMethod!.CreateDelegate(typeof(Action<KeyboardShortcut>), peek);
            _shortcutOwner = peek;
        }
        if (peek != null && _getShortcut!().MainKey != KeyCode.None)
            _setShortcut!(KeyboardShortcut.Empty);
    }

    private void ReleaseRaidShortcut()
    {
        if (_shortcutOwner != null && _getShortcut!().MainKey == KeyCode.None &&
            _configuredHotkey!.GetValue(null) is ConfigEntry<KeyboardShortcut> configured)
            _setShortcut!(configured.Value);
        _shortcutOwner = null;
        _getShortcut = null;
        _setShortcut = null;
    }

    internal void Restore()
    {
        ReleaseRaidShortcut();
        RestoreViewport();
    }

    private void RestoreViewport()
    {
        Cancel();
        if (_host != null) _host.anchoredPosition = _origin;
        _host = null;
        _viewport = null;
        _canvasParent = null;
        _canvas = null;
    }
}
