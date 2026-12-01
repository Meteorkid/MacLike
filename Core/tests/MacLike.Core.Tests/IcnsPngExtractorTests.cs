using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;
using MacLike.Core.Application.Icons;
using Xunit;

namespace MacLike.Core.Tests;

public sealed class IcnsPngExtractorTests
{
    [Fact]
    public void ExtractLargestPng_PicksLargestVariant()
    {
        var icns = BuildIcns(
            ("ic07", PngStub(128, 128)),
            ("ic10", PngStub(1024, 1024)),
            ("ic08", PngStub(256, 256)));

        var result = IcnsPngExtractor.ExtractLargestPng(icns);

        Assert.NotNull(result);
        Assert.Equal("ic10", result!.Type);
        Assert.Equal(1024, result.Width);
        Assert.Equal(1024, result.Height);
    }

    [Fact]
    public void ExtractLargestPng_ReturnsNullWhenNoPngChunk()
    {
        var icns = BuildIcns(("icp4", new byte[] { 0, 1, 2, 3, 4, 5, 6, 7 }));

        Assert.Null(IcnsPngExtractor.ExtractLargestPng(icns));
    }

    [Fact]
    public void ExtractLargestPng_RejectsBadHeader()
    {
        var bytes = Encoding.ASCII.GetBytes("nope0000");

        Assert.Throws<FormatException>(() => IcnsPngExtractor.ExtractLargestPng(bytes));
    }

    [Fact]
    public void ExtractLargestPng_RejectsTruncatedChunk()
    {
        var good = BuildIcns(("ic07", PngStub(128, 128)));
        var truncated = good.AsSpan(0, good.Length - 4).ToArray();

        Assert.Throws<FormatException>(() => IcnsPngExtractor.ExtractLargestPng(truncated));
    }

    private static byte[] BuildIcns(params (string Type, byte[] Data)[] chunks)
    {
        var body = new MemoryStream();
        using (var writer = new BinaryWriter(body, Encoding.ASCII, leaveOpen: true))
        {
            foreach (var chunk in chunks)
            {
                writer.Write(Encoding.ASCII.GetBytes(chunk.Type));
                var lengthBytes = new byte[4];
                BinaryPrimitives.WriteInt32BigEndian(lengthBytes, chunk.Data.Length + 8);
                writer.Write(lengthBytes);
                writer.Write(chunk.Data);
            }
        }

        var payload = body.ToArray();
        var total = 8 + payload.Length;
        var result = new byte[total];
        Encoding.ASCII.GetBytes("icns").CopyTo(result, 0);
        BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(4, 4), total);
        payload.CopyTo(result, 8);
        return result;
    }

    private static byte[] PngStub(int width, int height)
    {
        var bytes = new byte[33];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(bytes, 0);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(8, 4), 13);
        Encoding.ASCII.GetBytes("IHDR").CopyTo(bytes, 12);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16, 4), width);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20, 4), height);
        return bytes;
    }
}
