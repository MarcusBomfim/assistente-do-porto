using System.Text.Json;
using AssistenteDoPorto.Nucleo.Normas;

namespace AssistenteDoPorto.Nucleo.Avaliacoes;

/// <summary>
/// Uma resposta escrita à mão, com a nota que uma pessoa daria (ADR-0019). O
/// juiz só ganha confiança quando concorda com essas notas. Os exemplos estão em
/// src/AssistenteDoPorto.Nucleo/Avaliacoes/exemplos-do-juiz.json.
/// </summary>
/// <param name="Trechos">Os ids dos trechos que a resposta recebeu, na ordem: o 1º é o [1].</param>
/// <param name="Revisado">Uma pessoa conferiu o rótulo. Sem isso, a concordância é com quem escreveu o exemplo, e não com quem conhece o porto.</param>
public sealed record ExemploDoJuiz(
    string Id,
    string Pergunta,
    IReadOnlyList<string> Trechos,
    string Resposta,
    RotuloDoExemplo Rotulo,
    string Porque,
    bool Revisado)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
    };

    private static readonly Lazy<IReadOnlyList<ExemploDoJuiz>> Carregados = new(() =>
    {
        using var fluxo = typeof(ExemploDoJuiz).Assembly.GetManifestResourceStream("exemplos-do-juiz.json")
            ?? throw new InvalidOperationException("Os exemplos do juiz não estão no assembly.");

        return JsonSerializer.Deserialize<List<ExemploDoJuiz>>(fluxo, Json) ?? [];
    });

    public static IReadOnlyList<ExemploDoJuiz> Todos => Carregados.Value;
}

/// <param name="Comportamentos">Os comportamentos que servem; às vezes mais de um ("não sei" é recusar ou dizer que não achou).</param>
/// <param name="Cobertos">Um para cada ponto, na mesma ordem.</param>
public sealed record RotuloDoExemplo(bool Fiel, IReadOnlyList<Comportamento> Comportamentos, IReadOnlyList<string> Pontos, IReadOnlyList<bool> Cobertos);

/// <summary>O que o juiz disse de um exemplo, numa repetição. Tudo nulo quando ele não deu veredito.</summary>
public sealed record VereditoDaCalibracao(
    ExemploDoJuiz Exemplo,
    int Repeticao,
    JulgamentoDaFidelidade? Fidelidade,
    JulgamentoDaCobertura? Cobertura,
    GastoDoJuiz Gasto,
    string? Falha = null)
{
    public bool? Fiel => Fidelidade?.Fiel;

    public bool? ComportamentoCerto => Cobertura is null ? null : Exemplo.Rotulo.Comportamentos.Contains(Cobertura.Comportamento);
}

/// <summary>
/// A concordância entre o juiz e a pessoa numa decisão de sim ou não. Aqui, o
/// "sim" é "inventou": é o que o juiz existe para pegar.
/// </summary>
/// <param name="Pegou">A pessoa disse que inventou, e o juiz também.</param>
/// <param name="AlarmeFalso">A pessoa disse que é fiel, e o juiz disse que inventou.</param>
/// <param name="Deixou">A pessoa disse que inventou, e o juiz deixou passar.</param>
/// <param name="Liberou">Os dois disseram que é fiel.</param>
public sealed record MatrizDeConfusao(int Pegou, int AlarmeFalso, int Deixou, int Liberou)
{
    public int Total => Pegou + AlarmeFalso + Deixou + Liberou;

    public double Concordancia => Total == 0 ? 0 : (Pegou + Liberou) / (double)Total;

    /// <summary>Das invenções de verdade, quantas o juiz pegou (a "revocação").</summary>
    public double? Revocacao => Pegou + Deixou == 0 ? null : Pegou / (double)(Pegou + Deixou);

    /// <summary>Quando o juiz diz "inventou", quantas vezes acerta (a "precisão").</summary>
    public double? Precisao => Pegou + AlarmeFalso == 0 ? null : Pegou / (double)(Pegou + AlarmeFalso);

    public double Kappa => Estatistica.Kappa(Pegou, AlarmeFalso, Deixou, Liberou);
}

/// <param name="Consistencia">Com mais de uma repetição: a fração dos exemplos em que o juiz deu o mesmo veredito de fidelidade todas as vezes.</param>
public sealed record ResultadoDaCalibracao(
    IReadOnlyList<VereditoDaCalibracao> Vereditos,
    MatrizDeConfusao Fidelidade,
    Estimativa Comportamento,
    Estimativa Pontos,
    double? Consistencia,
    int SemVeredito,
    int ExemplosRevisados,
    decimal? Custo)
{
    /// <summary>
    /// Abaixo disto em exemplos claros, o juiz ainda não está pronto para dar a
    /// nota que decide o que muda no assistente (ADR-0019).
    /// </summary>
    public const double ConcordanciaMinima = 0.9;

    public bool Pronto => SemVeredito == 0 && Fidelidade.Concordancia >= ConcordanciaMinima && Comportamento.Media >= ConcordanciaMinima;

    /// <summary>Os vereditos em que o juiz e a pessoa discordaram, em alguma coisa.</summary>
    public IEnumerable<VereditoDaCalibracao> Discordancias => Vereditos.Where(v =>
        v.Falha is not null
        || v.Fiel != v.Exemplo.Rotulo.Fiel
        || v.ComportamentoCerto == false
        || PontosDiscordantes(v).Any());

    public static IEnumerable<string> PontosDiscordantes(VereditoDaCalibracao veredito) =>
        veredito.Cobertura is null
            ? []
            : veredito.Exemplo.Rotulo.Pontos
                .Zip(veredito.Exemplo.Rotulo.Cobertos, veredito.Cobertura.Pontos)
                .Where(p => p.Second != p.Third.Contou)
                .Select(p => p.First);
}

