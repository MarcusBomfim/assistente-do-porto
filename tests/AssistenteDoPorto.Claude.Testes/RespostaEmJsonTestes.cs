using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using AssistenteDoPorto.Nucleo;

namespace AssistenteDoPorto.Claude.Testes;

public sealed class RespostaEmJsonTestes
{
    private static readonly JsonObject Esquema = new()
    {
        ["type"] = "object",
        ["additionalProperties"] = false,
        ["required"] = new JsonArray("categoria"),
        ["properties"] = new JsonObject { ["categoria"] = new JsonObject { ["type"] = "string" } },
    };

    private static readonly PedidoEmJson Pedido = new("Instruções da requisição.", "<requisicao>2 ternos</requisicao>", Esquema);

    private static Task<RespostaEmJson> Responder(ApiDeMentira api) =>
        new ModeloClaude(api.Cliente(), new OpcoesDoClaude()).ResponderEmJson(Pedido, TestContext.Current.CancellationToken);

    [Fact]
    public async Task O_pedido_leva_o_esquema_o_esforco_baixo_e_nao_usa_streaming()
    {
        var api = new ApiDeMentira().ResponderComJson("requisicao-lida.json");

        await Responder(api);

        var corpo = JsonDocument.Parse(Assert.Single(api.Pedidos).Corpo).RootElement;
        var formato = corpo.GetProperty("output_config").GetProperty("format");
        Assert.Equal("json_schema", formato.GetProperty("type").GetString());
        Assert.True(JsonElement.DeepEquals(
            JsonSerializer.SerializeToElement(Esquema),
            formato.GetProperty("schema")));
        Assert.Equal("low", corpo.GetProperty("output_config").GetProperty("effort").GetString());
        Assert.Equal(16_000, corpo.GetProperty("max_tokens").GetInt64());
        Assert.False(corpo.TryGetProperty("stream", out var stream) && stream.GetBoolean());
        Assert.Equal("Instruções da requisição.", corpo.GetProperty("system").GetString());
        Assert.Equal("<requisicao>2 ternos</requisicao>", corpo.GetProperty("messages")[0].GetProperty("content").GetString());
        Assert.Equal("default", corpo.GetProperty("fallbacks").GetString());
    }

    [Fact]
    public async Task O_json_vem_do_ultimo_bloco_de_texto_e_o_raciocinio_fica_de_fora()
    {
        var resposta = await Responder(new ApiDeMentira().ResponderComJson("requisicao-lida.json"));

        Assert.Equal(MotivoDeParada.Terminou, resposta.Motivo);
        Assert.Equal(new UsoDeTokens(1_480, 390), resposta.Uso);
        var json = JsonDocument.Parse(resposta.Json!).RootElement;
        Assert.Equal("estiva", json.GetProperty("categoria").GetProperty("valor").GetString());
    }

    [Fact]
    public async Task Esquema_nao_cumprido_joga_o_texto_fora_mas_conta_o_uso()
    {
        var resposta = await Responder(new ApiDeMentira().ResponderComJson("requisicao-esquema-nao-cumprido.json"));

        Assert.Equal(MotivoDeParada.EsquemaNaoCumprido, resposta.Motivo);
        Assert.Null(resposta.Json);
        Assert.Equal(2_100, resposta.Uso.Saida);
    }

    [Fact]
    public async Task Os_erros_da_api_viram_falha_como_no_streaming()
    {
        var api = new ApiDeMentira().ResponderComErro(HttpStatusCode.Unauthorized, "authentication_error", "invalid x-api-key");

        var falha = await Assert.ThrowsAsync<FalhaDoModelo>(() => Responder(api));

        Assert.Equal(TipoDeFalha.SemCredencial, falha.Tipo);
    }
}
