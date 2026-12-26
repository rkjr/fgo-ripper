using System.Text;
using FgoRipper.Core.Serialization;
using Xunit;

namespace FgoRipper.Core.Tests;

public sealed class MsgPackTests
{
    [Fact]
    public void ReadsAStringMap()
    {
        // fixmap(2), "a" -> "1", "b" -> "2"
        byte[] payload =
        [
            0x82,
            0xA1, (byte)'a', 0xA1, (byte)'1',
            0xA1, (byte)'b', 0xA1, (byte)'2',
        ];

        var map = Assert.IsType<Dictionary<string, object?>>(MsgPack.ReadDocument(payload));

        Assert.Equal("1", map["a"]);
        Assert.Equal("2", map["b"]);
    }

    [Fact]
    public void ReadsAnArrayOfStringMaps()
    {
        // fixarray(1) of fixmap(1): "id" -> "abc"
        byte[] payload =
        [
            0x91,
            0x81,
            0xA2, (byte)'i', (byte)'d', 0xA3, (byte)'a', (byte)'b', (byte)'c',
        ];

        var list = Assert.IsType<List<object?>>(MsgPack.ReadDocument(payload));
        var entry = Assert.IsType<Dictionary<string, object?>>(list[0]);

        Assert.Equal("abc", entry["id"]);
    }

    [Fact]
    public void ReadsIntegersIncludingNegativeFixint()
    {
        Assert.Equal(127L, MsgPack.ReadDocument([0x7F]));
        Assert.Equal(-1L, MsgPack.ReadDocument([0xFF]));
        Assert.Equal(300L, MsgPack.ReadDocument([0xCD, 0x01, 0x2C]));
    }

    [Fact]
    public void ReadsBooleansAndNil()
    {
        Assert.True((bool)MsgPack.ReadDocument([0xC3])!);
        Assert.False((bool)MsgPack.ReadDocument([0xC2])!);
        Assert.Null(MsgPack.ReadDocument([0xC0]));
    }

    [Fact]
    public void ReadsMultiByteStrings()
    {
        // str8 with a 40-byte body
        var body = Encoding.UTF8.GetBytes(new string('x', 40));
        var payload = new byte[2 + body.Length];
        payload[0] = 0xD9;
        payload[1] = 40;
        body.CopyTo(payload, 2);

        Assert.Equal(new string('x', 40), MsgPack.ReadDocument(payload));
    }

    [Fact]
    public void TruncatedPayloadThrows()
        => Assert.Throws<FgoFormatException>(() => MsgPack.ReadDocument([0xA5, (byte)'a']));

    [Fact]
    public void UnknownFormatCodeThrows()
        => Assert.Throws<FgoFormatException>(() => MsgPack.ReadDocument([0xC1]));

    [Fact]
    public void NonStringMapKeyThrows()
    {
        // fixmap(1) with an integer key
        Assert.Throws<FgoFormatException>(() => MsgPack.ReadDocument([0x81, 0x01, 0xA1, (byte)'v']));
    }
}
