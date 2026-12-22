namespace AssistenteDoPorto.Nucleo.Testes;

public sealed class ConversaTestes
{
    [Fact]
    public void Pergunta_e_resposta_se_alternam()
    {
        var conversa = new Conversa();

        conversa.Perguntar("O que é o OGMO?");
        conversa.Responder(new MensagemDoAssistente("É o órgão gestor.", []));
        conversa.Perguntar("E o sindicato?");

        Assert.Equal(3, conversa.Mensagens.Count);
        Assert.Equal(2, conversa.Perguntas);
    }

    [Fact]
    public void Duas_perguntas_seguidas_nao_entram()
    {
        var conversa = new Conversa();
        conversa.Perguntar("Primeira");

        Assert.Throws<InvalidOperationException>(() => conversa.Perguntar("Segunda"));
    }

    [Fact]
    public void Resposta_sem_pergunta_nao_entra()
    {
        Assert.Throws<InvalidOperationException>(() => new Conversa().Responder(new MensagemDoAssistente("Oi", [])));
    }

    [Fact]
    public void Desfazer_tira_so_a_pergunta_que_ficou_sem_resposta()
    {
        var conversa = new Conversa();
        conversa.Perguntar("Primeira");
        conversa.Responder(new MensagemDoAssistente("Resposta", []));

        conversa.DesfazerPerguntaSemResposta();
        Assert.Equal(2, conversa.Mensagens.Count);

        conversa.Perguntar("Segunda");
        conversa.DesfazerPerguntaSemResposta();
        Assert.Equal(2, conversa.Mensagens.Count);
        Assert.IsType<MensagemDoAssistente>(conversa.Mensagens[^1]);
    }
}
