using System.ComponentModel;

[assembly: System.Reflection.Metadata.MetadataUpdateHandler(typeof(Khamsin.HotReload.KhamsinMetadataUpdateHandler))]

namespace Khamsin.HotReload;

/// <summary>
/// Called by the runtime after a hot reload delta is applied. Class lists produced by the old code
/// are still in the merge cache, and the edit may have added classes the stylesheet lacks.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class KhamsinMetadataUpdateHandler
{
    internal static event Action? Updated;

    public static void ClearCache(Type[]? updatedTypes) => KhamsinMerger.ClearCache();

    public static void UpdateApplication(Type[]? updatedTypes) => Updated?.Invoke();
}
