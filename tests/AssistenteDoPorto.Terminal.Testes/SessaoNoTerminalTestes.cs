using System.Runtime.CompilerServices;
using System.Text.Json;
using AssistenteDoPorto.Nucleo;
using AssistenteDoPorto.Terminal;

namespace AssistenteDoPorto.Terminal.Testes;

public sealed class SessaoNoTerminalTestes
{
    private sealed class ModeloFixo(params RespostaCompleta[] respostas) : IModeloDeLinguagem
    {
        private int _vez;

        public List<PedidoAoModelo> Recebidos { get; } = [];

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
        var assistente = new Assistente(modelo, TabelaDePrecos.Oficial, TimeProvider.System, "Instruções.");
        var saida = new StringWriter();
        var sessao = new SessaoNoTerminal(assistente, new StringReader(string.Join('\n', linhas)), saida, "claude-opus-5-6", "medium");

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

    [Fact]
    public void O_fim_da_entrada_fecha_como_sair()
    {
        var (saida, _) = Conversar(new ModeloFixo());

        Assert.Contains("Sessão: 0 pedido(s)", saida, StringComparison.Ordinal);
    }
}
