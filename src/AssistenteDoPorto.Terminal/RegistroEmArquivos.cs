using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using AssistenteDoPorto.Nucleo;
using AssistenteDoPorto.Nucleo.Avaliacoes;

namespace AssistenteDoPorto.Terminal;

/// <summary>
/// O registro da rodada em arquivos (ADR-0021), no formato que as ferramentas de
/// avaliação do Claude Code já leem (o relatório em HTML e o /claude-api
/// hillclimb). Fica em .claude/hillclimb/norma/:
///
///   _state.json                as métricas e quais casos são de ajuste e de conferência
///   baseline/ ou vN/           uma pasta por variante do assistente
///     results.jsonl            um caso com nota por linha
///     errors.jsonl             as tentativas que não deram nota (não são zero)
///     errors-superados.jsonl   falhas de casos que depois ganharam nota: o custo continua contado
///     respostas.jsonl          as respostas já pagas, para julgar de novo sem pagar outra vez
///     traces/caso_repN.json    a conversa inteira de cada caso, para ler no relatório
///
/// Cada linha é gravada assim que fica pronta: se o programa cair no meio, o que
/// foi pago está no disco.
/// </summary>
internal sealed partial class RegistroEmArquivos : IRegistroDaRodada
{
    public const string PastaPadrao = ".claude/hillclimb/norma";

    private static readonly JsonSerializerOptions Linha = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private static readonly JsonSerializerOptions Bonito = new(Linha) { WriteIndented = true };

    /// <summary>As respostas guardadas: o formato é só deste programa.</summary>
    private static readonly JsonSerializerOptions DaResposta = new(JsonSerializerDefaults.Web)
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>
    /// Os casos correm em paralelo e gravam no mesmo arquivo: uma linha de cada
    /// vez. A escrita é síncrona dentro da trava; uma linha é rápida.
    /// </summary>
    private readonly Lock _trava = new();

    public RegistroEmArquivos(string pasta, string variante)
    {
        if (!NomeDeVariante().IsMatch(variante))
        {
            throw new ArgumentException($"A variante \"{variante}\" precisa se chamar baseline, v1, v2...: é o nome que o relatório reconhece.");
        }

        Pasta = pasta;
        Variante = variante;
        PastaDaVariante = Path.Combine(pasta, variante);
    }

    public string Pasta { get; }

    public string Variante { get; }

    public string PastaDaVariante { get; }

    private string Resultados => Path.Combine(PastaDaVariante, "results.jsonl");

    private string Erros => Path.Combine(PastaDaVariante, "errors.jsonl");

    private string ErrosSuperados => Path.Combine(PastaDaVariante, "errors-superados.jsonl");

    private string Respostas => Path.Combine(PastaDaVariante, "respostas.jsonl");

    /// <summary>
    /// O _state.json da pasta: as métricas, na ordem do relatório, e a separação
    /// em ajuste (train) e conferência (test). Sobrescreve: vem sempre do arquivo de casos.
    /// </summary>
    public static void GravarEstado(string pasta, IReadOnlyList<CasoDeAvaliacao> casos)
    {
        Directory.CreateDirectory(pasta);

        var estado = new JsonObject
        {
            ["metrics"] = new JsonArray([.. Metricas.Todas.Select(m => new JsonObject
            {
                ["id"] = m.Id,
                ["label"] = m.Rotulo,
                ["kind"] = m.Fracao ? "float" : "binary",
                ["scale"] = 1,
            })]),
            ["perf_fields"] = new JsonArray(
                Campo("cost_usd", "Custo", "US$"),
                Campo("judge_cost_usd", "Custo do juiz", "US$"),
                Campo("in_tokens", "Entrada", "tokens"),
                Campo("out_tokens", "Saída", "tokens"),
                Campo("latency_s", "Tempo", "s")),
            ["train_ids"] = new JsonArray([.. casos.Where(c => c.Conjunto == Conjunto.Ajuste).Select(c => JsonValue.Create(c.Id))]),
            ["test_ids"] = new JsonArray([.. casos.Where(c => c.Conjunto == Conjunto.Conferencia).Select(c => JsonValue.Create(c.Id))]),
        };

        File.WriteAllText(Path.Combine(pasta, "_state.json"), estado.ToJsonString(Bonito) + "\n");

        static JsonObject Campo(string id, string rotulo, string unidade) => new() { ["id"] = id, ["label"] = rotulo, ["unit"] = unidade };
    }

