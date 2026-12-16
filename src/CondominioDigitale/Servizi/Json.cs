using System.Text.Json;
using System.Text.Json.Serialization;

namespace CondominioDigitale.Servizi;

public static class Json
{
    /// <summary>snake_case per proprietà ed enum, come le colonne del database.</summary>
    public static readonly JsonSerializerOptions Opzioni = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DictionaryKeyPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) },
    };
}
