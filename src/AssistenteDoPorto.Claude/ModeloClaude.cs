using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Helpers;
using Anthropic.Models.Beta.Messages;
using AssistenteDoPorto.Nucleo;

namespace AssistenteDoPorto.Claude;

/// <summary>
/// O adaptador do Claude (ADR-0001): implementa a porta do núcleo com o SDK
/// oficial da Anthropic. Tudo o que é da API mora aqui: o formato do pedido, o
/// streaming, o uso de tokens, a recusa e os erros.
/// </summary>
public sealed class ModeloClaude(AnthropicClient cliente, OpcoesDoClaude opcoes) : IModeloDeLinguagem
{
    /// <summary>Liga a reserva no servidor: se o modelo recusar, a API tenta o modelo indicado para aquele caso (ADR-0004).</summary>
    public const string BetaDaReserva = "server-side-fallback-2026-07-01";

    public async IAsyncEnumerable<EventoDaResposta> Responder(
        PedidoAoModelo pedido,
        [EnumeratorCancellation] CancellationToken cancelamento)
    {
        var parametros = MontarPedido(pedido);
        var agregador = new BetaMessageContentAggregator();

        // O C# não deixa um "yield" dentro de um try com catch. Por isso o
        // enumerador é movido à mão: o MoveNextAsync fica no try, e o yield fora.
        var eventos = cliente.Beta.Messages.CreateStreaming(parametros, cancelamento)
            .CollectAsync(agregador)
            .GetAsyncEnumerator(cancelamento);

        // Com documentos no pedido, a resposta vem em vários blocos de texto, e
        // cada bloco que cita alguma coisa traz as citações em "citations_delta".
        // A marca [1] só sai quando o bloco termina, depois do texto citado.
        var citadosNoBloco = new SortedSet<int>();

        try
        {
            while (await Proximo(eventos, cancelamento))
            {
                if (eventos.Current.TryPickContentBlockStop(out _))
                {
                    if (citadosNoBloco.Count > 0)
                    {
                        yield return new MarcaDeCitacao([.. citadosNoBloco]);
                        citadosNoBloco.Clear();
                    }

                    continue;
                }

                if (!eventos.Current.TryPickContentBlockDelta(out var pedaco))
                {
                    continue;
                }

                if (pedaco.Delta.TryPickText(out var texto))
                {
                    yield return new TrechoDeTexto(texto.Text);
                }
                else if (pedaco.Delta.TryPickThinking(out var raciocinio) && raciocinio.Thinking.Length > 0)
                {
                    yield return new TrechoDeRaciocinio(raciocinio.Thinking);
                }
                else if (pedaco.Delta.TryPickCitations(out var citacao)
                    && citacao.Citation.TryPickBetaCitationSearchResultLocation(out var local))
                {
                    citadosNoBloco.Add((int)local.SearchResultIndex);
                }
            }
        }
        finally
        {
            await eventos.DisposeAsync();
        }

        yield return Concluir(agregador.Message());
    }

    public async Task<RespostaEmJson> ResponderEmJson(PedidoEmJson pedido, CancellationToken cancelamento)
    {
        BetaMessage mensagem;

        try
        {
            // Sem streaming: a resposta é curta e só serve inteira. O SDK espera
            // o fim e devolve a mensagem pronta.
            mensagem = await cliente.Beta.Messages.Create(MontarPedidoEmJson(pedido), cancelamento);
        }
        catch (Exception erro) when (Traduzir(erro, cancelamento) is { } falha)
        {
            throw falha;
        }

        var motivo = Motivo(mensagem);

        // O JSON está no último bloco de texto, e só vale se a resposta terminou.
        // Num corte ou numa falha de esquema, o texto pode estar pela metade.
        var json = motivo == MotivoDeParada.Terminou
            ? mensagem.Content.Select(bloco => bloco.TryPickText(out var texto) ? texto.Text : null).LastOrDefault(t => t is not null)
            : null;

        return new RespostaEmJson(json, Uso(mensagem), motivo, mensagem.Model.Raw());
    }

    /// <summary>O pedido de JSON como a API o recebe (ADR-0007).</summary>
    public MessageCreateParams MontarPedidoEmJson(PedidoEmJson pedido) => new()
    {
        Model = opcoes.Modelo,
        MaxTokens = opcoes.MaxTokensDoJson,
        System = pedido.Instrucoes,
        Messages = [new BetaUserMessageParam { Content = pedido.Mensagem }],
        Thinking = new BetaThinkingConfigAdaptive { Display = Display.Omitted },
        OutputConfig = new BetaOutputConfig
        {
            Effort = opcoes.EsforcoDoJson,
            Format = new BetaJsonOutputFormat
            {
                Schema = pedido.Esquema.ToDictionary(
                    campo => campo.Key,
                    campo => JsonSerializer.SerializeToElement(campo.Value)),
            },
        },
        Betas = [BetaDaReserva],
        Fallbacks = new Default(),
    };

