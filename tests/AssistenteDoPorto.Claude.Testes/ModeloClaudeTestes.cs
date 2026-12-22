using System.Net;
using System.Text.Json;
using AssistenteDoPorto.Nucleo;

namespace AssistenteDoPorto.Claude.Testes;

public sealed class ModeloClaudeTestes
{
    private static readonly PedidoAoModelo PerguntaSimples = new(
        "Instruções de teste.",
        [new MensagemDoTrabalhador("O que é o OGMO?")],
        MostrarRaciocinio: false);

    private static async Task<List<EventoDaResposta>> Coletar(ModeloClaude modelo, PedidoAoModelo pedido)
    {
        var eventos = new List<EventoDaResposta>();

        await foreach (var evento in modelo.Responder(pedido, TestContext.Current.CancellationToken))
        {
            eventos.Add(evento);
        }

        return eventos;
    }

    [Fact]
    public async Task O_texto_chega_aos_pedacos_e_o_fim_traz_o_uso_e_o_motivo()
    {
        var api = new ApiDeMentira().ResponderComGravacao("resposta-normal.sse");

        var eventos = await Coletar(new ModeloClaude(api.Cliente(), new OpcoesDoClaude()), PerguntaSimples);

        Assert.Equal(
            ["O OGMO é o Órgão Gestor de Mão de Obra. ", "Ele organiza a escala dos avulsos."],
            eventos.OfType<TrechoDeTexto>().Select(t => t.Texto));
        var fim = Assert.IsType<RespostaCompleta>(eventos[^1]);
        Assert.Equal("O OGMO é o Órgão Gestor de Mão de Obra. Ele organiza a escala dos avulsos.", fim.Texto);
        Assert.Equal(new UsoDeTokens(812, 240), fim.Uso);
        Assert.Equal(MotivoDeParada.Terminou, fim.Motivo);
        Assert.Equal("claude-opus-5-6", fim.ModeloQueRespondeu);
    }

    [Fact]
    public async Task O_raciocinio_volta_inteiro_com_a_assinatura_para_ir_de_novo_no_historico()
    {
        var api = new ApiDeMentira().ResponderComGravacao("resposta-normal.sse");

        var fim = (await Coletar(new ModeloClaude(api.Cliente(), new OpcoesDoClaude()), PerguntaSimples))
            .OfType<RespostaCompleta>().Single();

        Assert.Equal(["thinking", "text"], fim.Blocos.Select(b => b.GetProperty("type").GetString()));
        Assert.Equal("assinatura-de-teste-0001", fim.Blocos[0].GetProperty("signature").GetString());
    }

    [Fact]
    public async Task O_pedido_leva_o_modelo_o_esforco_o_raciocinio_adaptativo_e_a_reserva()
    {
        var api = new ApiDeMentira().ResponderComGravacao("resposta-normal.sse");

        await Coletar(new ModeloClaude(api.Cliente(), new OpcoesDoClaude()), PerguntaSimples);

        var pedido = Assert.Single(api.Pedidos);
        Assert.Equal("/v1/messages", pedido.Caminho);
        Assert.Contains(ModeloClaude.BetaDaReserva, pedido.Betas, StringComparison.Ordinal);

        var corpo = JsonDocument.Parse(pedido.Corpo).RootElement;
        Assert.Equal("claude-opus-5-6", corpo.GetProperty("model").GetString());
        Assert.True(corpo.GetProperty("stream").GetBoolean());
        Assert.Equal(64_000, corpo.GetProperty("max_tokens").GetInt64());
        Assert.Equal("Instruções de teste.", corpo.GetProperty("system").GetString());
        Assert.Equal("adaptive", corpo.GetProperty("thinking").GetProperty("type").GetString());
        Assert.Equal("omitted", corpo.GetProperty("thinking").GetProperty("display").GetString());
        Assert.Equal("medium", corpo.GetProperty("output_config").GetProperty("effort").GetString());
        Assert.Equal("default", corpo.GetProperty("fallbacks").GetString());
        // Nada de temperature: nestes modelos ela foi retirada e dá erro 400.
        Assert.False(corpo.TryGetProperty("temperature", out _));
    }

    [Fact]
    public async Task Na_segunda_pergunta_o_historico_vai_inteiro_e_os_blocos_voltam_sem_mudanca()
    {
        var api = new ApiDeMentira()
            .ResponderComGravacao("resposta-normal.sse")
            .ResponderComGravacao("resposta-normal.sse");
        var modelo = new ModeloClaude(api.Cliente(), new OpcoesDoClaude());
        var primeira = (await Coletar(modelo, PerguntaSimples)).OfType<RespostaCompleta>().Single();

        await Coletar(modelo, PerguntaSimples with
        {
            Historico =
            [
                new MensagemDoTrabalhador("O que é o OGMO?"),
                new MensagemDoAssistente(primeira.Texto, primeira.Blocos),
                new MensagemDoTrabalhador("E quem paga o avulso?"),
            ],
        });

        var mensagens = JsonDocument.Parse(api.Pedidos[1].Corpo).RootElement.GetProperty("messages");
        Assert.Equal(["user", "assistant", "user"], mensagens.EnumerateArray().Select(m => m.GetProperty("role").GetString()));
        var blocosReenviados = mensagens[1].GetProperty("content");
        Assert.Equal(primeira.Blocos.Count, blocosReenviados.GetArrayLength());
        for (var i = 0; i < primeira.Blocos.Count; i++)
        {
            Assert.True(JsonElement.DeepEquals(primeira.Blocos[i], blocosReenviados[i]), $"O bloco {i} mudou na volta.");
        }
    }

