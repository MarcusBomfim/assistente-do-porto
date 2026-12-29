using System.Text.Json;
using System.Text.Json.Nodes;
using AssistenteDoPorto.Nucleo;
using AssistenteDoPorto.Nucleo.Avaliacoes;
using AssistenteDoPorto.Nucleo.Normas;

namespace AssistenteDoPorto.Terminal;

/// <summary>
/// Os comandos da Parte 4. Os que custam (avaliar e calibrar o juiz) primeiro
/// mostram o plano e param; só com --confirmar pedem à API (ADR-0021).
/// </summary>
/// <param name="criarJuiz">Monta o modelo do juiz pelo nome. O Program liga no Claude; os testes, na mentira.</param>
internal sealed class AvaliacaoNoTerminal(
    OpcoesDaAvaliacao opcoes,
    string modeloQueResponde,
    Func<string, IModeloDeLinguagem> criarJuiz,
    NormasDaSessao? normas,
    string? problemaDasNormas,
    TextWriter saida,
    TextWriter erros)
{
    public const string ArquivoDaCalibracao = "_calibracao-do-juiz.json";

    public async Task<int> Executar(CancellationToken cancelamento)
    {
        try
        {
            return opcoes.Comando switch
            {
                ComandoDaAvaliacao.Casos => Listar(),
                ComandoDaAvaliacao.Relatorio => await Relatorio(cancelamento),
                ComandoDaAvaliacao.Comparar => await Comparar(cancelamento),
                ComandoDaAvaliacao.CalibrarJuiz => await CalibrarJuiz(cancelamento),
                _ => await Avaliar(cancelamento),
            };
        }
        catch (FalhaDoModelo falha)
        {
            await erros.WriteLineAsync($"A rodada parou: {falha.Message} O que já tinha nota está gravado; rode de novo para continuar de onde parou.");
            return 1;
        }
        catch (OperationCanceledException) when (cancelamento.IsCancellationRequested)
        {
            await erros.WriteLineAsync("Interrompido. O que já tinha nota está gravado; rode de novo para continuar de onde parou.");
            return 130;
        }
        catch (ArgumentException erro)
        {
            await erros.WriteLineAsync(erro.Message);
            return 2;
        }
    }

    private int Listar()
    {
        saida.WriteLine(ApresentacaoDaAvaliacao.Casos(CasoDeAvaliacao.Todos));
        return 0;
    }

    private async Task<int> Avaliar(CancellationToken cancelamento)
    {
        var casos = opcoes.Casos(CasoDeAvaliacao.Todos);
        var registro = new RegistroEmArquivos(opcoes.Pasta, opcoes.Variante);
        var jaAvaliados = await registro.JaAvaliados(cancelamento);
        var jaFeitos = casos.Sum(c => Enumerable.Range(0, opcoes.Repeticoes).Count(r => jaAvaliados.Contains((c.Id, r))));

        if (!opcoes.Confirmar)
        {
            await saida.WriteLineAsync(ApresentacaoDaAvaliacao.Plano(opcoes, casos, jaFeitos, await CustoMedido(cancelamento)));
            return 0;
        }

        if (normas is null)
        {
            await erros.WriteLineAsync(problemaDasNormas);
            return 1;
        }

        if (await normas.Problema(cancelamento) is { } problema)
        {
            await erros.WriteLineAsync(problema);
            return 1;
        }

        RegistroEmArquivos.GravarEstado(opcoes.Pasta, CasoDeAvaliacao.Todos);
        var juiz = new Juiz(criarJuiz(opcoes.ModeloDoJuiz), TabelaDePrecos.Oficial);
        var rodada = new RodadaDeAvaliacao(normas.Consulta, juiz, registro)
        {
            ModeloQueResponde = modeloQueResponde,
            ModeloDoJuiz = opcoes.ModeloDoJuiz,
            Repeticoes = opcoes.Repeticoes,
            Paralelos = opcoes.Paralelos,
        };

        await saida.WriteLineAsync($"Avaliando {casos.Count} casos. Ctrl+C para: o que já tiver nota fica gravado.");
        var progresso = new ProgressoNaSaida(saida);
        var resumo = await rodada.Rodar(casos, progresso, cancelamento);

        await saida.WriteLineAsync();
        await saida.WriteLineAsync(ApresentacaoDaAvaliacao.Resumo(resumo));
        await saida.WriteLineAsync();

        return await RelatorioDe(opcoes.Variante, cancelamento);
    }

    private async Task<int> Relatorio(CancellationToken cancelamento)
    {
        var variantes = RegistroEmArquivos.Variantes(opcoes.Pasta);
        if (variantes.Count == 0)
        {
            await erros.WriteLineAsync($"Nenhuma rodada em {opcoes.Pasta}. Comece com --avaliar (sem --confirmar, mostra o plano).");
            return 1;
        }

        // Pediu uma variante: só ela. Senão, todas, em ordem.
        var escolhidas = opcoes.Variante != "baseline" || variantes.Count == 1 ? [opcoes.Variante] : variantes;
        for (var i = 0; i < escolhidas.Count; i++)
        {
            if (i > 0)
            {
                await saida.WriteLineAsync();
            }

            if (await RelatorioDe(escolhidas[i], cancelamento) != 0)
            {
                return 1;
            }
        }

        await saida.WriteLineAsync();
        await saida.WriteLineAsync("Para ver caso a caso no navegador, com as conversas inteiras:");
        await saida.WriteLineAsync($"  /claude-api hillclimb, ou node build-report-lite.mjs {opcoes.Pasta} (o script vem com a skill claude-api)");

        return 0;
    }

    private async Task<int> RelatorioDe(string variante, CancellationToken cancelamento)
    {
        var linhas = await RegistroEmArquivos.LerResultados(opcoes.Pasta, variante, CasoDeAvaliacao.Todos, cancelamento);
        var falhas = await RegistroEmArquivos.LerFalhas(opcoes.Pasta, variante, cancelamento);

        if (linhas.Count == 0)
        {
            await erros.WriteLineAsync(falhas.Count > 0
                ? $"A variante {variante} só tem falhas ({falhas.Values.Sum()}), nenhuma nota. Veja {Path.Combine(opcoes.Pasta, variante, "errors.jsonl")}."
                : $"A variante {variante} não tem resultados em {opcoes.Pasta}.");
            return 1;
        }

        await saida.WriteLineAsync(ApresentacaoDaAvaliacao.Relatorio(variante, RelatorioDaRodada.Calcular(linhas), falhas));
        return 0;
    }

    private async Task<int> Comparar(CancellationToken cancelamento)
    {
        var (antes, depois) = opcoes.Variantes!.Value;
        var linhasAntes = await RegistroEmArquivos.LerResultados(opcoes.Pasta, antes, CasoDeAvaliacao.Todos, cancelamento);
        var linhasDepois = await RegistroEmArquivos.LerResultados(opcoes.Pasta, depois, CasoDeAvaliacao.Todos, cancelamento);

        foreach (var (nome, linhas) in new[] { (antes, linhasAntes), (depois, linhasDepois) })
        {
            if (linhas.Count == 0)
            {
                await erros.WriteLineAsync($"A variante {nome} não tem resultados em {opcoes.Pasta}.");
                return 1;
            }
        }

        var comparacao = ComparacaoDeRodadas.Comparar(linhasAntes, linhasDepois, opcoes.Conjunto);
        if (comparacao.CasosEmComum == 0)
        {
            await erros.WriteLineAsync("As duas variantes não têm nenhum caso com nota em comum nesse conjunto. Tente --conjunto todos.");
            return 1;
        }

        await saida.WriteLineAsync(ApresentacaoDaAvaliacao.Comparacao(antes, depois, comparacao));
        return 0;
    }

    private async Task<int> CalibrarJuiz(CancellationToken cancelamento)
    {
        var todos = ExemploDoJuiz.Todos;
        var exemplos = opcoes.Limite is { } limite ? todos.Take(limite).ToList() : todos;
        var arquivo = Path.Combine(opcoes.Pasta, ArquivoDaCalibracao);

        if (!opcoes.Confirmar)
        {
            await saida.WriteLineAsync(ApresentacaoDaAvaliacao.PlanoDaCalibracao(exemplos.Count, opcoes.Repeticoes, opcoes.ModeloDoJuiz, CustoDaCalibracaoAnterior(arquivo)));
            return 0;
        }

        var calibracao = new CalibracaoDoJuiz(new Juiz(criarJuiz(opcoes.ModeloDoJuiz), TabelaDePrecos.Oficial), FontesDasNormas.Trechos);
        var progresso = new ProgressoDaCalibracao(saida, exemplos.Count * opcoes.Repeticoes);
        var resultado = await calibracao.Calibrar(exemplos, opcoes.Repeticoes, progresso, cancelamento);

        Directory.CreateDirectory(opcoes.Pasta);
        await File.WriteAllTextAsync(arquivo, Gravacao(resultado).ToJsonString(new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        }) + "\n", cancelamento);

        await saida.WriteLineAsync();
        await saida.WriteLineAsync(ApresentacaoDaAvaliacao.Calibracao(resultado, exemplos.Count));
        await saida.WriteLineAsync($"Os vereditos estão em {arquivo}.");

        return resultado.Pronto ? 0 : 1;
    }

    /// <summary>O custo de um caso, medido na rodada mais recente que tem custo conhecido.</summary>
    private async Task<(decimal PorCaso, int Casos, string Variante)?> CustoMedido(CancellationToken cancelamento)
    {
        foreach (var variante in RegistroEmArquivos.Variantes(opcoes.Pasta).Reverse().Prepend(opcoes.Variante).Distinct())
        {
            var relatorio = RelatorioDaRodada.Calcular(await RegistroEmArquivos.LerResultados(opcoes.Pasta, variante, CasoDeAvaliacao.Todos, cancelamento));
            if (relatorio.CustoPorCaso is { } porCaso)
            {
                return (porCaso, relatorio.ComNota, variante);
            }
        }

        return null;
    }

    private static decimal? CustoDaCalibracaoAnterior(string arquivo)
    {
        if (!File.Exists(arquivo))
        {
            return null;
        }

        var anterior = JsonNode.Parse(File.ReadAllText(arquivo));

        return anterior?["custo_por_veredito_usd"]?.GetValue<decimal>();
    }

    private static JsonObject Gravacao(ResultadoDaCalibracao resultado) => new()
    {
        ["concordancia_fidelidade"] = resultado.Fidelidade.Concordancia,
        ["kappa_fidelidade"] = resultado.Fidelidade.Kappa,
        ["concordancia_comportamento"] = resultado.Comportamento.Media,
        ["concordancia_pontos"] = resultado.Pontos.Media,
        ["sem_veredito"] = resultado.SemVeredito,
        ["pronto"] = resultado.Pronto,
        ["custo_usd"] = resultado.Custo,
        ["custo_por_veredito_usd"] = resultado.Vereditos.Count == 0 || resultado.Custo is null ? null : resultado.Custo / resultado.Vereditos.Count,
        ["vereditos"] = new JsonArray([.. resultado.Vereditos.Select(v => new JsonObject
        {
            ["exemplo"] = v.Exemplo.Id,
            ["rep"] = v.Repeticao,
            ["rotulo_fiel"] = v.Exemplo.Rotulo.Fiel,
            ["juiz_fiel"] = v.Fiel,
            ["juiz_comportamento"] = v.Cobertura?.Comportamento.ToString(),
            ["comportamento_certo"] = v.ComportamentoCerto,
            ["explicacao_fidelidade"] = v.Fidelidade?.Explicacao,
            ["explicacao_cobertura"] = v.Cobertura?.Explicacao,
            ["falha"] = v.Falha,
            ["modelo"] = v.Gasto.Modelo,
        })]),
    };

    /// <summary>Escreve cada caso assim que termina. Os casos correm em paralelo: a escrita é protegida.</summary>
    private sealed class ProgressoNaSaida(TextWriter saida) : IProgress<ProgressoDaRodada>
    {
        private readonly Lock _trava = new();

        public void Report(ProgressoDaRodada valor)
        {
            lock (_trava)
            {
                saida.WriteLine(ApresentacaoDaAvaliacao.Progresso(valor));
            }
        }
    }

    private sealed class ProgressoDaCalibracao(TextWriter saida, int total) : IProgress<VereditoDaCalibracao>
    {
        private int _feitos;

        public void Report(VereditoDaCalibracao valor) =>
            saida.WriteLine($"[{++_feitos}/{total}] {valor.Exemplo.Id}: {(valor.Falha is null ? (valor.Fiel == valor.Exemplo.Rotulo.Fiel && valor.ComportamentoCerto != false ? "concordou" : "discordou") : "sem veredito")}");
    }
}