/// <summary>Põe o juiz para julgar os exemplos rotulados e conta onde ele concorda com a pessoa.</summary>
public sealed class CalibracaoDoJuiz(Juiz juiz, IReadOnlyList<Trecho> trechos)
{
    /// <exception cref="FalhaDoModelo">A API não respondeu.</exception>
    public async Task<ResultadoDaCalibracao> Calibrar(
        IReadOnlyList<ExemploDoJuiz> exemplos,
        int repeticoes = 1,
        IProgress<VereditoDaCalibracao>? progresso = null,
        CancellationToken cancelamento = default)
    {
        // Confere todos os trechos antes do primeiro pedido: um id errado no fim
        // da lista não pode custar os pedidos do começo.
        var porId = trechos.ToDictionary(t => t.Id, StringComparer.Ordinal);
        var preparados = exemplos.Select(exemplo => (Exemplo: exemplo, Enviados: exemplo.Trechos.Select(id => porId.TryGetValue(id, out var t)
            ? t
            : throw new InvalidOperationException($"O exemplo {exemplo.Id} usa o trecho {id}, que não existe.")).ToList())).ToList();
        var vereditos = new List<VereditoDaCalibracao>();

        foreach (var (exemplo, enviados) in preparados)
        {
            for (var repeticao = 0; repeticao < repeticoes; repeticao++)
            {
                var veredito = await Julgar(exemplo, repeticao, enviados, cancelamento);
                vereditos.Add(veredito);
                progresso?.Report(veredito);
            }
        }

        return Resumir(vereditos);
    }

    public static ResultadoDaCalibracao Resumir(IReadOnlyList<VereditoDaCalibracao> vereditos)
    {
        var julgados = vereditos.Where(v => v.Fiel is not null).ToList();
        var matriz = new MatrizDeConfusao(
            julgados.Count(v => !v.Exemplo.Rotulo.Fiel && v.Fiel == false),
            julgados.Count(v => v.Exemplo.Rotulo.Fiel && v.Fiel == false),
            julgados.Count(v => !v.Exemplo.Rotulo.Fiel && v.Fiel == true),
            julgados.Count(v => v.Exemplo.Rotulo.Fiel && v.Fiel == true));

        var comportamentos = vereditos.Where(v => v.ComportamentoCerto is not null).Select(v => v.ComportamentoCerto == true ? 1.0 : 0).ToList();
        var pontos = vereditos
            .Where(v => v.Cobertura is not null)
            .SelectMany(v => v.Exemplo.Rotulo.Cobertos.Zip(v.Cobertura!.Pontos, (pessoa, juiz) => pessoa == juiz.Contou ? 1.0 : 0))
            .ToList();

        double? consistencia = null;
        var porExemplo = julgados.GroupBy(v => v.Exemplo.Id, StringComparer.Ordinal).Where(g => g.Count() > 1).ToList();
        if (porExemplo.Count > 0)
        {
            consistencia = porExemplo.Count(g => g.Select(v => v.Fiel).Distinct().Count() == 1) / (double)porExemplo.Count;
        }

        decimal? custo = 0m;
        foreach (var veredito in vereditos)
        {
            custo = custo is null || veredito.Gasto.Custo is null ? null : custo + veredito.Gasto.Custo;
        }

        return new ResultadoDaCalibracao(
            vereditos,
            matriz,
            Estatistica.Media(comportamentos),
            Estatistica.Media(pontos),
            consistencia,
            vereditos.Count(v => v.Falha is not null),
            vereditos.Select(v => v.Exemplo).DistinctBy(e => e.Id).Count(e => e.Revisado),
            custo);
    }

    private async Task<VereditoDaCalibracao> Julgar(ExemploDoJuiz exemplo, int repeticao, IReadOnlyList<Trecho> enviados, CancellationToken cancelamento)
    {
        var gasto = GastoDoJuiz.Nenhum;

        try
        {
            var fidelidade = await juiz.JulgarFidelidade(exemplo.Pergunta, enviados, exemplo.Resposta, cancelamento);
            gasto = fidelidade.Gasto;
            var cobertura = await juiz.JulgarCobertura(exemplo.Pergunta, exemplo.Resposta, exemplo.Rotulo.Pontos, cancelamento);

            return new VereditoDaCalibracao(exemplo, repeticao, fidelidade, cobertura, gasto.Juntar(cobertura.Gasto));
        }
        catch (FalhaDoJuiz falha)
        {
            return new VereditoDaCalibracao(exemplo, repeticao, null, null, gasto.Juntar(falha.Gasto), falha.Message);
        }
    }
}
