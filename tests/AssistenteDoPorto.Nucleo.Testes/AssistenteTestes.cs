namespace AssistenteDoPorto.Nucleo.Testes;

public sealed class AssistenteTestes
{
    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    private static async Task<List<EventoDaResposta>> Perguntar(Assistente assistente, string pergunta)
    {
        var eventos = new List<EventoDaResposta>();

        await foreach (var evento in assistente.Perguntar(pergunta, Cancelamento))
        {
            eventos.Add(evento);
        }

        return eventos;
    }

    private static Assistente Novo(IModeloDeLinguagem modelo, TimeProvider? relogio = null) =>
        new(modelo, TabelaDePrecos.Oficial, relogio ?? new RelogioDeTeste(), "Instruções de teste.");

    [Fact]
    public async Task A_resposta_entra_no_historico_e_vai_junto_na_proxima_pergunta()
    {
        var modelo = new ModeloDeMentira().ResponderTexto("É o órgão gestor.").ResponderTexto("Pelo OGMO.");
        var assistente = Novo(modelo);

        await Perguntar(assistente, "O que é o OGMO?");
        await Perguntar(assistente, "Quem paga?");

        Assert.Equal(4, assistente.Conversa.Mensagens.Count);
        Assert.Equal(3, modelo.Recebidos[1].Historico.Count);
        Assert.Equal("Instruções de teste.", modelo.Recebidos[1].Instrucoes);
    }

    [Fact]
    public async Task O_pedido_leva_uma_copia_do_historico_e_nao_a_lista_que_muda()
    {
        var modelo = new ModeloDeMentira().ResponderTexto("Um.").ResponderTexto("Dois.");
        var assistente = Novo(modelo);

        await Perguntar(assistente, "Primeira");
        await Perguntar(assistente, "Segunda");

        Assert.Single(modelo.Recebidos[0].Historico);
    }

    [Fact]
    public async Task A_ultima_coisa_e_a_resposta_medida_com_tempo_e_custo()
    {
        var relogio = new RelogioDeTeste();
        var modelo = new ModeloDeMentira(relogio).Responder(
            new Passo(new TrechoDeTexto("Olá"), Antes: TimeSpan.FromSeconds(2)),
            new Passo(ModeloDeMentira.Fim("Olá", new UsoDeTokens(800, 300)), Antes: TimeSpan.FromSeconds(1)));

        var eventos = await Perguntar(Novo(modelo, relogio), "Oi");

        var medida = Assert.IsType<RespostaMedida>(eventos[^1]);
        Assert.Equal(TimeSpan.FromSeconds(2), medida.Medicao.AtePrimeiroTexto);
        Assert.Equal(TimeSpan.FromSeconds(3), medida.Medicao.Total);
        Assert.Equal(0.0092m, medida.Custo);
    }

    [Fact]
    public async Task A_sessao_soma_o_custo_de_todas_as_conversas()
    {
        var modelo = new ModeloDeMentira()
            .ResponderTexto("Um.", new UsoDeTokens(800, 300))
            .ResponderTexto("Dois.", new UsoDeTokens(800, 300));
        var assistente = Novo(modelo);

        await Perguntar(assistente, "Primeira");
        assistente.Recomecar();
        await Perguntar(assistente, "Segunda");

        Assert.Equal(2, assistente.Sessao.Pedidos);
        Assert.Equal(0.0184m, assistente.Sessao.Custo);
        Assert.Equal(new UsoDeTokens(1600, 600), assistente.Sessao.Uso);
        Assert.Equal(2, assistente.Conversa.Mensagens.Count);
    }

    [Fact]
    public async Task Recusada_a_pergunta_sai_do_historico_mas_o_custo_conta()
    {
        var modelo = new ModeloDeMentira().Responder(
            new Passo(ModeloDeMentira.Fim("", new UsoDeTokens(640, 12), MotivoDeParada.Recusou)));
        var assistente = Novo(modelo);

        await Perguntar(assistente, "Pergunta recusada");

        Assert.Empty(assistente.Conversa.Mensagens);
        Assert.Equal(1, assistente.Sessao.Pedidos);
        Assert.True(assistente.Sessao.Custo > 0);
    }

    [Fact]
    public async Task Cortada_no_limite_sem_texto_a_pergunta_sai_do_historico()
    {
        var modelo = new ModeloDeMentira().Responder(
            new Passo(ModeloDeMentira.Fim("", new UsoDeTokens(640, 64_000), MotivoDeParada.LimiteDeTokens)));
        var assistente = Novo(modelo);

        await Perguntar(assistente, "Pergunta longa demais");

        Assert.Empty(assistente.Conversa.Mensagens);
    }

    [Fact]
    public async Task Cortada_no_limite_com_texto_a_resposta_fica()
    {
        var modelo = new ModeloDeMentira().Responder(
            new Passo(ModeloDeMentira.Fim("Metade da resp", new UsoDeTokens(640, 64_000), MotivoDeParada.LimiteDeTokens)));
        var assistente = Novo(modelo);

        await Perguntar(assistente, "Pergunta");

        Assert.Equal(2, assistente.Conversa.Mensagens.Count);
    }

    [Fact]
    public async Task Com_falha_a_pergunta_sai_e_a_conversa_continua()
    {
        var modelo = new ModeloDeMentira()
            .Responder(new Passo(new TrechoDeTexto("Começo")), Passo.Falhar(new FalhaDoModelo(TipoDeFalha.Indisponivel, "Caiu.")))
            .ResponderTexto("Agora foi.");
        var assistente = Novo(modelo);

        var falha = await Assert.ThrowsAsync<FalhaDoModelo>(() => Perguntar(assistente, "Primeira tentativa"));
        Assert.Equal(TipoDeFalha.Indisponivel, falha.Tipo);
        Assert.Empty(assistente.Conversa.Mensagens);

        await Perguntar(assistente, "Segunda tentativa");
        Assert.Equal(2, assistente.Conversa.Mensagens.Count);
    }

    [Fact]
    public async Task Interrompida_a_pergunta_sai_do_historico()
    {
        var modelo = new ModeloDeMentira().Responder(
            new Passo(new TrechoDeTexto("Começo")),
            new Passo(new TrechoDeTexto(" e mais")),
            new Passo(ModeloDeMentira.Fim("Começo e mais", new UsoDeTokens(10, 10))));
        var assistente = Novo(modelo);
        using var cancelamento = new CancellationTokenSource();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var evento in assistente.Perguntar("Pergunta", cancelamento.Token))
            {
                await cancelamento.CancelAsync();
            }
        });

        Assert.Empty(assistente.Conversa.Mensagens);
        Assert.Equal(0, assistente.Sessao.Pedidos);
    }

    [Fact]
    public async Task Modelo_fora_da_tabela_deixa_o_custo_da_sessao_marcado_como_incompleto()
    {
        var modelo = new ModeloDeMentira().ResponderTexto("Oi", modelo: "modelo-sem-preco");
        var assistente = Novo(modelo);

        var medida = (await Perguntar(assistente, "Oi")).OfType<RespostaMedida>().Single();

        Assert.Null(medida.Custo);
        Assert.False(assistente.Sessao.CustoConhecido);
    }

    [Fact]
    public async Task Pergunta_em_branco_nem_vai_para_o_modelo()
    {
        var modelo = new ModeloDeMentira();

        await Assert.ThrowsAsync<ArgumentException>(() => Perguntar(Novo(modelo), "   "));

        Assert.Empty(modelo.Recebidos);
    }
}
