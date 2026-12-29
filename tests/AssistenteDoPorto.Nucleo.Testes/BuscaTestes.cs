using AssistenteDoPorto.Nucleo.Normas;

namespace AssistenteDoPorto.Nucleo.Testes;

public sealed class PalavrasTestes
{
    [Fact]
    public void Sem_acento_em_minusculas_e_sem_pontuacao()
    {
        Assert.Equal(["o", "vigia", "do", "portalo", "nao", "pode"], Palavras.Separar("O vigia do portaló NÃO pode!"));
    }

    [Fact]
    public void Para_a_busca_saem_as_palavras_que_aparecem_em_tudo()
    {
        Assert.Equal(["vigia", "portalo", "pode"], Palavras.QueContam("O vigia do portaló não pode!"));
    }

    [Fact]
    public void O_numero_do_item_e_uma_palavra_so()
    {
        Assert.Equal(["item", "29.16.3", "fim"], Palavras.QueContam("o item 29.16.3. Fim"));
    }

    [Fact]
    public void O_ordinal_vira_letra_comum()
    {
        Assert.Equal(["5o", "a"], Palavras.Separar("5º-A"));
    }
}

public sealed class ReferenciasTestes
{
    [Theory]
    [InlineData("o que diz o item 29.16.3?", "nr-29:29.16.3")]
    [InlineData("e o subitem 29.16.3.1?", "nr-29:29.16.3")]
    [InlineData("o que diz o art. 40?", "lei-12815:art-40")]
    [InlineData("artigo 40º da lei", "lei-12815:art-40")]
    [InlineData("Art 5º-A", "lei-12815:art-5-a")]
    [InlineData("o anexo III da NR-29", "nr-29:anexo-iii")]
    [InlineData("o art. 40 da Lei 12.815", "lei-12815:art-40")]
    public void Acha_o_endereco_que_a_pergunta_da(string pergunta, string id)
    {
        Assert.Equal([id], Referencias.Na(pergunta));
    }

    [Theory]
    [InlineData("o que diz a seção 29.16?")]
    [InlineData("o art. 7º da Lei 8.213 vale para o avulso?")]
    [InlineData("quanto tempo dura o mandato na CPATP?")]
    public void Sem_endereco_ou_de_outra_lei_fica_para_a_busca(string pergunta)
    {
        Assert.Empty(Referencias.Na(pergunta));
    }

    [Fact]
    public void Na_ordem_em_que_aparecem_e_sem_repetir()
    {
        Assert.Equal(
            ["lei-12815:art-40", "nr-29:29.21.3"],
            Referencias.Na("compare o art. 40 com o item 29.21.3 e de novo o art. 40"));
    }
}

public sealed class IndiceEmMemoriaTestes
{
    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    private static Trecho Novo(string id, string texto) => new(id, "NR-29", id, "", texto);

    private static async Task<IndiceEmMemoria> Com(params Trecho[] trechos)
    {
        var gerador = new GeradorDeMentira();
        var indice = new IndiceEmMemoria();
        await indice.Substituir([.. trechos.Select(t => new TrechoIndexado(t, gerador.Vetor(t.ParaIndexar)))], "v1", Cancelamento);
        return indice;
    }

    [Fact]
    public async Task A_palavra_rara_pesa_mais_que_a_comum()
    {
        var indice = await Com(
            Novo("a", "o trabalhador deve usar o equipamento do trabalhador"),
            Novo("b", "o vigia fica junto ao portaló"),
            Novo("c", "o trabalhador descansa"),
            Novo("d", "o trabalhador almoça"));

        var achados = await indice.PorPalavras("trabalhador no portaló", 10, Cancelamento);

        Assert.Equal("b", achados[0].Trecho.Id);
    }

    [Fact]
    public async Task Basta_uma_palavra_em_comum_para_o_trecho_entrar()
    {
        var indice = await Com(Novo("a", "assento com encosto"), Novo("b", "cesto suspenso"));

        var achados = await indice.PorPalavras("o vigia tem assento ou cadeira?", 10, Cancelamento);

        Assert.Equal("a", Assert.Single(achados).Trecho.Id);
    }

    [Fact]
    public async Task Por_sentido_vem_do_mais_parecido_ao_menos()
    {
        var indice = await Com(Novo("a", "cesto suspenso gaiola"), Novo("b", "assento encosto vigia"), Novo("c", "assento"));

        // O vetor de "b" como foi indexado: com o título junto.
        var achados = await indice.PorSentido(new GeradorDeMentira().Vetor(Novo("b", "assento encosto vigia").ParaIndexar), 2, Cancelamento);

        Assert.Equal(["b", "c"], achados.Select(a => a.Trecho.Id));
        Assert.Equal(1, achados[0].Pontos, precision: 6);
    }

