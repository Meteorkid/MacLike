using System;
using System.Buffers.Binary;
using System.Text;

namespace MacLike.Core.Application.Icons;

public sealed record IcnsPngCandidate(string Type, int Width, int Height, byte[] Data);

/// <summary>
/// 读取 .icns 容器里的 PNG 变体。只接受 container 内的 PNG 块；
/// 老式 ARGB/JPEG2000 块不猜格式，交给 CLI 明确报错。
/// </summary>
public static class IcnsPngExtractor
{
    private static readonly byte[] PngSignature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    public static IcnsPngCandidate? ExtractLargestPng(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        if (bytes.Length < 8
            || bytes[0] != (byte)'i' || bytes[1] != (byte)'c' || bytes[2] != (byte)'n' || bytes[3] != (byte)'s')
        {
            throw new FormatException("不是有效的 ICNS：文件头应为 icns。");
        }

        var declaredLength = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(4, 4));
        if (declaredLength < 8 || declaredLength > bytes.Length)
        {
            throw new FormatException("ICNS 长度字段无效或文件被截断。");
        }

        IcnsPngCandidate? best = null;
        var offset = 8;
        while (offset + 8 <= declaredLength)
        {
            var type = Encoding.ASCII.GetString(bytes, offset, 4);
            var length = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(offset + 4, 4));
            if (length < 8 || offset + length > declaredLength)
            {
                throw new FormatException($"ICNS 块 {type} 长度无效。");
            }

            var data = bytes.AsSpan(offset + 8, length - 8);
            if (IsPng(data))
            {
                var width = BinaryPrimitives.ReadInt32BigEndian(data.Slice(16, 4));
                var height = BinaryPrimitives.ReadInt32BigEndian(data.Slice(20, 4));
                var candidate = new IcnsPngCandidate(type, width, height, data.ToArray());
                if (best is null
                    || candidate.Width * (long)candidate.Height > best.Width * (long)best.Height
                    || (candidate.Width * (long)candidate.Height == best.Width * (long)best.Height
                        && candidate.Data.Length > best.Data.Length))
                {
                    best = candidate;
                }
            }

            offset += length;
        }

        return best;
    }

    private static bool IsPng(ReadOnlySpan<byte> data)
    {
        if (data.Length < 24)
        {
            return false;
        }

        return data[..8].SequenceEqual(PngSignature)
            && data[12] == (byte)'I' && data[13] == (byte)'H'
            && data[14] == (byte)'D' && data[15] == (byte)'R';
    }
}
