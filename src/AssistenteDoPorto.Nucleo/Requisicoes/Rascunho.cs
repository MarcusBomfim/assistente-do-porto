using System.Text.Json;
using System.Text.Json.Serialization;

namespace AssistenteDoPorto.Nucleo.Requisicoes;

/// <summary>
/// O que o modelo leu no texto, do jeito que veio no JSON: cada campo pode faltar
/// (nulo) e vem com o trecho do texto de onde saiu. Ainda não é uma requisição:
/// é o rascunho que o <see cref="ValidadorDeRequisicao"/> confere (ADR-0008).
/// </summary>
public sealed record RascunhoDeRequisicao(
    CampoLido<Categoria>? Categoria,
    CampoLido<DateOnly>? Dia,
    CampoLido<Turno>? Turno,
    CampoLido<string>? Navio,
    CampoLido<string>? Terminal,
    CampoLido<string>? Berco,
    IReadOnlyList<GrupoDeTernos> Ternos,
    IReadOnlyList<string> Duvidas)
{
    private static readonly JsonSerializerOptions Opcoes = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower, allowIntegerValues: false) },
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    /// <summary>Lê o JSON da resposta.</summary>
    /// <exception cref="JsonException">O JSON não tem a forma do rascunho.</exception>
    public static RascunhoDeRequisicao Ler(string json) =>
        JsonSerializer.Deserialize<RascunhoDeRequisicao>(json, Opcoes)
        ?? throw new JsonException("A resposta veio como null.");

    public string ParaJson() => JsonSerializer.Serialize(this, Opcoes);
}

/// <summary>Um valor lido e o trecho do texto de onde ele saiu, copiado ao pé da letra.</summary>
public sealed record CampoLido<T>(T Valor, string Trecho);

/// <summary>"Dois ternos com seis estivadores cada": quantos ternos iguais, e as vagas de cada um.</summary>
public sealed record GrupoDeTernos(int? QuantidadeDeTernos, IReadOnlyList<VagaLida> Vagas, string Trecho);

/// <param name="Funcao">Uma função do catálogo, ou <see cref="CatalogoDeFuncoes.Outra"/>.</param>
/// <param name="ComoEscrito">A função como o operador escreveu ("guindasteiro").</param>
public sealed record VagaLida(string Funcao, string ComoEscrito, int? Quantidade);