    /// <summary>As variantes que já têm resultados, em ordem: baseline, v1, v2...</summary>
    public static IReadOnlyList<string> Variantes(string pasta) =>
        Directory.Exists(pasta)
            ? [.. Directory.GetDirectories(pasta)
                .Select(Path.GetFileName)
                .OfType<string>()
                .Where(n => NomeDeVariante().IsMatch(n) && File.Exists(Path.Combine(pasta, n, "results.jsonl")))
                .OrderBy(n => n == "baseline" ? -1 : int.Parse(n[1..], System.Globalization.CultureInfo.InvariantCulture))]
            : [];

    public async Task<IReadOnlySet<(string Caso, int Repeticao)>> JaAvaliados(CancellationToken cancelamento)
    {
        var feitos = new HashSet<(string, int)>();

        foreach (var linha in await LerLinhas(Resultados, cancelamento))
        {
            feitos.Add((linha["prompt_id"]!.GetValue<string>(), linha["rep"]?.GetValue<int>() ?? 0));
        }

        return feitos;
    }

    public async Task<RespostaDoCaso?> RespostaGuardada(string caso, int repeticao, CancellationToken cancelamento)
    {
        if (!File.Exists(Respostas))
        {
            return null;
        }

        RespostaDoCaso? achada = null;
        foreach (var linha in await File.ReadAllLinesAsync(Respostas, cancelamento))
        {
            if (linha.Length > 0 && JsonSerializer.Deserialize<RespostaDoCaso>(linha, DaResposta) is { } resposta
                && resposta.Caso == caso && resposta.Repeticao == repeticao)
            {
                achada = resposta;
            }
        }

        return achada;
    }

    public Task GuardarResposta(RespostaDoCaso resposta, CancellationToken cancelamento) =>
        Acrescentar(Respostas, JsonSerializer.Serialize(resposta, DaResposta), cancelamento);

    public async Task GuardarResultado(ResultadoDoCaso resultado, CancellationToken cancelamento)
    {
        var linha = LinhaDoArquivo(resultado);
        await Acrescentar(Resultados, linha.ToJsonString(Linha), cancelamento);

        var traco = Path.Combine(PastaDaVariante, "traces", $"{resultado.Caso.Id}_rep{resultado.Repeticao}.json");
        Directory.CreateDirectory(Path.GetDirectoryName(traco)!);
        await File.WriteAllTextAsync(traco, Conversa(resultado.Resposta).ToJsonString(Bonito) + "\n", cancelamento);

        Superar(resultado.Caso.Id, resultado.Repeticao);
    }

    public Task GuardarFalha(FalhaDoCaso falha, CancellationToken cancelamento)
    {
        var linha = new JsonObject
        {
            ["prompt_id"] = falha.Caso,
            ["rep"] = falha.Repeticao,
            ["failure_class"] = ClasseNoArquivo(falha.Classe),
            ["error"] = falha.Mensagem,
            ["retries"] = Math.Max(0, falha.Tentativas - 1),
            ["model"] = falha.Modelo,
            ["usage"] = Uso(falha.Uso),
            ["cost_usd"] = falha.Custo,
        };

        return Acrescentar(Erros, linha.ToJsonString(Linha), cancelamento);
    }

