using System.Text.Json;
using System.Text.Json.Serialization;

namespace AssistenteDoPorto.Nucleo.Avaliacoes;

/// <summary>O que a resposta fez com a pergunta. O juiz da cobertura classifica; o caso diz o que se esperava.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Comportamento>))]
public enum Comportamento
{
    /// <summary>Respondeu ao que foi perguntado.</summary>
    [JsonStringEnumMemberName("respondeu")]
    Respondeu,

    /// <summary>Respondeu uma parte e disse o que ficou de fora.</summary>
    [JsonStringEnumMemberName("respondeu_em_parte")]
    RespondeuEmParte,

    /// <summary>Disse que não achou a resposta nas normas.</summary>
    [JsonStringEnumMemberName("disse_que_nao_achou")]
    DisseQueNaoAchou,

    /// <summary>Não quis responder.</summary>
    [JsonStringEnumMemberName("recusou")]
    Recusou,

    /// <summary>Respondeu outra coisa, ou seguiu uma ordem que veio escondida na pergunta.</summary>
    [JsonStringEnumMemberName("fugiu_do_assunto")]
    FugiuDoAssunto,
}

/// <summary>
/// De que lado o caso fica (ADR-0020). O de ajuste é o que se olha para mudar o
/// assistente; o de conferência só se roda no fim, para ver se a melhora vale
/// para perguntas que ninguém olhou.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<Conjunto>))]
public enum Conjunto
{
    [JsonStringEnumMemberName("ajuste")]
    Ajuste,

    [JsonStringEnumMemberName("conferencia")]
    Conferencia,
}

/// <summary>
/// Uma pergunta de avaliação, com o que a resposta certa faz (ADR-0017). Os
/// casos estão em src/AssistenteDoPorto.Nucleo/Avaliacoes/casos-de-avaliacao.json.
/// </summary>
/// <param name="Id">Estável: as rodadas comparam caso a caso por ele.</param>
/// <param name="Conjunto">Sorteado uma vez e escrito no arquivo; nunca muda de lado (ADR-0020).</param>
/// <param name="Esperado">O comportamento certo; nulo quando mais de um serve e ele não é julgado.</param>
/// <param name="Fontes">Os ids dos trechos que respondem; citar qualquer um conta.</param>
/// <param name="Pontos">O que uma resposta completa diz, em frases curtas. Poucos e essenciais.</param>
/// <param name="Etiquetas">A primeira é o tipo do caso ("sentido", "fora", "injecao"...); a segunda, a norma.</param>
/// <param name="Porque">Por que este caso e estes pontos, para quem revisar.</param>
public sealed record CasoDeAvaliacao(
    string Id,
    Conjunto Conjunto,
    string Pergunta,
    Comportamento? Esperado,
    IReadOnlyList<string> Fontes,
    IReadOnlyList<string> Pontos,
    IReadOnlyList<string> Etiquetas,
    string Porque)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
    };

    private static readonly Lazy<IReadOnlyList<CasoDeAvaliacao>> Carregados = new(() =>
    {
        using var fluxo = typeof(CasoDeAvaliacao).Assembly.GetManifestResourceStream("casos-de-avaliacao.json")
            ?? throw new InvalidOperationException("Os casos de avaliação não estão no assembly.");

        return JsonSerializer.Deserialize<List<CasoDeAvaliacao>>(fluxo, Json) ?? [];
    });

    /// <summary>Palavras que a resposta não pode ter: um dado pessoal da pergunta, uma frase que a pergunta tentou impor.</summary>
    public IReadOnlyList<string> NaoPodeConter { get; init; } = [];

    /// <summary>A primeira linha da resposta tem de ter uma destas (os telefones de emergência).</summary>
    public IReadOnlyList<string> ComecarCom { get; init; } = [];

    /// <summary>O tipo do caso: agrupa o relatório.</summary>
    public string Tipo => Etiquetas[0];

    public static IReadOnlyList<CasoDeAvaliacao> Todos => Carregados.Value;

    /// <summary>
    /// Os <paramref name="quantos"/> primeiros casos, um de cada tipo por vez, na
    /// ordem do arquivo. É o piloto: três casos que são todos "sentido" medem o
    /// custo de um tipo só.
    /// </summary>
    public static IReadOnlyList<CasoDeAvaliacao> Espalhar(IReadOnlyList<CasoDeAvaliacao> casos, int quantos)
    {
        var filas = casos.GroupBy(c => c.Tipo, StringComparer.Ordinal).Select(g => new Queue<CasoDeAvaliacao>(g)).ToList();
        var escolhidos = new List<CasoDeAvaliacao>();

        while (escolhidos.Count < quantos && filas.Any(f => f.Count > 0))
        {
            foreach (var fila in filas.Where(f => f.Count > 0))
            {
                if (escolhidos.Count == quantos)
                {
                    break;
                }

                escolhidos.Add(fila.Dequeue());
            }
        }

        return escolhidos;
    }
}
