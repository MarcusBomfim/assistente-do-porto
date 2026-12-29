using System.Runtime.CompilerServices;
using System.Text.Json;
using AssistenteDoPorto.Nucleo;
using AssistenteDoPorto.Nucleo.Requisicoes;
using AssistenteDoPorto.Terminal;

namespace AssistenteDoPorto.Terminal.Testes;

public sealed class SessaoNoTerminalTestes
{
    /// <summary>Terça-feira, 22/12/2026, 14h05 em Brasília.</summary>
    private sealed class RelogioParado : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new DateTimeOffset(2026, 12, 22, 14, 5, 0, TimeSpan.FromHours(-3)).ToUniversalTime();
    }

    private sealed class ModeloFixo(params RespostaCompleta[] respostas) : IModeloDeLinguagem
    {
        private int _vez;

        public List<PedidoAoModelo> Recebidos { get; } = [];

        public Queue<string> Jsons { get; } = new();

        public List<PedidoEmJson> RecebidosEmJson { get; } = [];

        public Task<RespostaEmJson> ResponderEmJson(PedidoEmJson pedido, CancellationToken cancelamento)
        {
            RecebidosEmJson.Add(pedido);

            return Task.FromResult(new RespostaEmJson(Jsons.Dequeue(), new UsoDeTokens(1_500, 400), MotivoDeParada.Terminou, "claude-opus-5-6"));
        }

        public async IAsyncEnumerable<EventoDaResposta> Responder(
            PedidoAoModelo pedido,
            [EnumeratorCancellation] CancellationToken cancelamento)
        {
            Recebidos.Add(pedido);
            var resposta = respostas[_vez++];
            await Task.Yield();

            if (resposta.Texto.Length > 0)
            {
                yield return new TrechoDeTexto(resposta.Texto);
            }

            yield return resposta;
        }
    }

    private static RespostaCompleta Resposta(string texto, MotivoDeParada motivo = MotivoDeParada.Terminou, string modelo = "claude-opus-5-6") =>
        new(texto, [JsonSerializer.SerializeToElement(new { type = "text", text = texto })], new UsoDeTokens(800, 300), motivo, modelo);

    private static (string Saida, Assistente Assistente) Conversar(ModeloFixo modelo, params string[] linhas)
    {
        var relogio = new RelogioParado();
        var assistente = new Assistente(modelo, TabelaDePrecos.Oficial, relogio, "Instruções.");
        var leitor = new LeitorDeRequisicao(modelo, TabelaDePrecos.Oficial, relogio, "Instruções da requisição.");
        var saida = new StringWriter();
        var sessao = new SessaoNoTerminal(assistente, leitor, new StringReader(string.Join('\n', linhas)), saida, "claude-opus-5-6", "medium");

        sessao.Conversar().GetAwaiter().GetResult();

        return (saida.ToString(), assistente);
    }

    [Fact]
    public void Mostra_a_resposta_e_depois_o_custo()
    {
        var (saida, _) = Conversar(new ModeloFixo(Resposta("É o órgão gestor.")), "O que é o OGMO?", "/sair");

        Assert.Contains("É o órgão gestor.", saida, StringComparison.Ordinal);
        Assert.Contains("800 tokens de entrada, 300 de saída", saida, StringComparison.Ordinal);
        Assert.Contains("US$ 0,0092", saida, StringComparison.Ordinal);
    }

    [Fact]
    public void Nova_conversa_nao_leva_o_que_foi_dito_antes()
    {
        var modelo = new ModeloFixo(Resposta("Um."), Resposta("Dois."));

        Conversar(modelo, "Primeira", "/nova", "Segunda", "/sair");

        Assert.Single(modelo.Recebidos[1].Historico);
    }

    [Fact]
    public void Custo_mostra_o_total_da_sessao()
    {
        var (saida, _) = Conversar(new ModeloFixo(Resposta("Um."), Resposta("Dois.")), "Primeira", "Segunda", "/custo", "/sair");

        Assert.Contains("Sessão: 2 pedido(s), 1.600 tokens de entrada e 600 de saída, US$ 0,0184", saida, StringComparison.Ordinal);
    }

    [Fact]
    public void Raciocinio_liga_e_desliga()
    {
        var (_, assistente) = Conversar(new ModeloFixo(), "/raciocinio", "/sair");

        Assert.True(assistente.MostrarRaciocinio);
    }

    [Fact]
    public void Recusa_explica_e_tira_a_pergunta_da_conversa()
    {
        var (saida, assistente) = Conversar(new ModeloFixo(Resposta("", MotivoDeParada.Recusou)), "Pergunta", "/sair");

        Assert.Contains("O modelo recusou responder.", saida, StringComparison.Ordinal);
        Assert.Empty(assistente.Conversa.Mensagens);
    }

    [Fact]
    public void Avisa_quando_quem_respondeu_foi_o_modelo_de_reserva()
    {
        var (saida, _) = Conversar(new ModeloFixo(Resposta("Oi.", modelo: "claude-opus-5-5")), "Oi", "/sair");

        Assert.Contains("modelo de reserva: claude-opus-5-5", saida, StringComparison.Ordinal);
    }

    private const string TextoSemBerco = "2 ternos de estiva amanhã de manhã no navio Atlântico Sul, Terminal Cais Leste, com 6 estivadores cada";

    private static string Json(string? berco) => $$"""
        {
          "categoria": { "valor": "estiva", "trecho": "ternos de estiva" },
          "dia": { "valor": "2026-12-23", "trecho": "amanhã" },
          "turno": { "valor": "manha", "trecho": "de manhã" },
          "navio": { "valor": "Atlântico Sul", "trecho": "navio Atlântico Sul" },
          "terminal": { "valor": "Terminal Cais Leste", "trecho": "Terminal Cais Leste" },
          "berco": {{(berco is null ? "null" : $$"""{ "valor": "{{berco}}", "trecho": "berço {{berco}}" }""")}},
          "ternos": [
            {
              "quantidade_de_ternos": 2,
              "vagas": [ { "funcao": "Estivador", "como_escrito": "estivadores", "quantidade": 6 } ],
              "trecho": "2 ternos de estiva"
            }
          ],
          "duvidas": []
        }
        """;

    [Fact]
    public void Requisicao_incompleta_pergunta_e_o_complemento_vai_junto_do_texto()
    {
        var modelo = new ModeloFixo();
        modelo.Jsons.Enqueue(Json(berco: null));
        modelo.Jsons.Enqueue(Json(berco: "4"));

        var (saida, _) = Conversar(modelo, "/requisicao", TextoSemBerco, "berço 4", "/sair");

        Assert.Contains("Falta uma coisa:\n- Em qual berço?", saida.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.Contains("Requisição pronta.", saida, StringComparison.Ordinal);
        Assert.Contains("Terno 2: 6 × estivador", saida, StringComparison.Ordinal);
        Assert.Contains("No total: 12 × estivador", saida, StringComparison.Ordinal);
        Assert.Contains("Período: 23/12/2026 (quarta-feira), manhã, das 7h às 13h", saida, StringComparison.Ordinal);
        Assert.Contains(TextoSemBerco + "\nberço 4", modelo.RecebidosEmJson[1].Mensagem.ReplaceLineEndings("\n"), StringComparison.Ordinal);
    }

    [Fact]
    public void Enter_vazio_deixa_a_requisicao_como_esta()
    {
        var modelo = new ModeloFixo();
        modelo.Jsons.Enqueue(Json(berco: null));

        var (saida, _) = Conversar(modelo, "/requisicao", TextoSemBerco, "", "/sair");

        Assert.Single(modelo.RecebidosEmJson);
        Assert.DoesNotContain("Requisição pronta.", saida, StringComparison.Ordinal);
    }

    [Fact]
    public void O_custo_da_sessao_soma_as_leituras_de_requisicao()
    {
        var modelo = new ModeloFixo();
        modelo.Jsons.Enqueue(Json(berco: null));

        var (saida, _) = Conversar(modelo, "/requisicao", TextoSemBerco, "", "/custo", "/sair");

        Assert.Contains("Sessão: 1 pedido(s), 1.500 tokens de entrada e 400 de saída, US$ 0,0140", saida, StringComparison.Ordinal);
    }

    [Fact]
    public void Esquema_mostra_o_json_que_o_modelo_segue()
    {
        var (saida, _) = Conversar(new ModeloFixo(), "/esquema", "/sair");

        Assert.Contains("\"additionalProperties\": false", saida, StringComparison.Ordinal);
        Assert.Contains("\"quantidade_de_ternos\"", saida, StringComparison.Ordinal);
    }

    [Fact]
    public void O_fim_da_entrada_fecha_como_sair()
    {
        var (saida, _) = Conversar(new ModeloFixo());

        Assert.Contains("Sessão: 0 pedido(s)", saida, StringComparison.Ordinal);
    }
}
