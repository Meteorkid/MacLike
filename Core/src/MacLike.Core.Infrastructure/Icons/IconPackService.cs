using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MacLike.Core.Application.Abstractions;
using MacLike.Core.Application.Icons;

namespace MacLike.Core.Infrastructure.Icons;

public sealed class IconPackInfo
{
    public required string Id { get; init; }

    public required string Name { get; init; }

    public required string Directory { get; init; }

    public required string SourcePath { get; init; }

    public required string SourceType { get; init; }

    public required DateTime CreatedAt { get; init; }

    public required IReadOnlyList<int> Sizes { get; init; }

    public required string PrimaryPngPath { get; init; }

    public required string IcoPath { get; init; }

    public int FileCount { get; init; }
}

public sealed class IconPackBuildResult
{
    public required bool Built { get; init; }

    public required string Message { get; init; }

    public IconPackInfo? Pack { get; init; }
}

/// <summary>
/// 把 .icns / PNG 转成通用图标包：16–1024 PNG + 多尺寸 icon.ico。
/// 只生成资源，不替换系统图标或第三方 Dock 的私有配置。
/// </summary>
public sealed class IconPackService
{
    private static readonly byte[] PngSignature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
    private static readonly int[] StandardSizes = { 16, 32, 48, 64, 128, 256, 512, 1024 };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    private readonly IFileSystem _fileSystem;
    private readonly ILogService _log;

    public IconPackService(IFileSystem fileSystem, ILogService log, string outputDirectory)
    {
        _fileSystem = fileSystem ?? throw new ArgumentNullException(nameof(fileSystem));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        OutputDirectory = outputDirectory ?? throw new ArgumentNullException(nameof(outputDirectory));
        _fileSystem.EnsureDirectory(OutputDirectory);
    }

    public string OutputDirectory { get; }

