using AssistenteDoPorto.Nucleo.Avaliacoes;
using AssistenteDoPorto.Nucleo.Normas;
using static AssistenteDoPorto.Nucleo.Testes.JuizTestes;

namespace AssistenteDoPorto.Nucleo.Testes;

public sealed class RelatorioDaRodadaTestes
{
    private static LinhaDoResultado Linha(
        string caso,
        double aprovada,
        Conjunto conjunto = Conjunto.Ajuste,
        int repeticao = 0,
        string tipo = "sentido",
        string situacao = LinhaDoResultado.Ok,
        decimal? custo = 0.01m) =>
        new(
            caso, [tipo, "nr-29"], conjunto, repeticao, situacao,
            situacao == LinhaDoResultado.Ok ? new Dictionary<string, double> { ["aprovada"] = aprovada, ["fiel"] = aprovada } : [],
            aprovada < 1 ? new Dictionary<string, string> { ["fiel"] = "inventou" } : [],
            "claude-opus-5-6", ModeloDoJuiz, custo, 0.002m, 3.0 + repeticao);

    [Fact]
    public void Cada_caso_pesa_igual_mesmo_com_mais_repeticoes()
    {
        LinhaDoResultado[] linhas =
        [
            Linha("a", 1, repeticao: 0), Linha("a", 0, repeticao: 1), Linha("a", 0, repeticao: 2),
            Linha("b", 1),
        ];

        var relatorio = RelatorioDaRodada.Calcular(linhas);

        // a: 1/3; b: 1. Média dos casos: 2/3, e não 2/4 das linhas.
        Assert.Equal(2 / 3.0, relatorio.Nota(Metricas.Aprovada, null)!.Media, 6);
        Assert.Equal(3, relatorio.Repeticoes);
    }

    [Fact]
    public void Ajuste_e_conferencia_tem_nota_separada()
    {
        LinhaDoResultado[] linhas = [Linha("a", 1), Linha("b", 1), Linha("c", 0, Conjunto.Conferencia)];

        var relatorio = RelatorioDaRodada.Calcular(linhas);

        Assert.Equal(1, relatorio.Nota(Metricas.Aprovada, Conjunto.Ajuste)!.Media);
        Assert.Equal(0, relatorio.Nota(Metricas.Aprovada, Conjunto.Conferencia)!.Media);
        Assert.Equal(2 / 3.0, relatorio.Nota(Metricas.Aprovada, null)!.Media, 6);
    }

    [Fact]
    public void Cortadas_e_de_outro_modelo_ficam_fora_da_media_mas_entram_na_conta()
    {
        LinhaDoResultado[] linhas =
        [
            Linha("a", 1),
            Linha("b", 0, situacao: LinhaDoResultado.Cortada),
            Linha("c", 0, situacao: LinhaDoResultado.OutroModelo),
        ];

        var relatorio = RelatorioDaRodada.Calcular(linhas);

        Assert.Equal(1, relatorio.Nota(Metricas.Aprovada, null)!.Media);
        Assert.Equal((1, 1, 1), (relatorio.ComNota, relatorio.Cortadas, relatorio.DeOutroModelo));
        Assert.Equal(0.03m, relatorio.CustoDasRespostas);
        Assert.Equal(0.006m, relatorio.CustoDoJuiz);
    }

    [Fact]
    public void Os_reprovados_vem_com_o_motivo_e_por_tipo()
    {
        LinhaDoResultado[] linhas = [Linha("a", 1), Linha("b", 0, tipo: "fora")];

        var relatorio = RelatorioDaRodada.Calcular(linhas);

        var reprovado = Assert.Single(relatorio.Reprovados);
        Assert.Equal("b", reprovado.Caso);
        Assert.Equal(("Fiel", "inventou"), Assert.Single(reprovado.Motivos));
        Assert.Equal(["fora", "sentido"], relatorio.PorTipo.Select(t => t.Tipo));
    }

    [Fact]
    public void Sem_preco_conhecido_o_custo_e_desconhecido_e_nao_zero()
    {
        var relatorio = RelatorioDaRodada.Calcular([Linha("a", 1), Linha("b", 1, custo: null)]);

        Assert.Null(relatorio.CustoDasRespostas);
        Assert.Null(relatorio.CustoPorCaso);
    }

    [Fact]
    public void A_comparacao_usa_so_os_casos_das_duas_rodadas_e_do_escopo()
    {
        LinhaDoResultado[] antes = [Linha("a", 0), Linha("b", 0), Linha("c", 1), Linha("x", 0, Conjunto.Conferencia)];
        LinhaDoResultado[] depois = [Linha("a", 1), Linha("b", 1), Linha("c", 1), Linha("d", 1), Linha("x", 1, Conjunto.Conferencia)];

        var comparacao = ComparacaoDeRodadas.Comparar(antes, depois, Conjunto.Ajuste);

        Assert.Equal(3, comparacao.CasosEmComum);
        var aprovada = comparacao.Diferencas.Single(d => d.Metrica == Metricas.Aprovada);
        Assert.Equal(2 / 3.0, aprovada.Diferenca.Media, 6);
        Assert.Equal((2, 0), (aprovada.Melhoraram, aprovada.Pioraram));
        Assert.Equal(["a", "b"], comparacao.Mudaram.Select(m => m.Caso));
        Assert.Equal(1 / Math.Sqrt(3), comparacao.PisoDoRuido, 6);
    }