    /// <summary>O pedido como a API o recebe. Público para o teste e o estudo poderem olhar.</summary>
    public MessageCreateParams MontarPedido(PedidoAoModelo pedido) => new()
    {
        Model = opcoes.Modelo,
        MaxTokens = opcoes.MaxTokens,
        System = pedido.Instrucoes,
        Messages = [.. pedido.Historico.Select(ParaApi)],
        // O raciocínio adaptativo é o único modo deste modelo: ele decide quanto
        // pensar. O esforço é a alavanca de quanto (ADR-0004).
        Thinking = new BetaThinkingConfigAdaptive
        {
            Display = pedido.MostrarRaciocinio ? Display.Summarized : Display.Omitted,
        },
        OutputConfig = new BetaOutputConfig { Effort = opcoes.Esforco },
        Betas = [BetaDaReserva],
        Fallbacks = new Default(),
    };

    private static BetaMessageParam ParaApi(Mensagem mensagem) => mensagem switch
    {
        MensagemDoTrabalhador { Documentos: { Count: > 0 } documentos } pergunta => new BetaUserMessageParam
        {
            // Os trechos vão como resultados de busca, com a citação ligada em
            // todos (a API recusa misturar ligada e desligada), e a pergunta
            // depois deles (ADR-0015).
            Content = documentos
                .Select(documento => (BetaContentBlockParam)new BetaSearchResultBlockParam
                {
                    Source = documento.Id,
                    Title = documento.Titulo,
                    Content = [.. documento.Paragrafos.Select(paragrafo => new BetaTextBlockParam { Text = paragrafo })],
                    Citations = new BetaCitationsConfigParam { Enabled = true },
                })
                .Append(new BetaTextBlockParam { Text = pergunta.Texto })
                .ToList(),
        },
        MensagemDoTrabalhador pergunta => new BetaUserMessageParam { Content = pergunta.Texto },
        // Os blocos voltam como vieram, inclusive o raciocínio com a assinatura (ADR-0002).
        MensagemDoAssistente resposta => new BetaAssistantMessageParam
        {
            Content = resposta.BlocosOriginais.Select(bloco => new BetaContentBlockParam(bloco)).ToList(),
        },
        _ => throw new ArgumentOutOfRangeException(nameof(mensagem), mensagem.GetType().Name, "Mensagem desconhecida."),
    };

    private static RespostaCompleta Concluir(BetaMessage mensagem)
    {
        var texto = new StringBuilder();
        var citacoes = new List<Citacao>();

        foreach (var bloco in mensagem.Content)
        {
            if (bloco.TryPickText(out var trecho))
            {
                texto.Append(trecho.Text);

                foreach (var citacao in trecho.Citations ?? [])
                {
                    if (citacao.TryPickCitationSearchResultLocation(out var local))
                    {
                        citacoes.Add(new Citacao((int)local.SearchResultIndex, local.CitedText));
                    }
                }
            }
        }

        var motivo = Motivo(mensagem);

        return new RespostaCompleta(
            texto.ToString(),
            [.. mensagem.Content.Select(bloco => bloco.Json)],
            Uso(mensagem),
            motivo,
            mensagem.Model.Raw(),
            motivo == MotivoDeParada.Recusou ? (mensagem.StopDetails is { } detalhes && detalhes.TryPickRefusal(out var recusa) ? recusa.Explanation : null) : null)
        {
            Citacoes = citacoes,
        };
    }

    private static MotivoDeParada Motivo(BetaMessage mensagem) => mensagem.StopReason?.Raw() switch
    {
        "end_turn" => MotivoDeParada.Terminou,
        "max_tokens" => MotivoDeParada.LimiteDeTokens,
        "refusal" => MotivoDeParada.Recusou,
        "schema_enforcement_failed" => MotivoDeParada.EsquemaNaoCumprido,
        _ => MotivoDeParada.Outro,
    };

    private static UsoDeTokens Uso(BetaMessage mensagem) => new(
        mensagem.Usage.InputTokens,
        mensagem.Usage.OutputTokens,
        mensagem.Usage.CacheReadInputTokens ?? 0,
        mensagem.Usage.CacheCreationInputTokens ?? 0);

    /// <summary>Avança o streaming, traduzindo os erros do SDK para <see cref="FalhaDoModelo"/>.</summary>
    private static async Task<bool> Proximo(IAsyncEnumerator<BetaRawMessageStreamEvent> eventos, CancellationToken cancelamento)
    {
        try
        {
            return await eventos.MoveNextAsync();
        }
        catch (Exception erro) when (Traduzir(erro, cancelamento) is { } falha)
        {
            throw falha;
        }
    }

