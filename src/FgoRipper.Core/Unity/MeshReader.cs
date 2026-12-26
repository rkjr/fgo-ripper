using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using AssetsTools.NET;

namespace FgoRipper.Core.Unity;

/// <summary>
/// Decodes a <c>Mesh</c> object into an OBJ file.
/// </summary>
/// <remarks>
/// Vertex data is stored in parallel streams rather than one interleaved buffer. Each
/// stream holds one record per vertex, and a channel locates its attribute inside the
/// record by offset. A stream's stride is the furthest byte any of its channels
/// reaches, rounded up to four bytes. Channels with dimension zero are unused and are
/// skipped; most FGO body meshes have no normals.
/// <para>
/// Indices are stored in <c>m_IndexBuffer</c>; <c>m_IndexFormat</c> selects 16- or
/// 32-bit entries (1 means 32-bit).
/// </para>
/// </remarks>
internal static class MeshReader
{
    private const int PositionChannel = 0;
    private const int NormalChannel = 1;
    private const int UvChannel = 4;

    /// <summary>Writes the mesh as OBJ and returns the point count, or null if unusable.</summary>
    public static int? WriteObj(AssetTypeValueField mesh, string path)
    {
        ArgumentNullException.ThrowIfNull(mesh);

        // Compressed meshes use a different encoding in m_CompressedMesh and are not decoded.
        if (ValueFields.TryByte(mesh, "m_MeshCompression") != 0)
        {
            return null;
        }

        var vertexData = mesh["m_VertexData"];
        if (vertexData is null || vertexData.IsDummy)
        {
            return null;
        }

        var vertexCount = (int)ValueFields.TryUInt(vertexData, "m_VertexCount");
        if (vertexCount == 0)
        {
            return null;
        }

        var blob = vertexData["m_DataSize"];
        if (blob?.Value is null || blob.Value.ValueType != AssetValueType.ByteArray)
        {
            return null;
        }

        var vertexBytes = blob.Value.AsByteArray;
        if (vertexBytes is null || vertexBytes.Length == 0)
        {
            return null;
        }

        var channels = ReadChannels(vertexData["m_Channels"]);
        var layout = BuildLayout(channels);

        if (layout.TotalStride * vertexCount > vertexBytes.Length)
        {
            // Truncated or unexpected layout; refuse rather than emit nonsense geometry.
            return null;
        }

        var positions = ReadVectors(vertexBytes, vertexCount, layout, channels, PositionChannel, 3);
        var normals = ReadVectors(vertexBytes, vertexCount, layout, channels, NormalChannel, 3);
        var uvs = ReadVectors(vertexBytes, vertexCount, layout, channels, UvChannel, 2);

        var indices = ReadIndices(mesh, out var indexFormat);
        var subMeshes = ReadSubMeshes(mesh);

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        var builder = new StringBuilder(vertexCount * 48);

        foreach (var position in positions)
        {
            builder.Append(CultureInfo.InvariantCulture, $"v {position.X:0.######} {position.Y:0.######} {position.Z:0.######}\n");
        }

        foreach (var uv in uvs)
        {
            builder.Append(CultureInfo.InvariantCulture, $"vt {uv.X:0.######} {uv.Y:0.######}\n");
        }

        foreach (var normal in normals)
        {
            builder.Append(CultureInfo.InvariantCulture, $"vn {normal.X:0.######} {normal.Y:0.######} {normal.Z:0.######}\n");
        }

        var hasUv = uvs.Count == vertexCount;
        var hasNormal = normals.Count == vertexCount;

        foreach (var (subMeshIndex, subMesh) in subMeshes.Select((value, index) => (index, value)))
        {
            builder.Append(CultureInfo.InvariantCulture, $"g submesh{subMeshIndex}\n");

            var firstIndex = indexFormat == 1 ? (int)(subMesh.FirstByte / 4) : (int)(subMesh.FirstByte / 2);
            var count = (int)subMesh.IndexCount;

            for (var i = 0; i + 2 < count; i += 3)
            {
                if (firstIndex + i + 2 >= indices.Count)
                {
                    break;
                }

                var a = indices[firstIndex + i] + 1;
                var b = indices[firstIndex + i + 1] + 1;
                var c = indices[firstIndex + i + 2] + 1;

                builder.Append((hasUv, hasNormal) switch
                {
                    (true, true) => $"f {a}/{a}/{a} {b}/{b}/{b} {c}/{c}/{c}\n",
                    (true, false) => $"f {a}/{a} {b}/{b} {c}/{c}\n",
                    _ => $"f {a} {b} {c}\n",
                });
            }
        }

        File.WriteAllText(path, builder.ToString());
        return positions.Count;
    }

