using System.Runtime.Loader;
using Horizon;
using Mono.Cecil;

internal static class DynamicMapsProbeTests
{
    internal static bool Run(string gameRoot, AssemblyDefinition maps, Action<bool, string> check)
    {
        using var copy = new MemoryStream();
        maps.Write(copy);
        copy.Position = 0;
        using var variant = AssemblyDefinition.ReadAssembly(copy, new ReaderParameters { AssemblyResolver = maps.MainModule.AssemblyResolver });
        var plugin = variant.MainModule.GetType("DynamicMaps.Plugin");
        var metadata = plugin.CustomAttributes.Single(a => a.AttributeType.FullName == "BepInEx.BepInPlugin");
        var published = Version.Parse((string)metadata.ConstructorArguments[2].Value);
        var cameraSupport = plugin.Module.GetType("DynamicMaps.ExternalModSupport.FreecamSupport");
        bool native = published >= new Version(1, 3, 1) || cameraSupport != null;
        void Probe(Version reported, bool expectNative)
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
                check(DynamicMapsCompatibility.UsesNativeTracking(reported, assembly) == expectNative,
                    $"Select the expected tracking for Dynamic Maps {reported}");
                if (!expectNative)
                    check(DynamicMapsCompatibility.ResolveDisplayMethods(assembly).Length == 8, "All legacy display hooks resolve");
            }
            finally { context.Unload(); }
        }

        Probe(published, native);
        Probe(new Version(99, 0, 0), true);
        if (native)
        {
            if (cameraSupport != null)
            {
                Probe(new Version(1, 3, 0), true); // Older fork with backported native tracking.
                cameraSupport.Name = "RenamedCameraSupport";
            }
            Probe(new Version(1, 3, 1), true);
            Probe(new Version(99, 0, 0), true);
            return true;
        }
        var target = variant.MainModule.GetType("DynamicMaps.PlayerDotSpawner").Methods.Single(m => m.Name == "Update" && m.Parameters.Count == 0);
        target.Parameters.Add(new ParameterDefinition(variant.MainModule.TypeSystem.Boolean));
        try { Probe(published, false); throw new Exception("Accepted an incompatible map method signature"); }
        catch (MissingMethodException e) { check(e.Message.Contains("PlayerDotSpawner") && e.Message.Contains("Update"), "Warn with the missing method's name"); }
        target.Name = "NewUpdate";
        try { Probe(published, false); throw new Exception("Accepted a missing map method"); }
        catch (MissingMethodException e) { check(e.Message.Contains("PlayerDotSpawner"), "Reject a missing target before installing any hooks"); }
        return false;
    }
}
