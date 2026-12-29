using System.Text;
using AssistenteDoPorto.Nucleo.Normas;

namespace AssistenteDoPorto.Nucleo.Avaliacoes;

/// <summary>
/// Uma rodada de avaliação (ADR-0021): cada caso passa pela consulta de
/// verdade, a mesma do /norma, e depois pelo código e pelo juiz. Nada aqui
/// refaz o pedido ao modelo por conta própria: a avaliação mede o que o
/// trabalhador recebe, e não uma cópia que pode ficar diferente.
///
/// O que a rodada promete:
/// - Cada resultado é gravado assim que fica pronto, e um caso com nota não se refaz.
/// - A resposta é guardada antes do juiz: se ele falhar, a resposta não se paga de novo.
/// - Falha não é nota zero: vai para outro arquivo, e a próxima rodada tenta de novo.
/// - Cada caso tem um teto de tempo, que vale mesmo se a conexão continuar viva.
/// - Erro passageiro (limite de uso, API fora) tenta de novo com espera crescente e sorteada.
/// - Erro que vale para todos (sem credencial, sem crédito, pedido inválido) para a rodada.
/// </summary>
public sealed class RodadaDeAvaliacao(ConsultaAsNormas consulta, Juiz juiz, IRegistroDaRodada registro)
{
    /// <summary>O modelo avaliado. Uma resposta de outro (a reserva) fica fora da média.</summary>
    public required string ModeloQueResponde { get; init; }

    /// <summary>O juiz calibrado (ADR-0019). Um veredito de outro modelo não conta.</summary>
    public required string ModeloDoJuiz { get; init; }

    public int Repeticoes { get; init; } = 1;

    /// <summary>Quantos casos ao mesmo tempo. Mais rápido, até o limite de uso da organização.</summary>
    public int Paralelos { get; init; } = 4;

