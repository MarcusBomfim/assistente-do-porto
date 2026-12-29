using System.Runtime.CompilerServices;

namespace AssistenteDoPorto.Nucleo;

/// <summary>
/// O caso de uso da Parte 1: o trabalhador pergunta, o assistente responde.
/// Cuida da conversa (o que entra e o que sai do histórico), mede o tempo e
/// soma o custo. Quem fala com a API é o <see cref="IModeloDeLinguagem"/>.
/// </summary>
public sealed class Assistente(IModeloDeLinguagem modelo, TabelaDePrecos precos, TimeProvider relogio, string instrucoes)
{
    public Conversa Conversa { get; } = new();

    public ResumoDaSessao Sessao { get; private set; } = ResumoDaSessao.Vazio;

    /// <summary>Pede ao modelo um resumo do raciocínio, para ver como ele chegou à resposta.</summary>
    public bool MostrarRaciocinio { get; set; }

    /// <summary>
    /// Faz a pergunta e devolve a resposta aos poucos: os trechos conforme chegam
    /// e, por último, uma <see cref="RespostaMedida"/> com o tempo e o custo.
    /// </summary>
    /// <exception cref="FalhaDoModelo">A resposta não veio; a pergunta sai do histórico.</exception>
    public async IAsyncEnumerable<EventoDaResposta> Perguntar(
        string pergunta,
        [EnumeratorCancellation] CancellationToken cancelamento = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pergunta);

        Conversa.Perguntar(pergunta.Trim());
        var pedido = new PedidoAoModelo(instrucoes, [.. Conversa.Mensagens], MostrarRaciocinio);
        var cronometro = new Cronometro(relogio);
        var ficouNoHistorico = false;

        cronometro.Iniciar();

        try
        {
            await foreach (var evento in modelo.Responder(pedido, cancelamento).WithCancellation(cancelamento))
            {
                switch (evento)
                {
                    case TrechoDeTexto:
                        cronometro.MarcarPrimeiroTexto();
                        yield return evento;
                        break;

                    case TrechoDeRaciocinio:
                        yield return evento;
                        break;

                    case RespostaCompleta resposta:
                        var medicao = cronometro.Parar(resposta.Uso.Saida);
                        var custo = precos.Custo(resposta.ModeloQueRespondeu, resposta.Uso);

                        // Pedido recusado também gasta tokens: a sessão conta mesmo assim.
                        Sessao = Sessao.Somar(resposta.Uso, custo);
                        ficouNoHistorico = GuardarNoHistorico(resposta);

                        yield return new RespostaMedida(resposta, medicao, custo);
                        yield break;
                }
            }

            throw new FalhaDoModelo(TipoDeFalha.Outra, "A resposta terminou sem o fim que o modelo sempre manda.");
        }
        finally
        {
            // Sem resposta (falha, cancelamento, recusa), a pergunta sai do
            // histórico: a próxima pergunta não pode vir logo depois dela.
            if (!ficouNoHistorico)
            {
                Conversa.DesfazerPerguntaSemResposta();
            }
        }
    }

    /// <summary>Começa uma conversa nova. O custo da sessão continua somando.</summary>
    public void Recomecar() => Conversa.Recomecar();

    private bool GuardarNoHistorico(RespostaCompleta resposta)
    {
        var vale = resposta.Motivo switch
        {
            MotivoDeParada.Recusou => false,
            // Cortada no limite e sem nenhum texto: só raciocínio pela metade, que não serve de histórico.
            MotivoDeParada.LimiteDeTokens => resposta.Texto.Length > 0,
            _ => true,
        };

        if (vale)
        {
            Conversa.Responder(new MensagemDoAssistente(resposta.Texto, resposta.Blocos));
        }

        return vale;
    }
}

/// <summary>A resposta, com o tempo que levou e o que custou (nulo se o modelo não está na tabela).</summary>
public sealed record RespostaMedida(RespostaCompleta Resposta, MedicaoDaResposta Medicao, decimal? Custo) : EventoDaResposta;

/// <summary>O total desde que o programa abriu, somando todas as conversas.</summary>
/// <param name="CustoConhecido">Falso se algum pedido veio de um modelo fora da tabela de preços.</param>
public sealed record ResumoDaSessao(int Pedidos, UsoDeTokens Uso, decimal Custo, bool CustoConhecido)
{
    public static readonly ResumoDaSessao Vazio = new(0, UsoDeTokens.Zero, 0m, true);

    public ResumoDaSessao Somar(UsoDeTokens uso, decimal? custo) =>
        new(Pedidos + 1, Uso + uso, Custo + (custo ?? 0m), CustoConhecido && custo is not null);

    public ResumoDaSessao Juntar(ResumoDaSessao outro) =>
        new(Pedidos + outro.Pedidos, Uso + outro.Uso, Custo + outro.Custo, CustoConhecido && outro.CustoConhecido);
}
