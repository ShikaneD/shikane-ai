namespace ShikaneAI.Api.Services;

public class LlmOptions
{
    public string Provider { get; set; } = "Groq";
    public string BaseUrl { get; set; } = "https://api.groq.com/openai/v1/";
    public string Model { get; set; } = "openai/gpt-oss-120b";
    public string VisionModel { get; set; } = "qwen/qwen3.8-27b";
    public string ApiKey { get; set; } = "";
    public double Temperature { get; set; } = 0.6;
    public int MaxHistoryMessages { get; set; } = 20;
}
