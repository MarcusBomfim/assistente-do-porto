using System.Runtime.CompilerServices;
using System.Text.Json;
using AssistenteDoPorto.Nucleo;
using AssistenteDoPorto.Nucleo.Normas;
using AssistenteDoPorto.Nucleo.Requisicoes;

namespace AssistenteDoPorto.Terminal.Testes;

/// <summary>/busca e /norma (Parte 3), com o índice em memória e um modelo que cita.</summary>
public sealed class NormasNoTerminalTestes
{
    private sealed class GeradorSimples : IGeradorDeEmbeddings
    {
        public string Nome => "simples";

        public int Dimensoes => 32;

        public int Perguntas { get; private set; }

        public Task<IReadOnlyList<float[]>> Passagens(IReadOnlyList<string> textos, CancellationToken cancelamento) =>
            Task.FromResult<IReadOnlyList<float[]>>([.. textos.Select(Vetor)]);

        public Task<float[]> Pergunta(string texto, CancellationToken cancelamento)
        {
            Perguntas++;
            return Task.FromResult(Vetor(texto));
        }

        private float[] Vetor(string texto)
        {
            var vetor = new float[Dimensoes];
            foreach (var palavra in Palavras.QueContam(texto))
            {
                vetor[palavra.Aggregate(7u, (h, c) => (h * 31) + c) % (uint)Dimensoes] += 1;
            }

            return vetor;
        }
    }

    /// <summary>Responde com o roteiro dado: texto, marcas de citação e o fim com as citações.</summary>
    private sealed class ModeloQueCita(IReadOnlyList<EventoDaResposta> roteiro, params Citacao[] citacoes) : IModeloDeLinguagem
    {
        public List<PedidoAoModelo> Recebidos { get; } = [];

        public Task<RespostaEmJson> ResponderEmJson(PedidoEmJson pedido, CancellationToken cancelamento) =>
            throw new NotSupportedException();

        public async IAsyncEnumerable<EventoDaResposta> Responder(PedidoAoModelo pedido, [EnumeratorCancellation] CancellationToken cancelamento)
        {
            Recebidos.Add(pedido);
            await Task.Yield();

            foreach (var evento in roteiro)
            {
                yield return evento;
            }

            var texto = string.Concat(roteiro.OfType<TrechoDeTexto>().Select(t => t.Texto));
            yield return new RespostaCompleta(texto, [JsonSerializer.SerializeToElement(new { type = "text", text = texto })], new UsoDeTokens(4_000, 200), MotivoDeParada.Terminou, "claude-opus-5-6")
            {
                Citacoes = citacoes,
            };
        }
    }

