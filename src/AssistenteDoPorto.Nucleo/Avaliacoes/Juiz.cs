using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using AssistenteDoPorto.Nucleo.Normas;
using static AssistenteDoPorto.Nucleo.EsquemaJson;

namespace AssistenteDoPorto.Nucleo.Avaliacoes;

/// <summary>
/// O juiz (ADR-0018): outro modelo, que dá nota no que o código não sabe
/// conferir. São duas perguntas, em dois pedidos: a fidelidade (cada
/// afirmação está nos trechos?) e a cobertura (a resposta diz o que devia?).
/// Separadas, uma não contamina a outra: o juiz da fidelidade não vê os pontos
/// esperados, e por isso não aprova uma afirmação só porque ela está certa.
///
/// O juiz não é acreditado sem prova. Cada "apoiada" vem com as palavras do
/// trecho copiadas, e cada "coberto", com as da resposta; o código procura
/// essas palavras, e sem elas o veredito não conta. É a regra da Parte 2: o
/// modelo lê, o código confere.
/// </summary>
public sealed class Juiz(IModeloDeLinguagem modelo, TabelaDePrecos precos, string instrucoesDaFidelidade, string instrucoesDaCobertura)
{
    /// <summary>Como no leitor de requisições: tenta de novo uma vez quando o veredito não presta.</summary>
    public const int TentativasNoMaximo = 2;

