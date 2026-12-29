using System.Net;
using System.Text;
using Anthropic;

namespace AssistenteDoPorto.Claude.Testes;

/// <summary>
/// Faz o papel da API da Anthropic dentro do processo: guarda cada pedido que o
/// SDK manda e responde com uma gravação. Nada sai para a rede e nada é cobrado.
/// </summary>
internal sealed class ApiDeMentira : HttpMessageHandler
{
    private readonly Queue<Func<HttpResponseMessage>> _respostas = new();

    public List<PedidoGravado> Pedidos { get; } = [];

    public ApiDeMentira ResponderComGravacao(string arquivo) => Enfileirar(() =>
        new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "gravacoes", arquivo)),
                Encoding.UTF8,
                "text/event-stream"),
        });

    /// <summary>Uma resposta sem streaming: um JSON só, com a mensagem inteira.</summary>
    public ApiDeMentira ResponderComJson(string arquivo) => Enfileirar(() =>
        new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "gravacoes", arquivo)),
                Encoding.UTF8,
                "application/json"),
        });

    public ApiDeMentira ResponderComErro(HttpStatusCode status, string tipo, string mensagem) => Enfileirar(() =>
        new HttpResponseMessage(status)
        {
            Content = new StringContent(
                $$"""{"type":"error","error":{"type":"{{tipo}}","message":"{{mensagem}}"},"request_id":"req_teste"}""",
                Encoding.UTF8,
                "application/json"),
        });

    public ApiDeMentira FalharNaRede() => Enfileirar(() => throw new HttpRequestException("Sem rede (de teste)."));

    /// <summary>Um cliente do SDK que fala com esta API de mentira, sem novas tentativas.</summary>
    public AnthropicClient Cliente() => new()
    {
        ApiKey = "chave-de-teste-nao-vale",
        HttpClient = new HttpClient(this),
        MaxRetries = 0,
    };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage pedido, CancellationToken cancelamento)
    {
        var corpo = pedido.Content is null ? "" : await pedido.Content.ReadAsStringAsync(cancelamento);
        Pedidos.Add(new PedidoGravado(
            pedido.RequestUri!.AbsolutePath,
            pedido.Headers.TryGetValues("anthropic-beta", out var betas) ? string.Join(",", betas) : "",
            corpo));

        return _respostas.Count > 0
            ? _respostas.Dequeue()()
            : throw new InvalidOperationException("A API de mentira não tem mais respostas gravadas.");
    }

    private ApiDeMentira Enfileirar(Func<HttpResponseMessage> resposta)
    {
        _respostas.Enqueue(resposta);

        return this;
    }
}

internal sealed record PedidoGravado(string Caminho, string Betas, string Corpo);