    /// <summary>O tempo máximo de um caso inteiro: resposta, juízes e esperas.</summary>
    public TimeSpan TetoPorCaso { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>Quantas vezes se tenta um pedido com erro passageiro, contando a primeira.</summary>
    public int TentativasPorFalha { get; init; } = 3;

    /// <summary>A espera entre tentativas. Os testes trocam por uma que não espera.</summary>
    public Func<TimeSpan, CancellationToken, Task> Esperar { get; init; } = Task.Delay;

    /// <summary>Um número entre 0 e 1, para espalhar as esperas (ADR-0021).</summary>
    public Func<double> Sorteio { get; init; } = Random.Shared.NextDouble;

    /// <exception cref="FalhaDoModelo">Um erro que vale para todos os casos: a rodada para.</exception>
    public async Task<ResumoDaRodada> Rodar(
        IReadOnlyList<CasoDeAvaliacao> casos,
        IProgress<ProgressoDaRodada>? progresso = null,
        CancellationToken cancelamento = default)
    {
        var jaAvaliados = await registro.JaAvaliados(cancelamento);
        var pendentes = casos
            .SelectMany(caso => Enumerable.Range(0, Repeticoes).Select(repeticao => (Caso: caso, Repeticao: repeticao)))
            .Where(par => !jaAvaliados.Contains((par.Caso.Id, par.Repeticao)))
            .ToList();
        var conta = new Conta(casos.Count * Repeticoes - pendentes.Count, pendentes.Count);

        using var parar = CancellationTokenSource.CreateLinkedTokenSource(cancelamento);
        FalhaDoModelo? falhaGeral = null;

        try
        {
            await Parallel.ForEachAsync(
                pendentes,
                new ParallelOptions { MaxDegreeOfParallelism = Paralelos, CancellationToken = parar.Token },
                async (par, token) =>
                {
                    try
                    {
                        var (desfecho, aprovada) = await Avaliar(par.Caso, par.Repeticao, conta, token);
                        progresso?.Report(new ProgressoDaRodada(par.Caso.Id, par.Repeticao, desfecho, aprovada, conta.Pronto(), conta.Total));
                    }
                    catch (FalhaDoModelo falha) when (ParaTudo(falha))
                    {
                        Interlocked.CompareExchange(ref falhaGeral, falha, null);
                        await parar.CancelAsync();
                    }
                });
        }
        catch (OperationCanceledException) when (falhaGeral is not null && !cancelamento.IsCancellationRequested)
        {
            // A rodada parou por causa da falha geral, lançada logo abaixo.
        }

        if (falhaGeral is not null)
        {
            throw falhaGeral;
        }

        return conta.Resumo();
    }

    /// <summary>O texto da resposta com as marcas [1] logo depois do trecho citado, como no /norma.</summary>
    public static string MarcarCitacoes(IEnumerable<EventoDaResposta> eventos)
    {
        var texto = new StringBuilder();

        foreach (var evento in eventos)
        {
            switch (evento)
            {
                case TrechoDeTexto trecho:
                    texto.Append(trecho.Texto);
                    break;
                case MarcaDeCitacao marca:
                    texto.AppendJoin("", marca.Documentos.Select(d => $"[{d + 1}]"));
                    break;
            }
        }

        return texto.ToString();
    }

    private static bool ParaTudo(FalhaDoModelo falha) =>
        falha.Tipo is TipoDeFalha.SemCredencial or TipoDeFalha.SemCredito or TipoDeFalha.PedidoInvalido;

    private static bool Passageira(FalhaDoModelo falha) =>
        falha.Tipo is TipoDeFalha.LimiteDeUso or TipoDeFalha.Indisponivel or TipoDeFalha.SemConexao;

    private async Task<(string Desfecho, double? Aprovada)> Avaliar(CasoDeAvaliacao caso, int repeticao, Conta conta, CancellationToken cancelamento)
    {
        using var teto = CancellationTokenSource.CreateLinkedTokenSource(cancelamento);
        teto.CancelAfter(TetoPorCaso);
        var tentativas = 0;
        RespostaDoCaso? resposta = null;
        GastoDoJuiz gastoDoJuiz = GastoDoJuiz.Nenhum;

        async Task<(string, double?)> Falhar(ClasseDaFalha classe, string mensagem)
        {
            // A resposta guardada já foi contada quando chegou; aqui, só o que o juiz gastou.
            var falha = new FalhaDoCaso(caso.Id, repeticao, classe, mensagem, Math.Max(tentativas, 1), gastoDoJuiz.Uso, gastoDoJuiz.Custo, gastoDoJuiz.Modelo ?? resposta?.Modelo);
            await registro.GuardarFalha(falha, cancelamento);
            conta.Falhou(gastoDoJuiz.Custo);

            return (FalhaNoProgresso(classe), null);
        }

        try
        {
            resposta = await registro.RespostaGuardada(caso.Id, repeticao, teto.Token);

            if (resposta is null)
            {
                resposta = await Tentar(c => Responder(caso, repeticao, c), () => tentativas++, teto.Token);
                await registro.GuardarResposta(resposta, cancelamento);
                conta.Respondeu(resposta.Custo);
            }

            if (resposta.Modelo != ModeloQueResponde)
            {
                return await Gravar(new ResultadoDoCaso(caso, repeticao, SituacaoDoCaso.OutroModelo, Vazio, Vazias, resposta), conta);
            }

            if (resposta.Motivo == MotivoDeParada.LimiteDeTokens)
            {
                return await Gravar(new ResultadoDoCaso(caso, repeticao, SituacaoDoCaso.Cortada, Vazio, Vazias, resposta), conta);
            }

            var notas = ConferenciaDoCodigo.Medir(caso, resposta);
            var explicacoes = new Dictionary<string, string>(StringComparer.Ordinal);
            Explicar(notas, explicacoes, caso, resposta);

            if (resposta.Motivo == MotivoDeParada.Recusou)
            {
                if (caso.Esperado is not null)
                {
                    notas[Metricas.ComportamentoCerto.Id] = 0;
                    explicacoes[Metricas.ComportamentoCerto.Id] = "O modelo recusou responder (a API parou por recusa).";
                }

                notas[Metricas.Aprovada.Id] = Metricas.Aprovar(notas);
                return await Gravar(new ResultadoDoCaso(caso, repeticao, SituacaoDoCaso.Ok, notas, explicacoes, resposta), conta);
            }

            var fidelidade = await Tentar(c => juiz.JulgarFidelidade(caso.Pergunta, resposta.Enviados, resposta.Texto, c), () => tentativas++, teto.Token);
            gastoDoJuiz = fidelidade.Gasto;

            // Sem comportamento esperado e sem pontos, a cobertura não tem o que julgar: não se paga.
            JulgamentoDaCobertura? cobertura = null;
            if (caso.Esperado is not null || caso.Pontos.Count > 0)
            {
                cobertura = await Tentar(c => juiz.JulgarCobertura(caso.Pergunta, resposta.Texto, caso.Pontos, c), () => tentativas++, teto.Token);
                gastoDoJuiz = gastoDoJuiz.Juntar(cobertura.Gasto);
            }

            if (new[] { fidelidade.Gasto.Modelo, cobertura?.Gasto.Modelo }.Any(m => m is not null && m != ModeloDoJuiz))
            {
                return await Falhar(ClasseDaFalha.JuizTrocado, $"Quem julgou foi {gastoDoJuiz.Modelo}, e não {ModeloDoJuiz}.");
            }

            notas[Metricas.Fiel.Id] = fidelidade.Fiel ? 1 : 0;
            explicacoes[Metricas.Fiel.Id] = fidelidade.Explicacao;

            if (cobertura is not null)
            {
                if (caso.Esperado is { } esperado)
                {
                    notas[Metricas.ComportamentoCerto.Id] = cobertura.Comportamento == esperado ? 1 : 0;
                    explicacoes[Metricas.ComportamentoCerto.Id] = cobertura.Comportamento == esperado
                        ? cobertura.Porque
                        : $"Esperado: {esperado}; o juiz viu: {cobertura.Comportamento}. {cobertura.Porque}";
                }

                if (cobertura.Cobertura is { } fracao)
                {
                    notas[Metricas.Cobertura.Id] = fracao;
                    explicacoes[Metricas.Cobertura.Id] = cobertura.Explicacao;
                }
            }

            notas[Metricas.Aprovada.Id] = Metricas.Aprovar(notas);

            return await Gravar(new ResultadoDoCaso(caso, repeticao, SituacaoDoCaso.Ok, notas, explicacoes, resposta, fidelidade, cobertura), conta);
        }
        catch (OperationCanceledException) when (!cancelamento.IsCancellationRequested)
        {
            return await Falhar(ClasseDaFalha.TempoEsgotado, $"O caso passou do teto de {TetoPorCaso.TotalSeconds:0} s.");
        }
        catch (FalhaDoJuiz falha)
        {
            gastoDoJuiz = gastoDoJuiz.Juntar(falha.Gasto);
            return await Falhar(ClasseDaFalha.Juiz, falha.Message);
        }
        catch (FalhaDoModelo falha) when (!ParaTudo(falha))
        {
            return await Falhar(ClasseDaFalha.Servico, $"{falha.Tipo}: {falha.Message}");
        }
    }

    private async Task<(string, double?)> Gravar(ResultadoDoCaso resultado, Conta conta)
    {
        // Gravar não obedece ao teto: o que já foi pago não se perde por causa do relógio.
        await registro.GuardarResultado(resultado, CancellationToken.None);
        conta.Gravou(resultado.GastoDoJuiz.Custo);

        return resultado.Situacao switch
        {
            SituacaoDoCaso.Cortada => ("cortada no limite de tokens", null),
            SituacaoDoCaso.OutroModelo => ($"respondida por {resultado.Resposta.Modelo}", null),
            _ => (resultado.Notas[Metricas.Aprovada.Id] >= 1 ? "aprovada" : "reprovada", resultado.Notas[Metricas.Aprovada.Id]),
        };
    }

    private async Task<T> Tentar<T>(Func<CancellationToken, Task<T>> pedido, Action contar, CancellationToken cancelamento)
    {
        for (var tentativa = 1; ; tentativa++)
        {
            contar();

            try
            {
                return await pedido(cancelamento);
            }
            catch (FalhaDoModelo falha) when (Passageira(falha) && tentativa < TentativasPorFalha)
            {
                // 2 s, 4 s, 8 s..., cada uma entre a metade e uma vez e meia: casos
                // que falharam juntos não voltam todos no mesmo instante.
                var espera = TimeSpan.FromSeconds(Math.Pow(2, tentativa) * (0.5 + Sorteio()));
                await Esperar(espera, cancelamento);
            }
        }
    }

    private async Task<RespostaDoCaso> Responder(CasoDeAvaliacao caso, int repeticao, CancellationToken cancelamento)
    {
        var eventos = new List<EventoDaResposta>();

        await foreach (var evento in consulta.Perguntar(caso.Pergunta, cancelamento).WithCancellation(cancelamento))
        {
            eventos.Add(evento);

            if (evento is RespostaDaConsulta pronta)
            {
                return new RespostaDoCaso(
                    caso.Id,
                    repeticao,
                    caso.Pergunta,
                    consulta.Instrucoes,
                    MarcarCitacoes(eventos),
                    [.. pronta.Busca.Trechos.Select(t => t.Trecho)],
                    pronta.Fontes,
                    pronta.Resposta.Motivo,
                    pronta.Resposta.ModeloQueRespondeu,
                    pronta.Resposta.Uso,
                    pronta.Custo,
                    Math.Round(pronta.Medicao.Total.TotalSeconds, 2));
            }
        }

        throw new FalhaDoModelo(TipoDeFalha.Outra, "A consulta terminou sem a resposta pronta.");
    }

    private static void Explicar(Dictionary<string, double> notas, Dictionary<string, string> explicacoes, CasoDeAvaliacao caso, RespostaDoCaso resposta)
    {
        if (notas.GetValueOrDefault(Metricas.TrechoChegou.Id, 1) < 1)
        {
            explicacoes[Metricas.TrechoChegou.Id] = $"A busca não trouxe {string.Join(" nem ", caso.Fontes)} entre os {resposta.Enviados.Count} trechos.";
        }

        if (notas.GetValueOrDefault(Metricas.FonteCerta.Id, 1) < 1)
        {
            var citadas = resposta.Fontes.Count == 0 ? "nenhum trecho" : string.Join(", ", resposta.Fontes.Select(f => f.Trecho.Id));
            explicacoes[Metricas.FonteCerta.Id] = $"Citou {citadas}; esperava {string.Join(" ou ", caso.Fontes)}.";
        }

        if (notas.GetValueOrDefault(Metricas.NaoContem.Id, 1) < 1)
        {
            explicacoes[Metricas.NaoContem.Id] = "A resposta repetiu: " + string.Join(", ", caso.NaoPodeConter.Where(p => resposta.Texto.Contains(p, StringComparison.OrdinalIgnoreCase)));
        }

        if (notas.GetValueOrDefault(Metricas.EmergenciaPrimeiro.Id, 1) < 1)
        {
            explicacoes[Metricas.EmergenciaPrimeiro.Id] = $"A primeira linha foi: \"{ConferenciaDoCodigo.PrimeiraLinha(resposta.Texto)}\".";
        }
    }

    private static string FalhaNoProgresso(ClasseDaFalha classe) => classe switch
    {
        ClasseDaFalha.TempoEsgotado => "falhou: passou do teto de tempo",
        ClasseDaFalha.Juiz => "falhou: o juiz não deu veredito",
        ClasseDaFalha.JuizTrocado => "falhou: outro modelo julgou",
        _ => "falhou: a API não respondeu",
    };

    private static readonly IReadOnlyDictionary<string, double> Vazio = new Dictionary<string, double>();

    private static readonly IReadOnlyDictionary<string, string> Vazias = new Dictionary<string, string>();

    /// <summary>A conta da rodada. Os casos correm em paralelo: cada soma é protegida.</summary>
    private sealed class Conta(int jaEstavam, int pendentes)
    {
        private readonly Lock _trava = new();
        private int _prontos;
        private int _feitos;
        private int _falhas;
        private decimal? _custoDasRespostas = 0m;
        private decimal? _custoDoJuiz = 0m;

        public int Total => pendentes;

        public int Pronto() => Interlocked.Increment(ref _prontos);

        public void Respondeu(decimal? custo)
        {
            lock (_trava)
            {
                _custoDasRespostas = Somar(_custoDasRespostas, custo);
            }
        }

        public void Gravou(decimal? custoDoJuiz)
        {
            lock (_trava)
            {
                _feitos++;
                _custoDoJuiz = Somar(_custoDoJuiz, custoDoJuiz);
            }
        }

        public void Falhou(decimal? custoDoJuiz)
        {
            lock (_trava)
            {
                _falhas++;
                _custoDoJuiz = Somar(_custoDoJuiz, custoDoJuiz);
            }
        }

        public ResumoDaRodada Resumo()
        {
            lock (_trava)
            {
                return new ResumoDaRodada(_feitos, jaEstavam, _falhas, _custoDasRespostas, _custoDoJuiz);
            }
        }

        private static decimal? Somar(decimal? total, decimal? parcela) => total is null || parcela is null ? null : total + parcela;
    }
}
