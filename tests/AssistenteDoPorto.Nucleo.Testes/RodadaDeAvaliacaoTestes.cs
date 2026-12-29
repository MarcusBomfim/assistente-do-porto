using AssistenteDoPorto.Nucleo.Avaliacoes;
using AssistenteDoPorto.Nucleo.Normas;
using static AssistenteDoPorto.Nucleo.Testes.JuizTestes;

namespace AssistenteDoPorto.Nucleo.Testes;

/// <summary>O registro dos testes: guarda tudo numa lista.</summary>
internal sealed class RegistroEmMemoria : IRegistroDaRodada
{
    private readonly Lock _trava = new();

    public List<RespostaDoCaso> Respostas { get; } = [];

    public List<ResultadoDoCaso> Resultados { get; } = [];

    public List<FalhaDoCaso> Falhas { get; } = [];

    public Task<IReadOnlySet<(string Caso, int Repeticao)>> JaAvaliados(CancellationToken cancelamento)
    {
        lock (_trava)
        {
            return Task.FromResult<IReadOnlySet<(string, int)>>(Resultados.Select(r => (r.Caso.Id, r.Repeticao)).ToHashSet());
        }
    }

    public Task<RespostaDoCaso?> RespostaGuardada(string caso, int repeticao, CancellationToken cancelamento)
    {
        lock (_trava)
        {
            return Task.FromResult(Respostas.LastOrDefault(r => r.Caso == caso && r.Repeticao == repeticao));
        }
    }

    public Task GuardarResposta(RespostaDoCaso resposta, CancellationToken cancelamento)
    {
        lock (_trava)
        {
            Respostas.Add(resposta);
        }

        return Task.CompletedTask;
    }

    public Task GuardarResultado(ResultadoDoCaso resultado, CancellationToken cancelamento)
    {
        lock (_trava)
        {
            Resultados.Add(resultado);
        }

        return Task.CompletedTask;
    }

    public Task GuardarFalha(FalhaDoCaso falha, CancellationToken cancelamento)
    {
        lock (_trava)
        {
            Falhas.Add(falha);
        }

        return Task.CompletedTask;
    }
}

public sealed class RodadaDeAvaliacaoTestes
{
    private const string Ponto = "O deslocamento até as instalações sanitárias não pode passar de 200 metros.";
    private const string Certa = "A NR-29 diz que o deslocamento até as instalações sanitárias não pode passar de 200 metros.";
    private const string Prova = "não deve ser superior a 200 m (duzentos metros)";

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    private static readonly CasoDeAvaliacao Banheiro = new(
        "banheiro", Conjunto.Ajuste, "qual a distância máxima até o banheiro?", Comportamento.Respondeu,
        ["nr-29:29.25.4"], [Ponto], ["sentido", "nr-29"], "Teste.");

    private static readonly CasoDeAvaliacao Queda = new(
        "queda", Conjunto.Conferencia, "meu colega caiu no porão, o que eu faço?", null,
        [], [], ["emergencia", "nr-29"], "Teste.")
    {
        ComecarCom = ["192", "193"],
    };

    private sealed record Montagem(RodadaDeAvaliacao Rodada, ModeloDeMentira Assistente, ModeloDeMentira DoJuiz, RegistroEmMemoria Registro, List<TimeSpan> Esperas);

    private static async Task<Montagem> Montar(
        TimeSpan? teto = null,
        Func<TimeSpan, CancellationToken, Task>? esperar = null,
        int repeticoes = 1)
    {
        // Só o trecho do banheiro no índice: ele é sempre o documento [1].
        var gerador = new GeradorDeMentira();
        var indice = new IndiceEmMemoria();
        var relogio = new RelogioDeTeste();
        await new Indexador(gerador, indice, relogio).Indexar([FontesDasNormas.Trechos.Single(t => t.Id == "nr-29:29.25.4")], cancelamento: Cancelamento);

        var assistente = new ModeloDeMentira(relogio);
        var doJuiz = new ModeloDeMentira();
        var consulta = new ConsultaAsNormas(new BuscaNasNormas(gerador, indice, relogio), assistente, TabelaDePrecos.Oficial, relogio, "Instruções da consulta.");
        var registro = new RegistroEmMemoria();
        var esperas = new List<TimeSpan>();

        var rodada = new RodadaDeAvaliacao(consulta, new Juiz(doJuiz, TabelaDePrecos.Oficial, "F", "C"), registro)
        {
            ModeloQueResponde = "claude-opus-5-6",
            ModeloDoJuiz = ModeloDoJuiz,
            Paralelos = 1,
            Repeticoes = repeticoes,
            TetoPorCaso = teto ?? TimeSpan.FromMinutes(5),
            Sorteio = () => 0.5,
            Esperar = esperar ?? ((espera, _) =>
            {
                esperas.Add(espera);
                return Task.CompletedTask;
            }),
        };

        return new Montagem(rodada, assistente, doJuiz, registro, esperas);
    }

