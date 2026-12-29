using AssistenteDoPorto.Nucleo.Normas;

namespace AssistenteDoPorto.Terminal;

/// <summary>
/// O que a sessão usa para as normas (Parte 3). A sessão não sabe de modelo de
/// embeddings nem de Postgres: quem monta isto é o Program, e o teste monta com
/// o índice em memória.
/// </summary>
/// <param name="Problema">
/// Confere o índice antes do primeiro uso: nulo se está pronto, ou o que fazer
/// ("rode --indexar", "suba o banco"). Uma consulta ao banco, de graça.
/// </param>
internal sealed record NormasDaSessao(
    BuscaNasNormas Busca,
    ConsultaAsNormas Consulta,
    Func<CancellationToken, Task<string?>> Problema);
