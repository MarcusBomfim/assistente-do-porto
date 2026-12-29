using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AssistenteDoPorto.Nucleo;
using AssistenteDoPorto.Nucleo.Avaliacoes;
using AssistenteDoPorto.Nucleo.Normas;

namespace AssistenteDoPorto.Terminal.Testes;

public sealed class ArgumentosDaAvaliacaoTestes
{
    [Fact]
    public void Avaliar_sem_mais_nada_e_o_plano_do_baseline_no_ajuste()
    {
        var avaliacao = Argumentos.Ler(["--avaliar"]).Avaliacao!;

        Assert.Equal(ComandoDaAvaliacao.Avaliar, avaliacao.Comando);
        Assert.False(avaliacao.Confirmar);
        Assert.Equal("baseline", avaliacao.Variante);
        Assert.Equal(Conjunto.Ajuste, avaliacao.Conjunto);
        Assert.Equal((1, 4, "claude-sonnet-5-6", ".claude/hillclimb/norma"), (avaliacao.Repeticoes, avaliacao.Paralelos, avaliacao.ModeloDoJuiz, avaliacao.Pasta));
    }

    [Fact]
    public void Le_todas_as_opcoes_da_avaliacao()
    {
        var avaliacao = Argumentos.Ler([
            "--avaliar", "--confirmar", "--variante", "v2", "--conjunto", "todos", "--repeticoes", "3",
            "--limite", "8", "--paralelos", "2", "--modelo-juiz", "claude-haiku-5-5", "--pasta", "rodadas",
        ]).Avaliacao!;

        Assert.True(avaliacao.Confirmar);
        Assert.Equal(("v2", (Conjunto?)null, 3, 8, 2, "claude-haiku-5-5", "rodadas"),
            (avaliacao.Variante, avaliacao.Conjunto, avaliacao.Repeticoes, avaliacao.Limite, avaliacao.Paralelos, avaliacao.ModeloDoJuiz, avaliacao.Pasta));
    }

    [Fact]
    public void Comparar_le_as_duas_variantes()
    {
        var avaliacao = Argumentos.Ler(["--comparar", "baseline", "v1"]).Avaliacao!;

        Assert.Equal(ComandoDaAvaliacao.Comparar, avaliacao.Comando);
        Assert.Equal(("baseline", "v1"), avaliacao.Variantes);
    }

    [Fact]
    public void O_relatorio_olha_todos_os_casos_por_padrao()
    {
        Assert.Null(Argumentos.Ler(["--relatorio"]).Avaliacao!.Conjunto);
    }

    [Theory]
    [InlineData("--confirmar")]
    [InlineData("--variante", "v1")]
    [InlineData("--limite", "3")]
    public void Opcao_da_avaliacao_sem_o_comando_e_erro(params string[] args)
    {
        var erro = Assert.Throws<ArgumentException>(() => Argumentos.Ler(args));

        Assert.Contains("é da avaliação", erro.Message);
    }

    [Theory]
    [InlineData("--repeticoes", "0")]
    [InlineData("--paralelos", "99")]
    [InlineData("--limite", "três")]
    [InlineData("--conjunto", "treino")]
    public void Valor_fora_do_lugar_e_erro(string opcao, string valor)
    {
        Assert.Throws<ArgumentException>(() => Argumentos.Ler(["--avaliar", opcao, valor]));
    }

    [Fact]
    public void Dois_comandos_da_avaliacao_juntos_e_erro()
    {
        Assert.Throws<ArgumentException>(() => Argumentos.Ler(["--avaliar", "--relatorio"]));
    }
}

