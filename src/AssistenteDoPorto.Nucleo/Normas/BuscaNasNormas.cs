namespace AssistenteDoPorto.Nucleo.Normas;

public enum ModoDeBusca
{
    /// <summary>
    /// O que o assistente usa: se a pergunta cita um item, artigo ou anexo, ele
    /// vem primeiro; depois, a busca híbrida (ADR-0014).
    /// </summary>
    Completa,

    /// <summary>As duas buscas, juntas pela fusão de posições, sem olhar as referências (ADR-0014).</summary>
    Hibrida,

    /// <summary>Só a busca por sentido (os vetores).</summary>
    Sentido,

    /// <summary>Só a busca por palavras.</summary>
    Palavras,
}

/// <summary>
/// O caso de uso da busca: a pergunta vira vetor e palavras, as duas buscas
/// rodam ao mesmo tempo e os resultados se juntam. Não chama o Claude, e não
/// custa nada: o modelo de embeddings roda na máquina.
/// </summary>
public sealed class BuscaNasNormas(IGeradorDeEmbeddings gerador, IIndiceDeTrechos indice, TimeProvider relogio)
{
    /// <summary>
    /// A constante da fusão de posições. Com 60, ser o 1º numa busca vale pouco
    /// mais que ser o 5º: o que pesa é aparecer bem nas duas. É o valor do artigo
    /// original (Cormack e outros, 2009), e quase ninguém precisa mudá-lo.
    /// </summary>
    public const int K = 60;

    /// <summary>Quantos candidatos cada busca traz para a fusão. Mais que o necessário: a fusão reordena.</summary>
    public int CandidatosPorBusca { get; init; } = 20;

    public async Task<ResultadoDaBusca> Buscar(
        string pergunta,
        int quantos,
        ModoDeBusca modo = ModoDeBusca.Completa,
        CancellationToken cancelamento = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pergunta);

        var inicio = relogio.GetTimestamp();

        var porSentido = modo == ModoDeBusca.Palavras ? Task.FromResult<IReadOnlyList<Achado>>([]) : BuscarPorSentido();
        var porPalavras = modo == ModoDeBusca.Sentido ? Task.FromResult<IReadOnlyList<Achado>>([]) : indice.PorPalavras(pergunta, CandidatosPorBusca, cancelamento);

        var citados = modo == ModoDeBusca.Completa && Referencias.Na(pergunta) is { Count: > 0 } ids
            ? await indice.PorReferencia(ids, cancelamento)
            : [];

        var trechos = citados
            .Select(t => new TrechoAchado(t, 1, null, null, PelaReferencia: true))
            .Concat(Fundir(await porSentido, await porPalavras).Where(t => !citados.Any(c => c.Id == t.Trecho.Id)))
            .Take(quantos)
            .ToList();

        return new ResultadoDaBusca(pergunta, modo, trechos, relogio.GetElapsedTime(inicio));

        async Task<IReadOnlyList<Achado>> BuscarPorSentido()
        {
            var vetor = await gerador.Pergunta(pergunta, cancelamento);
            return await indice.PorSentido(vetor, CandidatosPorBusca, cancelamento);
        }
    }

    /// <summary>
    /// A fusão de posições (Reciprocal Rank Fusion): cada busca dá a cada trecho
    /// 1 / (K + posição), e as notas se somam. As notas originais não entram,
    /// porque não se comparam (ADR-0014). Quem aparece nas duas sobe.
    /// </summary>
    public static IReadOnlyList<TrechoAchado> Fundir(IReadOnlyList<Achado> porSentido, IReadOnlyList<Achado> porPalavras)
    {
        var trechos = new Dictionary<string, (Trecho Trecho, double Pontos, int? Sentido, int? Palavras)>(StringComparer.Ordinal);

        for (var i = 0; i < porSentido.Count; i++)
        {
            var trecho = porSentido[i].Trecho;
            trechos[trecho.Id] = (trecho, 1.0 / (K + i + 1), i + 1, null);
        }

        for (var i = 0; i < porPalavras.Count; i++)
        {
            var trecho = porPalavras[i].Trecho;
            var pontos = 1.0 / (K + i + 1);

            trechos[trecho.Id] = trechos.TryGetValue(trecho.Id, out var ja)
                ? (ja.Trecho, ja.Pontos + pontos, ja.Sentido, i + 1)
                : (trecho, pontos, null, i + 1);
        }

        return
        [
            .. trechos.Values
                .OrderByDescending(t => t.Pontos)
                .ThenBy(t => Math.Min(t.Sentido ?? int.MaxValue, t.Palavras ?? int.MaxValue))
                .ThenBy(t => t.Trecho.Id, StringComparer.Ordinal)
                .Select(t => new TrechoAchado(t.Trecho, t.Pontos, t.Sentido, t.Palavras)),
        ];
    }
}

/// <param name="PosicaoPorSentido">Em que posição a busca por sentido o trouxe; nulo se não trouxe.</param>
/// <param name="PosicaoPorPalavras">Em que posição a busca por palavras o trouxe; nulo se não trouxe.</param>
/// <param name="PelaReferencia">A pergunta citou este item, artigo ou anexo pelo número.</param>
public sealed record TrechoAchado(Trecho Trecho, double Pontos, int? PosicaoPorSentido, int? PosicaoPorPalavras, bool PelaReferencia = false);

public sealed record ResultadoDaBusca(string Pergunta, ModoDeBusca Modo, IReadOnlyList<TrechoAchado> Trechos, TimeSpan Tempo);
