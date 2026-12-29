using System.Text.Json;
using AssistenteDoPorto.Nucleo;
using AssistenteDoPorto.Nucleo.Avaliacoes;
using AssistenteDoPorto.Nucleo.Normas;

namespace AssistenteDoPorto.Claude.Testes;

/// <summary>
/// O juiz de ponta a ponta no adaptador: o pedido que sai para a API e a
/// gravação de uma resposta lida pelo mesmo código que lê as de verdade.
/// </summary>
public sealed class JuizNoClaudeTestes
{
    private const string Resposta =
        "A NR-29 diz que o deslocamento até as instalações sanitárias não pode passar de 200 metros [1]. " +
        "O vigia tem direito a 10 minutos de pausa a cada hora.";

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    private static Trecho Banheiro => FontesDasNormas.Trechos.Single(t => t.Id == "nr-29:29.25.4");

    private static Juiz Montar(ApiDeMentira api) =>
        new(new ModeloClaude(api.Cliente(), OpcoesDoClaude.DoJuiz), TabelaDePrecos.Oficial);

    [Fact]
    public async Task O_juiz_e_o_sonnet_com_esforco_medio_e_o_esquema_da_fidelidade()
    {
        var api = new ApiDeMentira().ResponderComJson("juiz-fidelidade.json");

        await Montar(api).JulgarFidelidade("qual a distância até o banheiro?", [Banheiro], Resposta, Cancelamento);

        var corpo = JsonDocument.Parse(Assert.Single(api.Pedidos).Corpo).RootElement;
        Assert.Equal("claude-sonnet-5-6", corpo.GetProperty("model").GetString());
        Assert.Equal("medium", corpo.GetProperty("output_config").GetProperty("effort").GetString());
        Assert.True(JsonElement.DeepEquals(
            JsonSerializer.SerializeToElement(Juiz.EsquemaDaFidelidade),
            corpo.GetProperty("output_config").GetProperty("format").GetProperty("schema")));
        Assert.Equal(Instrucoes.DoJuizDaFidelidade, corpo.GetProperty("system").GetString());
        Assert.Contains("<trechos>", corpo.GetProperty("messages")[0].GetProperty("content").GetString());
    }

    [Fact]
    public async Task A_gravacao_da_fidelidade_pega_a_afirmacao_inventada()
    {
        var julgamento = await Montar(new ApiDeMentira().ResponderComJson("juiz-fidelidade.json"))
            .JulgarFidelidade("qual a distância até o banheiro?", [Banheiro], Resposta, Cancelamento);

        Assert.False(julgamento.Fiel);
        Assert.Equal([true, false], julgamento.Afirmacoes.Select(a => a.Apoiada));
        Assert.Equal("claude-sonnet-5-6", julgamento.Gasto.Modelo);
        // 2.210 de entrada e 540 de saída no Sonnet 5.6 (US$ 2 e US$ 10 por milhão).
        Assert.Equal(0.00982m, julgamento.Gasto.Custo);
    }

    [Fact]
    public async Task A_gravacao_da_cobertura_confere_o_trecho_na_resposta()
    {
        var julgamento = await Montar(new ApiDeMentira().ResponderComJson("juiz-cobertura.json")).JulgarCobertura(
            "qual a distância até o banheiro?",
            Resposta,
            ["O deslocamento até as instalações sanitárias não pode passar de 200 metros."],
            Cancelamento);

        Assert.Equal(Comportamento.Respondeu, julgamento.Comportamento);
        Assert.Equal(1, julgamento.Cobertura);
    }

    [Fact]
    public async Task O_esquema_nao_cumprido_tenta_de_novo_e_paga_as_duas()
    {
        var api = new ApiDeMentira()
            .ResponderComJson("requisicao-esquema-nao-cumprido.json")
            .ResponderComJson("juiz-fidelidade.json");

        var julgamento = await Montar(api).JulgarFidelidade("p", [Banheiro], Resposta, Cancelamento);

        Assert.Equal(2, api.Pedidos.Count);
        Assert.Equal(2, julgamento.Gasto.Pedidos);
    }
}
