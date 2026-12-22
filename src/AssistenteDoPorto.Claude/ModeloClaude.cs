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

        try
        {
            while (await Proximo(eventos, cancelamento))
            {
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
            }
        }
        finally
        {
            await eventos.DisposeAsync();
        }

        yield return Concluir(agregador.Message());
    }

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

        foreach (var bloco in mensagem.Content)
        {
            if (bloco.TryPickText(out var trecho))
            {
                texto.Append(trecho.Text);
            }
        }

        var uso = mensagem.Usage;
        var motivo = mensagem.StopReason?.Raw() switch
        {
            "end_turn" => MotivoDeParada.Terminou,
            "max_tokens" => MotivoDeParada.LimiteDeTokens,
            "refusal" => MotivoDeParada.Recusou,
            _ => MotivoDeParada.Outro,
        };

        return new RespostaCompleta(
            texto.ToString(),
            [.. mensagem.Content.Select(bloco => bloco.Json)],
            new UsoDeTokens(
                uso.InputTokens,
                uso.OutputTokens,
                uso.CacheReadInputTokens ?? 0,
                uso.CacheCreationInputTokens ?? 0),
            motivo,
            mensagem.Model.Raw(),
            motivo == MotivoDeParada.Recusou ? (mensagem.StopDetails is { } detalhes && detalhes.TryPickRefusal(out var recusa) ? recusa.Explanation : null) : null);
    }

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
}
