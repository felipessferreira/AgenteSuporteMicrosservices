using System.Text;
using System.Text.Json;
using AgenteSuporte.Contratos.Eventos;
using AgenteSuporte.Contratos.Rpc;
using AgenteSuporte.Mensageria;
using AgenteSuporte.Mensageria.Rpc;
using Xunit;

namespace AgenteSuporte.Mensageria.Tests;

/// <summary>
/// Garante o "formato no fio": se alguém mudar a serialização sem querer,
/// os serviços em versões diferentes deixariam de se entender. Estes testes pegam isso.
/// </summary>
public class SerializadorMensagensTests
{
    [Fact]
    public void Evento_vai_e_volta_sem_perder_dados()
    {
        var original = new TicketAbertoEvento(42, "Deploy falhando", "Alta", new DateTime(2026, 12, 14, 10, 0, 0, DateTimeKind.Utc), "Agente");

        var copia = SerializadorMensagens.Desserializar<TicketAbertoEvento>(SerializadorMensagens.Serializar(original));

        Assert.Equal(original, copia);
    }

    [Fact]
    public void Json_usa_camelCase_para_ser_lido_por_qualquer_linguagem()
    {
        var json = Encoding.UTF8.GetString(SerializadorMensagens.Serializar(new ConsultarTicketRequisicao(7)));

        Assert.Equal("""{"id":7}""", json);
    }

    [Fact]
    public void Resposta_rpc_de_falha_preserva_o_motivo()
    {
        var falha = RespostaRpc<TicketResposta>.Falha("Título curto demais.");

        var copia = SerializadorMensagens.Desserializar<RespostaRpc<TicketResposta>>(SerializadorMensagens.Serializar(falha));

        Assert.False(copia.Sucesso);
        Assert.Null(copia.Dados);
        Assert.Equal("Título curto demais.", copia.Erro);
    }

    [Fact]
    public void Auditoria_consegue_ler_qualquer_evento_como_JsonElement()
    {
        var corpo = SerializadorMensagens.Serializar(new FerramentaExecutadaEvento("Tickets.abrir_ticket", "titulo=x", true, 120, DateTime.UtcNow));

        var json = SerializadorMensagens.Desserializar<JsonElement>(corpo);

        Assert.Equal("Tickets.abrir_ticket", json.GetProperty("ferramenta").GetString());
    }
}
