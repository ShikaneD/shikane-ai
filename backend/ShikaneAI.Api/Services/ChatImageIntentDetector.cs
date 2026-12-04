using System.Text.RegularExpressions;

namespace ShikaneAI.Api.Services;

public enum ChatImageOperation
{
    None,
    Generate,
    Edit,
    Variation
}

public static class ChatImageIntentDetector
{
    private static readonly Regex CodeRequest = new(
        @"\b(?:write|show|provide|implement|create|generate|build|debug|refactor)\b.{0,50}\b(?:code|script|program|function|html|svg|css|python|javascript|typescript)\b|\b(?:python|javascript|typescript)\s+(?:code|script|program|function)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex ExplicitImageTarget = new(
        @"\b(?:image|picture|photo|photograph|illustration|drawing|artwork|visual|portrait|landscape|wallpaper|logo|icon|graphic|character|scene|render|sketch|painting|avatar|background|cover)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex VisualSubject = new(
        @"\b(?:city|building|fisherman|boat|person|people|animal|creature|robot|vehicle|car|spaceship|forest|ocean|mountain|flower|food)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex VisualStyle = new(
        @"\b(?:animated|anime|cartoon|cinematic|photorealistic|realistic|futuristic|3d)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex VideoTarget = new(
        @"\b(?:video|film|movie|trailer|storyboard|episode|clip)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex CreateAction = new(
        @"\b(?:create|generate|draw|paint|illustrate|render|design|make|visualize|depict)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex EditAction = new(
        @"\b(?:edit|modify|change|alter|replace|remove|add|transform|turn|make)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex VariationAction = new(
        @"\b(?:variation|variations|alternate versions|alternative versions|another version)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static ChatImageOperation Detect(string prompt, bool hasImageContext)
    {
        if (string.IsNullOrWhiteSpace(prompt) || CodeRequest.IsMatch(prompt))
            return ChatImageOperation.None;

        var hasExplicitImageTarget = ExplicitImageTarget.IsMatch(prompt);
        var refersToImage = hasExplicitImageTarget ||
            VisualStyle.IsMatch(prompt) && VisualSubject.IsMatch(prompt);
        if (VideoTarget.IsMatch(prompt) && !hasExplicitImageTarget)
            return ChatImageOperation.None;
        if (VariationAction.IsMatch(prompt) && (hasImageContext || refersToImage))
            return ChatImageOperation.Variation;
        if (EditAction.IsMatch(prompt) && (hasImageContext || refersToImage))
            return ChatImageOperation.Edit;
        if (CreateAction.IsMatch(prompt) && refersToImage)
            return ChatImageOperation.Generate;

        return ChatImageOperation.None;
    }
}
