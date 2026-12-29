using AssistenteDoPorto.Nucleo.Requisicoes;

namespace AssistenteDoPorto.Nucleo.Testes;

public sealed class LeitorDeRequisicaoTestes
{
    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    private static (LeitorDeRequisicao Leitor, ModeloDeMentira Modelo) Novo()
    {
        var relogio = new RelogioDeTeste();
        var modelo = new ModeloDeMentira(relogio);

        return (new LeitorDeRequisicao(modelo, TabelaDePrecos.Oficial, relogio, "Instruções da requisição."), modelo);
    }

    [Fact]
    public void A_mensagem_traz_a_data_de_referencia_e_o_texto_entre_marcas()
    {
        var mensagem = LeitorDeRequisicao.MontarMensagem("  2 ternos amanhã  ", RelogioDeTeste.Inicio);

        Assert.Equal(
            "Data de referência, no horário de Brasília: terça-feira, 22/12/2026, 14:05.\n\n<requisicao>\n2 ternos amanhã\n</requisicao>",
            mensagem.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void A_data_de_referencia_e_a_de_brasilia_mesmo_quando_o_relogio_esta_em_utc()
    {
        // 02h30 em UTC do dia 23 ainda é 23h30 do dia 22 em Brasília.
        var mensagem = LeitorDeRequisicao.MontarMensagem("x", new DateTimeOffset(2026, 12, 23, 2, 30, 0, TimeSpan.Zero));

        Assert.Contains("terça-feira, 22/12/2026, 23:30", mensagem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Le_o_json_valida_e_mede()
    {
        var (leitor, modelo) = Novo();
        modelo.ResponderEmJson(Exemplos.JsonCompleto, uso: new UsoDeTokens(1_500, 400));

        var leitura = await leitor.Ler(Exemplos.TextoCompleto, Cancelamento);

        Assert.Equal(SituacaoDaLeitura.Lida, leitura.Situacao);
        Assert.True(leitura.Requisicao!.Pronta);
        Assert.Equal(1, leitura.Tentativas);
        Assert.Equal(0.014m, leitura.Custo);
        Assert.Equal(TimeSpan.FromSeconds(2), leitura.Tempo);

        var pedido = Assert.Single(modelo.RecebidosEmJson);
        Assert.Equal("Instruções da requisição.", pedido.Instrucoes);
        Assert.Equal("object", pedido.Esquema["type"]!.GetValue<string>());
        Assert.Contains(Exemplos.TextoCompleto, pedido.Mensagem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Esquema_nao_cumprido_tenta_de_novo_e_soma_as_duas_tentativas()
    {
        var (leitor, modelo) = Novo();
        modelo
            .ResponderEmJson(null, MotivoDeParada.EsquemaNaoCumprido, new UsoDeTokens(1_500, 900))
            .ResponderEmJson(Exemplos.JsonCompleto, uso: new UsoDeTokens(1_500, 400));

        var leitura = await leitor.Ler(Exemplos.TextoCompleto, Cancelamento);

        Assert.Equal(SituacaoDaLeitura.Lida, leitura.Situacao);
        Assert.Equal(2, leitura.Tentativas);
        Assert.Equal(new UsoDeTokens(3_000, 1_300), leitura.Uso);
        Assert.Equal(0.038m, leitura.Custo);
    }

    [Fact]
    public async Task Json_que_nao_se_le_tambem_tenta_de_novo()
    {
        var (leitor, modelo) = Novo();
        modelo.ResponderEmJson("{\"categoria\": ").ResponderEmJson(Exemplos.JsonCompleto);

        var leitura = await leitor.Ler(Exemplos.TextoCompleto, Cancelamento);

        Assert.Equal(SituacaoDaLeitura.Lida, leitura.Situacao);
        Assert.Equal(2, leitura.Tentativas);
    }

    [Fact]
    public async Task Duas_falhas_de_esquema_desistem()
    {
        var (leitor, modelo) = Novo();
        modelo
            .ResponderEmJson(null, MotivoDeParada.EsquemaNaoCumprido)
            .ResponderEmJson(null, MotivoDeParada.EsquemaNaoCumprido);

        var leitura = await leitor.Ler(Exemplos.TextoCompleto, Cancelamento);

        Assert.Equal(SituacaoDaLeitura.NaoLida, leitura.Situacao);
        Assert.Null(leitura.Requisicao);
        Assert.Equal(LeitorDeRequisicao.TentativasNoMaximo, modelo.RecebidosEmJson.Count);
    }

    [Theory]
    [InlineData(MotivoDeParada.Recusou, SituacaoDaLeitura.Recusada)]
    [InlineData(MotivoDeParada.LimiteDeTokens, SituacaoDaLeitura.Cortada)]
    public async Task Recusa_e_corte_nao_tentam_de_novo(MotivoDeParada motivo, SituacaoDaLeitura esperada)
    {
        var (leitor, modelo) = Novo();
        modelo.ResponderEmJson(null, motivo);

        var leitura = await leitor.Ler(Exemplos.TextoCompleto, Cancelamento);

        Assert.Equal(esperada, leitura.Situacao);
        Assert.Single(modelo.RecebidosEmJson);
    }
}
