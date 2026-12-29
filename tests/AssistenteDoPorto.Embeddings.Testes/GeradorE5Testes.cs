using AssistenteDoPorto.Testes;

namespace AssistenteDoPorto.Embeddings.Testes;

/// <summary>As contas do gerador, sem o modelo: rodam em qualquer lugar.</summary>
public sealed class ContasDoGeradorTestes
{
    [Fact]
    public void Os_numeros_do_tokenizador_sobem_um_e_ganham_comeco_e_fim()
    {
        var (ids, cortado) = GeradorE5.Numeros([5, 278, 7365]);

        Assert.Equal([GeradorE5.Inicio, 6, 279, 7366, GeradorE5.Fim], ids);
        Assert.False(cortado);
    }

    [Fact]
    public void O_pedaco_desconhecido_vira_o_desconhecido_do_modelo()
    {
        var (ids, _) = GeradorE5.Numeros([0]);

        Assert.Equal([GeradorE5.Inicio, GeradorE5.Desconhecido, GeradorE5.Fim], ids);
    }

    [Fact]
    public void O_texto_longo_e_cortado_no_limite_com_o_fim_no_lugar()
    {
        var (ids, cortado) = GeradorE5.Numeros([.. Enumerable.Repeat(10, 600)]);

        Assert.True(cortado);
        Assert.Equal(GeradorE5.MaximoDeTokens, ids.Length);
        Assert.Equal(GeradorE5.Fim, ids[^1]);
        Assert.Equal(11, ids[^2]);
    }

    [Fact]
    public void A_media_ignora_o_preenchimento_e_sai_com_tamanho_um()
    {
        // Duas linhas de 3 posições, 2 dimensões. Na linha 1, a 3ª posição é
        // preenchimento, com um valor enorme que estragaria a média.
        float[] estados =
        [
            1, 0, 1, 0, 1, 0,
            3, 0, 0, 4, 999, 999,
        ];
        long[] mascara = [1, 1, 1, 1, 1, 0];

        var primeira = GeradorE5.Media(estados, mascara, linha: 0, largura: 3, dimensoes: 2);
        var segunda = GeradorE5.Media(estados, mascara, linha: 1, largura: 3, dimensoes: 2);

        Assert.Equal([1f, 0f], primeira);
        // média (1,5; 2) dividida pelo tamanho 2,5.
        Assert.Equal(0.6f, segunda[0], 5);
        Assert.Equal(0.8f, segunda[1], 5);
    }

    [Fact]
    public void Sem_o_modelo_o_erro_diz_como_baixar()
    {
        var erro = Assert.Throws<FileNotFoundException>(() => new GeradorE5(Path.Combine(Path.GetTempPath(), "pasta-que-nao-existe")));

        Assert.Contains("baixar-modelo.ps1", erro.Message, StringComparison.Ordinal);
    }
}

/// <summary>O modelo de verdade (470 MB). Sem ele, os testes são pulados; no CI, falham.</summary>
public sealed class GeradorE5DeVerdadeTestes
{
    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    private static double Cosseno(float[] a, float[] b) => a.Zip(b, (x, y) => (double)x * y).Sum();

    [Fact]
    public async Task O_vetor_tem_384_numeros_e_tamanho_um()
    {
        using var gerador = new GeradorE5(Recursos.ExigirModelo());

        var vetor = await gerador.Pergunta("o vigia de portaló pode ficar em pé o turno todo?", Cancelamento);

        Assert.Equal(384, vetor.Length);
        Assert.Equal(1, Math.Sqrt(vetor.Sum(x => (double)x * x)), 4);
    }

    [Fact]
    public async Task A_pergunta_fica_mais_perto_do_trecho_que_responde()
    {
        using var gerador = new GeradorE5(Recursos.ExigirModelo());
        var passagens = await gerador.Passagens(
            [
                "29.21.3 O vigia de portaló deve dispor de assento com encosto, protegido das intempéries.",
                "29.27.6 O treinamento para trabalho com carga perigosa deve ter carga horária mínima de dezesseis horas.",
                "Art. 39. O órgão de gestão de mão de obra é reputado de utilidade pública, sendo-lhe vedado ter fins lucrativos.",
            ],
            Cancelamento);

        var pergunta = await gerador.Pergunta("o vigia tem direito a uma cadeira?", Cancelamento);
        var proximidades = passagens.Select(p => Cosseno(pergunta, p)).ToList();

        // Se o deslocamento dos números do tokenizador (Numeros) estiver errado,
        // os vetores viram ruído e este teste é o primeiro a cair.
        Assert.Equal(0, proximidades.IndexOf(proximidades.Max()));
    }

    [Fact]
    public async Task No_lote_o_preenchimento_nao_muda_o_vetor_do_texto_curto()
    {
        using var gerador = new GeradorE5(Recursos.ExigirModelo());
        const string Curto = "Portaló - local de entrada da embarcação.";

        var sozinho = (await gerador.Passagens([Curto], Cancelamento))[0];
        var noLote = (await gerador.Passagens([Curto, string.Join(' ', Enumerable.Repeat("O trabalhador portuário avulso", 40))], Cancelamento))[0];

        Assert.Equal(1, Cosseno(sozinho, noLote), 4);
    }

    [Fact]
    public async Task O_texto_que_passa_do_limite_e_contado()
    {
        using var gerador = new GeradorE5(Recursos.ExigirModelo());

        await gerador.Passagens([string.Join(' ', Enumerable.Repeat("contêiner", 700))], Cancelamento);

        Assert.Equal(1, gerador.TextosCortados);
    }
}
