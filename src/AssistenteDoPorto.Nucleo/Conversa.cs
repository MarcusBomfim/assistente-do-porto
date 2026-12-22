namespace AssistenteDoPorto.Nucleo;

/// <summary>
/// O histórico de uma conversa, na ordem em que aconteceu. Quem guarda a
/// conversa é o assistente, não o modelo: cada pedido à API leva tudo isto.
/// </summary>
public sealed class Conversa
{
    private readonly List<Mensagem> _mensagens = [];

    public IReadOnlyList<Mensagem> Mensagens => _mensagens;

    public int Perguntas => _mensagens.Count(m => m is MensagemDoTrabalhador);

    public void Perguntar(string texto)
    {
        if (_mensagens.Count > 0 && _mensagens[^1] is MensagemDoTrabalhador)
        {
            throw new InvalidOperationException("A pergunta anterior ainda não teve resposta.");
        }

        _mensagens.Add(new MensagemDoTrabalhador(texto));
    }

    public void Responder(MensagemDoAssistente resposta)
    {
        if (_mensagens.Count == 0 || _mensagens[^1] is not MensagemDoTrabalhador)
        {
            throw new InvalidOperationException("Só se responde a uma pergunta.");
        }

        _mensagens.Add(resposta);
    }

    /// <summary>
    /// Tira a última pergunta, quando ela ficou sem resposta (o modelo recusou,
    /// a rede caiu, o trabalhador cancelou). Assim a conversa continua válida:
    /// duas perguntas seguidas sem resposta no meio a API não aceita.
    /// </summary>
    public void DesfazerPerguntaSemResposta()
    {
        if (_mensagens.Count > 0 && _mensagens[^1] is MensagemDoTrabalhador)
        {
            _mensagens.RemoveAt(_mensagens.Count - 1);
        }
    }

    public void Recomecar() => _mensagens.Clear();
}
