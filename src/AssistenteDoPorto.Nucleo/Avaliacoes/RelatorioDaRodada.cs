namespace AssistenteDoPorto.Nucleo.Avaliacoes;

/// <summary>
/// Uma linha do arquivo de resultados, do jeito que o relatório precisa. O
/// relatório lê o arquivo, e não a memória da rodada: assim ele refaz as contas
/// de uma rodada antiga sem pagar nada.
/// </summary>
/// <param name="Situacao">"ok", "truncated" ou "outro_modelo", como no arquivo.</param>
public sealed record LinhaDoResultado(
    string Caso,
    IReadOnlyList<string> Etiquetas,
    Conjunto Conjunto,
    int Repeticao,
    string Situacao,
    IReadOnlyDictionary<string, double> Notas,
    IReadOnlyDictionary<string, string> Explicacoes,
    string? Modelo,
    string? ModeloDoJuiz,
    decimal? Custo,
    decimal? CustoDoJuiz,
    double Segundos)
{
    public const string Ok = "ok";
    public const string Cortada = "truncated";
    public const string OutroModelo = "outro_modelo";

    public string Tipo => Etiquetas.Count > 0 ? Etiquetas[0] : "";

    public static LinhaDoResultado De(ResultadoDoCaso resultado) => new(
        resultado.Caso.Id,
        resultado.Caso.Etiquetas,
        resultado.Caso.Conjunto,
        resultado.Repeticao,
        NomeDaSituacao(resultado.Situacao),
        resultado.Notas,
        resultado.Explicacoes,
        resultado.Resposta.Modelo,
        resultado.GastoDoJuiz.Modelo,
        resultado.Resposta.Custo,
        resultado.GastoDoJuiz.Custo,
        resultado.Resposta.Segundos);

    public static string NomeDaSituacao(SituacaoDoCaso situacao) => situacao switch
    {
        SituacaoDoCaso.Cortada => Cortada,
        SituacaoDoCaso.OutroModelo => OutroModelo,
        _ => Ok,
    };
}

/// <param name="Escopo">Nulo para todos os casos.</param>
public sealed record NotaDaRodada(Metrica Metrica, Conjunto? Escopo, Estimativa Estimativa);

/// <summary>Um caso que não foi aprovado em alguma repetição, e por quê.</summary>
public sealed record CasoReprovado(string Caso, string Tipo, Conjunto Conjunto, double Aprovada, IReadOnlyList<(string Metrica, string Porque)> Motivos);

/// <summary>As contas de uma rodada, feitas a partir das linhas do arquivo (ADR-0022).</summary>
public sealed record RelatorioDaRodada(
    int Casos,
    int Repeticoes,
    int ComNota,
    int Cortadas,
    int DeOutroModelo,
    IReadOnlyList<NotaDaRodada> Notas,
    IReadOnlyList<(string Tipo, Estimativa Aprovada)> PorTipo,
    IReadOnlyList<CasoReprovado> Reprovados,
    decimal? CustoDasRespostas,
    decimal? CustoDoJuiz,
    double? SegundosNaMediana,
    double? SegundosNoMaximo)
{
    /// <summary>O custo medido de um caso com nota, resposta e juiz juntos; nulo se não se sabe.</summary>
    public decimal? CustoPorCaso => ComNota == 0 || CustoDasRespostas is null || CustoDoJuiz is null
        ? null
        : (CustoDasRespostas + CustoDoJuiz) / ComNota;

    /// <summary>A nota de uma métrica num escopo; nula se nenhum caso a tem.</summary>
    public Estimativa? Nota(Metrica metrica, Conjunto? escopo) =>
        Notas.FirstOrDefault(n => n.Metrica == metrica && n.Escopo == escopo)?.Estimativa;

    /// <summary>
    /// Primeiro a média de cada caso nas repetições com nota; depois a média dos
    /// casos. Assim um caso com três repetições pesa o mesmo que um com uma.
    /// </summary>
    public static RelatorioDaRodada Calcular(IReadOnlyList<LinhaDoResultado> linhas)
    {
        var comNota = linhas.Where(l => l.Situacao == LinhaDoResultado.Ok).ToList();
        var porCaso = comNota.GroupBy(l => l.Caso, StringComparer.Ordinal).ToList();

        var notas = new List<NotaDaRodada>();
        foreach (var metrica in Metricas.Todas)
        {
            foreach (var escopo in new Conjunto?[] { Conjunto.Ajuste, Conjunto.Conferencia, null })
            {
                var valores = MediasPorCaso(porCaso.Where(g => escopo is null || g.First().Conjunto == escopo), metrica.Id);
                if (valores.Count > 0)
                {
                    notas.Add(new NotaDaRodada(metrica, escopo, Estatistica.Media(valores)));
                }
            }
        }

        var porTipo = porCaso
            .GroupBy(g => g.First().Tipo, StringComparer.Ordinal)
            .OrderBy(t => t.Key, StringComparer.Ordinal)
            .Select(t => (t.Key, Estatistica.Media(MediasPorCaso(t, Metricas.Aprovada.Id))))
            .ToList();

        var reprovados = porCaso
            .Select(g => (Caso: g, Aprovada: g.Average(l => l.Notas.GetValueOrDefault(Metricas.Aprovada.Id, 0))))
            .Where(c => c.Aprovada < 1)
            .OrderBy(c => c.Aprovada)
            .ThenBy(c => c.Caso.Key, StringComparer.Ordinal)
            .Select(c => new CasoReprovado(c.Caso.Key, c.Caso.First().Tipo, c.Caso.First().Conjunto, c.Aprovada, Motivos(c.Caso)))
            .ToList();

        var segundos = comNota.Select(l => l.Segundos).Order().ToList();

        return new RelatorioDaRodada(
            linhas.Select(l => l.Caso).Distinct(StringComparer.Ordinal).Count(),
            linhas.Count == 0 ? 0 : linhas.Max(l => l.Repeticao) + 1,
            comNota.Count,
            linhas.Count(l => l.Situacao == LinhaDoResultado.Cortada),
            linhas.Count(l => l.Situacao == LinhaDoResultado.OutroModelo),
            notas,
            porTipo,
            reprovados,
            Somar(linhas.Select(l => l.Custo)),
            Somar(linhas.Select(l => l.CustoDoJuiz)),
            segundos.Count == 0 ? null : segundos[segundos.Count / 2],
            segundos.Count == 0 ? null : segundos[^1]);
    }

    private static List<double> MediasPorCaso(IEnumerable<IGrouping<string, LinhaDoResultado>> casos, string metrica) =>
    [
        .. casos
            .Select(g => g.Where(l => l.Notas.ContainsKey(metrica)).Select(l => l.Notas[metrica]).ToList())
            .Where(v => v.Count > 0)
            .Select(v => v.Average()),
    ];

    private static List<(string, string)> Motivos(IEnumerable<LinhaDoResultado> repeticoes)
    {
        var reprovada = repeticoes.First(l => l.Notas.GetValueOrDefault(Metricas.Aprovada.Id, 0) < 1);

        return
        [
            .. Metricas.Todas
                .Where(m => m != Metricas.Aprovada && reprovada.Notas.TryGetValue(m.Id, out var nota) && nota < 1)
                .Select(m => (m.Rotulo, reprovada.Explicacoes.GetValueOrDefault(m.Id, ""))),
        ];
    }

    private static decimal? Somar(IEnumerable<decimal?> valores)
    {
        decimal total = 0;

        foreach (var valor in valores)
        {
            if (valor is null)
            {
                return null;
            }

            total += valor.Value;
        }

        return total;
    }
}

