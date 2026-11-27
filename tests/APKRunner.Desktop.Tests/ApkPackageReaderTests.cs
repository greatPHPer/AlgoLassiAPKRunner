using Xunit;
using System.IO.Compression;
using System.Text;
using APKRunner.Desktop.Services;

namespace APKRunner.Desktop.Tests;

public sealed class ApkPackageReaderTests
{
    [Fact]
    public void ReadsPackageNameFromTextXmlManifest()
    {
        using var apk = TemporaryApk.Create(
            "<manifest xmlns:android=\"http://schemas.android.com/apk/res/android\" package=\"org.algolassi.sample\" />");

        Assert.Equal("org.algolassi.sample", ApkPackageReader.ReadPackageName(apk.Path));
    }

    [Fact]
    public void ReadsPackageNameFromAndroidBinaryXmlManifest()
    {
        using var apk = TemporaryApk.Create(CreateBinaryManifest());

        Assert.Equal("org.algolassi.binarysample", ApkPackageReader.ReadPackageName(apk.Path));
    }

    [Fact]
    public void RejectsArchiveWithoutAndroidManifest()
    {
        using var apk = TemporaryApk.CreateWithoutManifest();

        Assert.Throws<InvalidDataException>(() => ApkPackageReader.ReadPackageName(apk.Path));
    }

    private static byte[] CreateBinaryManifest()
    {
        var strings = new[] { "manifest", "package", "org.algolassi.binarysample" };
        using var stringData = new MemoryStream();
        var offsets = new List<uint>();

        foreach (var value in strings)
        {
            offsets.Add((uint)stringData.Length);
            var bytes = Encoding.UTF8.GetBytes(value);
            WriteLength8(stringData, value.Length);
            WriteLength8(stringData, bytes.Length);
            stringData.Write(bytes);
            stringData.WriteByte(0);
        }

        using var pool = new MemoryStream();
        WriteUInt16(pool, 0x0001);
        WriteUInt16(pool, 28);
        var poolSize = 28 + strings.Length * 4 + (int)stringData.Length;
        WriteUInt32(pool, (uint)poolSize);
        WriteUInt32(pool, (uint)strings.Length);
        WriteUInt32(pool, 0);
        WriteUInt32(pool, 0x00000100);
        WriteUInt32(pool, (uint)(28 + strings.Length * 4));
        WriteUInt32(pool, 0);
        foreach (var offset in offsets)
        {
            WriteUInt32(pool, offset);
        }
        pool.Write(stringData.ToArray());

        using var startElement = new MemoryStream();
        WriteUInt16(startElement, 0x0102);
        WriteUInt16(startElement, 16);
        WriteUInt32(startElement, 56);
        WriteUInt32(startElement, 1);
        WriteUInt32(startElement, uint.MaxValue);
        WriteUInt32(startElement, uint.MaxValue);
        WriteUInt32(startElement, 0);
        WriteUInt16(startElement, 20);
        WriteUInt16(startElement, 20);
        WriteUInt16(startElement, 1);
        WriteUInt16(startElement, 0);
        WriteUInt16(startElement, 0);
        WriteUInt16(startElement, 0);
        WriteUInt32(startElement, uint.MaxValue);
        WriteUInt32(startElement, 1);
        WriteUInt32(startElement, 2);
        WriteUInt16(startElement, 8);
        startElement.WriteByte(0);
        startElement.WriteByte(0x03);
        WriteUInt32(startElement, 2);

        var body = pool.ToArray().Concat(startElement.ToArray()).ToArray();
        using var xml = new MemoryStream();
        WriteUInt16(xml, 0x0003);
        WriteUInt16(xml, 8);
        WriteUInt32(xml, (uint)(8 + body.Length));
        xml.Write(body);
        return xml.ToArray();
    }

    private static void WriteLength8(Stream stream, int value)
    {
        if (value < 0x80)
        {
            stream.WriteByte((byte)value);
            return;
        }
        stream.WriteByte((byte)((value >> 8) | 0x80));
        stream.WriteByte((byte)(value & 0xFF));
    }

    private static void WriteUInt16(Stream stream, ushort value)
    {
        stream.WriteByte((byte)(value & 0xFF));
        stream.WriteByte((byte)(value >> 8));
    }

    private static void WriteUInt32(Stream stream, uint value)
    {
        for (var shift = 0; shift < 32; shift += 8)
        {
            stream.WriteByte((byte)(value >> shift));
        }
    }

    private sealed class TemporaryApk : IDisposable
    {
        private TemporaryApk(string path) => Path = path;
        public string Path { get; }

        public static TemporaryApk Create(string xml) => Create(Encoding.UTF8.GetBytes(xml));

        public static TemporaryApk Create(byte[] manifest)
        {
            var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"apkrunner-{Guid.NewGuid():N}.apk");
            using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
            using (var target = archive.CreateEntry("AndroidManifest.xml").Open())
            {
                target.Write(manifest);
            }
            return new TemporaryApk(path);
        }

        public static TemporaryApk CreateWithoutManifest()
        {
            var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"apkrunner-{Guid.NewGuid():N}.apk");
            using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
            using (archive.CreateEntry("classes.dex").Open())
            {
            }
            return new TemporaryApk(path);
        }

        public void Dispose()
        {
            if (File.Exists(Path))
            {
                File.Delete(Path);
            }
        }
    }
}
