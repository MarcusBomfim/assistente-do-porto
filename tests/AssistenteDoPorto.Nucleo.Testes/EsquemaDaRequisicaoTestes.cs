using System.Text.Json.Nodes;
using AssistenteDoPorto.Nucleo.Requisicoes;

namespace AssistenteDoPorto.Nucleo.Testes;

/// <summary>
/// O esquema é conferido contra as regras da API antes de ir para ela (ADR-0010):
/// um esquema que a API não aceita só daria erro em produção.
/// </summary>
public sealed class EsquemaDaRequisicaoTestes
{
    private static readonly JsonObject Esquema = EsquemaDaRequisicao.Criar();

    private static IEnumerable<JsonObject> TodosOsNos(JsonNode? no)
    {
        switch (no)
        {
            case JsonObject objeto:
                yield return objeto;

                foreach (var filho in objeto.SelectMany(campo => TodosOsNos(campo.Value)))
                {
                    yield return filho;
                }

                break;
            case JsonArray lista:
                foreach (var filho in lista.SelectMany(TodosOsNos))
                {
                    yield return filho;
                }

                break;
        }
    }

    private static IEnumerable<JsonObject> Objetos => TodosOsNos(Esquema).Where(no => no["type"]?.GetValue<string>() == "object");

    [Fact]
    public void Todo_objeto_fecha_os_campos_e_exige_todos_eles()
    {
        Assert.NotEmpty(Objetos);

        foreach (var objeto in Objetos)
        {
            Assert.False(objeto["additionalProperties"]!.GetValue<bool>());
            var propriedades = objeto["properties"]!.AsObject().Select(p => p.Key).Order();
            var obrigatorias = objeto["required"]!.AsArray().Select(n => n!.GetValue<string>()).Order();
            Assert.Equal(propriedades, obrigatorias);
        }
    }

    [Theory]
    [InlineData("minimum")]
    [InlineData("maximum")]
    [InlineData("minLength")]
    [InlineData("maxLength")]
    [InlineData("multipleOf")]
    [InlineData("nullable")]
    public void Nao_usa_palavra_que_a_api_nao_aceita(string palavra)
    {
        // Quando a palavra é nome de campo do domínio, ela está dentro de "properties", não como regra.
        Assert.DoesNotContain(TodosOsNos(Esquema), no => no.ContainsKey(palavra) && no["properties"] is null);
    }

    [Fact]
    public void As_listas_saem_do_dominio()
    {
        var propriedades = Esquema["properties"]!;
        string[] Valores(JsonNode? lista) => [.. lista!.AsArray().Select(n => n!.GetValue<string>())];

        Assert.Equal(
            ["capatazia", "estiva", "conferencia_de_carga", "conserto_de_carga", "vigilancia_de_embarcacoes", "bloco"],
            Valores(propriedades["categoria"]!["anyOf"]![1]!["properties"]!["valor"]!["enum"]));
        Assert.Equal(
            ["madrugada", "manha", "tarde", "noite"],
            Valores(propriedades["turno"]!["anyOf"]![1]!["properties"]!["valor"]!["enum"]));
        Assert.Equal(
            [.. CatalogoDeFuncoes.Funcoes.Keys, CatalogoDeFuncoes.Outra],
            Valores(propriedades["ternos"]!["items"]!["properties"]!["vagas"]!["items"]!["properties"]!["funcao"]!["enum"]));
    }

    [Fact]
    public void Um_json_no_formato_do_esquema_vira_rascunho()
    {
        var rascunho = RascunhoDeRequisicao.Ler(Exemplos.JsonCompleto);

        Assert.Equal(Categoria.Estiva, rascunho.Categoria!.Valor);
        Assert.Equal(new DateOnly(2026, 12, 23), rascunho.Dia!.Valor);
        Assert.Equal(Turno.Manha, rascunho.Turno!.Valor);
        Assert.Equal(2, rascunho.Ternos[0].QuantidadeDeTernos);
        Assert.Equal("Estivador", rascunho.Ternos[0].Vagas[0].Funcao);
    }

    [Fact]
    public void Campo_nulo_continua_nulo()
    {
        var rascunho = RascunhoDeRequisicao.Ler(Exemplos.JsonSemDiaNemBerco);

        Assert.Null(rascunho.Dia);
        Assert.Null(rascunho.Berco);
    }
}