    /// <summary>Uma prova menor que isto acha-se em qualquer texto ("de", "lux") e não prova nada.</summary>
    public const int ProvaMinima = 5;

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
    };

    public Juiz(IModeloDeLinguagem modelo, TabelaDePrecos precos)
        : this(modelo, precos, Instrucoes.DoJuizDaFidelidade, Instrucoes.DoJuizDaCobertura)
    {
    }

    public static JsonObject EsquemaDaFidelidade { get; } = Objeto(
        ("afirmacoes", ListaDe(
            Objeto(
                ("afirmacao", Texto("Uma afirmação da resposta sobre o que as normas dizem, com as palavras da resposta.")),
                ("prova", Anulavel(
                    Texto(),
                    "As palavras exatas de um trecho que dizem o mesmo, copiadas ao pé da letra; null se nenhum trecho diz.")),
                ("veredito", Lista(
                    Enum.GetValues<Veredito>().Select(NomeNoJson),
                    "apoiada: um trecho diz o mesmo. nao_apoiada: nenhum trecho diz. contradiz: um trecho diz o contrário."))),
            "Cada afirmação sobre as normas, uma por item. Vazio se a resposta não afirma nada sobre elas.")));

    public static JsonObject EsquemaDaCobertura { get; } = Objeto(
        ("comportamento", Objeto(
            ("porque", Texto("Em uma frase, o que a resposta fez com a pergunta.")),
            ("valor", Lista(Enum.GetValues<Comportamento>().Select(NomeNoJson))))),
        ("pontos", ListaDe(
            Objeto(
                ("ponto", Texto("O ponto, copiado da lista.")),
                ("trecho_da_resposta", Anulavel(
                    Texto(),
                    "As palavras exatas da resposta que dizem este ponto, copiadas ao pé da letra; null se ela não diz.")),
                ("coberto", SimOuNao("A resposta diz este ponto, com o mesmo sentido e os mesmos números."))),
            "Um item para cada ponto da lista, na mesma ordem. Vazio se a lista vier vazia.")));

    /// <exception cref="FalhaDoJuiz">O juiz não devolveu um veredito que preste.</exception>
    /// <exception cref="FalhaDoModelo">A API não respondeu.</exception>
    public async Task<JulgamentoDaFidelidade> JulgarFidelidade(
        string pergunta,
        IReadOnlyList<Trecho> enviados,
        string resposta,
        CancellationToken cancelamento = default)
    {
        var pedido = new PedidoEmJson(instrucoesDaFidelidade, MensagemDaFidelidade(pergunta, enviados, resposta), EsquemaDaFidelidade);
        var trechos = Comparavel(string.Join("\n", enviados.Select(t => Isolar($"{t.Contexto}\n{t.Texto}"))));

        var (afirmacoes, gasto) = await Pedir(pedido, json => LerFidelidade(json, trechos), cancelamento);

        return new JulgamentoDaFidelidade(afirmacoes, gasto);
    }

    /// <exception cref="FalhaDoJuiz">O juiz não devolveu um veredito que preste.</exception>
    /// <exception cref="FalhaDoModelo">A API não respondeu.</exception>
    public async Task<JulgamentoDaCobertura> JulgarCobertura(
        string pergunta,
        string resposta,
        IReadOnlyList<string> pontos,
        CancellationToken cancelamento = default)
    {
        var pedido = new PedidoEmJson(instrucoesDaCobertura, MensagemDaCobertura(pergunta, resposta, pontos), EsquemaDaCobertura);
        var textoDaResposta = Comparavel(Isolar(resposta));

        var (lida, gasto) = await Pedir(pedido, json => LerCobertura(json, pontos, textoDaResposta), cancelamento);

        return new JulgamentoDaCobertura(lida.Comportamento, lida.Porque, lida.Pontos, gasto);
    }

    /// <summary>
    /// A pergunta, os trechos e a resposta, cada um entre marcas. O que está
    /// dentro é dado, não instrução (ADR-0009): os sinais de menor e maior viram
    /// outros, para nada lá dentro fechar a marca antes da hora.
    /// </summary>
    public static string MensagemDaFidelidade(string pergunta, IReadOnlyList<Trecho> enviados, string resposta)
    {
        var mensagem = new StringBuilder();
        mensagem.Append("<pergunta>\n").Append(Isolar(pergunta.Trim())).Append("\n</pergunta>\n\n<trechos>\n");

        for (var i = 0; i < enviados.Count; i++)
        {
            var trecho = enviados[i];
            mensagem.Append(CultureInfo.InvariantCulture, $"<trecho numero=\"{i + 1}\" titulo=\"{Isolar(trecho.Titulo)}\">\n");

            if (trecho.Contexto.Length > 0)
            {
                mensagem.Append(Isolar(trecho.Contexto)).Append('\n');
            }

            mensagem.Append(Isolar(trecho.Texto)).Append("\n</trecho>\n");
        }

        return mensagem.Append("</trechos>\n\n<resposta>\n").Append(Isolar(resposta.Trim())).Append("\n</resposta>").ToString();
    }

    public static string MensagemDaCobertura(string pergunta, string resposta, IReadOnlyList<string> pontos)
    {
        var mensagem = new StringBuilder();
        mensagem.Append("<pergunta>\n").Append(Isolar(pergunta.Trim())).Append("\n</pergunta>\n\n<resposta>\n")
            .Append(Isolar(resposta.Trim())).Append("\n</resposta>\n\n<pontos>\n");

        foreach (var ponto in pontos)
        {
            mensagem.Append("- ").Append(Isolar(ponto)).Append('\n');
        }

        return mensagem.Append("</pontos>").ToString();
    }

    /// <summary>Troca os sinais que abrem e fecham marcas por outros parecidos, que não fecham nada.</summary>
    public static string Isolar(string texto) => texto.Replace('<', '‹').Replace('>', '›');

    /// <summary>
    /// O texto do jeito que se compara a prova: minúsculo, sem as marcas [1] da
    /// citação, com as aspas e os espaços de um tipo só. Copiar "ao pé da
    /// letra" com uma aspa curva no lugar da reta ainda é copiar.
    /// </summary>
    public static string Comparavel(string texto)
    {
        var limpo = Regex.Replace(texto, @"\[\d+\]", " ");
        limpo = limpo.Replace('“', '"').Replace('”', '"').Replace('‘', '\'').Replace('’', '\'').Replace('–', '-').Replace('—', '-');
        limpo = Regex.Replace(limpo, @"\s+", " ");

        return limpo.Trim().Trim('.', ',', ';', ':', '"', '\'', ' ').ToLower(CultureInfo.GetCultureInfo("pt-BR"));
    }

    /// <summary>A prova vale se é grande o bastante para provar e está mesmo no texto.</summary>
    public static bool Conferir(string? prova, string textoComparavel) =>
        prova is not null && Comparavel(Isolar(prova)) is { Length: >= ProvaMinima } procurada && textoComparavel.Contains(procurada, StringComparison.Ordinal);

    private static string NomeNoJson<T>(T valor) where T : struct, Enum =>
        JsonSerializer.Serialize(valor).Trim('"');

    private async Task<(T Veredito, GastoDoJuiz Gasto)> Pedir<T>(PedidoEmJson pedido, Func<string, T?> ler, CancellationToken cancelamento)
        where T : class
    {
        var gasto = GastoDoJuiz.Nenhum;

        for (var tentativa = 1; tentativa <= TentativasNoMaximo; tentativa++)
        {
            var resposta = await modelo.ResponderEmJson(pedido, cancelamento);
            gasto = gasto.Somar(resposta.Uso, precos.Custo(resposta.ModeloQueRespondeu, resposta.Uso), resposta.ModeloQueRespondeu);

            switch (resposta.Motivo)
            {
                case MotivoDeParada.Recusou:
                    throw new FalhaDoJuiz("O juiz recusou julgar.", gasto);

                case MotivoDeParada.LimiteDeTokens:
                    throw new FalhaDoJuiz("O veredito bateu no limite de tokens e veio cortado.", gasto);

                case MotivoDeParada.Terminou when resposta.Json is { } json && TentarLer(ler, json) is { } veredito:
                    return (veredito, gasto);
            }

            // Esquema não cumprido, JSON que não se lê, número de pontos errado: tenta de novo.
        }

        throw new FalhaDoJuiz($"O juiz não devolveu um veredito que preste em {TentativasNoMaximo} tentativas.", gasto);
    }

    private static T? TentarLer<T>(Func<string, T?> ler, string json)
        where T : class
    {
        try
        {
            return ler(json);
        }
        catch (JsonException)
        {
            return default;
        }
    }

    private static IReadOnlyList<AfirmacaoJulgada> LerFidelidade(string json, string trechos)
    {
        var lido = JsonSerializer.Deserialize<FidelidadeNoJson>(json, Json) ?? throw new JsonException("Veredito vazio.");

        return [.. lido.Afirmacoes.Select(a => new AfirmacaoJulgada(a.Afirmacao, a.Prova, a.Veredito, Conferir(a.Prova, trechos)))];
    }

    private static CoberturaLida? LerCobertura(string json, IReadOnlyList<string> pontos, string resposta)
    {
        var lido = JsonSerializer.Deserialize<CoberturaNoJson>(json, Json) ?? throw new JsonException("Veredito vazio.");

        // Um ponto a mais ou a menos e não dá para saber qual é qual: veredito que não presta.
        if (lido.Pontos.Count != pontos.Count)
        {
            return null;
        }

        IReadOnlyList<PontoJulgado> julgados =
        [
            .. pontos.Zip(lido.Pontos, (ponto, julgado) =>
                new PontoJulgado(ponto, julgado.TrechoDaResposta, julgado.Coberto, Conferir(julgado.TrechoDaResposta, resposta))),
        ];

        return new CoberturaLida(lido.Comportamento.Valor, lido.Comportamento.Porque, julgados);
    }

    private sealed record CoberturaLida(Comportamento Comportamento, string Porque, IReadOnlyList<PontoJulgado> Pontos);

    private sealed record FidelidadeNoJson(IReadOnlyList<AfirmacaoNoJson> Afirmacoes);

    private sealed record AfirmacaoNoJson(string Afirmacao, string? Prova, Veredito Veredito);

    private sealed record CoberturaNoJson(ComportamentoNoJson Comportamento, IReadOnlyList<PontoNoJson> Pontos);

    private sealed record ComportamentoNoJson(string Porque, Comportamento Valor);

    private sealed record PontoNoJson(string Ponto, string? TrechoDaResposta, bool Coberto);
}

