using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Horizon;

internal static class DynamicMapsCompatibility
{
    private const string MapScreen = "DynamicMaps.UI.ModdedMapScreen";
    private const string MainController = "DynamicMaps.UI.Components.MainMapController";
    private const string MiniController = "DynamicMaps.UI.Components.MiniMapController";
    private const string MapView = "DynamicMaps.UI.Components.MapView";
    private const string Marker = "DynamicMaps.UI.Components.PlayerMapMarker";

    // Native support was introduced in 1.3.1. Probe the contract so compatible forks
    // can use it too. An incomplete native API must not fall back to the old transpilers.
    internal static bool HasNativeCameraMarker(Assembly maps)
    {
        var support = maps.GetType("DynamicMaps.ExternalModSupport.FreecamSupport");
        if (support == null) return false;
        var viewpoint = maps.GetType("DynamicMaps.ExternalModSupport.MapViewpoint", true)!;
        var method = support.GetMethod("TryGetCameraViewpoint", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
            null, new[] { viewpoint.MakeByRefType() }, null);
        if (method?.ReturnType != typeof(bool) || !method.GetParameters()[0].IsOut)
            throw new MissingMethodException(support.FullName, "TryGetCameraViewpoint(out MapViewpoint)");
        return true;
    }

    internal static MethodInfo[] ResolveDisplayMethods(Assembly maps)
    {
        bool separateControllers = maps.GetType(MainController) != null || maps.GetType(MiniController) != null;
        return DisplayMethods(separateControllers).Select(target => {
            var type = maps.GetType(target.Type, true)!;
            bool factory = target.Type == Marker && target.Method == "Create";
            var flags = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic |
                (factory ? BindingFlags.Static : BindingFlags.Instance);
            var method = type.GetMethods(flags).SingleOrDefault(m => m.Name == target.Method &&
                !m.ContainsGenericParameters && m.ReturnType == (factory ? type : typeof(void)) &&
                m.GetParameters().Select(p => p.ParameterType.FullName).SequenceEqual(target.Parameters));
            return method ?? throw new MissingMethodException(type.FullName, target.Method + "(" + string.Join(", ", target.Parameters) + ")");
        }).ToArray();
    }

    internal static IEnumerable<(string Type, string Method, string[] Parameters)> DisplayMethods(bool separateControllers)
    {
        if (separateControllers)
        {
            yield return (MainController, "UpdateMap", new[] { MapView, "EFT.Player", "System.Single", "System.Boolean", "System.Boolean", "System.Boolean" });
            yield return (MainController, "Center", new[] { "EFT.Player", "System.Boolean" });
            yield return (MainController, "SelectPlayerLevel", new[] { MapView, "EFT.Player" });
            yield return (MiniController, "UpdateMap", new[] { MapView, "EFT.Player", "System.Single", "System.Boolean" });
        }
        else
        {
            yield return (MapScreen, "OnShowInRaid", new[] { "System.Boolean" });
            yield return (MapScreen, "CenterOnPlayer", new[] { "System.Boolean" });
            yield return (MapScreen, "OnZoomMain", Array.Empty<string>());
            yield return (MapScreen, "OnZoomMini", Array.Empty<string>());
        }
        yield return (Marker, "Create", new[] { "EFT.IPlayer", "UnityEngine.GameObject", "System.String", "UnityEngine.Color", "System.String", "UnityEngine.Vector2", "System.Single", "System.Single" });
        yield return (Marker, "LateUpdate", Array.Empty<string>());
        yield return ("DynamicMaps.UI.Controls.PlayerPositionText", "Update", Array.Empty<string>());
        yield return ("DynamicMaps.PlayerDotSpawner", "Update", Array.Empty<string>());
    }

    // 1.3.0's main map reads the player both for selecting the floor and for peek zoom.
    internal static int PositionReads(string? type, string method) =>
        type == MainController && method == "UpdateMap" ? 2 : 1;
}
