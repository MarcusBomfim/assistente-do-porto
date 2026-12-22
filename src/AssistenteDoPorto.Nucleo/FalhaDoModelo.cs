namespace AssistenteDoPorto.Nucleo;

/// <summary>
/// A resposta não veio. O adaptador traduz os erros do SDK para isto, para o
/// núcleo e o terminal não precisarem conhecer as exceções da Anthropic.
/// </summary>
public sealed class FalhaDoModelo : Exception
{
    public FalhaDoModelo(TipoDeFalha tipo, string mensagem, Exception? causa = null)
        : base(mensagem, causa) => Tipo = tipo;

    public FalhaDoModelo() : this(TipoDeFalha.Outra, "A resposta não veio.") { }

    public FalhaDoModelo(string mensagem) : this(TipoDeFalha.Outra, mensagem) { }

    public FalhaDoModelo(string mensagem, Exception causa) : this(TipoDeFalha.Outra, mensagem, causa) { }

    public TipoDeFalha Tipo { get; }
}

public enum TipoDeFalha
{
    /// <summary>401: sem credencial, ou credencial vencida.</summary>
    SemCredencial,

    /// <summary>A organização no Console não tem créditos.</summary>
    SemCredito,

    /// <summary>429: muitos pedidos ou tokens por minuto, mesmo depois das novas tentativas do SDK.</summary>
    LimiteDeUso,

    /// <summary>5xx ou 529: a API está com problema ou sobrecarregada.</summary>
    Indisponivel,

    /// <summary>A rede caiu ou o pedido demorou demais.</summary>
    SemConexao,

    /// <summary>400: o pedido está errado. É erro do código, não do trabalhador.</summary>
    PedidoInvalido,

    Outra,
}