    [Fact]
    public async Task Com_o_raciocinio_pedido_o_resumo_chega_antes_do_texto()
    {
        var api = new ApiDeMentira().ResponderComGravacao("raciocinio-resumido.sse");

        var eventos = await Coletar(
            new ModeloClaude(api.Cliente(), new OpcoesDoClaude()),
            PerguntaSimples with { MostrarRaciocinio = true });

        Assert.IsType<TrechoDeRaciocinio>(eventos[0]);
        Assert.Equal("A pessoa quer saber o que é o OGMO.", ((TrechoDeRaciocinio)eventos[0]).Texto);
        Assert.IsType<TrechoDeTexto>(eventos[1]);
        var corpo = JsonDocument.Parse(api.Pedidos[0].Corpo).RootElement;
        Assert.Equal("summarized", corpo.GetProperty("thinking").GetProperty("display").GetString());
    }

    [Fact]
    public async Task A_recusa_vem_com_o_motivo_e_a_explicacao()
    {
        var api = new ApiDeMentira().ResponderComGravacao("recusa.sse");

        var fim = (await Coletar(new ModeloClaude(api.Cliente(), new OpcoesDoClaude()), PerguntaSimples))
            .OfType<RespostaCompleta>().Single();

        Assert.Equal(MotivoDeParada.Recusou, fim.Motivo);
        Assert.Equal("Explicação de teste da recusa.", fim.ExplicacaoDaRecusa);
        Assert.Equal("", fim.Texto);
    }

    [Fact]
    public async Task Quando_a_reserva_responde_o_fim_diz_qual_modelo_foi()
    {
        var api = new ApiDeMentira().ResponderComGravacao("modelo-de-reserva.sse");

        var fim = (await Coletar(new ModeloClaude(api.Cliente(), new OpcoesDoClaude()), PerguntaSimples))
            .OfType<RespostaCompleta>().Single();

        Assert.Equal("claude-opus-5-5", fim.ModeloQueRespondeu);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "authentication_error", "invalid x-api-key", TipoDeFalha.SemCredencial)]
    [InlineData(HttpStatusCode.TooManyRequests, "rate_limit_error", "Too many requests", TipoDeFalha.LimiteDeUso)]
    [InlineData((HttpStatusCode)529, "overloaded_error", "Overloaded", TipoDeFalha.Indisponivel)]
    [InlineData(HttpStatusCode.InternalServerError, "api_error", "Internal error", TipoDeFalha.Indisponivel)]
    [InlineData(HttpStatusCode.BadRequest, "invalid_request_error", "Your credit balance is too low to access the Anthropic API.", TipoDeFalha.SemCredito)]
    [InlineData(HttpStatusCode.BadRequest, "invalid_request_error", "max_tokens: field required", TipoDeFalha.PedidoInvalido)]
    public async Task Cada_erro_da_api_vira_uma_falha_que_diz_o_que_fazer(
        HttpStatusCode status,
        string tipo,
        string mensagem,
        TipoDeFalha esperado)
    {
        var api = new ApiDeMentira().ResponderComErro(status, tipo, mensagem);

        var falha = await Assert.ThrowsAsync<FalhaDoModelo>(
            () => Coletar(new ModeloClaude(api.Cliente(), new OpcoesDoClaude()), PerguntaSimples));

        Assert.Equal(esperado, falha.Tipo);
    }

    [Fact]
    public async Task Sem_rede_a_falha_diz_para_conferir_a_internet()
    {
        var api = new ApiDeMentira().FalharNaRede();

        var falha = await Assert.ThrowsAsync<FalhaDoModelo>(
            () => Coletar(new ModeloClaude(api.Cliente(), new OpcoesDoClaude()), PerguntaSimples));

        Assert.Equal(TipoDeFalha.SemConexao, falha.Tipo);
    }

    [Fact]
    public async Task Um_erro_no_meio_do_streaming_vira_falha_depois_do_texto_que_ja_chegou()
    {
        var api = new ApiDeMentira().ResponderComGravacao("erro-no-meio.sse");
        var modelo = new ModeloClaude(api.Cliente(), new OpcoesDoClaude());
        var recebidos = new List<string>();

        var falha = await Assert.ThrowsAsync<FalhaDoModelo>(async () =>
        {
            await foreach (var evento in modelo.Responder(PerguntaSimples, TestContext.Current.CancellationToken))
            {
                if (evento is TrechoDeTexto trecho)
                {
                    recebidos.Add(trecho.Texto);
                }
            }
        });

        Assert.Equal(["Começo da resposta"], recebidos);
        Assert.Equal(TipoDeFalha.Indisponivel, falha.Tipo);
    }
}
