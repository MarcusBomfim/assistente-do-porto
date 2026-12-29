namespace AssistenteDoPorto.Testes;

/// <summary>
/// Os testes que precisam do modelo de embeddings (470 MB) ou do Postgres. Na
/// máquina de quem estuda, sem eles o teste é pulado e diz o que falta. No CI
/// (CI=true) faltar é erro: um teste pulado em silêncio não testa nada.
/// </summary>
internal static class Recursos
{
    public const string BancoDeTestes = "Host=127.0.0.1;Port=5433;Username=porto;Password=porto-local;Database=normas_testes";

    public static bool NoCi => string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase);

    public static void Exigir(bool disponivel, string falta)
    {
        if (disponivel)
        {
            return;
        }

        if (NoCi)
        {
            Assert.Fail($"{falta} No CI isto é erro: o passo que prepara o teste não rodou.");
        }

        Assert.Skip(falta);
    }

    /// <summary>A pasta do modelo, ou nula se ele não foi baixado.</summary>
    public static string? PastaDoModelo()
    {
        if (Environment.GetEnvironmentVariable("ASSISTENTE_MODELO_EMBEDDINGS") is { Length: > 0 } variavel)
        {
            return File.Exists(Path.Combine(variavel, "model.onnx")) ? variavel : null;
        }

        for (var pasta = new DirectoryInfo(AppContext.BaseDirectory); pasta is not null; pasta = pasta.Parent)
        {
            var candidata = Path.Combine(pasta.FullName, "modelos", "multilingual-e5-small");
            if (File.Exists(Path.Combine(candidata, "model.onnx")))
            {
                return candidata;
            }
        }

        return null;
    }

    public static string ExigirModelo()
    {
        var pasta = PastaDoModelo();
        Exigir(pasta is not null, "O modelo de embeddings não foi baixado (ferramentas/baixar-modelo.ps1).");
        return pasta!;
    }

    public static string ConexaoDeTestes =>
        Environment.GetEnvironmentVariable("ASSISTENTE_BANCO_TESTES") is { Length: > 0 } variavel ? variavel : BancoDeTestes;
}
