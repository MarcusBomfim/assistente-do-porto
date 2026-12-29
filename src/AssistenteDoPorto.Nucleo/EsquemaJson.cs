using System.Text.Json.Nodes;

namespace AssistenteDoPorto.Nucleo;

/// <summary>
/// As peças dos esquemas JSON da saída estruturada (ADR-0007): a requisição da
/// Parte 2 e os vereditos do juiz da Parte 4 usam as mesmas, e por isso seguem
/// as mesmas regras da API.
/// </summary>
internal static class EsquemaJson
{
    /// <summary>
    /// Um objeto em que todo campo é obrigatório e nenhum outro é aceito. A API
    /// exige <c>additionalProperties: false</c>; e "obrigatório" com "pode ser
    /// null" faz o modelo dizer, campo por campo, que não achou o valor, em vez
    /// de simplesmente pular.
    /// </summary>
    public static JsonObject Objeto(params (string Nome, JsonObject Esquema)[] campos)
    {
        var propriedades = new JsonObject();

        foreach (var (nome, esquema) in campos)
        {
            propriedades[nome] = esquema;
        }

        return new JsonObject
        {
            ["type"] = "object",
            ["additionalProperties"] = false,
            ["required"] = new JsonArray([.. campos.Select(c => (JsonNode)c.Nome)]),
            ["properties"] = propriedades,
        };
    }

    public static JsonObject Texto(string? descricao = null) => ComDescricao(new JsonObject { ["type"] = "string" }, descricao);

    public static JsonObject SimOuNao(string? descricao = null) => ComDescricao(new JsonObject { ["type"] = "boolean" }, descricao);

    public static JsonObject Lista(IEnumerable<string> valores, string? descricao = null) => ComDescricao(
        new JsonObject
        {
            ["type"] = "string",
            ["enum"] = new JsonArray([.. valores.Select(v => (JsonNode)v)]),
        },
        descricao);

    public static JsonObject ListaDe(JsonObject itens, string? descricao = null) => ComDescricao(
        new JsonObject { ["type"] = "array", ["items"] = itens },
        descricao);

    /// <summary>O valor, ou <c>null</c>.</summary>
    public static JsonObject Anulavel(JsonObject tipo, string descricao) => new()
    {
        ["description"] = descricao,
        ["anyOf"] = new JsonArray(new JsonObject { ["type"] = "null" }, tipo),
    };

    private static JsonObject ComDescricao(JsonObject esquema, string? descricao)
    {
        if (descricao is not null)
        {
            esquema["description"] = descricao;
        }

        return esquema;
    }
}
