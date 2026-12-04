using System.Globalization;
using System.Text.RegularExpressions;

namespace ShikaneAI.Api.Services;

public interface IVideoScriptGenerator
{
    IReadOnlyList<VideoScene> Generate(string prompt, int durationSeconds, int seed);
}

public sealed class VideoScriptGenerator : IVideoScriptGenerator
{
    private static readonly string[] SceneActions =
    [
        "Begin with a wide view, then draw attention toward the central detail.",
        "Let the main subject drift into view while the background moves gently.",
        "Reveal a new detail with a slow pan across the composition.",
        "Bring the shapes closer together as the color palette shifts.",
        "Pause on the key idea before the next visual beat.",
        "Move past the foreground shapes to reveal the scene behind them.",
        "Build toward a clear focal point, then ease into the next moment.",
        "Close the beat with a soft transition and a steady view."
    ];

    public IReadOnlyList<VideoScene> Generate(string prompt, int durationSeconds, int seed)
    {
        var sceneCount = Math.Clamp((int)Math.Ceiling(durationSeconds / 15d), 1, 20);
        var pieces = Regex.Split(prompt.Trim(), @"(?<=[.!?;])\s+|,\s+")
            .Select(piece => Regex.Replace(piece, @"\s+", " ").Trim())
            .Where(piece => piece.Length > 0)
            .ToArray();
        if (pieces.Length == 0) pieces = [prompt.Trim()];
        var beats = SplitIntoBeats(prompt.Trim(), pieces, sceneCount);

        var scenes = new List<VideoScene>(sceneCount);
        for (var index = 0; index < sceneCount; index++)
        {
            var source = beats[index];
            var sceneDuration = durationSeconds / sceneCount + (index < durationSeconds % sceneCount ? 1 : 0);
            var title = MakeTitle(source, index + 1);
            var action = SceneActions[index % SceneActions.Length];
            var caption = Truncate($"{source.TrimEnd('.', '!', '?', ';')} — {action}", 120);
            var narration = $"{source.TrimEnd('.', '!', '?', ';')}. {action}";
            scenes.Add(new VideoScene(title, caption, narration, sceneDuration, unchecked(seed + index * 7919)));
        }

        return scenes;
    }

    private static string[] SplitIntoBeats(string prompt, string[] pieces, int sceneCount)
    {
        if (pieces.Length > 1)
        {
            return Enumerable.Range(0, sceneCount)
                .Select(index =>
                {
                    var start = index * pieces.Length / sceneCount;
                    var end = Math.Max(start + 1, (index + 1) * pieces.Length / sceneCount);
                    return string.Join(". ", pieces.Skip(start).Take(end - start));
                })
                .ToArray();
        }

        var words = prompt.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length < sceneCount)
            return Enumerable.Repeat(prompt, sceneCount).ToArray();

        return Enumerable.Range(0, sceneCount)
            .Select(index =>
            {
                var start = index * words.Length / sceneCount;
                var end = (index + 1) * words.Length / sceneCount;
                return string.Join(' ', words.Skip(start).Take(end - start));
            })
            .ToArray();
    }

    private static string MakeTitle(string source, int index)
    {
        var words = Regex.Matches(source, @"[\p{L}\p{N}'-]+")
            .Select(match => match.Value)
            .Take(5)
            .ToArray();
        var title = words.Length == 0 ? $"Scene {index}" : string.Join(' ', words);
        return CultureInfo.InvariantCulture.TextInfo.ToTitleCase(title.ToLowerInvariant());
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..(maxLength - 1)].TrimEnd() + "…";
}

public sealed record VideoScene(
    string Title,
    string Caption,
    string Narration,
    int DurationSeconds,
    int Seed);