public sealed class RegistroEmArquivosTestes : IDisposable
{
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "porto-avaliacao-" + Guid.NewGuid().ToString("N"));

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (Directory.Exists(_pasta))
        {
            Directory.Delete(_pasta, recursive: true);
        }
    }

    internal static CasoDeAvaliacao Caso(string id = "banheiro", Conjunto conjunto = Conjunto.Ajuste) =>
        new(id, conjunto, "qual a distância até o banheiro?", Comportamento.Respondeu, ["nr-29:29.25.4"], ["200 metros"], ["sentido", "nr-29"], "t");

    internal static RespostaDoCaso Resposta(string caso = "banheiro", int repeticao = 0)
    {
        var trecho = FontesDasNormas.Trechos.Single(t => t.Id == "nr-29:29.25.4");

        return new RespostaDoCaso(
            caso, repeticao, "qual a distância até o banheiro?", "Instruções.", "Até 200 metros.[1]",
            [trecho], [new FonteCitada(1, trecho, ["29.25.4 O deslocamento"])],
            MotivoDeParada.Terminou, "claude-opus-5-6", new UsoDeTokens(4_000, 200, 10, 5), 0.02m, 6.5);
    }

    internal static ResultadoDoCaso Resultado(CasoDeAvaliacao caso, double aprovada, int repeticao = 0) => new(
        caso, repeticao, SituacaoDoCaso.Ok,
        new Dictionary<string, double> { ["aprovada"] = aprovada, ["fiel"] = 1, ["cobertura"] = aprovada },
        aprovada < 1 ? new Dictionary<string, string> { ["cobertura"] = "faltou" } : [],
        Resposta(caso.Id, repeticao));

    [Fact]
    public void A_variante_tem_de_ter_o_nome_que_o_relatorio_reconhece()
    {
        Assert.Throws<ArgumentException>(() => new RegistroEmArquivos(_pasta, "instrucoes-novas"));
        _ = new RegistroEmArquivos(_pasta, "v12");
    }

    [Fact]
    public async Task A_resposta_guardada_volta_igual()
    {
        var registro = new RegistroEmArquivos(_pasta, "baseline");
        await registro.GuardarResposta(Resposta(), Cancelamento);

        var guardada = await registro.RespostaGuardada("banheiro", 0, Cancelamento);

        Assert.NotNull(guardada);
        Assert.Equal(Resposta().Texto, guardada.Texto);
        Assert.Equal(Resposta().Uso, guardada.Uso);
        Assert.Equal("nr-29:29.25.4", Assert.Single(guardada.Enviados).Id);
        Assert.Equal(1, Assert.Single(guardada.Fontes).Numero);
        Assert.Null(await registro.RespostaGuardada("banheiro", 1, Cancelamento));
    }

    [Fact]
    public async Task O_resultado_vai_no_formato_do_relatorio_com_a_conversa()
    {
        var registro = new RegistroEmArquivos(_pasta, "baseline");

        await registro.GuardarResultado(Resultado(Caso(), 1), Cancelamento);

        var linha = JsonNode.Parse(Assert.Single(File.ReadAllLines(Path.Combine(_pasta, "baseline", "results.jsonl"))))!;
        Assert.Equal("banheiro", linha["prompt_id"]!.GetValue<string>());
        Assert.Equal(0, linha["rep"]!.GetValue<int>());
        Assert.Equal("ok", linha["status"]!.GetValue<string>());
        Assert.Equal("end_turn", linha["stop_reason"]!.GetValue<string>());
        Assert.Equal(1, linha["grade"]!["aprovada"]!.GetValue<double>());
        Assert.Equal(4_015, linha["in_tokens"]!.GetValue<long>());
        Assert.Equal(["sentido", "nr-29"], linha["tags"]!.AsArray().Select(t => t!.GetValue<string>()));
        Assert.Equal("ajuste", linha["meta"]!["conjunto"]!.GetValue<string>());

        var conversa = JsonNode.Parse(File.ReadAllText(Path.Combine(_pasta, "baseline", "traces", "banheiro_rep0.json")))!.AsArray();
        Assert.Equal(["system", "user", "assistant"], conversa.Select(t => t!["role"]!.GetValue<string>()));
        Assert.Contains("[1] NR-29, item 29.25.4", conversa[1]!["content"]!.GetValue<string>());
        Assert.Contains((("banheiro", 0)), await registro.JaAvaliados(Cancelamento));
    }

    [Fact]
    public async Task A_falha_nao_ocupa_o_lugar_do_caso_e_sai_quando_ele_ganha_nota()
    {
        var registro = new RegistroEmArquivos(_pasta, "baseline");
        await registro.GuardarFalha(new FalhaDoCaso("banheiro", 0, ClasseDaFalha.TempoEsgotado, "passou do teto", 1, new UsoDeTokens(10, 5), 0.001m, null), Cancelamento);
        await registro.GuardarFalha(new FalhaDoCaso("outro", 0, ClasseDaFalha.Servico, "529", 3, UsoDeTokens.Zero, 0m, null), Cancelamento);

        Assert.Empty(await registro.JaAvaliados(Cancelamento));
        Assert.Equal(new Dictionary<string, int> { ["timeout"] = 1, ["api_error"] = 1 }, await RegistroEmArquivos.LerFalhas(_pasta, "baseline", Cancelamento));

        await registro.GuardarResultado(Resultado(Caso(), 1), Cancelamento);

        Assert.Equal(new Dictionary<string, int> { ["api_error"] = 1 }, await RegistroEmArquivos.LerFalhas(_pasta, "baseline", Cancelamento));
        var superada = JsonNode.Parse(Assert.Single(File.ReadAllLines(Path.Combine(_pasta, "baseline", "errors-superados.jsonl"))))!;
        Assert.Equal(0.001m, superada["cost_usd"]!.GetValue<decimal>());
    }

    [Fact]
    public async Task As_linhas_lidas_de_volta_dao_o_mesmo_relatorio()
    {
        var registro = new RegistroEmArquivos(_pasta, "baseline");
        await registro.GuardarResultado(Resultado(Caso("a"), 1), Cancelamento);
        await registro.GuardarResultado(Resultado(Caso("b", Conjunto.Conferencia), 0), Cancelamento);

        var linhas = await RegistroEmArquivos.LerResultados(_pasta, "baseline", [], Cancelamento);
        var relatorio = RelatorioDaRodada.Calcular(linhas);

        Assert.Equal(1, relatorio.Nota(Metricas.Aprovada, Conjunto.Ajuste)!.Media);
        Assert.Equal(0, relatorio.Nota(Metricas.Aprovada, Conjunto.Conferencia)!.Media);
        Assert.Equal(0.04m, relatorio.CustoDasRespostas);
        Assert.Equal("faltou", Assert.Single(relatorio.Reprovados).Motivos.Single().Porque);
    }

    [Fact]
    public void O_estado_diz_as_metricas_e_a_separacao()
    {
        RegistroEmArquivos.GravarEstado(_pasta, CasoDeAvaliacao.Todos);

        var estado = JsonNode.Parse(File.ReadAllText(Path.Combine(_pasta, "_state.json")))!;
        var metricas = estado["metrics"]!.AsArray();
        Assert.Equal("aprovada", metricas[0]!["id"]!.GetValue<string>());
        Assert.Equal("binary", metricas[0]!["kind"]!.GetValue<string>());
        Assert.Equal("float", metricas.Single(m => m!["id"]!.GetValue<string>() == "cobertura")!["kind"]!.GetValue<string>());
        Assert.Equal(CasoDeAvaliacao.Todos.Count, estado["train_ids"]!.AsArray().Count + estado["test_ids"]!.AsArray().Count);
        Assert.All(metricas, m => Assert.InRange(m!["label"]!.GetValue<string>().Length, 1, 14));
    }

    [Fact]
    public async Task As_variantes_saem_em_ordem_e_so_as_que_tem_resultado()
    {
        foreach (var nome in new[] { "v10", "baseline", "v2" })
        {
            await new RegistroEmArquivos(_pasta, nome).GuardarResultado(Resultado(Caso(), 1), Cancelamento);
        }

        Directory.CreateDirectory(Path.Combine(_pasta, "v3"));
        Directory.CreateDirectory(Path.Combine(_pasta, "rascunho"));

        Assert.Equal(["baseline", "v2", "v10"], RegistroEmArquivos.Variantes(_pasta));
    }
}