    private static List<Channel> ReadChannels(AssetTypeValueField channelsField)
    {
        var channels = new List<Channel>(14);

        if (channelsField is null || channelsField.IsDummy)
        {
            return channels;
        }

        // m_Channels may be the array itself or a vector struct wrapping it, and which
        // one varies by mesh, so normalize before iterating.
        var entries = ValueFields.FindArray(channelsField) ?? channelsField;

        foreach (var entry in entries.Children)
        {
            if (entry.IsDummy)
            {
                continue;
            }

            channels.Add(new Channel(
                Stream: ValueFields.TryByte(entry, "stream"),
                Offset: ValueFields.TryByte(entry, "offset"),
                Format: ValueFields.TryByte(entry, "format"),
                Dimension: ValueFields.TryByte(entry, "dimension")));
        }

        return channels;
    }

    /// <summary>Per-stream stride and the byte offset each stream starts at.</summary>
    private static (int[] StreamStride, int[] StreamStart, int TotalStride) BuildLayout(List<Channel> channels)
    {
        var strides = new int[4];

        for (var channelIndex = 0; channelIndex < channels.Count; channelIndex++)
        {
            var channel = channels[channelIndex];
            if (channel.Dimension == 0 || channel.Stream > 3)
            {
                continue;
            }

            var end = channel.Offset + ComponentSize(channel.Format) * channel.Dimension;
            strides[channel.Stream] = Math.Max(strides[channel.Stream], end);
        }

        for (var stream = 0; stream < strides.Length; stream++)
        {
            if (strides[stream] > 0)
            {
                // Unity pads each stream's stride to a four-byte boundary.
                strides[stream] = (strides[stream] + 3) / 4 * 4;
            }
        }

        var starts = new int[4];
        var cursor = 0;
        for (var stream = 0; stream < strides.Length; stream++)
        {
            starts[stream] = cursor;
            cursor += strides[stream];
        }

        return (strides, starts, cursor);
    }

    private static List<(float X, float Y, float Z)> ReadVectors(
        byte[] blob,
        int vertexCount,
        (int[] StreamStride, int[] StreamStart, int TotalStride) layout,
        List<Channel> channels,
        int channelIndex,
        int expectedDimension)
    {
        var result = new List<(float, float, float)>(vertexCount);

        if (channelIndex >= channels.Count)
        {
            return result;
        }

        var channel = channels[channelIndex];
        if (channel.Dimension < expectedDimension || channel.Stream > 3 || layout.StreamStride[channel.Stream] == 0)
        {
            return result;
        }

        var stride = layout.StreamStride[channel.Stream];
        var streamStart = layout.StreamStart[channel.Stream];

        for (var vertex = 0; vertex < vertexCount; vertex++)
        {
            var offset = streamStart + vertex * stride + channel.Offset;
            result.Add((
                ReadComponent(blob, offset, channel.Format),
                ReadComponent(blob, offset + ComponentSize(channel.Format), channel.Format),
                expectedDimension >= 3
                    ? ReadComponent(blob, offset + ComponentSize(channel.Format) * 2, channel.Format)
                    : 0f));
        }

        return result;
    }

    private static List<int> ReadIndices(AssetTypeValueField mesh, out int indexFormat)
    {
        indexFormat = ValueFields.TryInt32(mesh, "m_IndexFormat");

        var bytes = ValueFields.TryBytes(mesh["m_IndexBuffer"]);
        if (bytes is null || bytes.Length == 0)
        {
            return [];
        }

        var indices = new List<int>(bytes.Length / 2);

        if (indexFormat == 1)
        {
            for (var i = 0; i + 3 < bytes.Length; i += 4)
            {
                indices.Add(BitConverter.ToInt32(bytes, i));
            }
        }
        else
        {
            for (var i = 0; i + 1 < bytes.Length; i += 2)
            {
                indices.Add(BitConverter.ToUInt16(bytes, i));
            }
        }

        return indices;
    }

    private static List<(uint FirstByte, uint IndexCount, uint BaseVertex)> ReadSubMeshes(AssetTypeValueField mesh)
    {
        var subMeshes = ValueFields.FindArray(mesh["m_SubMeshes"]);
        var result = new List<(uint, uint, uint)>();

        if (subMeshes is null)
        {
            return result;
        }

        foreach (var entry in subMeshes.Children)
        {
            if (entry.IsDummy)
            {
                continue;
            }

            result.Add((
                ValueFields.TryUInt(entry, "firstByte"),
                ValueFields.TryUInt(entry, "indexCount"),
                ValueFields.TryUInt(entry, "baseVertex")));
        }

        return result;
    }

    private static float ReadComponent(byte[] blob, int offset, int format) => format switch
    {
        0 => BitConverter.ToSingle(blob, offset),
        1 => (float)BitConverter.ToHalf(blob, offset),
        2 => blob[offset] / 255f,
        3 => Math.Max(blob[offset] / 127f, -1f),
        4 or 8 => BitConverter.ToUInt16(blob, offset) / 65535f,
        5 or 9 => BitConverter.ToInt16(blob, offset) / 32767f,
        6 or 7 => blob[offset],
        10 or 11 => BitConverter.ToInt32(blob, offset),
        _ => 0f,
    };

    private static int ComponentSize(int format) => format switch
    {
        0 or 10 or 11 => 4,
        1 or 4 or 5 or 8 or 9 => 2,
        _ => 1,
    };

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Channel(byte Stream, byte Offset, byte Format, byte Dimension);
}
