using System.Globalization;
using System.Text.Json;

namespace ShikaneAI.Api.Services;

internal static class VideoRenderProbe
{
    public static VideoProbeResult Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var format = root.GetProperty("format");
        var streams = root.GetProperty("streams").EnumerateArray()
            .Select(stream => new VideoProbeStream(
                stream.GetProperty("codec_type").GetString() ?? "",
                stream.GetProperty("codec_name").GetString() ?? "",
                TryGetNumber(stream, "duration")))
            .ToArray();

        return new VideoProbeResult(
            GetNumber(format, "duration"),
            GetSize(format, "size"),
            format.GetProperty("format_name").GetString() ?? "",
            streams);
    }

    private static double GetNumber(JsonElement element, string propertyName)
    {
        var value = element.GetProperty(propertyName);
        return value.ValueKind == JsonValueKind.String
            ? double.Parse(value.GetString()!, CultureInfo.InvariantCulture)
            : value.GetDouble();
    }

    private static long GetSize(JsonElement element, string propertyName)
    {
        var value = element.GetProperty(propertyName);
        return value.ValueKind == JsonValueKind.String
            ? long.Parse(value.GetString()!, CultureInfo.InvariantCulture)
            : value.GetInt64();
    }

    private static double? TryGetNumber(JsonElement element, string propertyName)
    {
        if (!element.TryGetProperty(propertyName, out var value) || value.ValueKind == JsonValueKind.Null)
            return null;
        return value.ValueKind == JsonValueKind.String
            ? double.Parse(value.GetString()!, CultureInfo.InvariantCulture)
            : value.GetDouble();
    }
}

internal sealed record VideoProbeResult(
    double DurationSeconds,
    long SizeBytes,
    string FormatName,
    IReadOnlyList<VideoProbeStream> Streams);

internal sealed record VideoProbeStream(string CodecType, string CodecName, double? DurationSeconds);
