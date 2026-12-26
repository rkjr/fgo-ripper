using AssetsTools.NET;

namespace FgoRipper.Core.Unity;

/// <summary>Helpers for walking a type-tree value field without hardcoded structs.</summary>
internal static class ValueFields
{
    /// <summary>
    /// Converts a value field to plain objects (dictionaries, lists, scalars) suitable
    /// for JSON. Byte arrays are summarised rather than expanded.
    /// </summary>
    public static object? ToJson(AssetTypeValueField field)
    {
        if (field.IsDummy)
        {
            return null;
        }

        if (field.TemplateField.IsArray)
        {
            var items = new List<object?>(field.Children.Count);
            foreach (var child in field.Children)
            {
                if (!child.IsDummy)
                {
                    items.Add(ToJson(child));
                }
            }

            return items;
        }

        if (field.Children.Count == 0)
        {
            return Scalar(field);
        }

        // Unity wraps vectors in a struct whose only member is the array itself; emit
        // the list directly rather than an object with a single "Array" key.
        if (field.Children.Count == 1 && string.Equals(field.Children[0].FieldName, "Array", StringComparison.Ordinal))
        {
            return ToJson(field.Children[0]);
        }

        var map = new Dictionary<string, object?>(field.Children.Count, StringComparer.Ordinal);
        foreach (var child in field.Children)
        {
            map[child.FieldName] = ToJson(child);
        }

        return map;
    }

    private static object? Scalar(AssetTypeValueField field)
    {
        try
        {
            return field.TemplateField.ValueType switch
            {
                AssetValueType.Bool => field.AsBool,
                AssetValueType.String => field.AsString,
                AssetValueType.Int8 => field.AsSByte,
                AssetValueType.UInt8 => field.AsByte,
                AssetValueType.Int16 => field.AsShort,
                AssetValueType.UInt16 => field.AsUShort,
                AssetValueType.Int32 => field.AsInt,
                AssetValueType.UInt32 => field.AsUInt,
                AssetValueType.Int64 => field.AsLong,
                AssetValueType.UInt64 => field.AsULong,
                AssetValueType.Float => field.AsFloat,
                AssetValueType.Double => field.AsDouble,
                AssetValueType.ByteArray => $"<{field.AsByteArray.Length} bytes>",
                _ => null,
            };
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // A field the reader could not materialise is better reported as absent
            // than allowed to abort an entire bundle's export.
            return null;
        }
    }

    /// <summary>Finds the first array-typed field beneath <paramref name="field"/>.</summary>
    public static AssetTypeValueField? FindArray(AssetTypeValueField? field, int depth = 0)
    {
        if (field is null || field.IsDummy || depth > 4)
        {
            return null;
        }

        if (field.TemplateField.IsArray)
        {
            return field;
        }

        foreach (var child in field.Children)
        {
            var found = FindArray(child, depth + 1);
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>
    /// Extracts raw bytes from a field that may hold them directly, on a nested array
    /// element, or as a list of byte fields. FGO meshes use all three shapes.
    /// </summary>
    public static byte[]? TryBytes(AssetTypeValueField? field, int depth = 0)
    {
        if (field is null || field.IsDummy || depth > 4)
        {
            return null;
        }

        if (field.Value is { ValueType: AssetValueType.ByteArray } value)
        {
            return value.AsByteArray;
        }

        if (field.Children.Count == 0)
        {
            return null;
        }

        // A vector of bytes exposes its payload on the single nested array element.
        if (field.Children.Count == 1)
        {
            var nested = TryBytes(field.Children[0], depth + 1);
            if (nested is not null)
            {
                return nested;
            }
        }

        var bytes = new byte[field.Children.Count];
        for (var i = 0; i < field.Children.Count; i++)
        {
            var child = field.Children[i];
            if (child.IsDummy || child.TemplateField.ValueType != AssetValueType.UInt8)
            {
                return null;
            }

            bytes[i] = child.AsByte;
        }

        return bytes;
    }

    public static byte TryByte(AssetTypeValueField? field, string name)
    {
        var child = field?[name];
        return child is { IsDummy: false } ? child.AsByte : (byte)0;
    }

    public static uint TryUInt(AssetTypeValueField? field, string name)
    {
        var child = field?[name];
        return child is { IsDummy: false } ? child.AsUInt : 0u;
    }

    public static int TryInt32(AssetTypeValueField? field, string name)
    {
        var child = field?[name];
        return child is { IsDummy: false } ? child.AsInt : 0;
    }

    public static string? TryString(AssetTypeValueField field, string name)
    {
        var child = field[name];
        return child is { IsDummy: false } ? child.AsString : null;
    }

    /// <summary>Reads a <c>PPtr</c> style reference and returns its target path id.</summary>
    public static long? TryPathId(AssetTypeValueField field, string name)
    {
        var reference = field[name];
        if (reference is null || reference.IsDummy)
        {
            return null;
        }

        var pathId = reference["m_PathID"];
        if (pathId is null || pathId.IsDummy)
        {
            return null;
        }

        var value = pathId.AsLong;

        // File id 0 means "this file"; anything else points into another bundle,
        // which we do not resolve across bundles.
        var fileId = reference["m_FileID"];
        if (fileId is { IsDummy: false } && fileId.AsInt != 0)
        {
            return null;
        }

        return value == 0 ? null : value;
    }
}