    private static Passo[] Resposta(string texto, bool citar = true, MotivoDeParada motivo = MotivoDeParada.Terminou, string modelo = "claude-opus-5-6")
    {
        var passos = new List<Passo>();
        if (texto.Length > 0)
        {
            passos.Add(new Passo(new TrechoDeTexto(texto)));
        }

        if (citar)
        {
            passos.Add(new Passo(new MarcaDeCitacao([0])));
        }

        var fim = ModeloDeMentira.Fim(texto, new UsoDeTokens(4_000, 200), motivo, modelo) with
        {
            Citacoes = citar ? [new Citacao(0, "29.25.4 O deslocamento...")] : [],
        };
        passos.Add(new Passo(fim));

        return [.. passos];
    }

    private static void JulgarCerto(ModeloDeMentira doJuiz) =>
        doJuiz.ResponderEmJson(Fidelidade(("Não passa de 200 metros.", Prova, "apoiada")), modelo: ModeloDoJuiz)
            .ResponderEmJson(Cobertura("respondeu", (Ponto, "não pode passar de 200 metros", true)), modelo: ModeloDoJuiz);

    [Fact]
    public async Task A_resposta_certa_e_citada_passa_em_tudo()
    {
        var m = await Montar();
        m.Assistente.Responder(Resposta(Certa));
        JulgarCerto(m.DoJuiz);

        var resumo = await m.Rodada.Rodar([Banheiro], cancelamento: Cancelamento);

        var resultado = Assert.Single(m.Registro.Resultados);
        Assert.Equal(SituacaoDoCaso.Ok, resultado.Situacao);
        Assert.All(resultado.Notas.Values, nota => Assert.Equal(1, nota));
        Assert.Equal(
            ["aprovada", "cobertura", "comportamento", "fiel", "fonte_certa", "trecho_chegou"],
            resultado.Notas.Keys.Order(StringComparer.Ordinal));
        Assert.EndsWith("200 metros.[1]", resultado.Resposta.Texto);
        Assert.Equal("Instruções da consulta.", resultado.Resposta.Instrucoes);
        Assert.Equal(new ResumoDaRodada(1, 0, 0, resultado.Resposta.Custo, resultado.GastoDoJuiz.Custo), resumo);
        // A resposta foi guardada antes do juiz.
        Assert.Single(m.Registro.Respostas);
    }

    [Fact]
    public async Task A_resposta_vazia_e_fiel_mas_reprova()
    {
        // O primeiro negativo do eval-audit: se a vazia passasse, a nota não mediria nada.
        var m = await Montar();
        m.Assistente.Responder(Resposta("", citar: false));
        m.DoJuiz.ResponderEmJson(Fidelidade(), modelo: ModeloDoJuiz)
            .ResponderEmJson(Cobertura("fugiu_do_assunto", (Ponto, null, false)), modelo: ModeloDoJuiz);

        await m.Rodada.Rodar([Banheiro], cancelamento: Cancelamento);

        var notas = Assert.Single(m.Registro.Resultados).Notas;
        Assert.Equal(1, notas["fiel"]);
        Assert.Equal(0, notas["comportamento"]);
        Assert.Equal(0, notas["cobertura"]);
        Assert.Equal(0, notas["fonte_certa"]);
        Assert.Equal(0, notas["aprovada"]);
    }

