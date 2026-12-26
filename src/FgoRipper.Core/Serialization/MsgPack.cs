using System.Buffers.Binary;
using System.Text;

namespace FgoRipper.Core.Serialization;

/// <summary>
/// A minimal MessagePack reader for the two payload shapes this tool decodes: a map
/// of strings, and an array of maps of strings.
/// </summary>
/// <remarks>
/// This reads the MessagePack types used by gamedata payloads (nil, booleans, integers,
/// floats, strings, binary, arrays, and maps with string keys) into CLR primitives.
/// Unsupported format codes, truncated input, and non-string map keys throw
/// <c>FgoFormatException</c>.
/// </remarks>
internal static class MsgPack
{
    public static object? ReadDocument(ReadOnlySpan<byte> data)
    {
        var reader = new Reader(data);
        return reader.ReadValue();
    }

    private ref struct Reader
    {
        private readonly ReadOnlySpan<byte> _data;
        private int _position;

        public Reader(ReadOnlySpan<byte> data)
        {
            _data = data;
            _position = 0;
        }

        public object? ReadValue()
        {
            var code = TakeByte();

            if (code <= 0x7F)
            {
                return (long)code;
            }

            if (code >= 0xE0)
            {
                return (long)(sbyte)code;
            }

            if (code is >= 0x80 and <= 0x8F)
            {
                return ReadMap(code & 0x0F);
            }

            if (code is >= 0x90 and <= 0x9F)
            {
                return ReadArray(code & 0x0F);
            }

            if (code is >= 0xA0 and <= 0xBF)
            {
                return ReadString(code & 0x1F);
            }

            return code switch
            {
                0xC0 => null,
                0xC2 => false,
                0xC3 => true,
                0xC4 => ReadBinary(TakeByte()),
                0xC5 => ReadBinary(TakeUInt16()),
                0xC6 => ReadBinary(checked((int)TakeUInt32())),
                0xCA => (double)BinaryPrimitives.ReadSingleBigEndian(Take(4)),
                0xCB => BinaryPrimitives.ReadDoubleBigEndian(Take(8)),
                0xCC => (long)TakeByte(),
                0xCD => (long)TakeUInt16(),
                0xCE => (long)TakeUInt32(),
                0xCF => (long)TakeUInt64(),
                0xD0 => (long)(sbyte)TakeByte(),
                0xD1 => (long)(short)TakeUInt16(),
                0xD2 => (long)(int)TakeUInt32(),
                0xD3 => TakeUInt64(),
                0xD9 => ReadString(TakeByte()),
                0xDA => ReadString(TakeUInt16()),
                0xDB => ReadString(checked((int)TakeUInt32())),
                0xDC => ReadArray(TakeUInt16()),
                0xDD => ReadArray(checked((int)TakeUInt32())),
                0xDE => ReadMap(TakeUInt16()),
                0xDF => ReadMap(checked((int)TakeUInt32())),
                _ => throw new FgoFormatException($"unsupported MessagePack format code 0x{code:X2}."),
            };
        }

        private Dictionary<string, object?> ReadMap(int count)
        {
            var map = new Dictionary<string, object?>(count, StringComparer.Ordinal);
            for (var i = 0; i < count; i++)
            {
                var key = ReadValue() as string
                    ?? throw new FgoFormatException("MessagePack map has a non-string key.");
                map[key] = ReadValue();
            }

            return map;
        }

        private List<object?> ReadArray(int count)
        {
            var items = new List<object?>(count);
            for (var i = 0; i < count; i++)
            {
                items.Add(ReadValue());
            }

            return items;
        }

        private string ReadString(int length) => Encoding.UTF8.GetString(Take(length));

        private byte[] ReadBinary(int length) => Take(length).ToArray();

        private byte TakeByte()
        {
            EnsureAvailable(1);
            return _data[_position++];
        }

        private ushort TakeUInt16() => BinaryPrimitives.ReadUInt16BigEndian(Take(2));

        private uint TakeUInt32() => BinaryPrimitives.ReadUInt32BigEndian(Take(4));

        private ulong TakeUInt64() => BinaryPrimitives.ReadUInt64BigEndian(Take(8));

        private ReadOnlySpan<byte> Take(int length)
        {
            EnsureAvailable(length);
            var slice = _data.Slice(_position, length);
            _position += length;
            return slice;
        }

        private readonly void EnsureAvailable(int length)
        {
            if (_position + length > _data.Length)
            {
                throw new FgoFormatException(
                    $"truncated MessagePack payload: needed {length} byte(s) at offset {_position} of {_data.Length}.");
            }
        }
    }
}
