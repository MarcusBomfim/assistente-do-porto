using AssistenteDoPorto.Nucleo.Avaliacoes;

namespace AssistenteDoPorto.Nucleo.Testes;

public sealed class EstatisticaTestes
{
    [Fact]
    public void O_intervalo_de_wilson_bate_com_a_conta_de_referencia()
    {
        // 18 de 24: 75%, de 55,1% a 88,0% (calculado à mão pela fórmula de Wilson).
        var estimativa = Estatistica.Proporcao(18, 24);

        Assert.Equal(0.75, estimativa.Media);
        Assert.Equal(0.551, estimativa.Baixo, 3);
        Assert.Equal(0.880, estimativa.Alto, 3);
    }

    [Fact]
    public void Com_tudo_certo_o_intervalo_nao_vira_um_ponto()
    {
        // 10 de 10 não prova 100%: com 10 casos, até uns 72% dariam esse resultado.
        var estimativa = Estatistica.Proporcao(10, 10);

        Assert.Equal(1, estimativa.Alto);
        Assert.Equal(0.722, estimativa.Baixo, 3);
    }

    [Fact]
    public void Notas_de_zero_a_um_que_nao_sao_inteiras_usam_a_media_e_o_erro()
    {
        var estimativa = Estatistica.Media([0.5, 1, 1, 0.5]);

        Assert.Equal(0.75, estimativa.Media);
        // desvio 0,2887; erro 0,1443; ×1,96 = 0,283.
        Assert.Equal(0.467, estimativa.Baixo, 3);
        Assert.Equal(1, estimativa.Alto);
    }

    [Fact]
    public void A_comparacao_pareada_ve_a_melhora_que_se_repete_caso_a_caso()
    {
        var diferenca = Estatistica.Pareada([1, 1, 1, 0, 0, 0, 0, 0, 0, 1, 1, 0]);

        Assert.Equal(5 / 12.0, diferenca.Media, 6);
        Assert.True(diferenca.Significativa);
    }

    [Fact]
    public void Melhoras_e_pioras_que_se_cancelam_nao_sao_significativas()
    {
        var diferenca = Estatistica.Pareada([1, -1, 1, -1, 0, 0, 1, -1]);

        Assert.Equal(0, diferenca.Media);
        Assert.False(diferenca.Significativa);
    }

    [Fact]
    public void Um_caso_so_nao_prova_nada()
    {
        Assert.False(Estatistica.Pareada([1]).Significativa);
        Assert.False(Estatistica.Pareada([0, 0, 0]).Significativa);
    }

    [Theory]
    [InlineData(24, 1, 0.204)]
    [InlineData(24, 3, 0.118)]
    [InlineData(100, 1, 0.1)]
    public void O_piso_do_ruido_cai_com_a_raiz_dos_casos(int casos, int repeticoes, double piso)
    {
        Assert.Equal(piso, Estatistica.PisoDoRuido(casos, repeticoes), 3);
    }

    [Fact]
    public void O_kappa_desconta_a_concordancia_do_acaso()
    {
        // Um juiz que diz sempre "fiel" numa lista com 70% de fiéis: 70% de acerto, kappa 0.
        Assert.Equal(0, Estatistica.Kappa(0, 0, 3, 7), 6);
        Assert.Equal(1, Estatistica.Kappa(3, 0, 0, 7), 6);
        // 20 exemplos, 2 discordâncias: concordância 90%, acaso 50%, kappa 0,8.
        Assert.Equal(0.8, Estatistica.Kappa(9, 1, 1, 9), 6);
    }
}
