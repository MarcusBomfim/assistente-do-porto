using System.Text.Json;

namespace AssistenteDoPorto.Nucleo.Normas;

/// <summary>
/// Mede a busca sozinha, antes de qualquer resposta (ADR-0016): se o trecho
/// certo não chega ao modelo, nenhuma instrução salva a resposta. Não chama o
/// Claude e não custa nada. A Parte 4 mede a resposta inteira.
/// </summary>
public sealed class MedidorDaBusca(BuscaNasNormas busca)
{
    /// <summary>Até onde se olha para achar o trecho certo: o dobro do que vai para o modelo.</summary>
    public const int Fundo = 12;

    public async Task<MedicaoDaBusca> Medir(
        IReadOnlyList<PerguntaDeReferencia> perguntas,
        ModoDeBusca modo,
        CancellationToken cancelamento = default)
    {
        var resultados = new List<ResultadoDaPergunta>();

        foreach (var pergunta in perguntas)
        {
            var achados = await busca.Buscar(pergunta.Pergunta, Fundo, modo, cancelamento);
            var posicao = achados.Trechos
                .Select((t, i) => (t.Trecho, Posicao: i + 1))
                .FirstOrDefault(t => pergunta.Esperados.Any(e => Bate(t.Trecho, e)))
                .Posicao;

            resultados.Add(new ResultadoDaPergunta(pergunta, posicao == 0 ? null : posicao));
        }

        return new MedicaoDaBusca(modo, resultados);
    }

    /// <summary>"lei-12815:art-40" bate com o artigo inteiro ou com qualquer parte dele.</summary>
    public static bool Bate(Trecho trecho, string esperado) =>
        trecho.Id == esperado || trecho.Id.StartsWith(esperado + "#", StringComparison.Ordinal);
}

/// <param name="Esperados">Os ids dos trechos que respondem; achar qualquer um conta.</param>
/// <param name="Tipo">O que a pergunta testa: "sentido", "palavras" ou "referencia".</param>
/// <param name="Porque">Por que esses trechos, para quem revisar a pergunta.</param>
public sealed record PerguntaDeReferencia(string Pergunta, IReadOnlyList<string> Esperados, string Tipo, string Porque)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
    };

    private static readonly Lazy<IReadOnlyList<PerguntaDeReferencia>> Carregadas = new(() =>
    {
        using var fluxo = typeof(PerguntaDeReferencia).Assembly.GetManifestResourceStream("perguntas-de-referencia.json")
            ?? throw new InvalidOperationException("As perguntas de referência não estão no assembly.");

        return JsonSerializer.Deserialize<List<PerguntaDeReferencia>>(fluxo, Json) ?? [];
    });

    /// <summary>As perguntas de src/AssistenteDoPorto.Nucleo/Normas/perguntas-de-referencia.json.</summary>
    public static IReadOnlyList<PerguntaDeReferencia> Todas => Carregadas.Value;
}

/// <param name="Posicao">Em que posição veio o primeiro trecho certo; nulo se não veio até o fundo.</param>
public sealed record ResultadoDaPergunta(PerguntaDeReferencia Pergunta, int? Posicao);

public sealed record MedicaoDaBusca(ModoDeBusca Modo, IReadOnlyList<ResultadoDaPergunta> Resultados)
{
    /// <summary>A fração das perguntas em que um trecho certo veio entre os <paramref name="primeiros"/>.</summary>
    public double AcertosAte(int primeiros) =>
        Resultados.Count == 0 ? 0 : Resultados.Count(r => r.Posicao <= primeiros) / (double)Resultados.Count;

    /// <summary>
    /// A média de 1/posição do primeiro trecho certo (MRR): 1 se ele vem sempre
    /// em primeiro, 0,5 se vem sempre em segundo, 0 se nunca vem. Premia trazer
    /// o certo cedo, e não só trazer.
    /// </summary>
    public double PosicaoReciprocaMedia =>
        Resultados.Count == 0 ? 0 : Resultados.Average(r => r.Posicao is { } p ? 1.0 / p : 0);
}