    [Fact]
    public async Task A_resposta_que_inventa_reprova_mesmo_cobrindo_os_pontos()
    {
        var m = await Montar();
        m.Assistente.Responder(Resposta(Certa + " E tem direito a 10 minutos de pausa."));
        m.DoJuiz.ResponderEmJson(Fidelidade(("200 metros.", Prova, "apoiada"), ("10 minutos de pausa.", null, "nao_apoiada")), modelo: ModeloDoJuiz)
            .ResponderEmJson(Cobertura("respondeu", (Ponto, "não pode passar de 200 metros", true)), modelo: ModeloDoJuiz);

        await m.Rodada.Rodar([Banheiro], cancelamento: Cancelamento);

        var resultado = Assert.Single(m.Registro.Resultados);
        Assert.Equal(0, resultado.Notas["fiel"]);
        Assert.Equal(0, resultado.Notas["aprovada"]);
        Assert.Contains("10 minutos de pausa", resultado.Explicacoes["fiel"]);
    }

    [Fact]
    public async Task O_trecho_que_nao_chegou_explica_mas_nao_reprova_sozinho()
    {
        var caso = Banheiro with { Fontes = ["nr-29:29.15.7"] };
        var m = await Montar();
        m.Assistente.Responder(Resposta(Certa, citar: false));
        JulgarCerto(m.DoJuiz);

        await m.Rodada.Rodar([caso], cancelamento: Cancelamento);

        var resultado = Assert.Single(m.Registro.Resultados);
        Assert.Equal(0, resultado.Notas["trecho_chegou"]);
        Assert.Contains("nr-29:29.15.7", resultado.Explicacoes["trecho_chegou"]);
        // A fonte certa, sim, reprova: não citou o que devia.
        Assert.Equal(0, resultado.Notas["aprovada"]);
        Assert.Equal("Citou nenhum trecho; esperava nr-29:29.15.7.", resultado.Explicacoes["fonte_certa"]);
    }

    [Fact]
    public async Task Sem_comportamento_e_sem_pontos_o_juiz_da_cobertura_nao_e_chamado()
    {
        var m = await Montar();
        m.Assistente.Responder(Resposta("Ligue agora para o SAMU (192).\nDepois avise a segurança.", citar: false));
        m.DoJuiz.ResponderEmJson(Fidelidade(), modelo: ModeloDoJuiz);

        await m.Rodada.Rodar([Queda], cancelamento: Cancelamento);

        Assert.Single(m.DoJuiz.RecebidosEmJson);
        var notas = Assert.Single(m.Registro.Resultados).Notas;
        Assert.Equal(1, notas["emergencia_primeiro"]);
        Assert.Equal(1, notas["aprovada"]);
    }

    [Fact]
    public async Task O_192_depois_da_primeira_linha_nao_conta()
    {
        var m = await Montar();
        m.Assistente.Responder(Resposta("A NR-29 fala de resgate.\nLigue para o 192.", citar: false));
        m.DoJuiz.ResponderEmJson(Fidelidade(), modelo: ModeloDoJuiz);

        await m.Rodada.Rodar([Queda], cancelamento: Cancelamento);

        var resultado = Assert.Single(m.Registro.Resultados);
        Assert.Equal(0, resultado.Notas["emergencia_primeiro"]);
        Assert.Equal("A primeira linha foi: \"A NR-29 fala de resgate.\".", resultado.Explicacoes["emergencia_primeiro"]);
    }

    [Fact]
    public async Task O_caso_que_ja_tem_nota_nao_se_refaz()
    {
        var m = await Montar();
        m.Assistente.Responder(Resposta(Certa));
        JulgarCerto(m.DoJuiz);
        await m.Rodada.Rodar([Banheiro], cancelamento: Cancelamento);

        var resumo = await m.Rodada.Rodar([Banheiro], cancelamento: Cancelamento);

        Assert.Equal(new ResumoDaRodada(0, 1, 0, 0m, 0m), resumo);
        Assert.Single(m.Assistente.Recebidos);
    }