    [Fact]
    public async Task Pela_referencia_vem_todas_as_partes_na_ordem_da_norma()
    {
        var indice = await Com(Novo("x#1", "um"), Novo("x#2", "dois"), Novo("y", "três"), Novo("x#10", "dez"));

        var trechos = await indice.PorReferencia(["y", "x"], Cancelamento);

        Assert.Equal(["y", "x#1", "x#2", "x#10"], trechos.Select(t => t.Id));
    }

    [Fact]
    public async Task Substituir_troca_tudo_e_a_versao_junto()
    {
        var indice = await Com(Novo("a", "velho"));
        Assert.Equal("v1", await indice.Versao(Cancelamento));

        await indice.Substituir([new TrechoIndexado(Novo("b", "novo"), new float[64])], "v2", Cancelamento);

        Assert.Equal("v2", await indice.Versao(Cancelamento));
        Assert.Empty(await indice.PorPalavras("velho", 10, Cancelamento));
    }

    [Fact]
    public async Task O_indice_novo_nao_tem_versao()
    {
        Assert.Null(await new IndiceEmMemoria().Versao(Cancelamento));
    }
}

public sealed class BuscaNasNormasTestes
{
    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    private static Achado A(string id) => new(new Trecho(id, "NR-29", id, "", id), 0);

    [Fact]
    public void Na_fusao_quem_aparece_nas_duas_buscas_passa_quem_so_aparece_numa()
    {
        // "c" é o 2º nas duas: 1/62 + 1/62 = 0,0323. "a" e "b" são 1º numa só: 1/61 = 0,0164.
        var fundidos = BuscaNasNormas.Fundir([A("a"), A("c")], [A("b"), A("c")]);

        Assert.Equal(["c", "a", "b"], fundidos.Select(t => t.Trecho.Id));
        Assert.Equal((2.0 / 62), fundidos[0].Pontos, precision: 10);
        Assert.Equal((2, 2), (fundidos[0].PosicaoPorSentido, fundidos[0].PosicaoPorPalavras));
        Assert.Equal((1, (int?)null), (fundidos[1].PosicaoPorSentido, fundidos[1].PosicaoPorPalavras));
    }

    [Fact]
    public void Empate_na_fusao_vai_para_quem_tem_a_melhor_posicao()
    {
        var fundidos = BuscaNasNormas.Fundir([A("a"), A("b")], [A("b"), A("a")]);

        Assert.Equal(fundidos[0].Pontos, fundidos[1].Pontos);
        Assert.Equal(["a", "b"], fundidos.Select(t => t.Trecho.Id));
    }

    [Fact]
    public async Task Na_busca_completa_o_que_a_pergunta_cita_vem_primeiro()
    {
        var (busca, _) = await Montar();

        var resultado = await busca.Buscar("o que diz o item 29.16.3?", 3, cancelamento: Cancelamento);

        Assert.StartsWith("nr-29:29.16.3", resultado.Trechos[0].Trecho.Id, StringComparison.Ordinal);
        Assert.True(resultado.Trechos[0].PelaReferencia);
        Assert.Equal(3, resultado.Trechos.Count);
    }

    [Fact]
    public async Task Na_busca_so_por_palavras_o_modelo_de_embeddings_nem_e_chamado()
    {
        var (busca, gerador) = await Montar();

        var resultado = await busca.Buscar("portaló", 5, ModoDeBusca.Palavras, Cancelamento);

        Assert.Empty(gerador.Perguntas);
        Assert.All(resultado.Trechos, t => Assert.Null(t.PosicaoPorSentido));
    }

    [Fact]
    public async Task A_busca_hibrida_nao_olha_as_referencias()
    {
        var (busca, _) = await Montar();

        var resultado = await busca.Buscar("o que diz o item 29.16.3?", 6, ModoDeBusca.Hibrida, Cancelamento);

        Assert.DoesNotContain(resultado.Trechos, t => t.PelaReferencia);
    }

    private static async Task<(BuscaNasNormas Busca, GeradorDeMentira Gerador)> Montar()
    {
        var gerador = new GeradorDeMentira();
        var indice = new IndiceEmMemoria();
        await new Indexador(gerador, indice, new RelogioDeTeste()).Indexar(FontesDasNormas.Trechos, cancelamento: Cancelamento);
        gerador.Perguntas.Clear();

        return (new BuscaNasNormas(gerador, indice, new RelogioDeTeste()), gerador);
    }
}

public sealed class IndexadorTestes
{
    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    private static readonly Trecho[] Trechos = [.. Enumerable.Range(1, 40).Select(i => new Trecho($"t{i}", "NR-29", $"item {i}", "", $"texto {i}"))];

