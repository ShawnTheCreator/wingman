using System.Text.Json.Serialization;

namespace Wingman.Models;

[JsonSerializable(typeof(ContextPayload))]
[JsonSerializable(typeof(OpenAiResponse))]
[JsonSerializable(typeof(OpenAiRequest))]
public partial class WingmanJsonContext : JsonSerializerContext
{
}

public class OpenAiRequest
{
    [JsonPropertyName("model")]
    public string Model { get; set; } = "gpt-5.6";
    
    [JsonPropertyName("messages")]
    public List<OpenAiMessage> Messages { get; set; } = new();

    [JsonPropertyName("temperature")]
    public double Temperature { get; set; } = 0.2;

    [JsonPropertyName("max_tokens")]
    public int MaxTokens { get; set; } = 2048;

    [JsonPropertyName("response_format")]
    public OpenAiResponseFormat ResponseFormat { get; set; } = new();
}

public class OpenAiMessage
{
    [JsonPropertyName("role")]
    public string Role { get; set; } = "";
    
    [JsonPropertyName("content")]
    public string Content { get; set; } = "";
}

public class OpenAiResponseFormat
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = "json_object";
}
