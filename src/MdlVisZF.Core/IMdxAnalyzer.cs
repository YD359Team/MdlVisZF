using System.Runtime.Loader;

namespace MdlVisZF.Core;

/// <summary>Experimental contract for a trusted, synchronous MDX index analyzer.</summary>
public interface IMdxAnalyzer
{
    string Analyze(MdxIndex model);
}

public static class AnalyzerHost
{
    /// <summary>Runs a user-selected DLL with full process privileges. This is not a sandbox.</summary>
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Loading a third-party assembly requires an untrimmed desktop host.")]
    public static string RunTrusted(string path, MdxIndex model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var context = new AssemblyLoadContext("MDX analyzer", isCollectible: true);
        try
        {
            var assembly = context.LoadFromAssemblyPath(Path.GetFullPath(path));
            var candidates = assembly.GetExportedTypes().Where(t =>
                t.IsClass && !t.IsAbstract && !t.ContainsGenericParameters &&
                typeof(IMdxAnalyzer).IsAssignableFrom(t) &&
                t.GetConstructor(Type.EmptyTypes) != null).ToArray();
            if (candidates.Length != 1)
                throw new InvalidDataException("Expected one public IMdxAnalyzer with a public parameterless constructor.");

            var analyzer = (IMdxAnalyzer)Activator.CreateInstance(candidates[0])!;
            return analyzer.Analyze(model) ?? throw new InvalidDataException("Analyzer returned no report.");
        }
        finally
        {
            context.Unload();
        }
    }
}
