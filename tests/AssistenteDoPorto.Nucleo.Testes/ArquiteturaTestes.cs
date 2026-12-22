namespace AssistenteDoPorto.Nucleo.Testes;

/// <summary>As regras da arquitetura, conferidas a cada build (ADR-0001 e ADR-0003).</summary>
public sealed class ArquiteturaTestes
{
    [Fact]
    public void O_nucleo_nao_conhece_o_sdk_da_anthropic()
    {
        var referencias = typeof(Assistente).Assembly.GetReferencedAssemblies().Select(a => a.Name);

        Assert.DoesNotContain(referencias, nome => nome!.StartsWith("Anthropic", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void As_instrucoes_do_sistema_vem_do_arquivo_e_nao_mudam_a_cada_pedido()
    {
        var instrucoes = Instrucoes.DoSistema;

        Assert.StartsWith("Você é o Assistente do Porto", instrucoes, StringComparison.Ordinal);
        Assert.Same(instrucoes, Instrucoes.DoSistema);
        // Nada de data ou hora: mudaria o prefixo do pedido e mataria o cache (Parte 8).
        Assert.DoesNotMatch(@"\d{2}/\d{2}/\d{4}|\d{4}-\d{2}-\d{2}", instrucoes);
    }
}