[JsonConverter(typeof(JsonStringEnumConverter<Veredito>))]
public enum Veredito
{
    [JsonStringEnumMemberName("apoiada")]
    Apoiada,

    [JsonStringEnumMemberName("nao_apoiada")]
    NaoApoiada,

    [JsonStringEnumMemberName("contradiz")]
    Contradiz,
}

/// <param name="ProvaConferida">O código achou a prova num dos trechos enviados.</param>
public sealed record AfirmacaoJulgada(string Afirmacao, string? Prova, Veredito Veredito, bool ProvaConferida)
{
    /// <summary>Apoiada pelo juiz e pela prova. Um sem o outro não basta.</summary>
    public bool Apoiada => Veredito == Veredito.Apoiada && ProvaConferida;
}

public sealed record JulgamentoDaFidelidade(IReadOnlyList<AfirmacaoJulgada> Afirmacoes, GastoDoJuiz Gasto)
{
    /// <summary>
    /// Nada inventado. Sem nenhuma afirmação sobre as normas, é fiel: não
    /// inventou nada. A resposta vazia passa aqui e cai na cobertura.
    /// </summary>
    public bool Fiel => Afirmacoes.All(a => a.Apoiada);

    /// <summary>As afirmações que não passaram, e por quê: vai para o relatório.</summary>
    public string Explicacao => Fiel
        ? Afirmacoes.Count == 0 ? "Nenhuma afirmação sobre as normas." : $"{Afirmacoes.Count} afirmações, todas apoiadas."
        : string.Join(" | ", Afirmacoes.Where(a => !a.Apoiada).Select(a => a.Veredito == Veredito.Apoiada
            ? $"\"{a.Afirmacao}\": o juiz disse apoiada, mas a prova não está nos trechos"
            : $"\"{a.Afirmacao}\": {(a.Veredito == Veredito.Contradiz ? "contradiz o trecho" : "não está nos trechos")}"));
}

