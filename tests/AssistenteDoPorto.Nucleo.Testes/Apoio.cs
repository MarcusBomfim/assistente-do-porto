using System.Runtime.CompilerServices;
using System.Text.Json;

namespace AssistenteDoPorto.Nucleo.Testes;

/// <summary>Um relógio que só anda quando o teste manda.</summary>
internal sealed class RelogioDeTeste : TimeProvider
{
    private long _agora;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    /// <summary>O instante "agora" dos testes: terça-feira, 22/12/2026, 14h05 em Brasília.</summary>
    public static readonly DateTimeOffset Inicio = new(2026, 12, 22, 14, 5, 0, TimeSpan.FromHours(-3));

    public override long GetTimestamp() => _agora;

    public override DateTimeOffset GetUtcNow() => Inicio.ToUniversalTime() + TimeSpan.FromTicks(_agora);

    public void Avancar(TimeSpan tempo) => _agora += tempo.Ticks;
}

/// <summary>
/// Um modelo de linguagem de mentira: devolve o roteiro que o teste montou e
/// guarda o que recebeu. Pode adiantar o relógio entre um evento e outro.
/// Aguenta pedidos ao mesmo tempo (a rodada de avaliação faz vários), mas aí a
/// ordem das respostas é a ordem em que os pedidos chegam.
/// </summary>
internal sealed class ModeloDeMentira(RelogioDeTeste? relogio = null) : IModeloDeLinguagem
{
    private readonly Queue<IReadOnlyList<Passo>> _roteiros = new();
    private readonly Queue<Func<RespostaEmJson>> _respostasEmJson = new();
    private readonly Lock _trava = new();

    public List<PedidoAoModelo> Recebidos { get; } = [];

    public List<PedidoEmJson> RecebidosEmJson { get; } = [];

    public ModeloDeMentira ResponderEmJson(
        string? json,
        MotivoDeParada motivo = MotivoDeParada.Terminou,
        UsoDeTokens? uso = null,
        string modelo = "claude-opus-5-6")
    {
        lock (_trava)
        {
            var resposta = new RespostaEmJson(json, uso ?? new UsoDeTokens(1_500, 400), motivo, modelo);
            _respostasEmJson.Enqueue(() => resposta);
        }

        return this;
    }

    /// <summary>O próximo pedido em JSON falha assim.</summary>
    public ModeloDeMentira FalharEmJson(Exception falha)
    {
        lock (_trava)
        {
            _respostasEmJson.Enqueue(() => throw falha);
        }

        return this;
    }

    public async Task<RespostaEmJson> ResponderEmJson(PedidoEmJson pedido, CancellationToken cancelamento)
    {
        Func<RespostaEmJson> proxima;
        lock (_trava)
        {
            RecebidosEmJson.Add(pedido);
            proxima = _respostasEmJson.Dequeue();
        }

        await Task.Yield();
        cancelamento.ThrowIfCancellationRequested();
        relogio?.Avancar(TimeSpan.FromSeconds(2));

        return proxima();
    }

    public ModeloDeMentira Responder(params Passo[] passos)
    {
        lock (_trava)
        {
            _roteiros.Enqueue(passos);
        }


        return this;
    }

    public ModeloDeMentira ResponderTexto(string texto, UsoDeTokens? uso = null, string modelo = "claude-opus-5-6") =>
        Responder(
            new Passo(new TrechoDeTexto(texto)),
            new Passo(Fim(texto, uso ?? new UsoDeTokens(100, 50), modelo: modelo)));

    public static RespostaCompleta Fim(
        string texto,
        UsoDeTokens uso,
        MotivoDeParada motivo = MotivoDeParada.Terminou,
        string modelo = "claude-opus-5-6") =>
        new(texto, [Bloco(texto)], uso, motivo, modelo);

    public static JsonElement Bloco(string texto) =>
        JsonSerializer.SerializeToElement(new { type = "text", text = texto });

    public async IAsyncEnumerable<EventoDaResposta> Responder(
        PedidoAoModelo pedido,
        [EnumeratorCancellation] CancellationToken cancelamento)
    {
        IReadOnlyList<Passo> roteiro;
        lock (_trava)
        {
            Recebidos.Add(pedido);
            roteiro = _roteiros.Dequeue();
        }

        foreach (var passo in roteiro)
        {
            await Task.Yield();
            cancelamento.ThrowIfCancellationRequested();
            relogio?.Avancar(passo.Antes);

            if (passo.Falha is { } falha)
            {
                throw falha;
            }

            yield return passo.Evento!;
        }
    }
}

internal sealed record Passo(EventoDaResposta? Evento, TimeSpan Antes = default, Exception? Falha = null)
{
    public static Passo Falhar(Exception falha) => new(null, Falha: falha);
}

/// <summary>
/// Embeddings de mentira: cada palavra cai numa posição do vetor (um "saco de
/// palavras"). Textos com palavras em comum ficam próximos, o bastante para
/// testar a busca sem o modelo de 470 MB. Guarda os lotes que recebeu.
/// </summary>
internal sealed class GeradorDeMentira(string nome = "mentira") : AssistenteDoPorto.Nucleo.Normas.IGeradorDeEmbeddings
{
    public string Nome => nome;

    public int Dimensoes => 64;

    public List<int> Lotes { get; } = [];

    public List<string> Perguntas { get; } = [];

    public Task<IReadOnlyList<float[]>> Passagens(IReadOnlyList<string> textos, CancellationToken cancelamento)
    {
        Lotes.Add(textos.Count);
        return Task.FromResult<IReadOnlyList<float[]>>([.. textos.Select(Vetor)]);
    }

    public Task<float[]> Pergunta(string texto, CancellationToken cancelamento)
    {
        Perguntas.Add(texto);
        return Task.FromResult(Vetor(texto));
    }

    public float[] Vetor(string texto)
    {
        var vetor = new float[Dimensoes];
        foreach (var palavra in AssistenteDoPorto.Nucleo.Normas.Palavras.QueContam(texto))
        {
            // Um hash estável entre execuções (o string.GetHashCode muda a cada uma).
            var posicao = palavra.Aggregate(17u, (h, c) => (h * 31) + c) % (uint)Dimensoes;
            vetor[posicao] += 1;
        }

        return vetor;
    }
}