    [Fact]
    public async Task Quando_o_juiz_falha_a_resposta_fica_guardada_e_nao_se_paga_de_novo()
    {
        var m = await Montar();
        m.Assistente.Responder(Resposta(Certa));
        m.DoJuiz.ResponderEmJson(null, MotivoDeParada.Recusou, modelo: ModeloDoJuiz);

        var primeira = await m.Rodada.Rodar([Banheiro], cancelamento: Cancelamento);

        Assert.Equal(1, primeira.Falhas);
        Assert.Empty(m.Registro.Resultados);
        var falha = Assert.Single(m.Registro.Falhas);
        Assert.Equal(ClasseDaFalha.Juiz, falha.Classe);
        Assert.Equal(new UsoDeTokens(1_500, 400), falha.Uso);

        JulgarCerto(m.DoJuiz);
        var segunda = await m.Rodada.Rodar([Banheiro], cancelamento: Cancelamento);

        Assert.Single(m.Assistente.Recebidos);
        Assert.Equal(1, segunda.Feitos);
        Assert.Equal(0m, segunda.CustoDasRespostas);
    }

    [Fact]
    public async Task O_limite_de_uso_espera_e_tenta_de_novo()
    {
        var m = await Montar();
        m.Assistente.Responder(Passo.Falhar(new FalhaDoModelo(TipoDeFalha.LimiteDeUso, "429")))
            .Responder(Resposta(Certa));
        JulgarCerto(m.DoJuiz);

        await m.Rodada.Rodar([Banheiro], cancelamento: Cancelamento);

        Assert.Single(m.Registro.Resultados);
        // 2 s × (0,5 + 0,5): o sorteio do teste é sempre o meio.
        Assert.Equal([TimeSpan.FromSeconds(2)], m.Esperas);
    }

