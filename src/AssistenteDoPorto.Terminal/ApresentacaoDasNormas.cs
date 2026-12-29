using System.Globalization;
using System.Text;
using AssistenteDoPorto.Nucleo;
using AssistenteDoPorto.Nucleo.Normas;

namespace AssistenteDoPorto.Terminal;

/// <summary>Como a busca, as fontes e a medição aparecem no terminal (Parte 3).</summary>
internal static class ApresentacaoDasNormas
{
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>
    /// Os trechos achados, com a posição em cada busca: dá para ver quem achou
    /// o quê, e por que a fusão pôs cada um onde pôs.
    /// </summary>
    public static string Busca(ResultadoDaBusca resultado)
    {
        var texto = new StringBuilder();
        texto.AppendLine(Br, $"[{resultado.Trechos.Count} trechos em {resultado.Tempo.TotalMilliseconds:0} ms. Sem custo: a busca roda nesta máquina.]");

        for (var i = 0; i < resultado.Trechos.Count; i++)
        {
            var achado = resultado.Trechos[i];
            texto.AppendLine();
            texto.AppendLine(Br, $"{i + 1}. {achado.Trecho.Titulo} ({Origem(achado)})");
            texto.AppendLine(Br, $"   {Fragmentador.Resumir(achado.Trecho.Texto.ReplaceLineEndings(" "), 240)}");
        }

        return texto.ToString().TrimEnd();
    }

    /// <summary>Uma linha com os trechos que vão para o modelo, numerados como ele vai citar.</summary>
    public static string TrechosEnviados(ResultadoDaBusca resultado) =>
        string.Format(
            Br,
            "[Busca: {0} trechos em {1:0} ms. {2}]",
            resultado.Trechos.Count,
            resultado.Tempo.TotalMilliseconds,
            string.Join("; ", resultado.Trechos.Select((t, i) => $"[{i + 1}] {t.Trecho.Titulo}")));

    /// <summary>A API conta os documentos a partir de zero; o trabalhador lê [1] para o primeiro.</summary>
    public static string Marca(MarcaDeCitacao marca) => string.Concat(marca.Documentos.Select(d => $"[{d + 1}]"));

    public static string Fontes(RespostaDaConsulta resposta)
    {
        var texto = new StringBuilder();

        if (resposta.SemCitacao)
        {
            texto.AppendLine("Atenção: a resposta não citou nenhum trecho das normas. Se ela diz alguma regra, essa regra não veio da Lei 12.815 nem da NR-29 que estão no índice.");
            return texto.ToString().TrimEnd();
        }

        if (resposta.Fontes.Count == 0)
        {
            return "";
        }

        texto.AppendLine("Fontes citadas:");
        foreach (var fonte in resposta.Fontes)
        {
            texto.AppendLine(Br, $"[{fonte.Numero}] {fonte.Trecho.Titulo}");
            foreach (var citado in fonte.TextosCitados)
            {
                texto.AppendLine(Br, $"    \"{Fragmentador.Resumir(citado.Trim().ReplaceLineEndings(" "), 200)}\"");
            }
        }

        texto.Append("Confira no texto oficial antes de decidir: o texto copiado pode estar desatualizado.");
        return texto.ToString();
    }

    public static string Medicao(IReadOnlyList<MedicaoDaBusca> medicoes, int enviados)
    {
        var texto = new StringBuilder();
        var perguntas = medicoes.Count > 0 ? medicoes[0].Resultados.Count : 0;

        texto.AppendLine(Br, $"A busca com {perguntas} perguntas de referência. Em cada uma, a posição do primeiro trecho certo; vão {enviados} para o modelo.");
        texto.AppendLine();
        texto.AppendLine(Br, $"modo        em 1º   até 3º   até {enviados}º   MRR    posições");

        foreach (var medicao in medicoes)
        {
            var posicoes = string.Join(' ', medicao.Resultados.Select(r => r.Posicao?.ToString(Br) ?? "-"));
            texto.AppendLine(Br, $"{Nome(medicao.Modo),-10} {medicao.AcertosAte(1),6:P0} {medicao.AcertosAte(3),8:P0} {medicao.AcertosAte(enviados),8:P0}   {medicao.PosicaoReciprocaMedia:0.00}   {posicoes}");
        }

        if (medicoes.FirstOrDefault(m => m.Modo == ModoDeBusca.Completa) is { } completa
            && completa.Resultados.Where(r => r.Posicao is null || r.Posicao > enviados).ToList() is { Count: > 0 } perdidas)
        {
            texto.AppendLine();
            texto.AppendLine(Br, $"A busca completa não pôs o trecho certo entre os {enviados} primeiros em:");
            foreach (var perdida in perdidas)
            {
                texto.AppendLine(Br, $"  \"{perdida.Pergunta.Pergunta}\" (esperado {string.Join(" ou ", perdida.Pergunta.Esperados)}; veio {(perdida.Posicao is { } p ? $"em {p}º" : "depois do 12º")})");
            }
        }

        texto.AppendLine();
        texto.Append("MRR: a média de 1/posição. 1,00 é o certo sempre em primeiro.");
        return texto.ToString();
    }

    public static string Nome(ModoDeBusca modo) => modo switch
    {
        ModoDeBusca.Completa => "completa",
        ModoDeBusca.Hibrida => "híbrida",
        ModoDeBusca.Sentido => "sentido",
        ModoDeBusca.Palavras => "palavras",
        _ => modo.ToString(),
    };

    private static string Origem(TrechoAchado achado)
    {
        if (achado.PelaReferencia)
        {
            return "a pergunta citou";
        }

        var partes = new List<string>();
        if (achado.PosicaoPorSentido is { } sentido)
        {
            partes.Add($"sentido {sentido}º");
        }

        if (achado.PosicaoPorPalavras is { } palavras)
        {
            partes.Add($"palavras {palavras}º");
        }

        return string.Join(", ", partes);
    }
}
