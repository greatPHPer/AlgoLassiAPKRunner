using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace APKRunner.Desktop.Services;

public static partial class ApkPackageReader
{
    private const ushort StringPoolChunk = 0x0001;
    private const ushort XmlChunk = 0x0003;
    private const ushort StartElementChunk = 0x0102;
    private const uint NoIndex = 0xFFFFFFFF;
    private const byte StringValueType = 0x03;
    private const int MaximumManifestBytes = 8 * 1024 * 1024;

    public static string ReadPackageName(string apkPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apkPath);

        using var archive = ZipFile.OpenRead(apkPath);
        var manifest = archive.GetEntry("AndroidManifest.xml")
            ?? throw new InvalidDataException("The APK does not contain AndroidManifest.xml.");

        if (manifest.Length is <= 0 or > MaximumManifestBytes)
        {
            throw new InvalidDataException("The APK manifest is empty or exceeds the 8 MiB safety limit.");
        }

        using var stream = manifest.Open();
        using var memory = new MemoryStream((int)manifest.Length);
        stream.CopyTo(memory);
        var bytes = memory.ToArray();

        string packageName;
        if (LooksLikeTextXml(bytes))
        {
            using var xmlStream = new MemoryStream(bytes, writable: false);
            var document = XDocument.Load(xmlStream, LoadOptions.None);
            packageName = document.Root?.Attribute("package")?.Value
                ?? throw new InvalidDataException("The APK manifest does not declare a package name.");
        }
        else
        {
            packageName = ReadBinaryXmlPackageName(bytes);
        }

        if (!PackageNamePattern().IsMatch(packageName))
        {
            throw new InvalidDataException($"The APK manifest contains an invalid Android package name: '{packageName}'.");
        }