    public IReadOnlyList<IconPackInfo> List()
    {
        var result = new List<IconPackInfo>();
        foreach (var manifestPath in _fileSystem.EnumerateFiles(OutputDirectory, "manifest.json", recursive: true))
        {
            if (!string.Equals(Path.GetFileName(manifestPath), "manifest.json", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            try
            {
                var manifest = JsonSerializer.Deserialize<IconPackManifest>(
                    _fileSystem.ReadAllText(manifestPath), JsonOptions);
                if (manifest is null)
                {
                    continue;
                }

                result.Add(ToInfo(manifest, Path.GetDirectoryName(manifestPath) ?? OutputDirectory, manifestPath));
            }
            catch (Exception ex)
            {
                _log.Warn("读取图标包 manifest 失败：" + manifestPath, ex);
            }
        }

        return result.OrderByDescending(p => p.CreatedAt).ToList();
    }

    public IconPackBuildResult Build(string sourcePath)
    {
        if (!_fileSystem.FileExists(sourcePath))
        {
            return Failed("找不到输入文件：" + sourcePath);
        }

        var extension = Path.GetExtension(sourcePath).ToLowerInvariant();
        if (extension is not ".icns" and not ".png")
        {
            return Failed("只支持 .icns 或 .png 图标文件。");
        }

        byte[] png;
        try
        {
            var source = _fileSystem.ReadAllBytes(sourcePath);
            if (extension == ".icns")
            {
                var candidate = IcnsPngExtractor.ExtractLargestPng(source);
                if (candidate is null)
                {
                    return Failed("ICNS 里没有 PNG 变体。请先用 macOS iconutil/预览导出 PNG，再导入。");
                }

                png = candidate.Data;
            }
            else
            {
                if (!IsPng(source))
                {
                    return Failed("文件不是有效的 PNG。");
                }

                png = source;
            }
        }
        catch (Exception ex)
        {
            _log.Warn("读取图标源文件失败：" + sourcePath, ex);
            return Failed("读取图标失败：" + ex.Message);
        }

        try
        {
            var baseName = Sanitize(Path.GetFileNameWithoutExtension(sourcePath));
            var packDirectory = CreateUniqueDirectory(baseName);
            _fileSystem.EnsureDirectory(packDirectory);

            var written = new List<(int Size, string Path)>();
            foreach (var size in StandardSizes)
            {
                var resized = ResizeSquarePng(png, size);
                var path = Path.Combine(packDirectory, $"icon-{size}.png");
                _fileSystem.WriteAllBytes(path, resized);
                written.Add((size, path));
            }

            var icoPath = Path.Combine(packDirectory, "icon.ico");
            _fileSystem.WriteAllBytes(icoPath, BuildIco(png, new[] { 16, 32, 48, 64, 128, 256 }));

            var primary = written.FirstOrDefault(w => w.Size == 256).Path ?? written.Last().Path;
            var manifest = new IconPackManifest
            {
                Name = baseName,
                SourcePath = sourcePath,
                SourceType = extension.TrimStart('.'),
                SourceSha256 = Convert.ToHexString(SHA256.HashData(_fileSystem.ReadAllBytes(sourcePath))),
                CreatedAt = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"),
                Sizes = StandardSizes,
                PrimaryPng = Path.GetFileName(primary),
                Ico = Path.GetFileName(icoPath),
            };
            _fileSystem.WriteAllText(
                Path.Combine(packDirectory, "manifest.json"),
                JsonSerializer.Serialize(manifest, JsonOptions));

            _log.Info($"图标包已生成：{packDirectory}");
            var info = ToInfo(manifest, packDirectory, Path.Combine(packDirectory, "manifest.json"));
            return new IconPackBuildResult
            {
                Built = true,
                Message = $"已生成 {StandardSizes.Length} 个 PNG + 1 个 ICO。",
                Pack = info,
            };
        }
        catch (Exception ex)
        {
            _log.Error("生成图标包失败", ex);
            return Failed("生成失败：" + ex.Message);
        }
    }

    private string CreateUniqueDirectory(string baseName)
    {
        var candidate = Path.Combine(OutputDirectory, baseName);
        if (!_fileSystem.DirectoryExists(candidate))
        {
            return candidate;
        }

        for (var i = 2; i < 1000; i++)
        {
            candidate = Path.Combine(OutputDirectory, $"{baseName}-{i}");
            if (!_fileSystem.DirectoryExists(candidate))
            {
                return candidate;
            }
        }

        throw new InvalidOperationException("图标包目录过多，无法创建新目录。");
    }

    private static IconPackInfo ToInfo(IconPackManifest manifest, string directory, string manifestPath)
    {
        var sizes = manifest.Sizes ?? Array.Empty<int>();
        return new IconPackInfo
        {
            Id = Path.GetFileName(directory),
            Name = manifest.Name,
            Directory = directory,
            SourcePath = manifest.SourcePath,
            SourceType = manifest.SourceType,
            CreatedAt = DateTime.TryParse(manifest.CreatedAt, out var date) ? date : DateTime.MinValue,
            Sizes = sizes,
            PrimaryPngPath = Path.Combine(directory, manifest.PrimaryPng),
            IcoPath = Path.Combine(directory, manifest.Ico),
            FileCount = sizes.Count + 2,
        };
    }

    private static IconPackBuildResult Failed(string message)
        => new() { Built = false, Message = message };

    private static string Sanitize(string name)
    {
        var sb = new StringBuilder();
        foreach (var c in name.Trim())
        {
            if (char.IsLetterOrDigit(c) || c is '-' or '_')
            {
                sb.Append(c);
            }
            else if (char.IsWhiteSpace(c))
            {
                sb.Append('-');
            }
        }

        var safe = sb.ToString().Trim('-', '.');
        return string.IsNullOrEmpty(safe) ? "icon-pack" : safe[..Math.Min(48, safe.Length)];
    }

    private static bool IsPng(ReadOnlySpan<byte> data)
        => data.Length > 8 && data[..8].SequenceEqual(PngSignature);

    private static byte[] ResizeSquarePng(byte[] source, int size)
    {
        using var stream = new MemoryStream(source, writable: false);
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var frame = decoder.Frames[0];
        var side = Math.Min(frame.PixelWidth, frame.PixelHeight);
        if (side <= 0)
        {
            throw new InvalidOperationException("图标尺寸为 0。");
        }

        var x = (frame.PixelWidth - side) / 2;
        var y = (frame.PixelHeight - side) / 2;
        var cropped = new CroppedBitmap(frame, new Int32Rect(x, y, side, side));
        var scale = new ScaleTransform((double)size / side, (double)size / side);
        var scaled = new TransformedBitmap(cropped, scale);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(scaled));
        using var output = new MemoryStream();
        encoder.Save(output);
        return output.ToArray();
    }

    private static byte[] BuildIco(byte[] source, IReadOnlyList<int> sizes)
    {
        var frames = sizes.Select(size => (Size: size, Png: ResizeSquarePng(source, size))).ToList();
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        writer.Write((ushort)0);
        writer.Write((ushort)1);
        writer.Write((ushort)frames.Count);
        var offset = 6 + 16 * frames.Count;
        foreach (var frame in frames)
        {
            writer.Write(frame.Size >= 256 ? (byte)0 : (byte)frame.Size);
            writer.Write(frame.Size >= 256 ? (byte)0 : (byte)frame.Size);
            writer.Write((byte)0);
            writer.Write((byte)0);
            writer.Write((ushort)1);
            writer.Write((ushort)32);
            writer.Write(frame.Png.Length);
            writer.Write(offset);
            offset += frame.Png.Length;
        }

        foreach (var frame in frames)
        {
            writer.Write(frame.Png);
        }

        writer.Flush();
        return stream.ToArray();
    }

    private sealed class IconPackManifest
    {
        public string Name { get; set; } = string.Empty;

        public string SourcePath { get; set; } = string.Empty;

        public string SourceType { get; set; } = string.Empty;

        public string SourceSha256 { get; set; } = string.Empty;

        public string CreatedAt { get; set; } = string.Empty;

        public IReadOnlyList<int> Sizes { get; set; } = Array.Empty<int>();

        public string PrimaryPng { get; set; } = string.Empty;

        public string Ico { get; set; } = string.Empty;
    }
}
