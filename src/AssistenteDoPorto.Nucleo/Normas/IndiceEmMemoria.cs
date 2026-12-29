namespace AssistenteDoPorto.Nucleo.Normas;

/// <summary>
/// O índice sem banco: as duas buscas escritas à mão, para ver o que o Postgres
/// faz por baixo (ADR-0013). Os testes usam este; o terminal, o Postgres.
/// Serve bem para alguns milhares de trechos: compara a pergunta com todos.
/// </summary>
public sealed class IndiceEmMemoria : IIndiceDeTrechos
{
    /// <summary>Quanto a repetição de uma palavra no mesmo trecho ainda soma (BM25). 1,2 é o valor de costume.</summary>
    private const double K1 = 1.2;

    /// <summary>Quanto um trecho longo é penalizado por ter mais chances de conter a palavra (BM25).</summary>
    private const double B = 0.75;

    // Trocado inteiro de uma vez: quem busca durante a troca vê o velho ou o novo.
    private volatile Conteudo _conteudo = Conteudo.Vazio;

    public Task<string?> Versao(CancellationToken cancelamento) => Task.FromResult(_conteudo.Versao);

    public Task Substituir(IReadOnlyList<TrechoIndexado> trechos, string versao, CancellationToken cancelamento)
    {
        _conteudo = Conteudo.Criar(trechos, versao);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Semelhança de cosseno: o ângulo entre os vetores, sem importar o tamanho.
    /// 1 é o mesmo sentido; perto de 0, nada a ver.
    /// </summary>
    public Task<IReadOnlyList<Achado>> PorSentido(float[] vetor, int quantos, CancellationToken cancelamento)
    {
        IReadOnlyList<Achado> achados =
        [
            .. _conteudo.Trechos
                .Select(t => new Achado(t.Trecho, Cosseno(vetor, t.Vetor)))
                .OrderByDescending(a => a.Pontos)
                .ThenBy(a => a.Trecho.Id, StringComparer.Ordinal)
                .Take(quantos),
        ];

        return Task.FromResult(achados);
    }

    /// <summary>
    /// BM25: cada palavra da pergunta que aparece no trecho soma pontos. Palavra
    /// rara (portaló) soma muito; palavra comum (trabalho) soma pouco; repetir a
    /// mesma palavra soma cada vez menos. Basta uma palavra em comum para o
    /// trecho entrar: é um OU, não um E (ADR-0013).
    /// </summary>
    public Task<IReadOnlyList<Achado>> PorPalavras(string consulta, int quantos, CancellationToken cancelamento)
    {
        var conteudo = _conteudo;
        var palavras = Palavras.QueContam(consulta).Distinct().ToList();
        var total = conteudo.Trechos.Count;

        IReadOnlyList<Achado> achados =
        [
            .. Enumerable.Range(0, total)
                .Select(i =>
                {
                    var pontos = 0.0;
                    foreach (var palavra in palavras)
                    {
                        if (!conteudo.Frequencias[i].TryGetValue(palavra, out var vezes))
                        {
                            continue;
                        }

                        var comAPalavra = conteudo.TrechosComAPalavra[palavra];
                        var raridade = Math.Log(1 + ((total - comAPalavra + 0.5) / (comAPalavra + 0.5)));
                        var proporcao = conteudo.Tamanhos[i] / conteudo.TamanhoMedio;
                        pontos += raridade * vezes * (K1 + 1) / (vezes + (K1 * (1 - B + (B * proporcao))));
                    }

                    return new Achado(conteudo.Trechos[i].Trecho, pontos);
                })
                .Where(a => a.Pontos > 0)
                .OrderByDescending(a => a.Pontos)
                .ThenBy(a => a.Trecho.Id, StringComparer.Ordinal)
                .Take(quantos),
        ];

        return Task.FromResult(achados);
    }

    public Task<IReadOnlyList<Trecho>> PorReferencia(IReadOnlyList<string> ids, CancellationToken cancelamento)
    {
        IReadOnlyList<Trecho> trechos =
        [
            .. ids.SelectMany(id => _conteudo.Trechos
                .Select(t => t.Trecho)
                // Na ordem em que foram guardados, que é a ordem da norma: a parte 2 depois da 1.
                .Where(t => t.Id == id || t.Id.StartsWith(id + "#", StringComparison.Ordinal)))
                .DistinctBy(t => t.Id),
        ];

        return Task.FromResult(trechos);
    }

    internal static double Cosseno(float[] a, float[] b)
    {
        if (a.Length != b.Length)
        {
            throw new ArgumentException($"Vetores de tamanhos diferentes ({a.Length} e {b.Length}): de modelos diferentes?");
        }

        double produto = 0, normaA = 0, normaB = 0;
        for (var i = 0; i < a.Length; i++)
        {
            produto += a[i] * b[i];
            normaA += a[i] * a[i];
            normaB += b[i] * b[i];
        }

        return normaA == 0 || normaB == 0 ? 0 : produto / (Math.Sqrt(normaA) * Math.Sqrt(normaB));
    }

    private sealed record Conteudo(
        string? Versao,
        IReadOnlyList<TrechoIndexado> Trechos,
        IReadOnlyList<Dictionary<string, int>> Frequencias,
        IReadOnlyList<int> Tamanhos,
        Dictionary<string, int> TrechosComAPalavra,
        double TamanhoMedio)
    {
        public static readonly Conteudo Vazio = new(null, [], [], [], [], 1);

        public static Conteudo Criar(IReadOnlyList<TrechoIndexado> trechos, string versao)
        {
            var frequencias = new List<Dictionary<string, int>>();
            var tamanhos = new List<int>();
            var trechosComAPalavra = new Dictionary<string, int>(StringComparer.Ordinal);

            foreach (var trecho in trechos)
            {
                var palavras = Palavras.QueContam(trecho.Trecho.ParaIndexar).ToList();
                var frequencia = palavras.GroupBy(p => p, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);

                foreach (var palavra in frequencia.Keys)
                {
                    trechosComAPalavra[palavra] = trechosComAPalavra.GetValueOrDefault(palavra) + 1;
                }

                frequencias.Add(frequencia);
                tamanhos.Add(palavras.Count);
            }

            var media = tamanhos.Count == 0 ? 1 : Math.Max(1, tamanhos.Average());
            return new Conteudo(versao, [.. trechos], frequencias, tamanhos, trechosComAPalavra, media);
        }
    }
}
