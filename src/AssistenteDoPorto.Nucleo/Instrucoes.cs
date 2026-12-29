namespace AssistenteDoPorto.Nucleo;

/// <summary>
/// As instruções do sistema ficam num arquivo .md dentro do assembly, e não numa
/// string no código: são texto para ler e revisar como texto, e mudam mais que o
/// código. Elas não levam data nem nada que mude a cada pedido, para poderem ir
/// para o cache de prompt na Parte 8 (ADR-0003).
/// </summary>
public static class Instrucoes
{
    public static string DoSistema { get; } = Ler("instrucoes-do-sistema.md");

    /// <summary>As instruções do leitor de requisições (Parte 2).</summary>
    public static string DaRequisicao { get; } = Ler("instrucoes-da-requisicao.md");

    /// <summary>As instruções da consulta às normas, com as fontes citadas (Parte 3).</summary>
    public static string DaConsulta { get; } = Ler("instrucoes-da-consulta.md");

    /// <summary>O juiz que confere se cada afirmação está nos trechos (Parte 4).</summary>
    public static string DoJuizDaFidelidade { get; } = Ler("instrucoes-do-juiz-fidelidade.md");

    /// <summary>O juiz que confere o comportamento e os pontos esperados (Parte 4).</summary>
    public static string DoJuizDaCobertura { get; } = Ler("instrucoes-do-juiz-cobertura.md");

    private static string Ler(string nome)
    {
        using var fluxo = typeof(Instrucoes).Assembly.GetManifestResourceStream(nome)
            ?? throw new InvalidOperationException($"O recurso {nome} não está no assembly.");
        using var leitor = new StreamReader(fluxo);

        return leitor.ReadToEnd().Trim();
    }
}
