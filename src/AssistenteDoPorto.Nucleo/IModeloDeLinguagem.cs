using System.Text.Json;

namespace AssistenteDoPorto.Nucleo;

/// <summary>
/// A porta para o modelo de linguagem (ADR-0001). O núcleo só conhece isto; o
/// adaptador do Claude a implementa com o SDK da Anthropic, e os testes, com um
/// modelo de mentira.
/// </summary>
public interface IModeloDeLinguagem
{
    /// <summary>
    /// Responde aos poucos: primeiro os trechos, conforme chegam (streaming), e
    /// por último uma <see cref="RespostaCompleta"/> com o uso de tokens.
    /// </summary>
    /// <exception cref="FalhaDoModelo">A resposta não veio, e por quê.</exception>
    IAsyncEnumerable<EventoDaResposta> Responder(PedidoAoModelo pedido, CancellationToken cancelamento);

    /// <summary>
    /// Responde com um JSON que segue o esquema do pedido (saída estruturada,
    /// ADR-0007). Sem streaming: quem usa precisa do objeto inteiro, e não de
    /// pedaços para mostrar.
    /// </summary>
    /// <exception cref="FalhaDoModelo">A resposta não veio, e por quê.</exception>
    Task<RespostaEmJson> ResponderEmJson(PedidoEmJson pedido, CancellationToken cancelamento);
}

/// <param name="Instrucoes">As instruções do sistema da tarefa, fixas (ADR-0003).</param>
/// <param name="Mensagem">O que muda a cada pedido: os dados de referência e o texto a ler.</param>
/// <param name="Esquema">O esquema JSON que a resposta tem de seguir.</param>
public sealed record PedidoEmJson(string Instrucoes, string Mensagem, System.Text.Json.Nodes.JsonObject Esquema);

/// <param name="Json">O JSON da resposta; nulo quando ela não terminou bem (veja o motivo).</param>
public sealed record RespostaEmJson(string? Json, UsoDeTokens Uso, MotivoDeParada Motivo, string ModeloQueRespondeu);

/// <param name="Instrucoes">As instruções do sistema: quem o assistente é e como responde.</param>
/// <param name="Historico">A conversa inteira, terminando na pergunta nova.</param>
/// <param name="MostrarRaciocinio">Pede um resumo do raciocínio, para estudar como o modelo pensou.</param>
public sealed record PedidoAoModelo(string Instrucoes, IReadOnlyList<Mensagem> Historico, bool MostrarRaciocinio);

public abstract record EventoDaResposta;

/// <summary>Um pedaço do texto da resposta, assim que ele chega.</summary>
public sealed record TrechoDeTexto(string Texto) : EventoDaResposta;

/// <summary>Um pedaço do resumo do raciocínio (só quando pedido).</summary>
public sealed record TrechoDeRaciocinio(string Texto) : EventoDaResposta;

/// <summary>
/// O trecho de texto que acabou de chegar foi tirado destes documentos (Parte 3).
/// Vem logo depois do texto citado, para a marca [1] aparecer no lugar certo.
/// </summary>
/// <param name="Documentos">A posição de cada documento no pedido, a contar de zero.</param>
public sealed record MarcaDeCitacao(IReadOnlyList<int> Documentos) : EventoDaResposta;

/// <param name="Documento">A posição do documento citado no pedido, a contar de zero.</param>
/// <param name="TextoCitado">Os parágrafos citados, como estavam no documento. A API não cobra estes tokens.</param>
public sealed record Citacao(int Documento, string TextoCitado);

/// <summary>O fim da resposta, com tudo o que o modelo devolveu.</summary>
/// <param name="ModeloQueRespondeu">
/// Quem respondeu de fato. Pode ser outro modelo que o pedido, quando o primeiro
/// recusou e a API passou o pedido para o modelo de reserva (ADR-0004).
/// </param>
public sealed record RespostaCompleta(
    string Texto,
    IReadOnlyList<JsonElement> Blocos,
    UsoDeTokens Uso,
    MotivoDeParada Motivo,
    string ModeloQueRespondeu,
    string? ExplicacaoDaRecusa = null) : EventoDaResposta
{
    /// <summary>De onde saiu cada frase da resposta, quando o pedido levou documentos (Parte 3).</summary>
    public IReadOnlyList<Citacao> Citacoes { get; init; } = [];
}

/// <summary>
/// Os tokens que a API cobrou neste pedido. <see cref="Saida"/> inclui os tokens
/// de raciocínio: eles são cobrados como saída, mesmo quando não aparecem.
/// </summary>
public sealed record UsoDeTokens(long Entrada, long Saida, long LidosDoCache = 0, long GravadosNoCache = 0)
{
    public static readonly UsoDeTokens Zero = new(0, 0);

    /// <summary>Tudo o que o modelo leu: a entrada normal mais a que veio do cache ou foi gravada nele.</summary>
    public long EntradaTotal => Entrada + LidosDoCache + GravadosNoCache;

    public static UsoDeTokens operator +(UsoDeTokens a, UsoDeTokens b) =>
        new(a.Entrada + b.Entrada, a.Saida + b.Saida, a.LidosDoCache + b.LidosDoCache, a.GravadosNoCache + b.GravadosNoCache);
}

public enum MotivoDeParada
{
    /// <summary>O modelo terminou o que tinha a dizer.</summary>
    Terminou,

    /// <summary>A resposta bateu no limite de tokens e foi cortada.</summary>
    LimiteDeTokens,

    /// <summary>O modelo recusou responder.</summary>
    Recusou,

    /// <summary>
    /// Pediu-se JSON com esquema e a saída não conseguiu seguir o esquema
    /// (`schema_enforcement_failed`). A resposta é cobrada e deve ser jogada fora.
    /// </summary>
    EsquemaNaoCumprido,

    /// <summary>Um motivo que este assistente ainda não trata.</summary>
    Outro,
}
