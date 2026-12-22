namespace AssistenteDoPorto.Nucleo;

/// <summary>
/// Mede o tempo de uma resposta. Dois números importam, e são diferentes: quanto
/// tempo a pessoa espera até ver a primeira palavra, e quanto tempo a resposta
/// leva inteira. Com o streaming, o primeiro é o que a pessoa sente.
/// </summary>
public sealed class Cronometro(TimeProvider relogio)
{
    private long _inicio;
    private long? _primeiroTexto;

    public void Iniciar()
    {
        _inicio = relogio.GetTimestamp();
        _primeiroTexto = null;
    }

    /// <summary>Marca a primeira palavra da resposta. As seguintes não mudam nada.</summary>
    public void MarcarPrimeiroTexto() => _primeiroTexto ??= relogio.GetTimestamp();

    public MedicaoDaResposta Parar(long tokensDeSaida)
    {
        var fim = relogio.GetTimestamp();
        TimeSpan? atePrimeiroTexto = _primeiroTexto is { } primeiro ? relogio.GetElapsedTime(_inicio, primeiro) : null;

        return new MedicaoDaResposta(atePrimeiroTexto, relogio.GetElapsedTime(_inicio, fim), tokensDeSaida);
    }
}

/// <param name="AtePrimeiroTexto">Nulo quando nenhuma palavra chegou (uma recusa, por exemplo).</param>
public sealed record MedicaoDaResposta(TimeSpan? AtePrimeiroTexto, TimeSpan Total, long TokensDeSaida)
{
    /// <summary>
    /// Tokens de saída por segundo, no pedido inteiro. Conta o raciocínio também:
    /// ele é gerado antes do texto, e por isso o primeiro texto demora.
    /// </summary>
    public double? TokensPorSegundo => Total > TimeSpan.Zero ? TokensDeSaida / Total.TotalSeconds : null;
}
