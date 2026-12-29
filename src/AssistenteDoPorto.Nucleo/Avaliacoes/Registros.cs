using AssistenteDoPorto.Nucleo.Normas;

namespace AssistenteDoPorto.Nucleo.Avaliacoes;

/// <summary>
/// Onde a rodada guarda o que fez (ADR-0021). O adaptador grava em arquivos, no
/// formato que o relatório e as ferramentas de avaliação já leem; os testes, na
/// memória.
/// </summary>
public interface IRegistroDaRodada
{
    /// <summary>Os pares (caso, repetição) que já têm nota. A rodada não refaz nenhum.</summary>
    Task<IReadOnlySet<(string Caso, int Repeticao)>> JaAvaliados(CancellationToken cancelamento);

    /// <summary>A resposta já paga de um caso que ainda não tem nota (o juiz falhou da outra vez).</summary>
    Task<RespostaDoCaso?> RespostaGuardada(string caso, int repeticao, CancellationToken cancelamento);

    /// <summary>Guarda a resposta antes de julgar: se o juiz falhar, a resposta não se paga de novo.</summary>
    Task GuardarResposta(RespostaDoCaso resposta, CancellationToken cancelamento);

    Task GuardarResultado(ResultadoDoCaso resultado, CancellationToken cancelamento);

    /// <summary>Uma tentativa que não deu nota. Não ocupa o lugar do caso: a próxima rodada tenta de novo.</summary>
    Task GuardarFalha(FalhaDoCaso falha, CancellationToken cancelamento);
}

/// <summary>A resposta do assistente a um caso, com tudo o que o juiz e o relatório precisam.</summary>
/// <param name="Texto">A resposta com as marcas [1] no lugar das citações, como o trabalhador vê.</param>
/// <param name="Instrucoes">As instruções do sistema que o assistente recebeu (vão para o registro da conversa).</param>
/// <param name="Enviados">Os trechos que foram junto da pergunta, na ordem: o 1º é a fonte [1].</param>
/// <param name="Modelo">Quem respondeu de fato, como a API disse.</param>
/// <param name="Segundos">Quanto a resposta levou, do pedido ao fim.</param>
public sealed record RespostaDoCaso(
    string Caso,
    int Repeticao,
    string Pergunta,
    string Instrucoes,
    string Texto,
    IReadOnlyList<Trecho> Enviados,
    IReadOnlyList<FonteCitada> Fontes,
    MotivoDeParada Motivo,
    string Modelo,
    UsoDeTokens Uso,
    decimal? Custo,
    double Segundos);

public enum SituacaoDoCaso
{
    /// <summary>Tem nota.</summary>
    Ok,

    /// <summary>A resposta bateu no limite de tokens. Conta-se à parte, fora da média: não é resposta errada.</summary>
    Cortada,

    /// <summary>Outro modelo respondeu (a reserva da recusa, ADR-0004). Fora da média: a nota não seria do modelo avaliado.</summary>
    OutroModelo,
}

/// <param name="Notas">Só as que valem para o caso, de 0 a 1. Vazio quando a situação não é <see cref="SituacaoDoCaso.Ok"/>.</param>
/// <param name="Explicacoes">O porquê de cada nota que não foi 1, para quem lê o relatório.</param>
public sealed record ResultadoDoCaso(
    CasoDeAvaliacao Caso,
    int Repeticao,
    SituacaoDoCaso Situacao,
    IReadOnlyDictionary<string, double> Notas,
    IReadOnlyDictionary<string, string> Explicacoes,
    RespostaDoCaso Resposta,
    JulgamentoDaFidelidade? Fidelidade = null,
    JulgamentoDaCobertura? Cobertura = null)
{
    public GastoDoJuiz GastoDoJuiz =>
        (Fidelidade?.Gasto ?? GastoDoJuiz.Nenhum).Juntar(Cobertura?.Gasto ?? GastoDoJuiz.Nenhum);
}

public enum ClasseDaFalha
{
    /// <summary>A API não respondeu, mesmo depois das novas tentativas.</summary>
    Servico,

    /// <summary>O caso passou do teto de tempo.</summary>
    TempoEsgotado,

    /// <summary>O juiz não deu um veredito que preste.</summary>
    Juiz,

    /// <summary>Outro modelo julgou: a nota não seria do juiz calibrado.</summary>
    JuizTrocado,
}

/// <param name="Tentativas">Quantas vezes se tentou, contando a primeira.</param>
/// <param name="Uso">O que foi cobrado mesmo sem nota: a resposta já paga, o juiz que falhou.</param>
public sealed record FalhaDoCaso(
    string Caso,
    int Repeticao,
    ClasseDaFalha Classe,
    string Mensagem,
    int Tentativas,
    UsoDeTokens Uso,
    decimal? Custo,
    string? Modelo);

/// <param name="Feitos">Quantos pares (caso, repetição) ganharam resultado nesta rodada.</param>
/// <param name="JaEstavam">Quantos já tinham nota e foram pulados.</param>
/// <param name="CustoDasRespostas">Só as respostas pagas nesta rodada; nulo se algum modelo não está na tabela.</param>
public sealed record ResumoDaRodada(
    int Feitos,
    int JaEstavam,
    int Falhas,
    decimal? CustoDasRespostas,
    decimal? CustoDoJuiz);

/// <param name="Aprovada">Nula quando o caso não ganhou nota.</param>
public sealed record ProgressoDaRodada(string Caso, int Repeticao, string Desfecho, double? Aprovada, int Prontos, int Total);
