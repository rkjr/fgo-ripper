using System.Text.Json;
using AssetsTools.NET;
using AssetsTools.NET.Texture;
using FgoRipper.Core.Unity;

namespace FgoRipper.Core.Extract;

/// <summary>
/// Writes one decrypted bundle to disk: textures, meshes, particle systems, materials,
/// MonoBehaviour payloads, an asset inventory, and the GameObject hierarchy.
/// </summary>
/// <remarks>
/// Object data is read through embedded type trees, so the same code handles servant
/// rigs, effect bundles, and UI bundles. Class ids are used only for routing and for
/// reading the fixed MonoBehaviour header.
/// <para>
/// Components such as <c>ParticleSystem</c> have no name field and are named after
/// their owning GameObject.
/// </para>
/// </remarks>
public static class BundleExtractor
{
    private const int GameObjectClass = 1;
    private const int TransformClass = 4;
    private const int MaterialClass = 21;
    private const int Texture2DClass = 28;
    private const int MonoBehaviourClass = 114;
    private const int MonoScriptClass = 115;
    private const int MeshClass = 43;
    private const int ParticleSystemClass = 198;

    // A MonoBehaviour header has fixed fields even though its body layout lives in the
    // game assembly: PPtr m_GameObject, bool m_Enabled (+pad), PPtr m_Script, string
    // m_Name. The two path ids identify the owner and script class.
    private const int MonoBehaviourGameObjectOffset = 4;
    private const int MonoBehaviourScriptOffset = 20;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
    };

    public static ExtractionResult Extract(
        UnityAssetBundle bundle,
        string directory,
        ExtractionOptions options,
        Action<string>? report = null)
    {
        ArgumentNullException.ThrowIfNull(bundle);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);

        Directory.CreateDirectory(directory);

        var classNames = bundle.AssetInfos
            .ToDictionary(info => info.PathId, info => UnityAssetBundle.ClassName(info.TypeId));

        // GameObjects first: they own the names every other component is filed under.
        var gameObjectNames = new Dictionary<long, string>();
        var gameObjectComponents = new Dictionary<long, List<long>>();

        foreach (var info in bundle.AssetInfos)
        {
            if (info.TypeId != GameObjectClass)
            {
                continue;
            }

            var field = TryRead(bundle, info, report);
            if (field is not null)
            {
                gameObjectNames[info.PathId] = ValueFields.TryString(field, "m_Name") ?? $"gameobject_{info.PathId}";
                gameObjectComponents[info.PathId] = ComponentPathIds(field);
            }
        }

        // Script class names, used to name and route MonoBehaviour payloads.
        var scriptNames = new Dictionary<long, ScriptInfo>();

        foreach (var info in bundle.AssetInfos)
        {
            if (info.TypeId != MonoScriptClass)
            {
                continue;
            }

            var field = TryRead(bundle, info, report);
            if (field is null)
            {
                continue;
            }

            scriptNames[info.PathId] = new ScriptInfo(
                ValueFields.TryString(field, "m_ClassName") ?? "Unknown",
                ValueFields.TryString(field, "m_AssemblyName") ?? string.Empty,
                ValueFields.TryString(field, "m_Namespace") ?? string.Empty);
        }

        var texturesDir = Path.Combine(directory, "textures");
        var meshesDir = Path.Combine(directory, "meshes");
        var scriptsDir = Path.Combine(directory, "monobehaviours");
        var vfxDir = Path.Combine(directory, "vfx");
        var materialsDir = Path.Combine(directory, "materials");

        var assets = new List<ExtractedAsset>(bundle.AssetInfos.Count);
        var transforms = new Dictionary<long, TransformNode>();
        var usedNames = new HashSet<string>(StringComparer.Ordinal);

        var textureCount = 0;
        var meshCount = 0;
        var particleCount = 0;
        var materialCount = 0;
        var skippedCount = 0;
        long bytesWritten = 0;

        foreach (var info in bundle.AssetInfos)
        {
            var className = classNames[info.PathId];

            if (info.TypeId == GameObjectClass)
            {
                var gameObjectName = gameObjectNames.GetValueOrDefault(info.PathId, $"gameobject_{info.PathId}");
                assets.Add(new ExtractedAsset(info.PathId, info.TypeId, className, gameObjectName, null));
                continue;
            }

            if (info.TypeId == MonoBehaviourClass)
            {
                var exported = ExportMonoBehaviour(
                    bundle, info, gameObjectNames, scriptNames, scriptsDir,
                    options.MonoBehaviourPayloads, usedNames, out var scriptName);

                if (exported is null)
                {
                    skippedCount++;
                }

                bytesWritten += exported is null ? 0 : new FileInfo(exported).Length;

                assets.Add(new ExtractedAsset(
                    info.PathId,
                    info.TypeId,
                    className,
                    scriptName,
                    exported is null ? null : Relative(directory, exported),
                    exported is null
                        ? "payload not written"
                        : "header decoded; body layout lives in the game's assembly"));

                continue;
            }

            var field = TryRead(bundle, info, report);
            if (field is null)
            {
                skippedCount++;
                continue;
            }

            var name = ValueFields.TryString(field, "m_Name")
                ?? ResolveOwnerName(field, gameObjectNames)
                ?? $"{className.ToLowerInvariant()}_{info.PathId}";

            string? written = null;

            try
            {
                switch (info.TypeId)
                {
                    case Texture2DClass when options.Textures:
                        written = WriteTexture(bundle, field, texturesDir, name, info.PathId, usedNames);
                        if (written is not null)
                        {
                            textureCount++;
                            bytesWritten += new FileInfo(written).Length;
                        }

                        break;

                    case MeshClass when options.Meshes:
                        {
                            var meshPath = UniquePath(meshesDir, name, info.PathId, ".obj", usedNames);
                            if (MeshReader.WriteObj(field, meshPath) is not null)
                            {
                                written = meshPath;
                                meshCount++;
                                bytesWritten += new FileInfo(meshPath).Length;
                            }

                            break;
                        }

                    case ParticleSystemClass when options.Vfx:
                        written = WriteJson(field, vfxDir, name, info.PathId, usedNames);
                        particleCount++;
                        bytesWritten += new FileInfo(written).Length;
                        break;

                    case MaterialClass when options.Materials:
                        written = WriteJson(field, materialsDir, name, info.PathId, usedNames);
                        materialCount++;
                        bytesWritten += new FileInfo(written).Length;
                        break;

                    case TransformClass:
                        transforms[info.PathId] = new TransformNode(
                            ValueFields.TryPathId(field, "m_GameObject"),
                            ValueFields.TryPathId(field, "m_Father"));
                        break;
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // One malformed asset must not cost the rest of the bundle.
                skippedCount++;
                report?.Invoke($"{info.PathId}: export failed ({ex.GetType().Name}: {ex.Message})");
            }

            assets.Add(new ExtractedAsset(
                info.PathId,
                info.TypeId,
                className,
                name,
                written is null ? null : Relative(directory, written)));
        }

        File.WriteAllText(
            Path.Combine(directory, "assets.json"),
            JsonSerializer.Serialize(assets, JsonOptions));

        if (options.Hierarchy)
        {
            var hierarchy = BuildHierarchy(gameObjectNames, gameObjectComponents, transforms, classNames);
            var path = Path.Combine(directory, "hierarchy.json");
            File.WriteAllText(path, JsonSerializer.Serialize(hierarchy, JsonOptions));
            bytesWritten += new FileInfo(path).Length;
        }

        return new ExtractionResult(
            assets.Count,
            textureCount,
            meshCount,
            particleCount,
            materialCount,
            bytesWritten,
            skippedCount);
    }

    /// <summary>Reads the fixed MonoBehaviour header, resolves the script class, and writes the payload verbatim.</summary>
    private static string? ExportMonoBehaviour(
        UnityAssetBundle bundle,
        AssetFileInfo info,
        Dictionary<long, string> gameObjectNames,
        Dictionary<long, ScriptInfo> scriptNames,
        string directory,
        bool writePayload,
        HashSet<string> usedNames,
        out string displayName)
    {
        displayName = $"monobehaviour_{info.PathId}";
        string? path = null;

        try
        {
            var raw = bundle.ReadRawBytes(info);
            long scriptPathId = 0;
            long gameObjectPathId = 0;

            if (raw.Length >= MonoBehaviourScriptOffset + sizeof(long))
            {
                gameObjectPathId = BitConverter.ToInt64(raw, MonoBehaviourGameObjectOffset);
                scriptPathId = BitConverter.ToInt64(raw, MonoBehaviourScriptOffset);
            }

            var script = scriptNames.GetValueOrDefault(scriptPathId);
            displayName = script?.ClassName ?? $"monobehaviour_{info.PathId}";

            if (script is not null && gameObjectNames.TryGetValue(gameObjectPathId, out var owner))
            {
                displayName = $"{owner}.{script.ClassName}";
            }

            if (writePayload)
            {
                Directory.CreateDirectory(directory);
                path = UniquePath(directory, displayName, info.PathId, ".bin", usedNames);
                File.WriteAllBytes(path, raw);
            }

            if (script is { } found && !string.IsNullOrEmpty(found.Assembly))
            {
                // The assembly and class name let a metadata dump be matched to the payload later.
                File.WriteAllText(
                    Path.ChangeExtension(path ?? Path.Combine(directory, SafeFileName(displayName) + "_" + info.PathId), ".txt"),
                    $"{found.Namespace}.{found.ClassName}, {found.Assembly}\n");
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return null;
        }

        return path;
    }

    private static AssetTypeValueField? TryRead(UnityAssetBundle bundle, AssetFileInfo info, Action<string>? report)
    {
        try
        {
            return bundle.Read(info);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            report?.Invoke($"{info.PathId}: unreadable ({ex.GetType().Name}: {ex.Message})");
            return null;
        }
    }

    /// <summary>
    /// Components have no name field, so fall back to the name of the GameObject that
    /// owns them via the <c>m_GameObject</c> reference.
    /// </summary>
    private static string? ResolveOwnerName(AssetTypeValueField field, Dictionary<long, string> gameObjectNames)
    {
        var owner = ValueFields.TryPathId(field, "m_GameObject");
        return owner is not null && gameObjectNames.TryGetValue(owner.Value, out var name) ? name : null;
    }

    private static string? WriteTexture(
        UnityAssetBundle bundle,
        AssetTypeValueField field,
        string directory,
        string name,
        long pathId,
        HashSet<string> usedNames)
    {
        try
        {
            var texture = TextureFile.ReadTextureFile(field);
            var data = bundle.ReadTextureData(texture);

            if (data.Length == 0)
            {
                return null;
            }

            Directory.CreateDirectory(directory);
            var path = UniquePath(directory, name, pathId, ".png", usedNames);

            return texture.DecodeTextureImage(data, path, ImageExportType.Png, -1) ? path : null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // An unsupported texture format must not abort the rest of the bundle.
            return null;
        }
    }

    private static string WriteJson(
        AssetTypeValueField field,
        string directory,
        string name,
        long pathId,
        HashSet<string> usedNames)
    {
        Directory.CreateDirectory(directory);
        var path = UniquePath(directory, name, pathId, ".json", usedNames);
        File.WriteAllText(path, JsonSerializer.Serialize(ValueFields.ToJson(field), JsonOptions));
        return path;
    }

    private static string UniquePath(string directory, string name, long pathId, string extension, HashSet<string> usedNames)
    {
        var stem = SafeFileName(name);

        lock (usedNames)
        {
            var candidate = stem;
            if (!usedNames.Add(candidate))
            {
                // Duplicate names are common (effects sharing a target's name), so
                // disambiguate with the stable path id instead of overwriting.
                candidate = $"{stem}_{pathId}";
                usedNames.Add(candidate);
            }

            return Path.Combine(directory, candidate + extension);
        }
    }

    private static List<HierarchyNode> BuildHierarchy(
        Dictionary<long, string> gameObjectNames,
        Dictionary<long, List<long>> gameObjectComponents,
        Dictionary<long, TransformNode> transforms,
        Dictionary<long, string> classNames)
    {
        var childrenOf = transforms
            .Where(pair => pair.Value.Father is not null && transforms.ContainsKey(pair.Value.Father.Value))
            .GroupBy(pair => pair.Value.Father!.Value)
            .ToDictionary(group => group.Key, group => group.Select(pair => pair.Key).ToList());

        var roots = transforms
            .Where(pair => pair.Value.Father is null || !transforms.ContainsKey(pair.Value.Father.Value))
            .Select(pair => pair.Key)
            .ToList();

        HierarchyNode Build(long transformId, int depth)
        {
            var transform = transforms[transformId];

            var name = transform.GameObject is { } owner && gameObjectNames.TryGetValue(owner, out var ownerName)
                ? ownerName
                : $"(transform {transformId})";

            var components = transform.GameObject is { } id && gameObjectComponents.TryGetValue(id, out var componentIds)
                ? componentIds
                    .Select(componentId => classNames.GetValueOrDefault(componentId, "Unknown"))
                    .Where(className => !string.Equals(className, "Transform", StringComparison.Ordinal))
                    .ToList()
                : [];

            // Guard against pathological depth in a malformed bundle.
            var children = depth >= 64 || !childrenOf.TryGetValue(transformId, out var childIds)
                ? []
                : childIds.Select(childId => Build(childId, depth + 1)).ToList();

            return new HierarchyNode(name, components, children);
        }

        return [.. roots.Select(rootId => Build(rootId, 0))];
    }

    private static List<long> ComponentPathIds(AssetTypeValueField gameObject)
    {
        var ids = new List<long>();

        // m_Component is a vector struct that wraps an array field, so unwrap to the
        // array before iterating its entries.
        var components = ValueFields.FindArray(gameObject["m_Component"]);

        if (components is null)
        {
            return ids;
        }

        foreach (var entry in components.Children)
        {
            if (entry.IsDummy)
            {
                continue;
            }

            // Each entry wraps a PPtr in a one-field struct whose field name varies
            // between Unity versions, so take the first populated child.
            var reference = entry.Children.FirstOrDefault(child => !child.IsDummy);
            if (reference is null)
            {
                continue;
            }

            var pathId = reference["m_PathID"];
            if (pathId is { IsDummy: false } && pathId.AsLong != 0)
            {
                ids.Add(pathId.AsLong);
            }
        }

        return ids;
    }

    private static string Relative(string root, string path)
        => Path.GetRelativePath(root, path).Replace('\\', '/');

    private static string SafeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var chars = name.Select(character => invalid.Contains(character) ? '_' : character).ToArray();
        var safe = new string(chars).Trim();

        return safe.Length == 0 ? "unnamed" : safe;
    }

    private sealed record ScriptInfo(string ClassName, string Assembly, string Namespace);

    private sealed record TransformNode(long? GameObject, long? Father);

    private sealed record HierarchyNode(string Name, List<string> Components, List<HierarchyNode> Children);
}