    [Fact]
    public async Task Gera_os_vetores_em_lotes_e_conta_o_progresso()
    {
        var gerador = new GeradorDeMentira();
        var progresso = new List<int>();

        var resultado = await new Indexador(gerador, new IndiceEmMemoria(), new RelogioDeTeste())
            .Indexar(Trechos, new ProgressoNaHora(progresso), cancelamento: Cancelamento);

        Assert.False(resultado.JaEstavaEmDia);
        Assert.Equal([16, 16, 8], gerador.Lotes);
        Assert.Equal([16, 32, 40], progresso);
    }

    [Fact]
    public async Task Com_a_mesma_versao_nao_refaz_nada()
    {
        var gerador = new GeradorDeMentira();
        var indice = new IndiceEmMemoria();
        var indexador = new Indexador(gerador, indice, new RelogioDeTeste());
        await indexador.Indexar(Trechos, cancelamento: Cancelamento);

        var deNovo = await indexador.Indexar(Trechos, cancelamento: Cancelamento);

        Assert.True(deNovo.JaEstavaEmDia);
        Assert.Equal(3, gerador.Lotes.Count);
        Assert.True(await indexador.EstaEmDia(Trechos, Cancelamento));
    }

    [Fact]
    public void A_versao_muda_com_o_modelo_ou_com_uma_letra_das_normas()
    {
        var relogio = new RelogioDeTeste();
        var versao = new Indexador(new GeradorDeMentira("a"), new IndiceEmMemoria(), relogio).VersaoPara(Trechos);
        var outroModelo = new Indexador(new GeradorDeMentira("b"), new IndiceEmMemoria(), relogio).VersaoPara(Trechos);
        var outraLetra = new Indexador(new GeradorDeMentira("a"), new IndiceEmMemoria(), relogio)
            .VersaoPara([.. Trechos[..^1], Trechos[^1] with { Texto = "texto 40." }]);

        Assert.StartsWith($"a/64/fragmentador-{Fragmentador.Versao}/", versao, StringComparison.Ordinal);
        Assert.NotEqual(versao, outroModelo);
        Assert.NotEqual(versao, outraLetra);
    }

    /// <summary>O Progress&lt;T&gt; do .NET avisa em outra thread, depois; este avisa na hora.</summary>
    private sealed class ProgressoNaHora(List<int> valores) : IProgress<int>
    {
        public void Report(int value) => valores.Add(value);
    }
}

public sealed class MedidorDaBuscaTestes
{
    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Fact]
    public void Os_trechos_esperados_das_perguntas_de_referencia_existem()
    {
        var trechos = FontesDasNormas.Trechos;

        Assert.All(
            PerguntaDeReferencia.Todas.SelectMany(p => p.Esperados),
            esperado => Assert.Contains(trechos, t => MedidorDaBusca.Bate(t, esperado)));
        Assert.True(PerguntaDeReferencia.Todas.Count >= 15);
    }

    [Fact]
    public void Bate_com_o_trecho_ou_com_uma_parte_dele_e_nada_mais()
    {
        static Trecho T(string id) => new(id, "", "", "", "");

        Assert.True(MedidorDaBusca.Bate(T("lei-12815:art-40"), "lei-12815:art-40"));
        Assert.True(MedidorDaBusca.Bate(T("lei-12815:art-40#2"), "lei-12815:art-40"));
        Assert.False(MedidorDaBusca.Bate(T("lei-12815:art-41"), "lei-12815:art-4"));
        Assert.False(MedidorDaBusca.Bate(T("lei-12815:art-40#1"), "lei-12815:art-40#2"));
    }

    [Fact]
    public void As_contas_da_medicao()
    {
        var pergunta = new PerguntaDeReferencia("p", ["x"], "sentido", "");
        var medicao = new MedicaoDaBusca(ModoDeBusca.Completa, [new(pergunta, 1), new(pergunta, 2), new(pergunta, 4), new(pergunta, null)]);

        Assert.Equal(0.25, medicao.AcertosAte(1));
        Assert.Equal(0.5, medicao.AcertosAte(3));
        Assert.Equal(0.75, medicao.AcertosAte(6));
        Assert.Equal((1 + 0.5 + 0.25 + 0) / 4, medicao.PosicaoReciprocaMedia, precision: 10);
    }

    [Fact]
    public async Task Mede_a_posicao_do_primeiro_trecho_certo()
    {
        var gerador = new GeradorDeMentira();
        var indice = new IndiceEmMemoria();
        await new Indexador(gerador, indice, new RelogioDeTeste()).Indexar(FontesDasNormas.Trechos, cancelamento: Cancelamento);
        var medidor = new MedidorDaBusca(new BuscaNasNormas(gerador, indice, new RelogioDeTeste()));

        var medicao = await medidor.Medir([new PerguntaDeReferencia("o que diz o item 29.16.3?", ["nr-29:29.16.3"], "referencia", "")], ModoDeBusca.Completa, Cancelamento);

        Assert.Equal(1, Assert.Single(medicao.Resultados).Posicao);
    }
}
