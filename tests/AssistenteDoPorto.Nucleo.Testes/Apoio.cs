using System.Runtime.CompilerServices;
using System.Text.Json;

namespace AssistenteDoPorto.Nucleo.Testes;

/// <summary>Um relógio que só anda quando o teste manda.</summary>
internal sealed class RelogioDeTeste : TimeProvider
{
    private long _agora;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp() => _agora;

    public void Avancar(TimeSpan tempo) => _agora += tempo.Ticks;
}

/// <summary>
/// Um modelo de linguagem de mentira: devolve o roteiro que o teste montou e
/// guarda o que recebeu. Pode adiantar o relógio entre um evento e outro.
/// </summary>
internal sealed class ModeloDeMentira(RelogioDeTeste? relogio = null) : IModeloDeLinguagem
{
    private readonly Queue<IReadOnlyList<Passo>> _roteiros = new();

    public List<PedidoAoModelo> Recebidos { get; } = [];

    public ModeloDeMentira Responder(params Passo[] passos)
    {
        _roteiros.Enqueue(passos);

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
        Recebidos.Add(pedido);

        foreach (var passo in _roteiros.Dequeue())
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