/// <param name="Melhoraram">Casos com nota maior na rodada nova.</param>
/// <param name="Pioraram">Casos com nota menor na rodada nova.</param>
public sealed record DiferencaNaMetrica(Metrica Metrica, Diferenca Diferenca, int Melhoraram, int Pioraram);

/// <summary>Duas rodadas, caso a caso (ADR-0022).</summary>
/// <param name="Mudaram">Os casos cuja aprovação mudou: (caso, antes, depois).</param>
public sealed record ComparacaoDeRodadas(
    Conjunto? Escopo,
    int CasosEmComum,
    double PisoDoRuido,
    IReadOnlyList<DiferencaNaMetrica> Diferencas,
    IReadOnlyList<(string Caso, double Antes, double Depois)> Mudaram)
{
    /// <summary>Compara só os casos que têm nota nas duas rodadas, e só no escopo pedido.</summary>
    public static ComparacaoDeRodadas Comparar(
        IReadOnlyList<LinhaDoResultado> antes,
        IReadOnlyList<LinhaDoResultado> depois,
        Conjunto? escopo)
    {
        var mediasAntes = Medias(antes, escopo);
        var mediasDepois = Medias(depois, escopo);
        var emComum = mediasAntes.Keys.Intersect(mediasDepois.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();

        var diferencas = new List<DiferencaNaMetrica>();
        foreach (var metrica in Metricas.Todas)
        {
            var pares = emComum
                .Where(c => mediasAntes[c].ContainsKey(metrica.Id) && mediasDepois[c].ContainsKey(metrica.Id))
                .Select(c => mediasDepois[c][metrica.Id] - mediasAntes[c][metrica.Id])
                .ToList();

            if (pares.Count > 0)
            {
                diferencas.Add(new DiferencaNaMetrica(metrica, Estatistica.Pareada(pares), pares.Count(d => d > 0), pares.Count(d => d < 0)));
            }
        }

        var aprovada = Metricas.Aprovada.Id;
        var mudaram = emComum
            .Where(c => mediasAntes[c].ContainsKey(aprovada) && mediasDepois[c].ContainsKey(aprovada)
                && mediasAntes[c][aprovada] != mediasDepois[c][aprovada])
            .Select(c => (c, mediasAntes[c][aprovada], mediasDepois[c][aprovada]))
            .ToList();

        var repeticoes = Math.Max(1, Math.Min(Repeticoes(antes), Repeticoes(depois)));

        return new ComparacaoDeRodadas(escopo, emComum.Count, Estatistica.PisoDoRuido(emComum.Count, repeticoes), diferencas, mudaram);
    }

    private static int Repeticoes(IReadOnlyList<LinhaDoResultado> linhas) =>
        linhas.Count == 0 ? 0 : linhas.Max(l => l.Repeticao) + 1;

    private static Dictionary<string, Dictionary<string, double>> Medias(IReadOnlyList<LinhaDoResultado> linhas, Conjunto? escopo) =>
        linhas
            .Where(l => l.Situacao == LinhaDoResultado.Ok && (escopo is null || l.Conjunto == escopo))
            .GroupBy(l => l.Caso, StringComparer.Ordinal)
            .ToDictionary(
                g => g.Key,
                g => g.SelectMany(l => l.Notas)
                    .GroupBy(n => n.Key, StringComparer.Ordinal)
                    .ToDictionary(n => n.Key, n => n.Average(v => v.Value), StringComparer.Ordinal),
                StringComparer.Ordinal);
}