    /// <summary>As linhas de resultado de uma variante, para o relatório. Ler não custa nada.</summary>
    public static async Task<IReadOnlyList<LinhaDoResultado>> LerResultados(string pasta, string variante, IReadOnlyList<CasoDeAvaliacao> casos, CancellationToken cancelamento)
    {
        var porId = casos.ToDictionary(c => c.Id, StringComparer.Ordinal);
        var linhas = new List<LinhaDoResultado>();

        foreach (var linha in await LerLinhas(Path.Combine(pasta, variante, "results.jsonl"), cancelamento))
        {
            var id = linha["prompt_id"]!.GetValue<string>();
            var conjunto = linha["meta"]?["conjunto"]?.GetValue<string>() is { } nome
                ? (nome == "conferencia" ? Conjunto.Conferencia : Conjunto.Ajuste)
                : porId.GetValueOrDefault(id)?.Conjunto ?? Conjunto.Ajuste;

            linhas.Add(new LinhaDoResultado(
                id,
                linha["tags"]?.AsArray().Select(t => t!.GetValue<string>()).ToList() ?? [],
                conjunto,
                linha["rep"]?.GetValue<int>() ?? 0,
                linha["status"]?.GetValue<string>() ?? LinhaDoResultado.Ok,
                linha["grade"]?.AsObject().ToDictionary(p => p.Key, p => p.Value!.GetValue<double>()) ?? [],
                linha["explanation"]?.AsObject().ToDictionary(p => p.Key, p => p.Value!.GetValue<string>()) ?? [],
                linha["model"]?.GetValue<string>(),
                linha["judge_model"]?.GetValue<string>(),
                linha["cost_usd"]?.GetValue<decimal>(),
                linha["judge_cost_usd"]?.GetValue<decimal>(),
                linha["latency_s"]?.GetValue<double>() ?? 0));
        }

        return linhas;
    }

    /// <summary>As falhas que ainda não foram superadas, por classe.</summary>
    public static async Task<IReadOnlyDictionary<string, int>> LerFalhas(string pasta, string variante, CancellationToken cancelamento) =>
        (await LerLinhas(Path.Combine(pasta, variante, "errors.jsonl"), cancelamento))
            .GroupBy(l => l["failure_class"]?.GetValue<string>() ?? "error", StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);

    /// <summary>A linha de results.jsonl: os nomes são os do formato, em inglês.</summary>
    public static JsonObject LinhaDoArquivo(ResultadoDoCaso resultado)
    {
        var resposta = resultado.Resposta;
        var juiz = resultado.GastoDoJuiz;

        return new JsonObject
        {
            ["prompt_id"] = resultado.Caso.Id,
            ["rep"] = resultado.Repeticao,
            ["prompt"] = resultado.Caso.Pergunta,
            ["tags"] = new JsonArray([.. resultado.Caso.Etiquetas.Select(e => JsonValue.Create(e))]),
            ["status"] = LinhaDoResultado.NomeDaSituacao(resultado.Situacao),
            ["stop_reason"] = MotivoNaApi(resposta.Motivo),
            ["model"] = resposta.Modelo,
            ["usage"] = Uso(resposta.Uso),
            ["judge_model"] = juiz.Modelo,
            ["judge_usage"] = juiz.Pedidos == 0 ? null : Uso(juiz.Uso),
            ["latency_s"] = resposta.Segundos,
            ["cost_usd"] = resposta.Custo,
            ["judge_cost_usd"] = juiz.Custo,
            ["in_tokens"] = resposta.Uso.EntradaTotal,
            ["out_tokens"] = resposta.Uso.Saida,
            ["grade"] = new JsonObject([.. resultado.Notas.OrderBy(n => n.Key, StringComparer.Ordinal)
                .Select(n => KeyValuePair.Create<string, JsonNode?>(n.Key, n.Value))]),
            ["explanation"] = new JsonObject([.. resultado.Explicacoes.OrderBy(n => n.Key, StringComparer.Ordinal)
                .Select(n => KeyValuePair.Create<string, JsonNode?>(n.Key, n.Value))]),
            ["meta"] = new JsonObject
            {
                ["conjunto"] = resultado.Caso.Conjunto == Conjunto.Conferencia ? "conferencia" : "ajuste",
                ["fontes_citadas"] = new JsonArray([.. resposta.Fontes.Select(f => JsonValue.Create(f.Trecho.Id))]),
                ["trechos_enviados"] = new JsonArray([.. resposta.Enviados.Select(t => JsonValue.Create(t.Id))]),
                ["judge_requests"] = juiz.Pedidos,
            },
        };
    }

