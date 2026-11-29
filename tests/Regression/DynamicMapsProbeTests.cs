using System.Runtime.Loader;
using Horizon;
using Mono.Cecil;

internal static class DynamicMapsProbeTests
{
    internal static void Run(string gameRoot, AssemblyDefinition maps, Action<bool, string> check)
    {
        using var copy = new MemoryStream();
        maps.Write(copy);
        copy.Position = 0;
        using var variant = AssemblyDefinition.ReadAssembly(copy, new ReaderParameters { AssemblyResolver = maps.MainModule.AssemblyResolver });
        var plugin = variant.MainModule.GetType("DynamicMaps.Plugin");
        var metadata = plugin.CustomAttributes.Single(a => a.AttributeType.FullName == "BepInEx.BepInPlugin");
        metadata.ConstructorArguments[2] = new CustomAttributeArgument(variant.MainModule.TypeSystem.String, "99.0.0");
        variant.Name.Version = new Version(99, 0, 0, 0);

        bool native = plugin.Module.GetType("DynamicMaps.ExternalModSupport.FreecamSupport") != null;
        void Probe()
        {
            using var image = new MemoryStream();
            variant.Write(image);
            image.Position = 0;
            var context = new AssemblyLoadContext("DynamicMaps API probe", isCollectible: true);
            context.Resolving += (owner, name) => {
                var dirs = new[] { "BepInEx/core", "EscapeFromTarkov_Data/Managed", "BepInEx/plugins/spt" };
                string? file = dirs.Select(dir => Path.Combine(gameRoot, dir, name.Name + ".dll")).FirstOrDefault(File.Exists);
                return file == null ? null : owner.LoadFromAssemblyPath(Path.GetFullPath(file));
            };
            try
            {
                var assembly = context.LoadFromStream(image);
                check(DynamicMapsCompatibility.HasNativeCameraMarker(assembly) == native,
                    "Select native or legacy tracking from the API even when the version number changes");
                if (!native)
                    check(DynamicMapsCompatibility.ResolveDisplayMethods(assembly).Length == 8, "All legacy display hooks resolve");
            }
            finally { context.Unload(); }
        }

        Probe();
        if (native)
        {
            var method = variant.MainModule.GetType("DynamicMaps.ExternalModSupport.FreecamSupport").Methods.Single(m => m.Name == "TryGetCameraViewpoint");
            method.Parameters[0].IsOut = false;
            try { Probe(); throw new Exception("Accepted an incompatible native camera API"); }
            catch (MissingMethodException e) { check(e.Message.Contains("TryGetCameraViewpoint"), "An incompatible native API never selects legacy hooks"); }
            return;
        }
        var target = variant.MainModule.GetType("DynamicMaps.PlayerDotSpawner").Methods.Single(m => m.Name == "Update" && m.Parameters.Count == 0);
        target.Parameters.Add(new ParameterDefinition(variant.MainModule.TypeSystem.Boolean));
        try { Probe(); throw new Exception("Accepted an incompatible map method signature"); }
        catch (MissingMethodException e) { check(e.Message.Contains("PlayerDotSpawner") && e.Message.Contains("Update"), "Warn with the missing method's name"); }
        target.Name = "NewUpdate";
        try { Probe(); throw new Exception("Accepted a missing map method"); }
        catch (MissingMethodException e) { check(e.Message.Contains("PlayerDotSpawner"), "Reject a missing target before installing any hooks"); }
    }
}