    /// <summary>
    /// Do mais específico ao mais geral: cada tipo de erro pede uma atitude
    /// diferente de quem usa. Os erros 429 e 5xx chegam aqui depois das novas
    /// tentativas que o próprio SDK já fez.
    /// </summary>
    internal static FalhaDoModelo? Traduzir(Exception erro, CancellationToken cancelamento) => erro switch
    {
        OperationCanceledException when cancelamento.IsCancellationRequested => null,
        AnthropicUnauthorizedException => new(
            TipoDeFalha.SemCredencial,
            "Sem credencial para a API. Entre com \"ant auth login\" ou defina ANTHROPIC_API_KEY.",
            erro),
        AnthropicRateLimitException => new(
            TipoDeFalha.LimiteDeUso,
            "O limite de pedidos por minuto foi atingido. Espere um pouco e pergunte de novo.",
            erro),
        AnthropicOverloadedException or AnthropicServiceUnavailableException or Anthropic5xxException => new(
            TipoDeFalha.Indisponivel,
            "A API está com problema ou sobrecarregada agora. Tente de novo em alguns minutos.",
            erro),
        // Um erro no meio do streaming chega com o status 200 (o cabeçalho já
        // tinha saído) e sem nova tentativa do SDK: só o tipo diz o que foi.
        AnthropicSseException sse when TipoDoErro(sse) is "overloaded_error" or "api_error" => new(
            TipoDeFalha.Indisponivel,
            "A API caiu no meio da resposta. Pergunte de novo daqui a pouco.",
            erro),
        AnthropicServiceException servico when servico.ToString().Contains("credit balance", StringComparison.OrdinalIgnoreCase) => new(
            TipoDeFalha.SemCredito,
            "A organização no Claude Console está sem créditos. Compre créditos em Billing, no Console.",
            erro),
        AnthropicBadRequestException => new(
            TipoDeFalha.PedidoInvalido,
            $"A API recusou o formato do pedido: {erro.Message}",
            erro),
        AnthropicIOException or HttpRequestException => new(
            TipoDeFalha.SemConexao,
            "Não deu para falar com a API. Confira a internet.",
            erro),
        // Sem o cancelamento de quem usa, é o tempo limite do SDK que estourou.
        TaskCanceledException => new(
            TipoDeFalha.SemConexao,
            "A API demorou demais para responder.",
            erro),
        AnthropicException => new(TipoDeFalha.Outra, erro.Message, erro),
        _ => null,
    };

    private static string? TipoDoErro(AnthropicServiceException erro) => erro.Type?.Raw();
}

/// <summary>As escolhas de como chamar o modelo (ADR-0004).</summary>
public sealed record OpcoesDoClaude
{
    /// <summary>O modelo padrão. Exige a retenção de dados de 30 dias na organização.</summary>
    public string Modelo { get; init; } = "claude-opus-5-6";

    /// <summary>
    /// O teto de tokens de saída de cada resposta, raciocínio incluído. É só um
    /// teto: cobra-se o que for usado. Baixo demais corta a resposta no meio.
    /// </summary>
    public long MaxTokens { get; init; } = 64_000;

    /// <summary>Quanto o modelo se esforça: mais esforço, mais raciocínio, mais tempo e mais custo.</summary>
    public Effort Esforco { get; init; } = Effort.Medium;

    /// <summary>
    /// O esforço das respostas em JSON. Ler uma requisição é tarefa simples e
    /// repetida: esforço baixo responde mais rápido e mais barato (ADR-0009). A
    /// Parte 4 mede se a qualidade aguenta.
    /// </summary>
    public Effort EsforcoDoJson { get; init; } = Effort.Low;

    /// <summary>
    /// O teto das respostas em JSON. A requisição cabe em poucas centenas de
    /// tokens, mas o raciocínio conta junto, e a saída que não cumpre o esquema
    /// também: folga de sobra, que só é cobrada se usada.
    /// </summary>
    public long MaxTokensDoJson { get; init; } = 16_000;

    /// <summary>
    /// O juiz da avaliação (ADR-0018): outro modelo, mais barato que o avaliado,
    /// que só responde em JSON. Julgar pede mais cuidado que ler uma requisição,
    /// e por isso o esforço é médio. Se a reserva entrar (recusa), a rodada vê o
    /// outro nome e não conta o veredito.
    /// </summary>
    public static OpcoesDoClaude DoJuiz { get; } = new()
    {
        Modelo = "claude-sonnet-5-6",
        EsforcoDoJson = Effort.Medium,
    };
}
