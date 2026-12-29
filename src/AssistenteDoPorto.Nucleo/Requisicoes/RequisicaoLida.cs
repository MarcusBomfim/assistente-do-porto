namespace AssistenteDoPorto.Nucleo.Requisicoes;

/// <summary>
/// A requisição depois de conferida. Pode estar incompleta: as pendências dizem o
/// que falta perguntar ao operador. Só sem pendências ela está pronta.
/// </summary>
public sealed record RequisicaoLida(
    Categoria? Categoria,
    Periodo? Periodo,
    string? Navio,
    string? Terminal,
    string? Berco,
    IReadOnlyList<Terno> Ternos,
    IReadOnlyList<Pendencia> Pendencias,
    IReadOnlyList<string> Duvidas)
{
    public bool Pronta => Pendencias.Count == 0;

    /// <summary>As vagas de cada função, somadas em todos os ternos, na ordem em que aparecem.</summary>
    public IReadOnlyList<Vaga> VagasPorFuncao =>
    [
        .. Ternos
            .SelectMany(terno => terno.Vagas)
            .GroupBy(vaga => vaga.Funcao, StringComparer.Ordinal)
            .Select(grupo => new Vaga(grupo.Key, grupo.Sum(vaga => vaga.Quantidade))),
    ];
}

/// <summary>Um terno, numerado na ordem do pedido: o primeiro é o terno 1.</summary>
public sealed record Terno(int Numero, IReadOnlyList<Vaga> Vagas);

public sealed record Vaga(string Funcao, int Quantidade);

/// <summary>O que falta ou não confere, dito como pergunta para o operador.</summary>
/// <param name="Campo">O campo a que se refere: "dia", "ternos", "berco"...</param>
public sealed record Pendencia(string Campo, string Pergunta);
