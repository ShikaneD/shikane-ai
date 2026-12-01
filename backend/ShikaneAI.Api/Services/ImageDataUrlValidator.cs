namespace ShikaneAI.Api.Services;

public sealed class ImageInputException(string message) : Exception(message);

public static class ImageDataUrlValidator
{
    private const int MaxImageBytes = 10 * 1024 * 1024;
    private const int MaxBase64Length = ((MaxImageBytes + 2) / 3) * 4;

    public static string? Validate(string? dataUrl)
    {
        if (dataUrl is null) return null;

        var comma = dataUrl.IndexOf(',');
        if (comma < 0 || dataUrl.Length - comma - 1 > MaxBase64Length)
            throw new ImageInputException("Image must be 10 MB or smaller.");

        var mimeType = dataUrl[..comma] switch
        {
            "data:image/jpeg;base64" => "image/jpeg",
            "data:image/png;base64" => "image/png",
            "data:image/webp;base64" => "image/webp",
            _ => throw new ImageInputException("Upload a JPEG, PNG, or WebP image.")
        };

        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(dataUrl[(comma + 1)..]);
        }
        catch (FormatException)
        {
            throw new ImageInputException("The uploaded image data is invalid.");
        }

        if (bytes.Length == 0 || bytes.Length > MaxImageBytes || !HasExpectedSignature(mimeType, bytes))
            throw new ImageInputException("The uploaded file is not a valid JPEG, PNG, or WebP image.");

        return dataUrl;
    }

    private static bool HasExpectedSignature(string mimeType, byte[] bytes) => mimeType switch
    {
        "image/jpeg" => bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF,
        "image/png" => bytes.Length >= 8 && bytes.AsSpan(0, 8).SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }),
        "image/webp" => bytes.Length >= 12 && bytes.AsSpan(0, 4).SequenceEqual("RIFF"u8) && bytes.AsSpan(8, 4).SequenceEqual("WEBP"u8),
        _ => false
    };
}