public sealed partial class AvaliacaoNoTerminalTestes : IDisposable
{
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "porto-avaliacao-" + Guid.NewGuid().ToString("N"));

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (Directory.Exists(_pasta))
        {
            Directory.Delete(_pasta, recursive: true);
        }
    }

    /// <summary>
    /// Faz o assistente e o juiz ao mesmo tempo. O assistente responde sempre a
    /// mesma frase; o juiz não vê afirmação nenhuma e não acha nenhum ponto
    /// (conta os pontos da mensagem para devolver o número certo).
    /// </summary>
    private sealed partial class ModeloDeTeste(string modelo) : IModeloDeLinguagem
    {
        private int _pedidos;

        public int Pedidos => _pedidos;

        public Task<RespostaEmJson> ResponderEmJson(PedidoEmJson pedido, CancellationToken cancelamento)
        {
            Interlocked.Increment(ref _pedidos);
            var json = pedido.Mensagem.Contains("<pontos>", StringComparison.Ordinal)
                ? JsonSerializer.Serialize(new
                {
                    comportamento = new { porque = "Não achou.", valor = "disse_que_nao_achou" },
                    pontos = Ponto().Matches(pedido.Mensagem[pedido.Mensagem.IndexOf("<pontos>", StringComparison.Ordinal)..])
                        .Select(m => new { ponto = m.Groups[1].Value, trecho_da_resposta = (string?)null, coberto = false }),
                })
                : """{"afirmacoes":[]}""";

            return Task.FromResult(new RespostaEmJson(json, new UsoDeTokens(1_000, 100), MotivoDeParada.Terminou, modelo));
        }

        public async IAsyncEnumerable<EventoDaResposta> Responder(PedidoAoModelo pedido, [EnumeratorCancellation] CancellationToken cancelamento)
        {
            Interlocked.Increment(ref _pedidos);
            await Task.Yield();
            const string Texto = "Não achei isso na Lei 12.815 nem na NR-29.";
            yield return new TrechoDeTexto(Texto);
            yield return new RespostaCompleta(Texto, [JsonSerializer.SerializeToElement(new { type = "text", text = Texto })], new UsoDeTokens(3_000, 100), MotivoDeParada.Terminou, modelo);
        }

        [GeneratedRegex(@"^- (.+)$", RegexOptions.Multiline)]
        private static partial Regex Ponto();
    }

    private sealed class RelogioParado : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new DateTimeOffset(2026, 12, 29, 10, 0, 0, TimeSpan.FromHours(-3)).ToUniversalTime();
    }

    private static readonly Lazy<(IndiceEmMemoria Indice, GeradorDePalavras Gerador)> Indexado = new(() =>
    {
        var gerador = new GeradorDePalavras();
        var indice = new IndiceEmMemoria();
        new Indexador(gerador, indice, new RelogioParado()).Indexar(FontesDasNormas.Trechos).GetAwaiter().GetResult();
        return (indice, gerador);
    });

    private sealed class GeradorDePalavras : IGeradorDeEmbeddings
    {
        public string Nome => "palavras";

        public int Dimensoes => 32;

        public Task<IReadOnlyList<float[]>> Passagens(IReadOnlyList<string> textos, CancellationToken cancelamento) =>
            Task.FromResult<IReadOnlyList<float[]>>([.. textos.Select(Vetor)]);

        public Task<float[]> Pergunta(string texto, CancellationToken cancelamento) => Task.FromResult(Vetor(texto));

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

    private async Task<(int Codigo, string Saida, string Erros, ModeloDeTeste Assistente, ModeloDeTeste Juiz)> Rodar(params string[] args)
    {
        var assistente = new ModeloDeTeste("claude-opus-5-6");
        var juiz = new ModeloDeTeste("claude-sonnet-5-6");
        var (indice, gerador) = Indexado.Value;
        var relogio = new RelogioParado();
        var busca = new BuscaNasNormas(gerador, indice, relogio);
        var normas = new NormasDaSessao(busca, new ConsultaAsNormas(busca, assistente, TabelaDePrecos.Oficial, relogio, "Instruções."), _ => Task.FromResult<string?>(null));
        var opcoes = Argumentos.Ler([.. args, "--pasta", _pasta, "--paralelos", "1"]).Avaliacao!;
        var (saida, erros) = (new StringWriter(), new StringWriter());

        var codigo = await new AvaliacaoNoTerminal(opcoes, "claude-opus-5-6", _ => juiz, normas, null, saida, erros).Executar(Cancelamento);

        return (codigo, saida.ToString(), erros.ToString(), assistente, juiz);
    }

    [Fact]
    public async Task Sem_confirmar_mostra_o_plano_e_nao_pede_nada()
    {
        var (codigo, saida, _, assistente, juiz) = await Rodar("--avaliar");

        Assert.Equal(0, codigo);
        Assert.Contains("Plano da rodada baseline (casos de ajuste)", saida);
        Assert.Contains("ainda sem medida", saida);
        Assert.Contains("Nada foi pedido à API", saida);
        Assert.Equal(0, assistente.Pedidos + juiz.Pedidos);
        Assert.False(Directory.Exists(_pasta));
    }

    [Fact]
    public async Task O_piloto_confirmado_grava_tudo_e_depois_o_plano_estima_pelo_medido()
    {
        var (codigo, saida, _, assistente, juiz) = await Rodar("--avaliar", "--limite", "2", "--confirmar");

        Assert.Equal(0, codigo);
        Assert.Equal(2, assistente.Pedidos);
        Assert.InRange(juiz.Pedidos, 2, 4);
        Assert.Equal(2, File.ReadAllLines(Path.Combine(_pasta, "baseline", "results.jsonl")).Length);
        Assert.True(File.Exists(Path.Combine(_pasta, "_state.json")));
        Assert.Contains("[2/2]", saida);
        Assert.Contains("Variante baseline: 2 respostas com nota", saida);

        var (_, plano, _, _, _) = await Rodar("--avaliar");

        Assert.Contains("2 já têm nota e não se refazem", plano);
        Assert.Contains("medido em 2 casos de baseline", plano);
    }

    [Fact]
    public async Task O_relatorio_e_a_comparacao_leem_os_arquivos_sem_pedir_nada()
    {
        await Rodar("--avaliar", "--limite", "3", "--confirmar");
        await Rodar("--avaliar", "--limite", "3", "--confirmar", "--variante", "v1");

        var (codigo, relatorio, _, a, j) = await Rodar("--relatorio");
        var (codigoDaComparacao, comparacao, _, _, _) = await Rodar("--comparar", "baseline", "v1");

        Assert.Equal((0, 0), (codigo, codigoDaComparacao));
        Assert.Equal(0, a.Pedidos + j.Pedidos);
        Assert.Contains("Variante baseline", relatorio);
        Assert.Contains("Variante v1", relatorio);
        Assert.Contains("v1 contra baseline, nos 3 casos", comparacao);
        Assert.Contains("dentro do ruído", comparacao);
    }

    [Fact]
    public async Task O_relatorio_sem_rodada_diz_por_onde_comecar()
    {
        var (codigo, _, erros, _, _) = await Rodar("--relatorio");

        Assert.Equal(1, codigo);
        Assert.Contains("Comece com --avaliar", erros);
    }

    [Fact]
    public async Task A_calibracao_sem_confirmar_so_mostra_o_plano()
    {
        var (codigo, saida, _, _, juiz) = await Rodar("--calibrar-juiz");

        Assert.Equal(0, codigo);
        Assert.Contains($"{ExemploDoJuiz.Todos.Count} exemplos × 1", saida);
        Assert.Equal(0, juiz.Pedidos);
    }

    [Fact]
    public async Task A_calibracao_confirmada_grava_os_vereditos()
    {
        var (_, saida, _, _, juiz) = await Rodar("--calibrar-juiz", "--limite", "2", "--confirmar");

        Assert.Equal(4, juiz.Pedidos);
        Assert.Contains("Calibração do juiz: 2 vereditos de 2 exemplos", saida);
        var gravado = JsonNode.Parse(File.ReadAllText(Path.Combine(_pasta, AvaliacaoNoTerminal.ArquivoDaCalibracao)))!;
        Assert.Equal(2, gravado["vereditos"]!.AsArray().Count);
    }

    [Fact]
    public async Task Os_casos_aparecem_por_tipo_com_o_conjunto()
    {
        var (_, saida, _, _, _) = await Rodar("--casos");

        Assert.Contains($"{CasoDeAvaliacao.Todos.Count} casos:", saida);
        Assert.Contains("ferias [conferência]", saida);
    }
}
