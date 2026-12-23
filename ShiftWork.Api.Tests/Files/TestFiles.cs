using Microsoft.AspNetCore.Http;

namespace ShiftWork.Api.Tests.Files;

internal static class TestFiles
{
    public static readonly byte[] JpegBytes = { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01 };
    public static readonly byte[] HeicBytes = { 0, 0, 0, 0x18, 0x66, 0x74, 0x79, 0x70, 0x68, 0x65, 0x69, 0x63 };
    public static readonly byte[] WebpBytes = { 0x52, 0x49, 0x46, 0x46, 1, 2, 3, 4, 0x57, 0x45, 0x42, 0x50 };
    public static readonly byte[] PngBytes = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0 };

    public static IFormFile Jpeg() => File(JpegBytes, "image/jpeg", "p.jpg");

    public static IFormFile File(byte[] bytes, string contentType, string name, long? declaredLength = null) =>
        new FormFile(new MemoryStream(bytes), 0, declaredLength ?? bytes.Length, "file", name)
        {
            Headers = new HeaderDictionary(),
            ContentType = contentType,
        };
}
