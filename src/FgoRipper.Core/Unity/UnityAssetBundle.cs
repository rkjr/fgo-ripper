using AssetsTools.NET;
using AssetsTools.NET.Extra;
using AssetsTools.NET.Texture;

namespace FgoRipper.Core.Unity;

/// <summary>
/// A read-only view of one decrypted <c>UnityFS</c> bundle: its serialized file and
/// the generic type-tree reader that turns object bytes into named value fields.
/// </summary>
/// <remarks>
/// Unity 6 serialized files carry embedded type trees, so objects are read without a
/// hardcoded class database. Generic reads go through the type tree; <c>ReadRawBytes</c>
/// exposes stored bytes for objects whose layout is not described there.
/// </remarks>
public sealed class UnityAssetBundle : IDisposable
{
    private readonly AssetsManager _manager;
    private readonly AssetsFileInstance _file;

    private UnityAssetBundle(AssetsManager manager, AssetsFileInstance file)
    {
        _manager = manager;
        _file = file;
    }

    /// <summary>Every object in the bundle's serialized file.</summary>
    public IList<AssetFileInfo> AssetInfos => _file.file.Metadata.AssetInfos;

    public static UnityAssetBundle Open(byte[] bundleBytes, string name)
    {
        ArgumentNullException.ThrowIfNull(bundleBytes);

        var manager = new AssetsManager();
        var bundle = manager.LoadBundleFile(new MemoryStream(bundleBytes, writable: false), name);
        var file = manager.LoadAssetsFileFromBundle(bundle, 0, loadDeps: false);

        return new UnityAssetBundle(manager, file);
    }

    /// <summary>Reads one object into a value field using its embedded type tree.</summary>
    public AssetTypeValueField Read(AssetFileInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);

        var metadata = _file.file.Metadata;

        var typeTree = metadata.FindTypeTreeTypeByID(info.TypeIdOrIndex, info.ScriptTypeIndex)
            ?? metadata.FindTypeTreeTypeByID(info.TypeId)
            ?? throw new FgoFormatException(
                $"bundle has no type tree for class {info.TypeId} (path id {info.PathId}), so its layout is unknown.");

        var template = new AssetTypeTemplateField();
        template.FromTypeTree(typeTree);

        return template.MakeValue(
            _file.file.Reader,
            info.GetAbsoluteByteOffset(_file.file),
            new RefTypeManager());
    }

    /// <summary>
    /// Raw serialized bytes of an object, exactly as stored. Used for objects whose
    /// layout is not described by an embedded type tree, such as MonoBehaviours.
    /// </summary>
    public byte[] ReadRawBytes(AssetFileInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);

        var reader = _file.file.Reader;
        reader.Position = info.GetAbsoluteByteOffset(_file.file);

        return reader.ReadBytes((int)info.ByteSize);
    }

    /// <summary>Raw texture bytes, resolved through the bundle's <c>.resS</c> stream if needed.</summary>
    public byte[] ReadTextureData(TextureFile texture)
    {
        ArgumentNullException.ThrowIfNull(texture);
        return texture.FillPictureData(_file);
    }

    /// <summary>Resolves the class name for an asset's class id.</summary>
    public static string ClassName(int typeId) => ((AssetClassID)typeId).ToString();

    public void Dispose()
    {
        _manager.UnloadAllAssetsFiles(clearCache: true);
        _manager.UnloadAllBundleFiles();
    }
}