        return packageName;
    }

    private static bool LooksLikeTextXml(byte[] bytes)
    {
        var hasUtf8Bom = bytes.Length >= 3
            && bytes[0] == 0xEF
            && bytes[1] == 0xBB
            && bytes[2] == 0xBF;
        var index = hasUtf8Bom ? 3 : 0;
        while (index < bytes.Length && char.IsWhiteSpace((char)bytes[index]))
        {
            index++;
        }
        return index < bytes.Length && bytes[index] == (byte)'<';
    }

    private static string ReadBinaryXmlPackageName(byte[] bytes)
    {
        IReadOnlyList<string>? strings = null;
        var offset = 0;

        while (offset <= bytes.Length - 8)
        {
            var type = ReadUInt16(bytes, offset);
            var headerSize = ReadUInt16(bytes, offset + 2);
            var chunkSize = checked((int)ReadUInt32(bytes, offset + 4));

            if (headerSize < 8 || chunkSize < headerSize || chunkSize > bytes.Length - offset)
            {
                throw new InvalidDataException("The APK contains a malformed Android binary XML chunk.");
            }

            if (type == XmlChunk && offset == 0)
            {
                // The XML document chunk wraps the following string-pool and
                // node chunks. Advance past its header, not past the full document.
                if (headerSize < 8 || chunkSize != bytes.Length)
                {
                    throw new InvalidDataException("The APK manifest XML document header is malformed.");
                }

                offset += headerSize;
                continue;
            }

            if (type == StringPoolChunk)
            {
                strings = ReadStringPool(bytes, offset, headerSize, chunkSize);
            }
            else if (type == StartElementChunk && strings is not null)
            {
                var nodeExtension = offset + 16;
                if (chunkSize < 36 || nodeExtension + 20 > offset + chunkSize)
                {
                    throw new InvalidDataException("The APK manifest has a malformed start-element chunk.");
                }

                var elementNameIndex = ReadUInt32(bytes, nodeExtension + 4);
                if (GetString(strings, elementNameIndex) == "manifest")
                {
                    var attributeStart = ReadUInt16(bytes, nodeExtension + 8);
                    var attributeSize = ReadUInt16(bytes, nodeExtension + 10);
                    var attributeCount = ReadUInt16(bytes, nodeExtension + 12);

                    if (attributeSize < 20)
                    {
                        throw new InvalidDataException("The APK manifest has an unsupported attribute layout.");
                    }

                    var attributesOffset = checked(nodeExtension + attributeStart);
                    var attributesBytes = checked(attributeCount * attributeSize);
                    if (attributesOffset < nodeExtension || attributesOffset > offset + chunkSize - attributesBytes)
                    {
                        throw new InvalidDataException("The APK manifest attributes exceed their XML chunk.");
                    }

                    for (var index = 0; index < attributeCount; index++)
                    {
                        var attribute = attributesOffset + index * attributeSize;
                        var attributeName = GetString(strings, ReadUInt32(bytes, attribute + 4));
                        if (attributeName != "package")
                        {
                            continue;
                        }

                        var rawValue = ReadUInt32(bytes, attribute + 8);
                        if (rawValue != NoIndex)
                        {
                            return GetString(strings, rawValue);
                        }

                        var valueType = bytes[attribute + 15];
                        var valueData = ReadUInt32(bytes, attribute + 16);
                        if (valueType == StringValueType)
                        {
                            return GetString(strings, valueData);
                        }

                        throw new InvalidDataException("The APK manifest package attribute is not a string.");
                    }

                    throw new InvalidDataException("The APK manifest does not declare a package name.");
                }
            }
            offset += chunkSize;
        }

        throw new InvalidDataException("Could not locate the manifest package name in Android binary XML.");
    }

    private static IReadOnlyList<string> ReadStringPool(byte[] bytes, int offset, int headerSize, int chunkSize)
    {
        if (headerSize < 28 || chunkSize < headerSize)
        {
            throw new InvalidDataException("The APK manifest string pool is malformed.");
        }

        var stringCount = checked((int)ReadUInt32(bytes, offset + 8));
        var flags = ReadUInt32(bytes, offset + 16);
        var stringsStart = checked((int)ReadUInt32(bytes, offset + 20));
        var offsetsStart = offset + headerSize;

        if (stringCount > 100_000
            || offsetsStart > offset + chunkSize - stringCount * 4
            || stringsStart < headerSize
            || stringsStart > chunkSize)
        {
            throw new InvalidDataException("The APK manifest string pool has invalid offsets.");
        }

        var utf8 = (flags & 0x00000100) != 0;
        var result = new string[stringCount];

        for (var index = 0; index < stringCount; index++)
        {
            var relativeOffset = checked((int)ReadUInt32(bytes, offsetsStart + index * 4));
            var stringOffset = checked(offset + stringsStart + relativeOffset);
            var chunkEnd = offset + chunkSize;

            if (stringOffset < offset + stringsStart || stringOffset >= chunkEnd)
            {
                throw new InvalidDataException("An APK manifest string offset is out of range.");
            }

            result[index] = utf8
                ? ReadUtf8String(bytes, stringOffset, chunkEnd)
                : ReadUtf16String(bytes, stringOffset, chunkEnd);
        }

        return result;
    }

    private static string ReadUtf8String(byte[] bytes, int offset, int end)
    {
        _ = ReadLength8(bytes, ref offset, end);
        var byteLength = ReadLength8(bytes, ref offset, end);
        if (byteLength < 0 || offset > end - byteLength - 1)
        {
            throw new InvalidDataException("An APK manifest UTF-8 string is truncated.");
        }

        var value = new UTF8Encoding(false, true).GetString(bytes, offset, byteLength);
        if (bytes[offset + byteLength] != 0)
        {
            throw new InvalidDataException("An APK manifest UTF-8 string is not terminated.");
        }
        return value;
    }

    private static string ReadUtf16String(byte[] bytes, int offset, int end)
    {
        var characterCount = ReadLength16(bytes, ref offset, end);
        var byteLength = checked(characterCount * 2);
        if (characterCount < 0 || offset > end - byteLength - 2)
        {
            throw new InvalidDataException("An APK manifest UTF-16 string is truncated.");
        }

        var value = Encoding.Unicode.GetString(bytes, offset, byteLength);
        if (ReadUInt16(bytes, offset + byteLength) != 0)
        {
            throw new InvalidDataException("An APK manifest UTF-16 string is not terminated.");
        }
        return value;
    }

    private static int ReadLength8(byte[] bytes, ref int offset, int end)
    {
        if (offset >= end)
        {
            throw new InvalidDataException("An APK manifest string length is truncated.");
        }

        var first = bytes[offset++];
        if ((first & 0x80) == 0)
        {
            return first;
        }

        if (offset >= end)
        {
            throw new InvalidDataException("An APK manifest string length is truncated.");
        }
        return ((first & 0x7F) << 8) | bytes[offset++];
    }

    private static int ReadLength16(byte[] bytes, ref int offset, int end)
    {
        var first = ReadUInt16(bytes, offset);
        offset += 2;
        if ((first & 0x8000) == 0)
        {
            return first;
        }

        var second = ReadUInt16(bytes, offset);
        offset += 2;
        return ((first & 0x7FFF) << 16) | second;
    }

    private static string GetString(IReadOnlyList<string> strings, uint index)
    {
        if (index >= strings.Count)
        {
            throw new InvalidDataException("An APK manifest string index is out of range.");
        }
        return strings[(int)index];
    }

    private static ushort ReadUInt16(byte[] bytes, int offset)
    {
        if (offset < 0 || offset > bytes.Length - 2)
        {
            throw new InvalidDataException("Unexpected end of APK manifest data.");
        }
        return BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(offset, 2));
    }

    private static uint ReadUInt32(byte[] bytes, int offset)
    {
        if (offset < 0 || offset > bytes.Length - 4)
        {
            throw new InvalidDataException("Unexpected end of APK manifest data.");
        }
        return BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset, 4));
    }

    [GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_]*(\.[A-Za-z_][A-Za-z0-9_]*)+$", RegexOptions.CultureInvariant)]
    private static partial Regex PackageNamePattern();
}
