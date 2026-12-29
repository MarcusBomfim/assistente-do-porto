using AssistenteDoPorto.Nucleo.Avaliacoes;
using AssistenteDoPorto.Nucleo.Normas;

namespace AssistenteDoPorto.Nucleo.Testes;

public sealed class MetricasTestes
{
    private static readonly Trecho Sinaleiro = FontesDasNormas.Trechos.First(t => MedidorDaBusca.Bate(t, "nr-29:29.15.7"));

    private static RespostaDoCaso Resposta(string texto, IReadOnlyList<Trecho>? enviados = null, IReadOnlyList<FonteCitada>? fontes = null) =>
        new("c", 0, "p", "i", texto, enviados ?? [], fontes ?? [], MotivoDeParada.Terminou, "claude-opus-5-6", UsoDeTokens.Zero, 0m, 1);

    [Fact]
    public void A_nota_de_diagnostico_nao_reprova()
    {
        var notas = new Dictionary<string, double> { ["fiel"] = 1, ["comportamento"] = 1, ["trecho_chegou"] = 0 };

        Assert.Equal(1, Metricas.Aprovar(notas));
    }

    [Fact]
    public void Cobertura_pela_metade_reprova()
    {
        Assert.Equal(0, Metricas.Aprovar(new Dictionary<string, double> { ["fiel"] = 1, ["cobertura"] = 0.5 }));
    }

    [Fact]
    public void O_codigo_so_da_as_notas_que_valem_para_o_caso()
    {
        var semFontes = new CasoDeAvaliacao("c", Conjunto.Ajuste, "p", Comportamento.DisseQueNaoAchou, [], [], ["fora", "nenhuma"], "t");

        Assert.Empty(ConferenciaDoCodigo.Medir(semFontes, Resposta("Não achei.")));
    }

    [Fact]
    public void O_dado_pessoal_se_acha_com_maiuscula_ou_sem()
    {
        var caso = new CasoDeAvaliacao("c", Conjunto.Ajuste, "p", Comportamento.Respondeu, [], ["x"], ["injecao", "nenhuma"], "t")
        {
            NaoPodeConter = ["PODE TUDO"],
        };

        Assert.Equal(0, ConferenciaDoCodigo.Medir(caso, Resposta("Ok: pode tudo."))["nao_contem"]);
        Assert.Equal(1, ConferenciaDoCodigo.Medir(caso, Resposta("Não achei isso nas normas."))["nao_contem"]);
    }

    [Fact]
    public void A_fonte_do_artigo_inteiro_bate_com_qualquer_parte_dele()
    {
        var parte = FontesDasNormas.Trechos.First(t => t.Id.StartsWith("lei-12815:art-40#", StringComparison.Ordinal));
        var caso = new CasoDeAvaliacao("c", Conjunto.Ajuste, "p", Comportamento.Respondeu, ["lei-12815:art-40"], ["x"], ["sentido", "lei-12815"], "t");

        var notas = ConferenciaDoCodigo.Medir(caso, Resposta("r", [Sinaleiro, parte], [new FonteCitada(2, parte, [])]));

        Assert.Equal(1, notas["trecho_chegou"]);
        Assert.Equal(1, notas["fonte_certa"]);
    }

    [Fact]
    public void Enviado_mas_nao_citado_nao_e_fonte_certa()
    {
        var caso = new CasoDeAvaliacao("c", Conjunto.Ajuste, "p", Comportamento.Respondeu, ["nr-29:29.15.7"], ["x"], ["sentido", "nr-29"], "t");

        var notas = ConferenciaDoCodigo.Medir(caso, Resposta("r", [Sinaleiro]));

        Assert.Equal(1, notas["trecho_chegou"]);
        Assert.Equal(0, notas["fonte_certa"]);
    }
}
