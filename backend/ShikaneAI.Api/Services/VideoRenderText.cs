using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ShikaneAI.Api.Services;

internal static partial class VideoRenderText
{
    public static string NormalizeNarration(string value)
    {
        var text = WhitespacePattern().Replace(value.Normalize(NormalizationForm.FormC), " ").Trim();
        text = text.Replace("…", ".", StringComparison.Ordinal)
            .Replace("—", "; ", StringComparison.Ordinal)
            .Replace("–", ", ", StringComparison.Ordinal);
        text = RepeatedPunctuationPattern().Replace(text, "$1");
        text = PunctuationSpacingPattern().Replace(text, "$1 ");
        return WhitespacePattern().Replace(text, " ").Trim();
    }

    public static string NormalizeOverlayText(string value) =>
        string.Concat(value.Select(character =>
            char.IsControl(character) && character is not '\n' and not '\r' ? ' ' : character))
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n');

    public static string BuildSubtitles(
        IReadOnlyList<VideoScene> scenes,
        IReadOnlyList<double>? speechDurationsSeconds = null)
    {
        if (speechDurationsSeconds is not null && speechDurationsSeconds.Count != scenes.Count)
            throw new ArgumentException("Speech durations must match the scene count.", nameof(speechDurationsSeconds));

        var output = new StringBuilder();
        var absoluteStartMilliseconds = 0;
        var cueNumber = 1;
        for (var sceneIndex = 0; sceneIndex < scenes.Count; sceneIndex++)
        {
            var scene = scenes[sceneIndex];
            var segments = SplitCaption(scene.Caption);
            var weights = segments.Select(segment => segment.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length).ToArray();
            var totalWeight = Math.Max(1, weights.Sum());
            var sceneDurationMilliseconds = checked(scene.DurationSeconds * 1000);
            var subtitleDurationMilliseconds = speechDurationsSeconds is null
                ? sceneDurationMilliseconds
                : Math.Clamp(
                    (int)Math.Round(speechDurationsSeconds[sceneIndex] * 1000),
                    Math.Min(500, sceneDurationMilliseconds),
                    sceneDurationMilliseconds);
            var elapsedWeight = 0;
            var previousOffset = 0;
            for (var index = 0; index < segments.Count; index++)
            {
                elapsedWeight += weights[index];
                var nextOffset = index == segments.Count - 1
                    ? subtitleDurationMilliseconds
                    : Math.Max(previousOffset + 1, (int)Math.Round(subtitleDurationMilliseconds * elapsedWeight / (double)totalWeight));
                nextOffset = Math.Min(nextOffset, subtitleDurationMilliseconds);

                output.Append(cueNumber++).Append('\n')
                    .Append(FormatSrtTime(absoluteStartMilliseconds + previousOffset)).Append(" --> ")
                    .Append(FormatSrtTime(absoluteStartMilliseconds + nextOffset)).Append('\n')
                    .Append(EscapeSubtitleText(segments[index])).Append("\n\n");
                previousOffset = nextOffset;
            }

            absoluteStartMilliseconds = checked(absoluteStartMilliseconds + sceneDurationMilliseconds);
        }

        return output.ToString();
    }

    public static string EscapeFilterPath(string path) =>
        path.Replace("\\", "/", StringComparison.Ordinal)
            .Replace(":", "\\:", StringComparison.Ordinal)
            .Replace("'", "\\'", StringComparison.Ordinal);

    public static string CameraMotionFilter(int width, int height, int seed)
    {
        var phase = ((uint)seed % 628) / 100d;
        var horizontalDrift = Math.Max(1, (int)(width * 0.018));
        var verticalDrift = Math.Max(1, (int)(height * 0.018));
        return string.Create(CultureInfo.InvariantCulture,
            $"scale=ceil(iw*1.08/2)*2:ceil(ih*1.08/2)*2:eval=init,crop={width}:{height}:x='(in_w-out_w)/2+sin(t*0.24+{phase:0.00})*{horizontalDrift}':y='(in_h-out_h)/2+cos(t*0.19+{phase:0.00})*{verticalDrift}'");
    }

    private static IReadOnlyList<string> SplitCaption(string caption)
    {
        var words = caption.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return [""];
        var segments = new List<string>();
        for (var index = 0; index < words.Length; index += 8)
            segments.Add(string.Join(' ', words.Skip(index).Take(8)));
        return segments;
    }

    private static string EscapeSubtitleText(string value) =>
        value.Replace("{", "\\{", StringComparison.Ordinal)
            .Replace("}", "\\}", StringComparison.Ordinal)
            .Replace("\r", " ", StringComparison.Ordinal)
            .Replace("\n", " ", StringComparison.Ordinal)
            .Replace("\0", " ", StringComparison.Ordinal);

    private static string FormatSrtTime(int milliseconds)
    {
        var time = TimeSpan.FromMilliseconds(milliseconds);
        return string.Create(CultureInfo.InvariantCulture,
            $"{(int)time.TotalHours:00}:{time.Minutes:00}:{time.Seconds:00},{time.Milliseconds:000}");
    }

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex WhitespacePattern();

    [GeneratedRegex(@"([.!?])\1+", RegexOptions.CultureInvariant)]
    private static partial Regex RepeatedPunctuationPattern();

    [GeneratedRegex(@"\s*([,;:])\s*", RegexOptions.CultureInvariant)]
    private static partial Regex PunctuationSpacingPattern();
}
