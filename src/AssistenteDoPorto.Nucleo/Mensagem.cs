using System.Text.Json;

namespace AssistenteDoPorto.Nucleo;

/// <summary>Uma fala da conversa: do trabalhador ou do assistente.</summary>
public abstract record Mensagem;

/// <summary>O que o trabalhador perguntou.</summary>
/// <param name="Documentos">
/// Os trechos das normas que a busca achou para esta pergunta (Parte 3). O
/// modelo responde com base neles e diz de qual tirou cada frase (ADR-0015).
/// </param>
public sealed record MensagemDoTrabalhador(string Texto, IReadOnlyList<DocumentoDeApoio>? Documentos = null) : Mensagem;

/// <summary>
/// Um documento que vai junto da pergunta para o modelo citar. Cada parágrafo
/// vai separado: a citação aponta os parágrafos, e assim diz de qual item ou
/// inciso a frase saiu, e não só de qual trecho.
/// </summary>
/// <param name="Id">De onde veio, estável: o id do trecho.</param>
public sealed record DocumentoDeApoio(string Id, string Titulo, IReadOnlyList<string> Paragrafos);

/// <summary>
/// O que o assistente respondeu. <see cref="Texto"/> é o que aparece na tela;
/// <see cref="BlocosOriginais"/> são os blocos exatamente como o modelo os
/// devolveu (o texto, o raciocínio e a sua assinatura). A API não guarda a
/// conversa: a cada pergunta, o histórico inteiro vai de novo, e os blocos de
/// raciocínio precisam voltar sem nenhuma mudança (ADR-0002).
/// </summary>
public sealed record MensagemDoAssistente(string Texto, IReadOnlyList<JsonElement> BlocosOriginais) : Mensagem;
