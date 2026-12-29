using Anthropic.Models.Beta.Messages;
using AssistenteDoPorto.Terminal;

namespace AssistenteDoPorto.Terminal.Testes;

public sealed class ArgumentosTestes
{
    [Fact]
    public void Sem_nada_vale_o_padrao()
    {
        var argumentos = Argumentos.Ler([]);

        Assert.Equal("claude-opus-5-6", argumentos.Claude.Modelo);
        Assert.Equal(Effort.Medium, argumentos.Claude.Esforco);
        Assert.False(argumentos.MostrarRaciocinio);
        Assert.Null(argumentos.Pergunta);
    }

    [Fact]
    public void Le_o_modelo_o_esforco_o_raciocinio_e_a_pergunta()
    {
        var argumentos = Argumentos.Ler(["--modelo", "claude-sonnet-5-6", "--esforco", "HIGH", "--raciocinio", "--pergunta", "O que é o OGMO?"]);

        Assert.Equal("claude-sonnet-5-6", argumentos.Claude.Modelo);
        Assert.Equal(Effort.High, argumentos.Claude.Esforco);
        Assert.True(argumentos.MostrarRaciocinio);
        Assert.Equal("O que é o OGMO?", argumentos.Pergunta);
    }

    [Fact]
    public void Le_a_requisicao()
    {
        Assert.Equal("2 ternos amanhã", Argumentos.Ler(["--requisicao", "2 ternos amanhã"]).Requisicao);
    }

    [Fact]
    public void Le_os_comandos_das_normas()
    {
        Assert.Equal("portaló", Argumentos.Ler(["--busca", "portaló"]).Busca);
        Assert.Equal("o vigia tem cadeira?", Argumentos.Ler(["--norma", "o vigia tem cadeira?"]).Norma);
        Assert.True(Argumentos.Ler(["--indexar"]).Indexar);
        Assert.True(Argumentos.Ler(["--medir-busca"]).MedirBusca);
        Assert.False(Argumentos.Ler([]).Indexar);
    }

    [Theory]
    [InlineData("--esforco", "altissimo")]
    [InlineData("--modelo")]
    [InlineData("--temperatura", "0")]
    public void Opcao_errada_explica_o_que_houve(params string[] args)
    {
        Assert.Throws<ArgumentException>(() => Argumentos.Ler(args));
    }
}