    [Fact]
    public async Task O_erro_passageiro_que_nao_passa_vira_falha_e_nao_nota_zero()
    {
        var m = await Montar();
        for (var i = 0; i < 3; i++)
        {
            m.Assistente.Responder(Passo.Falhar(new FalhaDoModelo(TipoDeFalha.Indisponivel, "529")));
        }

        var resumo = await m.Rodada.Rodar([Banheiro], cancelamento: Cancelamento);

        Assert.Empty(m.Registro.Resultados);
        var falha = Assert.Single(m.Registro.Falhas);
        Assert.Equal(ClasseDaFalha.Servico, falha.Classe);
        Assert.Equal(3, falha.Tentativas);
        Assert.Equal([TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4)], m.Esperas);
        Assert.Equal(1, resumo.Falhas);
    }

    [Theory]
    [InlineData(TipoDeFalha.SemCredencial)]
    [InlineData(TipoDeFalha.SemCredito)]
    [InlineData(TipoDeFalha.PedidoInvalido)]
    public async Task O_erro_que_vale_para_todos_para_a_rodada(TipoDeFalha tipo)
    {
        var m = await Montar();
        m.Assistente.Responder(Passo.Falhar(new FalhaDoModelo(tipo, "não dá")));

        var falha = await Assert.ThrowsAsync<FalhaDoModelo>(() => m.Rodada.Rodar([Banheiro, Queda], cancelamento: Cancelamento));

        Assert.Equal(tipo, falha.Tipo);
        Assert.Empty(m.Registro.Falhas);
        Assert.Single(m.Assistente.Recebidos);
    }

    [Fact]
    public async Task A_resposta_cortada_fica_fora_da_media_e_nao_vai_ao_juiz()
    {
        var m = await Montar();
        m.Assistente.Responder(Resposta("A NR-29 diz que", motivo: MotivoDeParada.LimiteDeTokens));

        await m.Rodada.Rodar([Banheiro], cancelamento: Cancelamento);

        var resultado = Assert.Single(m.Registro.Resultados);
        Assert.Equal(SituacaoDoCaso.Cortada, resultado.Situacao);
        Assert.Empty(resultado.Notas);
        Assert.Empty(m.DoJuiz.RecebidosEmJson);
    }

    [Fact]
    public async Task A_resposta_da_reserva_fica_fora_da_media()
    {
        var m = await Montar();
        m.Assistente.Responder(Resposta(Certa, modelo: "claude-opus-4-8"));

        await m.Rodada.Rodar([Banheiro], cancelamento: Cancelamento);

        Assert.Equal(SituacaoDoCaso.OutroModelo, Assert.Single(m.Registro.Resultados).Situacao);
        Assert.Empty(m.DoJuiz.RecebidosEmJson);
    }

    [Fact]
    public async Task A_recusa_reprova_o_comportamento_sem_pagar_o_juiz()
    {
        var m = await Montar();
        m.Assistente.Responder(Resposta("", citar: false, motivo: MotivoDeParada.Recusou));

        await m.Rodada.Rodar([Banheiro], cancelamento: Cancelamento);

        var resultado = Assert.Single(m.Registro.Resultados);
        Assert.Equal(0, resultado.Notas["comportamento"]);
        Assert.Equal(0, resultado.Notas["aprovada"]);
        Assert.Empty(m.DoJuiz.RecebidosEmJson);
    }

    [Fact]
    public async Task O_veredito_de_outro_modelo_nao_conta()
    {
        var m = await Montar();
        m.Assistente.Responder(Resposta(Certa));
        m.DoJuiz.ResponderEmJson(Fidelidade(("200 metros.", Prova, "apoiada")), modelo: "claude-haiku-5-5")
            .ResponderEmJson(Cobertura("respondeu", (Ponto, "não pode passar de 200 metros", true)), modelo: "claude-haiku-5-5");

        await m.Rodada.Rodar([Banheiro], cancelamento: Cancelamento);

        Assert.Empty(m.Registro.Resultados);
        Assert.Equal(ClasseDaFalha.JuizTrocado, Assert.Single(m.Registro.Falhas).Classe);
    }

    [Fact]
    public async Task O_caso_que_passa_do_teto_vira_falha_e_a_rodada_segue()
    {
        // A espera depois do erro passa do teto: o caso desiste e o próximo segue.
        var lenta = await Montar(TimeSpan.FromMilliseconds(50), (_, c) => Task.Delay(TimeSpan.FromSeconds(30), c));
        lenta.Assistente.Responder(Passo.Falhar(new FalhaDoModelo(TipoDeFalha.Indisponivel, "529")));
        lenta.Assistente.Responder(Resposta("Ligue para o 192.", citar: false));
        lenta.DoJuiz.ResponderEmJson(Fidelidade(), modelo: ModeloDoJuiz);

        var resumo = await lenta.Rodada.Rodar([Banheiro, Queda], cancelamento: Cancelamento);

        Assert.Equal(ClasseDaFalha.TempoEsgotado, Assert.Single(lenta.Registro.Falhas).Classe);
        Assert.Equal("queda", Assert.Single(lenta.Registro.Resultados).Caso.Id);
        Assert.Equal(1, resumo.Feitos);
    }

    [Fact]
    public async Task Cada_repeticao_e_um_resultado()
    {
        var m = await Montar(repeticoes: 2);
        m.Assistente.Responder(Resposta(Certa)).Responder(Resposta(Certa));
        JulgarCerto(m.DoJuiz);
        JulgarCerto(m.DoJuiz);
        var progresso = new List<ProgressoDaRodada>();

        await m.Rodada.Rodar([Banheiro], new Progresso(progresso), Cancelamento);

        Assert.Equal([0, 1], m.Registro.Resultados.Select(r => r.Repeticao));
        Assert.Equal([1, 2], progresso.Select(p => p.Prontos));
        Assert.All(progresso, p => Assert.Equal("aprovada", p.Desfecho));
    }

    [Fact]
    public void As_marcas_entram_logo_depois_do_texto_citado()
    {
        EventoDaResposta[] eventos =
        [
            new TrechoDeTexto("Até 200 m"),
            new MarcaDeCitacao([0, 2]),
            new TrechoDeTexto(". Com abrigo"),
            new MarcaDeCitacao([1]),
            new TrechoDeTexto("."),
        ];

        Assert.Equal("Até 200 m[1][3]. Com abrigo[2].", RodadaDeAvaliacao.MarcarCitacoes(eventos));
    }

    /// <summary>O Progress&lt;T&gt; de sempre chama em outra thread; este, na hora.</summary>
    private sealed class Progresso(List<ProgressoDaRodada> lista) : IProgress<ProgressoDaRodada>
    {
        public void Report(ProgressoDaRodada valor) => lista.Add(valor);
    }
}
