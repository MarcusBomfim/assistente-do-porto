namespace AssistenteDoPorto.Nucleo;

/// <summary>Preço, em dólares, de um milhão de tokens de cada tipo.</summary>
/// <param name="GravacaoNoCache">A gravação no cache que dura 5 minutos, a padrão.</param>
public sealed record PrecoPorMilhao(decimal Entrada, decimal Saida, decimal LeituraDoCache, decimal GravacaoNoCache);

/// <summary>
/// O custo de cada pedido, calculado aqui a partir do uso que a API devolve
/// (ADR-0005). A API não diz quanto custou: diz quantos tokens de cada tipo
/// usou, e o preço de cada tipo é diferente.
/// </summary>
public sealed class TabelaDePrecos
{
    /// <summary>Quando os preços foram conferidos na página oficial. Preço muda: confira antes de confiar.</summary>
    public const string ConferidaEm = "2026-12-22";

    /// <summary>Acima deste tamanho de prompt, o Claude Haiku 5.5 cobra o preço de contexto longo.</summary>
    public const long LimiteDoHaikuCurto = 100_000;

    private readonly Dictionary<string, PrecoPorMilhao> _precos;
    private readonly Dictionary<string, PrecoPorMilhao> _precosDeContextoLongo;

    public TabelaDePrecos(
        IReadOnlyDictionary<string, PrecoPorMilhao> precos,
        IReadOnlyDictionary<string, PrecoPorMilhao>? precosDeContextoLongo = null)
    {
        _precos = new(precos, StringComparer.Ordinal);
        _precosDeContextoLongo = new(precosDeContextoLongo ?? new Dictionary<string, PrecoPorMilhao>(), StringComparer.Ordinal);
    }

    /// <summary>Os preços de https://platform.claude.com/docs/en/about-claude/pricing, em <see cref="ConferidaEm"/>.</summary>
    public static TabelaDePrecos Oficial { get; } = new(
        new Dictionary<string, PrecoPorMilhao>
        {
            ["claude-opus-5-6"] = new(Entrada: 4m, Saida: 20m, LeituraDoCache: 0.20m, GravacaoNoCache: 5m),
            ["claude-opus-5-5"] = new(Entrada: 4m, Saida: 20m, LeituraDoCache: 0.20m, GravacaoNoCache: 5m),
            ["claude-sonnet-5-6"] = new(Entrada: 2m, Saida: 10m, LeituraDoCache: 0.10m, GravacaoNoCache: 2.50m),
            ["claude-haiku-5-5"] = new(Entrada: 0.10m, Saida: 0.50m, LeituraDoCache: 0.01m, GravacaoNoCache: 0.125m),
        },
        new Dictionary<string, PrecoPorMilhao>
        {
            ["claude-haiku-5-5"] = new(Entrada: 0.50m, Saida: 2.50m, LeituraDoCache: 0.05m, GravacaoNoCache: 0.625m),
        });

    /// <summary>O custo em dólares, ou nulo quando o modelo não está na tabela.</summary>
    public decimal? Custo(string modelo, UsoDeTokens uso)
    {
        var preco = uso.EntradaTotal > LimiteDoHaikuCurto && _precosDeContextoLongo.TryGetValue(modelo, out var longo)
            ? longo
            : _precos.GetValueOrDefault(modelo);

        if (preco is null)
        {
            return null;
        }

        const decimal Milhao = 1_000_000m;

        return (uso.Entrada * preco.Entrada
            + uso.Saida * preco.Saida
            + uso.LidosDoCache * preco.LeituraDoCache
            + uso.GravadosNoCache * preco.GravacaoNoCache) / Milhao;
    }
}
