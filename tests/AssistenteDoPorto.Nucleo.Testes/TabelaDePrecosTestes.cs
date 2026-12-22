namespace AssistenteDoPorto.Nucleo.Testes;

public sealed class TabelaDePrecosTestes
{
    [Fact]
    public void Um_milhao_de_tokens_de_cada_tipo_custa_o_preco_da_tabela()
    {
        var tabela = TabelaDePrecos.Oficial;

        Assert.Equal(4m, tabela.Custo("claude-opus-5-6", new UsoDeTokens(1_000_000, 0)));
        Assert.Equal(20m, tabela.Custo("claude-opus-5-6", new UsoDeTokens(0, 1_000_000)));
        Assert.Equal(0.20m, tabela.Custo("claude-opus-5-6", new UsoDeTokens(0, 0, LidosDoCache: 1_000_000)));
        Assert.Equal(5m, tabela.Custo("claude-opus-5-6", new UsoDeTokens(0, 0, GravadosNoCache: 1_000_000)));
    }

    [Fact]
    public void Uma_pergunta_tipica_custa_frações_de_centavo_de_dolar()
    {
        // 800 tokens de entrada (instruções + pergunta) e 300 de saída (raciocínio + texto).
        var custo = TabelaDePrecos.Oficial.Custo("claude-opus-5-6", new UsoDeTokens(800, 300));

        Assert.Equal(0.0092m, custo);
    }

    [Fact]
    public void O_haiku_cobra_mais_quando_o_prompt_passa_de_cem_mil_tokens()
    {
        var tabela = TabelaDePrecos.Oficial;

        Assert.Equal(0.01m, tabela.Custo("claude-haiku-5-5", new UsoDeTokens(100_000, 0)));
        // Com o cache contando no tamanho do prompt: 60 mil normais + 50 mil lidos do cache.
        Assert.Equal(0.0325m, tabela.Custo("claude-haiku-5-5", new UsoDeTokens(60_000, 0, LidosDoCache: 50_000)));
    }

    [Fact]
    public void Modelo_fora_da_tabela_tem_custo_desconhecido()
    {
        Assert.Null(TabelaDePrecos.Oficial.Custo("modelo-que-nao-existe", new UsoDeTokens(10, 10)));
    }
}