    /// <summary>
    /// A conversa, como o relatório mostra: as instruções, a pergunta com os
    /// trechos que foram junto, e a resposta com as marcas [1].
    /// </summary>
    public static JsonArray Conversa(RespostaDoCaso resposta)
    {
        var pergunta = new StringBuilder(resposta.Pergunta).Append("\n\n---\nTrechos enviados:\n");
        for (var i = 0; i < resposta.Enviados.Count; i++)
        {
            var trecho = resposta.Enviados[i];
            pergunta.Append("\n**[").Append(i + 1).Append("] ").Append(trecho.Titulo).Append("**\n").Append(trecho.Texto).Append('\n');
        }

        return
        [
            new JsonObject { ["role"] = "system", ["content"] = resposta.Instrucoes },
            new JsonObject { ["role"] = "user", ["content"] = pergunta.ToString().TrimEnd() },
            new JsonObject { ["role"] = "assistant", ["content"] = resposta.Texto },
        ];
    }

    public static string ClasseNoArquivo(ClasseDaFalha classe) => classe switch
    {
        ClasseDaFalha.TempoEsgotado => "timeout",
        ClasseDaFalha.Juiz => "judge_error",
        ClasseDaFalha.JuizTrocado => "judge_substitution",
        _ => "api_error",
    };

    private static string MotivoNaApi(MotivoDeParada motivo) => motivo switch
    {
        MotivoDeParada.Terminou => "end_turn",
        MotivoDeParada.LimiteDeTokens => "max_tokens",
        MotivoDeParada.Recusou => "refusal",
        MotivoDeParada.EsquemaNaoCumprido => "schema_enforcement_failed",
        _ => "other",
    };

    private static JsonObject Uso(UsoDeTokens uso) => new()
    {
        ["input_tokens"] = uso.Entrada,
        ["output_tokens"] = uso.Saida,
        ["cache_read_input_tokens"] = uso.LidosDoCache,
        ["cache_creation_input_tokens"] = uso.GravadosNoCache,
    };

    private static async Task<List<JsonNode>> LerLinhas(string arquivo, CancellationToken cancelamento)
    {
        if (!File.Exists(arquivo))
        {
            return [];
        }

        var linhas = new List<JsonNode>();
        foreach (var linha in await File.ReadAllLinesAsync(arquivo, cancelamento))
        {
            if (linha.Trim().Length > 0 && JsonNode.Parse(linha) is { } no)
            {
                linhas.Add(no);
            }
        }

        return linhas;
    }

    private Task Acrescentar(string arquivo, string linha, CancellationToken cancelamento)
    {
        cancelamento.ThrowIfCancellationRequested();
        lock (_trava)
        {
            Directory.CreateDirectory(PastaDaVariante);
            File.AppendAllText(arquivo, linha + "\n", new UTF8Encoding(false));
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// O caso ganhou nota: as falhas dele saem de errors.jsonl (o relatório não
    /// avisa mais "sem nota") e vão para errors-superados.jsonl, onde o custo continua.
    /// </summary>
    private void Superar(string caso, int repeticao)
    {
        lock (_trava)
        {
            if (!File.Exists(Erros))
            {
                return;
            }

            var linhas = File.ReadAllLines(Erros);
            var (superadas, ficam) = (new List<string>(), new List<string>());
            foreach (var linha in linhas.Where(l => l.Trim().Length > 0))
            {
                var no = JsonNode.Parse(linha);
                var desteCaso = no?["prompt_id"]?.GetValue<string>() == caso && (no["rep"]?.GetValue<int>() ?? 0) == repeticao;
                (desteCaso ? superadas : ficam).Add(linha);
            }

            if (superadas.Count == 0)
            {
                return;
            }

            File.AppendAllLines(ErrosSuperados, superadas, new UTF8Encoding(false));
            File.WriteAllLines(Erros, ficam, new UTF8Encoding(false));
        }
    }

    [GeneratedRegex("^(baseline|v[0-9]+)$")]
    private static partial Regex NomeDeVariante();
}
