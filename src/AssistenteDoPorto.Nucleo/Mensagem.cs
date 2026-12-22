using System.Text.Json;

namespace AssistenteDoPorto.Nucleo;

/// <summary>Uma fala da conversa: do trabalhador ou do assistente.</summary>
public abstract record Mensagem;

/// <summary>O que o trabalhador perguntou.</summary>
public sealed record MensagemDoTrabalhador(string Texto) : Mensagem;

/// <summary>
/// O que o assistente respondeu. <see cref="Texto"/> é o que aparece na tela;
/// <see cref="BlocosOriginais"/> são os blocos exatamente como o modelo os
/// devolveu (o texto, o raciocínio e a sua assinatura). A API não guarda a
/// conversa: a cada pergunta, o histórico inteiro vai de novo, e os blocos de
/// raciocínio precisam voltar sem nenhuma mudança (ADR-0002).
/// </summary>
public sealed record MensagemDoAssistente(string Texto, IReadOnlyList<JsonElement> BlocosOriginais) : Mensagem;