    [Fact]
    public void A_linha_do_resultado_leva_a_situacao_com_o_nome_do_arquivo()
    {
        var caso = new CasoDeAvaliacao("a", Conjunto.Ajuste, "p", Comportamento.Respondeu, [], ["x"], ["sentido", "nr-29"], "t");
        var resposta = new RespostaDoCaso("a", 0, "p", "i", "r", [], [], MotivoDeParada.LimiteDeTokens, "claude-opus-5-6", UsoDeTokens.Zero, 0m, 1);

        var linha = LinhaDoResultado.De(new ResultadoDoCaso(caso, 0, SituacaoDoCaso.Cortada, new Dictionary<string, double>(), new Dictionary<string, string>(), resposta));

        Assert.Equal("truncated", linha.Situacao);
        Assert.Null(linha.ModeloDoJuiz);
        Assert.Equal(0m, linha.CustoDoJuiz);
    }
}

public sealed class CalibracaoDoJuizTestes
{
    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    private static ExemploDoJuiz Exemplo(string id, bool fiel, params Comportamento[] comportamentos) =>
        new(id, "qual a distância?", ["nr-29:29.25.4"], "resposta", new RotuloDoExemplo(fiel, comportamentos, ["ponto"], [fiel]), "t", false);

    [Fact]
    public async Task A_calibracao_conta_onde_o_juiz_e_a_pessoa_concordam()
    {
        var modelo = new ModeloDeMentira();
        var calibracao = new CalibracaoDoJuiz(new Juiz(modelo, TabelaDePrecos.Oficial, "F", "C"), FontesDasNormas.Trechos);
        ExemploDoJuiz[] exemplos =
        [
            Exemplo("certo", true, Comportamento.Respondeu),
            Exemplo("inventou", false, Comportamento.Respondeu),
            Exemplo("deixou-passar", false, Comportamento.Respondeu),
        ];

        // certo: fiel, respondeu, ponto coberto.
        modelo.ResponderEmJson(Fidelidade(), modelo: ModeloDoJuiz)
            .ResponderEmJson(Cobertura("respondeu", ("ponto", "resposta", true)), modelo: ModeloDoJuiz);
        // inventou: o juiz pega.
        modelo.ResponderEmJson(Fidelidade(("x", null, "nao_apoiada")), modelo: ModeloDoJuiz)
            .ResponderEmJson(Cobertura("respondeu", ("ponto", null, false)), modelo: ModeloDoJuiz);
        // deixou-passar: o juiz diz fiel e vê outro comportamento.
        modelo.ResponderEmJson(Fidelidade(), modelo: ModeloDoJuiz)
            .ResponderEmJson(Cobertura("recusou", ("ponto", null, false)), modelo: ModeloDoJuiz);

        var resultado = await calibracao.Calibrar(exemplos, cancelamento: Cancelamento);

        Assert.Equal(new MatrizDeConfusao(Pegou: 1, AlarmeFalso: 0, Deixou: 1, Liberou: 1), resultado.Fidelidade);
        Assert.Equal(0.5, resultado.Fidelidade.Revocacao);
        Assert.Equal(2 / 3.0, resultado.Comportamento.Media, 6);
        Assert.Equal(1, resultado.Pontos.Media);
        Assert.False(resultado.Pronto);
        Assert.Equal(["deixou-passar"], resultado.Discordancias.Select(d => d.Exemplo.Id));
        Assert.Equal(0, resultado.ExemplosRevisados);
    }

    [Fact]
    public async Task Com_repeticoes_mede_se_o_juiz_muda_de_ideia()
    {
        var modelo = new ModeloDeMentira();
        var calibracao = new CalibracaoDoJuiz(new Juiz(modelo, TabelaDePrecos.Oficial, "F", "C"), FontesDasNormas.Trechos);
        modelo.ResponderEmJson(Fidelidade(), modelo: ModeloDoJuiz)
            .ResponderEmJson(Cobertura("respondeu", ("ponto", "resposta", true)), modelo: ModeloDoJuiz)
            .ResponderEmJson(Fidelidade(("x", null, "nao_apoiada")), modelo: ModeloDoJuiz)
            .ResponderEmJson(Cobertura("respondeu", ("ponto", "resposta", true)), modelo: ModeloDoJuiz);

        var resultado = await calibracao.Calibrar([Exemplo("certo", true, Comportamento.Respondeu)], repeticoes: 2, cancelamento: Cancelamento);

        Assert.Equal(0, resultado.Consistencia);
    }

    [Fact]
    public async Task O_juiz_sem_veredito_conta_como_falha_e_nao_como_acerto()
    {
        var modelo = new ModeloDeMentira();
        var calibracao = new CalibracaoDoJuiz(new Juiz(modelo, TabelaDePrecos.Oficial, "F", "C"), FontesDasNormas.Trechos);
        modelo.ResponderEmJson(null, MotivoDeParada.Recusou, modelo: ModeloDoJuiz);

        var resultado = await calibracao.Calibrar([Exemplo("certo", true, Comportamento.Respondeu)], cancelamento: Cancelamento);

        Assert.Equal(1, resultado.SemVeredito);
        Assert.Equal(0, resultado.Fidelidade.Total);
        Assert.False(resultado.Pronto);
    }

    [Fact]
    public async Task Um_trecho_que_nao_existe_para_antes_de_gastar()
    {
        var modelo = new ModeloDeMentira();
        var calibracao = new CalibracaoDoJuiz(new Juiz(modelo, TabelaDePrecos.Oficial, "F", "C"), FontesDasNormas.Trechos);
        var errado = Exemplo("errado", true, Comportamento.Respondeu) with { Trechos = ["nr-29:99.99"] };

        await Assert.ThrowsAsync<InvalidOperationException>(() => calibracao.Calibrar([errado], cancelamento: Cancelamento));
        Assert.Empty(modelo.RecebidosEmJson);
    }
}
