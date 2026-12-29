using System.Text.Json;
using System.Text.Json.Nodes;
using static AssistenteDoPorto.Nucleo.EsquemaJson;

namespace AssistenteDoPorto.Nucleo.Requisicoes;

/// <summary>
/// O esquema JSON que a resposta do modelo tem de seguir (ADR-0007 e ADR-0010).
/// Ele nasce daqui, do domínio: as categorias, os turnos e as funções vêm dos
/// tipos e do catálogo, e não de um arquivo escrito à parte que pode se perder
/// deles.
/// </summary>
/// <remarks>
/// O esquema diz a <em>forma</em>. Ele não diz que a quantidade é pelo menos 1,
/// nem que o dia não passou: a API não aceita <c>minimum</c> nem regras entre
/// campos. Isso é com o <see cref="ValidadorDeRequisicao"/>.
/// </remarks>
public static class EsquemaDaRequisicao
{
    public static JsonObject Criar() => Objeto(
        ("categoria", Campo(
            Lista(System.Enum.GetValues<Categoria>().Select(NomeNoJson)),
            "A categoria do trabalho, se o texto disser (\"estiva\", \"conferência\").")),
        ("dia", Campo(
            new JsonObject { ["type"] = "string", ["format"] = "date" },
            "O dia do período, AAAA-MM-DD, calculado a partir da data de referência da mensagem.")),
        ("turno", Campo(
            Lista(System.Enum.GetValues<Turno>().Select(NomeNoJson)),
            "madrugada (1h-7h), manha (7h-13h), tarde (13h-19h) ou noite (19h-1h).")),
        ("navio", Campo(Texto(), "O nome do navio.")),
        ("terminal", Campo(Texto(), "O terminal ou cais.")),
        ("berco", Campo(Texto(), "O berço de atracação, como escrito (\"4\", \"35\").")),
        ("ternos", new JsonObject
        {
            ["type"] = "array",
            ["description"] = "Os ternos pedidos, em grupos de ternos iguais. Vazio se o texto não disser.",
            ["items"] = Objeto(
                ("quantidade_de_ternos", Anulavel(new JsonObject { ["type"] = "integer" }, "Quantos ternos iguais; null se o texto não disser.")),
                ("vagas", new JsonObject
                {
                    ["type"] = "array",
                    ["items"] = Objeto(
                        ("funcao", Lista([.. CatalogoDeFuncoes.Funcoes.Keys, CatalogoDeFuncoes.Outra])),
                        ("como_escrito", Texto("A função como está no texto.")),
                        ("quantidade", Anulavel(new JsonObject { ["type"] = "integer" }, "Quantas vagas desta função em cada terno; null se não disser."))),
                }),
                ("trecho", Texto("O trecho do texto que pede estes ternos, copiado ao pé da letra."))),
        }),
        ("duvidas", new JsonObject
        {
            ["type"] = "array",
            ["description"] = "O que ficou ambíguo no texto, em frases curtas. Vazio se nada.",
            ["items"] = Texto(),
        }));

    /// <summary>O nome que um valor de enum tem no JSON: <c>ConferenciaDeCarga</c> vira <c>conferencia_de_carga</c>.</summary>
    public static string NomeNoJson<T>(T valor) where T : struct, Enum =>
        JsonNamingPolicy.SnakeCaseLower.ConvertName(valor.ToString());

    /// <summary>Um campo que pode faltar: <c>null</c>, ou o valor com o trecho de onde saiu.</summary>
    private static JsonObject Campo(JsonObject valor, string descricao) => new()
    {
        ["description"] = descricao + " null se o texto não disser.",
        ["anyOf"] = new JsonArray(
            new JsonObject { ["type"] = "null" },
            Objeto(
                ("valor", valor),
                ("trecho", Texto("As palavras do texto de onde o valor saiu, copiadas ao pé da letra.")))),
    };
}