    private sealed class RelogioParado : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new DateTimeOffset(2026, 12, 28, 10, 0, 0, TimeSpan.FromHours(-3)).ToUniversalTime();
    }

    private static readonly Lazy<(IndiceEmMemoria Indice, GeradorSimples Gerador)> Indexado = new(() =>
    {
        var gerador = new GeradorSimples();
        var indice = new IndiceEmMemoria();
        new Indexador(gerador, indice, new RelogioParado()).Indexar(FontesDasNormas.Trechos).GetAwaiter().GetResult();
        return (indice, gerador);
    });

    private static (string Saida, ModeloQueCita Modelo) Conversar(
        ModeloQueCita modelo,
        string? problema,
        bool semNormas,
        params string[] linhas)
    {
        var relogio = new RelogioParado();
        var (indice, gerador) = Indexado.Value;
        var busca = new BuscaNasNormas(gerador, indice, relogio);
        var normas = semNormas
            ? null
            : new NormasDaSessao(busca, new ConsultaAsNormas(busca, modelo, TabelaDePrecos.Oficial, relogio, "Instruções."), _ => Task.FromResult(problema));
        var saida = new StringWriter();
        var sessao = new SessaoNoTerminal(
            new Assistente(modelo, TabelaDePrecos.Oficial, relogio, "Instruções."),
            new LeitorDeRequisicao(modelo, TabelaDePrecos.Oficial, relogio, "Instruções."),
            new StringReader(string.Join('\n', linhas)),
            saida,
            "claude-opus-5-6",
            "medium",
            normas,
            "O modelo de embeddings não está aqui. Baixe com ferramentas/baixar-modelo.ps1.");

        sessao.Conversar().GetAwaiter().GetResult();
        return (saida.ToString(), modelo);
    }

    private static (string Saida, ModeloQueCita Modelo) Conversar(ModeloQueCita modelo, params string[] linhas) =>
        Conversar(modelo, problema: null, semNormas: false, linhas);

    private static ModeloQueCita Silencioso() => new([]);

    [Fact]
    public void A_busca_mostra_os_trechos_e_quem_achou_sem_chamar_o_modelo()
    {
        var (saida, modelo) = Conversar(Silencioso(), "/busca o que diz o item 29.16.3?", "/sair");

        Assert.Contains("Sem custo: a busca roda nesta máquina.", saida, StringComparison.Ordinal);
        Assert.Contains("1. NR-29, item 29.16.3 (a pergunta citou)", saida, StringComparison.Ordinal);
        Assert.Empty(modelo.Recebidos);
    }

    [Fact]
    public void Busca_sozinha_pergunta_o_que_buscar()
    {
        var (saida, _) = Conversar(Silencioso(), "/busca", "portaló", "/sair");

        Assert.Contains("Buscar nas normas: ", saida, StringComparison.Ordinal);
        Assert.Contains("Glossário, Portaló", saida, StringComparison.Ordinal);
    }

    [Fact]
    public void Um_comando_parecido_nao_e_a_busca()
    {
        var modelo = new ModeloQueCita([new TrechoDeTexto("Resposta comum.")]);

        var (saida, _) = Conversar(modelo, "/buscar portaló", "/sair");

        Assert.DoesNotContain("Sem custo", saida, StringComparison.Ordinal);
        Assert.Equal("/buscar portaló", Assert.IsType<MensagemDoTrabalhador>(Assert.Single(modelo.Recebidos).Historico[^1]).Texto);
    }

    [Fact]
    public void A_consulta_mostra_a_marca_logo_depois_do_texto_citado_e_as_fontes_no_fim()
    {
        var modelo = new ModeloQueCita(
            [new TrechoDeTexto("Precisa de cesto ou gaiola"), new MarcaDeCitacao([0]), new TrechoDeTexto(".")],
            new Citacao(0, "por meio de cesto ou gaiola"));

        var (saida, _) = Conversar(modelo, "/norma o que diz o item 29.16.3?", "/sair");

        Assert.Contains("[Busca: 6 trechos", saida, StringComparison.Ordinal);
        Assert.Contains("Precisa de cesto ou gaiola[1].", saida, StringComparison.Ordinal);
        Assert.Contains("Fontes citadas:\n[1] NR-29, item 29.16.3\n    \"por meio de cesto ou gaiola\"".ReplaceLineEndings(), saida, StringComparison.Ordinal);
        Assert.Contains("Confira no texto oficial", saida, StringComparison.Ordinal);
    }

    [Fact]
    public void Resposta_sem_citacao_vem_com_aviso()
    {
        var (saida, _) = Conversar(new ModeloQueCita([new TrechoDeTexto("Acho que pode.")]), "/norma posso fumar no porão?", "/sair");

        Assert.Contains("Atenção: a resposta não citou nenhum trecho das normas.", saida, StringComparison.Ordinal);
    }

    [Fact]
    public void Com_o_indice_fora_de_dia_diz_o_que_rodar_e_nao_chama_o_modelo()
    {
        var modelo = Silencioso();

        var (saida, _) = Conversar(modelo, problema: "Rode --indexar.", semNormas: false, "/norma portaló", "/sair");

        Assert.Contains("Rode --indexar.", saida, StringComparison.Ordinal);
        Assert.Empty(modelo.Recebidos);
    }

    [Fact]
    public void Sem_o_modelo_de_embeddings_diz_como_baixar()
    {
        var (saida, _) = Conversar(Silencioso(), problema: null, semNormas: true, "/busca portaló", "/sair");

        Assert.Contains("baixar-modelo.ps1", saida, StringComparison.Ordinal);
    }

    [Fact]
    public void O_custo_da_sessao_soma_as_consultas()
    {
        var (saida, _) = Conversar(new ModeloQueCita([new TrechoDeTexto("Um.")]), "/norma portaló", "/custo", "/sair");

        // Opus 5.6: 4.000 × US$ 4/M + 200 × US$ 20/M = US$ 0,0200.
        Assert.Contains("Sessão: 1 pedido(s), 4.000 tokens de entrada e 200 de saída, US$ 0,0200", saida, StringComparison.Ordinal);
    }

    [Fact]
    public void A_ajuda_da_conversa_fala_dos_comandos_novos()
    {
        var (saida, _) = Conversar(Silencioso(), "/sair");

        Assert.Contains("/busca <texto>", saida, StringComparison.Ordinal);
        Assert.Contains("/norma <pergunta>", saida, StringComparison.Ordinal);
    }
}

public sealed class ApresentacaoDasNormasTestes
{
    [Fact]
    public void A_marca_numera_a_partir_de_um()
    {
        Assert.Equal("[1][3]", ApresentacaoDasNormas.Marca(new MarcaDeCitacao([0, 2])));
    }

    [Fact]
    public void A_medicao_mostra_a_tabela_e_as_perguntas_perdidas()
    {
        var perdida = new PerguntaDeReferencia("o OGMO pode ter lucro?", ["lei-12815:art-39"], "sentido", "");
        var achada = new PerguntaDeReferencia("item 29.16.3", ["nr-29:29.16.3"], "referencia", "");
        var medicao = new MedicaoDaBusca(ModoDeBusca.Completa, [new(achada, 1), new(perdida, null)]);

        var texto = ApresentacaoDasNormas.Medicao([medicao], enviados: 6);

        Assert.Contains("completa      50%      50%      50%   0,50   1 -", texto, StringComparison.Ordinal);
        Assert.Contains("\"o OGMO pode ter lucro?\" (esperado lei-12815:art-39; veio depois do 12º)", texto, StringComparison.Ordinal);
    }
}
