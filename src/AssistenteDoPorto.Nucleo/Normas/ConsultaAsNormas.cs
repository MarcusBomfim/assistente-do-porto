using System.Runtime.CompilerServices;

namespace AssistenteDoPorto.Nucleo.Normas;

/// <summary>
/// O caso de uso da Parte 3: o trabalhador pergunta sobre as normas, a busca
/// acha os trechos, e o modelo responde com base neles, citando de onde tirou
/// cada frase (RAG: geração aumentada pela recuperação).
///
/// Cada consulta é um pedido só, sem a conversa de antes (ADR-0015). Os
/// trechos de uma pergunta não servem para a outra, e tirá-los do histórico
/// depois seria editar a conversa, que este modelo recusa.
/// </summary>
public sealed class ConsultaAsNormas(
    BuscaNasNormas busca,
    IModeloDeLinguagem modelo,
    TabelaDePrecos precos,
    TimeProvider relogio,
    string instrucoes)
{
    /// <summary>
    /// Quantos trechos vão junto da pergunta. Poucos, e a resposta pode estar no
    /// sétimo; muitos, e o pedido fica caro e o modelo se distrai. A Parte 4 mede.
    /// </summary>
    public int TrechosPorPergunta { get; init; } = 6;

    private readonly Lock _trava = new();
    private ResumoDaSessao _sessao = ResumoDaSessao.Vazio;

    /// <summary>
    /// O que a sessão gastou até agora. A avaliação da Parte 4 faz várias
    /// consultas ao mesmo tempo, e por isso a soma é protegida.
    /// </summary>
    public ResumoDaSessao Sessao
    {
        get
        {
            lock (_trava)
            {
                return _sessao;
            }
        }
    }

    /// <summary>As instruções do sistema que vão em cada consulta (a avaliação as registra junto da resposta).</summary>
    public string Instrucoes => instrucoes;

    /// <summary>
    /// Primeiro a <see cref="BuscaFeita"/>; depois a resposta aos poucos, com
    /// as <see cref="MarcaDeCitacao"/> logo após o texto citado; por último a
    /// <see cref="RespostaDaConsulta"/>, com as fontes citadas, o tempo e o custo.
    /// </summary>
    /// <exception cref="FalhaDoModelo">A resposta não veio.</exception>
    public async IAsyncEnumerable<EventoDaResposta> Perguntar(
        string pergunta,
        [EnumeratorCancellation] CancellationToken cancelamento = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pergunta);

        var achados = await busca.Buscar(pergunta.Trim(), TrechosPorPergunta, ModoDeBusca.Completa, cancelamento);
        yield return new BuscaFeita(achados);

        var documentos = achados.Trechos.Select(t => ParaDocumento(t.Trecho)).ToList();
        var pedido = new PedidoAoModelo(instrucoes, [new MensagemDoTrabalhador(pergunta.Trim(), documentos)], MostrarRaciocinio: false);
        var cronometro = new Cronometro(relogio);

        cronometro.Iniciar();

        await foreach (var evento in modelo.Responder(pedido, cancelamento).WithCancellation(cancelamento))
        {
            switch (evento)
            {
                case TrechoDeTexto:
                    cronometro.MarcarPrimeiroTexto();
                    yield return evento;
                    break;

                case MarcaDeCitacao:
                    yield return evento;
                    break;

                case RespostaCompleta resposta:
                    var medicao = cronometro.Parar(resposta.Uso.Saida);
                    var custo = precos.Custo(resposta.ModeloQueRespondeu, resposta.Uso);
                    lock (_trava)
                    {
                        _sessao = _sessao.Somar(resposta.Uso, custo);
                    }

                    yield return new RespostaDaConsulta(resposta, medicao, custo, achados, FontesCitadas(resposta, achados));
                    yield break;
            }
        }

        throw new FalhaDoModelo(TipoDeFalha.Outra, "A resposta terminou sem o fim que o modelo sempre manda.");
    }

    /// <summary>
    /// O contexto vai como primeiro parágrafo: o modelo precisa saber que o
    /// "§ 2º" é do Art. 40, e a citação que apontar só o contexto ainda diz de
    /// onde veio.
    /// </summary>
    public static DocumentoDeApoio ParaDocumento(Trecho trecho) =>
        new(trecho.Id, trecho.Titulo, [.. (trecho.Contexto.Length > 0 ? [trecho.Contexto] : Array.Empty<string>()), .. trecho.Texto.Split('\n')]);

    /// <summary>
    /// As fontes que a resposta citou, numeradas como os documentos do pedido
    /// (o 1º documento é a fonte [1]). Uma citação que apontasse um documento
    /// que não foi no pedido seria defeito da API; fica de fora, e não derruba a resposta.
    /// </summary>
    private static List<FonteCitada> FontesCitadas(RespostaCompleta resposta, ResultadoDaBusca achados) =>
    [
        .. resposta.Citacoes
            .Where(c => c.Documento >= 0 && c.Documento < achados.Trechos.Count)
            .GroupBy(c => c.Documento)
            .OrderBy(g => g.Key)
            .Select(g => new FonteCitada(g.Key + 1, achados.Trechos[g.Key].Trecho, [.. g.Select(c => c.TextoCitado).Distinct(StringComparer.Ordinal)])),
    ];
}

/// <summary>Os trechos que a busca achou, antes de o modelo começar a responder.</summary>
public sealed record BuscaFeita(ResultadoDaBusca Resultado) : EventoDaResposta;

/// <param name="Numero">O número que aparece na resposta: [1], [2]...</param>
public sealed record FonteCitada(int Numero, Trecho Trecho, IReadOnlyList<string> TextosCitados);

public sealed record RespostaDaConsulta(
    RespostaCompleta Resposta,
    MedicaoDaResposta Medicao,
    decimal? Custo,
    ResultadoDaBusca Busca,
    IReadOnlyList<FonteCitada> Fontes) : EventoDaResposta
{
    /// <summary>
    /// O modelo respondeu sem citar nada. Pode ser certo ("não achei isso nas
    /// normas"), mas também pode ser resposta da cabeça dele: quem lê precisa saber.
    /// </summary>
    public bool SemCitacao => Resposta.Motivo == MotivoDeParada.Terminou && Fontes.Count == 0;
}