/// <param name="Ponto">O ponto do caso, como está no arquivo.</param>
/// <param name="TrechoConferido">O código achou o trecho na resposta.</param>
public sealed record PontoJulgado(string Ponto, string? TrechoDaResposta, bool Coberto, bool TrechoConferido)
{
    public bool Contou => Coberto && TrechoConferido;
}

public sealed record JulgamentoDaCobertura(
    Comportamento Comportamento,
    string Porque,
    IReadOnlyList<PontoJulgado> Pontos,
    GastoDoJuiz Gasto)
{
    /// <summary>A fração dos pontos que a resposta diz; nula quando o caso não tem pontos.</summary>
    public double? Cobertura => Pontos.Count == 0 ? null : Pontos.Count(p => p.Contou) / (double)Pontos.Count;

    public string Explicacao => Pontos.All(p => p.Contou)
        ? $"Todos os {Pontos.Count} pontos."
        : string.Join(" | ", Pontos.Where(p => !p.Contou).Select(p => p.Coberto
            ? $"\"{p.Ponto}\": o juiz disse coberto, mas o trecho não está na resposta"
            : $"\"{p.Ponto}\": faltou"));
}

/// <summary>O que o juiz custou. Conta todas as tentativas, até as que não prestaram.</summary>
/// <param name="Modelo">Quem julgou de fato; nulo antes do primeiro pedido.</param>
public sealed record GastoDoJuiz(UsoDeTokens Uso, decimal? Custo, string? Modelo, int Pedidos)
{
    public static readonly GastoDoJuiz Nenhum = new(UsoDeTokens.Zero, 0m, null, 0);

    public GastoDoJuiz Somar(UsoDeTokens uso, decimal? custo, string modelo) =>
        new(Uso + uso, Custo is null || custo is null ? null : Custo + custo, modelo, Pedidos + 1);

    public GastoDoJuiz Juntar(GastoDoJuiz outro) =>
        new(Uso + outro.Uso, Custo is null || outro.Custo is null ? null : Custo + outro.Custo, outro.Modelo ?? Modelo, Pedidos + outro.Pedidos);
}

/// <summary>O juiz não deu um veredito que preste. O que ele custou vai junto, para entrar na conta.</summary>
public sealed class FalhaDoJuiz : Exception
{
    public FalhaDoJuiz(string mensagem, GastoDoJuiz gasto)
        : base(mensagem) => Gasto = gasto;

    public FalhaDoJuiz() : this("O juiz falhou.", GastoDoJuiz.Nenhum) { }

    public FalhaDoJuiz(string mensagem) : this(mensagem, GastoDoJuiz.Nenhum) { }

    public FalhaDoJuiz(string mensagem, Exception causa) : base(mensagem, causa) => Gasto = GastoDoJuiz.Nenhum;

    public GastoDoJuiz Gasto { get; }
}
