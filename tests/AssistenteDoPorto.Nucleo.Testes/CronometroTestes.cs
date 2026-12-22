namespace AssistenteDoPorto.Nucleo.Testes;

public sealed class CronometroTestes
{
    [Fact]
    public void Mede_a_espera_ate_a_primeira_palavra_e_o_tempo_total()
    {
        var relogio = new RelogioDeTeste();
        var cronometro = new Cronometro(relogio);

        cronometro.Iniciar();
        relogio.Avancar(TimeSpan.FromSeconds(3));
        cronometro.MarcarPrimeiroTexto();
        relogio.Avancar(TimeSpan.FromSeconds(1));
        cronometro.MarcarPrimeiroTexto();
        relogio.Avancar(TimeSpan.FromSeconds(1));
        var medicao = cronometro.Parar(tokensDeSaida: 250);

        Assert.Equal(TimeSpan.FromSeconds(3), medicao.AtePrimeiroTexto);
        Assert.Equal(TimeSpan.FromSeconds(5), medicao.Total);
        Assert.Equal(50, medicao.TokensPorSegundo);
    }

    [Fact]
    public void Sem_nenhuma_palavra_a_espera_fica_vazia()
    {
        var relogio = new RelogioDeTeste();
        var cronometro = new Cronometro(relogio);

        cronometro.Iniciar();
        relogio.Avancar(TimeSpan.FromSeconds(2));

        Assert.Null(cronometro.Parar(10).AtePrimeiroTexto);
    }
}
