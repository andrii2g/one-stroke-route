using System.Text.Json;
using System.Text.Json.Serialization;

namespace OneStrokeRoute;

public static class DrawingJson
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    public static Drawing Read(Stream input) =>
        JsonSerializer.Deserialize<Drawing>(input, SerializerOptions)
        ?? throw new JsonException("The input must contain a drawing object.");
}
