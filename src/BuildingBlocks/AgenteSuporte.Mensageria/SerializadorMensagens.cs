using System.Text.Json;
using System.Text.Json.Serialization;

namespace AgenteSuporte.Mensageria;

/// <summary>
/// O RabbitMQ só transporta BYTES: ele não sabe o que é JSON nem C#.
/// Aqui definimos, em um único lugar, como objetos viram bytes e vice-versa.
/// Todos os serviços usam a mesma configuração (camelCase, enums como texto).
/// </summary>
public static class SerializadorMensagens
{
    public const string TipoConteudo = "application/json";

    public static readonly JsonSerializerOptions Opcoes = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public static byte[] Serializar<T>(T mensagem) => JsonSerializer.SerializeToUtf8Bytes(mensagem, Opcoes);

    public static T Desserializar<T>(ReadOnlySpan<byte> corpo)
        => JsonSerializer.Deserialize<T>(corpo, Opcoes)
           ?? throw new InvalidOperationException($"Mensagem vazia ao desserializar {typeof(T).Name}.");
}
