using AssistenteDoPorto.Nucleo.Normas;

namespace AssistenteDoPorto.Nucleo.Testes;

public sealed class ConsultaAsNormasTestes
{
    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    private static async Task<(ConsultaAsNormas Consulta, ModeloDeMentira Modelo)> Montar(params Passo[] passos)
    {
        var gerador = new GeradorDeMentira();
        var indice = new IndiceEmMemoria();
        var relogio = new RelogioDeTeste();
        await new Indexador(gerador, indice, relogio).Indexar(FontesDasNormas.Trechos, cancelamento: Cancelamento);
        var modelo = new ModeloDeMentira(relogio).Responder(passos);
        var consulta = new ConsultaAsNormas(new BuscaNasNormas(gerador, indice, relogio), modelo, TabelaDePrecos.Oficial, relogio, "Instruções da consulta.");

        return (consulta, modelo);
    }

    private static async Task<List<EventoDaResposta>> Perguntar(ConsultaAsNormas consulta, string pergunta)
    {
        var eventos = new List<EventoDaResposta>();
        await foreach (var evento in consulta.Perguntar(pergunta, Cancelamento))
        {
            eventos.Add(evento);
        }

        return eventos;
    }

    private static Passo Fim(string texto, params Citacao[] citacoes) =>
        new(ModeloDeMentira.Fim(texto, new UsoDeTokens(4_000, 200)) with { Citacoes = citacoes });

    [Fact]
    public async Task Os_trechos_achados_vao_como_documentos_antes_da_pergunta()
    {
        var (consulta, modelo) = await Montar(Fim("Pode."));

        await Perguntar(consulta, "  o que diz o item 29.16.3?  ");

        var pedido = Assert.Single(modelo.Recebidos);
        var mensagem = Assert.IsType<MensagemDoTrabalhador>(Assert.Single(pedido.Historico));
        Assert.Equal("o que diz o item 29.16.3?", mensagem.Texto);
        Assert.Equal("Instruções da consulta.", pedido.Instrucoes);
        Assert.Equal(6, mensagem.Documentos!.Count);
        // O grupo 29.16.3 é grande e foi cortado em partes; cada parte diz os
        // itens que leva, e a do item 29.16.3 vem primeiro.
        Assert.Equal("nr-29:29.16.3#1", mensagem.Documentos[0].Id);
        Assert.Equal("NR-29, item 29.16.3", mensagem.Documentos[0].Titulo);
        Assert.Equal("NR-29, item 29.16.3.1", mensagem.Documentos[1].Titulo);
    }

    [Fact]
    public void O_contexto_vai_como_primeiro_paragrafo_do_documento()
    {
        var trecho = Assert.Single(FontesDasNormas.Trechos, t => t.Id == "lei-12815:art-40#2");

        var documento = ConsultaAsNormas.ParaDocumento(trecho);

        Assert.Equal(trecho.Contexto, documento.Paragrafos[0]);
        Assert.Equal(trecho.Texto.Split('\n'), documento.Paragrafos.Skip(1));
    }

    [Fact]
    public async Task Cada_consulta_vai_sozinha_sem_a_conversa_de_antes()
    {
        var (consulta, modelo) = await Montar(Fim("Um."));
        modelo.Responder(Fim("Dois."));

        await Perguntar(consulta, "o que é o portaló?");
        await Perguntar(consulta, "e o vigia?");

        Assert.Single(modelo.Recebidos[1].Historico);
    }

    [Fact]
    public async Task A_busca_vem_primeiro_depois_o_texto_com_as_marcas_e_por_ultimo_as_fontes()
    {
        var (consulta, _) = await Montar(
            new Passo(new TrechoDeTexto("Precisa de cesto ou gaiola.")),
            new Passo(new MarcaDeCitacao([0])),
            Fim("Precisa de cesto ou gaiola.", new Citacao(0, "o acesso deve ser feito por meio de cesto ou gaiola")));

        var eventos = await Perguntar(consulta, "o que diz o item 29.16.3?");

        Assert.IsType<BuscaFeita>(eventos[0]);
        Assert.IsType<TrechoDeTexto>(eventos[1]);
        Assert.Equal([0], Assert.IsType<MarcaDeCitacao>(eventos[2]).Documentos);
        var fim = Assert.IsType<RespostaDaConsulta>(eventos[3]);
        var fonte = Assert.Single(fim.Fontes);
        Assert.Equal(1, fonte.Numero);
        Assert.Equal("nr-29:29.16.3#1", fonte.Trecho.Id);
        Assert.False(fim.SemCitacao);
    }

    [Fact]
    public async Task As_citacoes_do_mesmo_documento_viram_uma_fonte_so_na_ordem_dos_documentos()
    {
        var (consulta, _) = await Montar(Fim(
            "Texto.",
            new Citacao(2, "c"),
            new Citacao(0, "a"),
            new Citacao(2, "d"),
            new Citacao(2, "c")));

        var fim = (await Perguntar(consulta, "o que diz o item 29.16.3?")).OfType<RespostaDaConsulta>().Single();

        Assert.Equal([1, 3], fim.Fontes.Select(f => f.Numero));
        Assert.Equal(["c", "d"], fim.Fontes[1].TextosCitados);
    }

    [Fact]
    public async Task Uma_citacao_de_documento_que_nao_foi_no_pedido_fica_de_fora()
    {
        var (consulta, _) = await Montar(Fim("Texto.", new Citacao(6, "x"), new Citacao(-1, "y")));

        var fim = (await Perguntar(consulta, "portaló")).OfType<RespostaDaConsulta>().Single();

        Assert.Empty(fim.Fontes);
        Assert.True(fim.SemCitacao);
    }

    [Fact]
    public async Task A_recusa_nao_conta_como_resposta_sem_citacao()
    {
        var (consulta, _) = await Montar(new Passo(ModeloDeMentira.Fim("", new UsoDeTokens(10, 0), MotivoDeParada.Recusou)));

        var fim = (await Perguntar(consulta, "portaló")).OfType<RespostaDaConsulta>().Single();

        Assert.False(fim.SemCitacao);
    }

    [Fact]
    public async Task O_custo_entra_na_sessao_da_consulta()
    {
        var (consulta, _) = await Montar(Fim("Um."));

        var fim = (await Perguntar(consulta, "portaló")).OfType<RespostaDaConsulta>().Single();

        Assert.NotNull(fim.Custo);
        Assert.Equal(1, consulta.Sessao.Pedidos);
        Assert.Equal(fim.Custo, consulta.Sessao.Custo);
    }

    [Fact]
    public async Task Sem_o_fim_a_consulta_avisa_que_a_resposta_nao_veio()
    {
        var (consulta, _) = await Montar(new Passo(new TrechoDeTexto("Começou e")));

        await Assert.ThrowsAsync<FalhaDoModelo>(() => Perguntar(consulta, "portaló"));
    }
}
