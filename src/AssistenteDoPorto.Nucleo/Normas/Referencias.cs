using System.Text.RegularExpressions;

namespace AssistenteDoPorto.Nucleo.Normas;

/// <summary>
/// Acha na pergunta os endereços que ela já dá: "item 29.16.3", "art. 40",
/// "anexo III". Quem cita o endereço quer aquele texto, e não o que mais se
/// parece com a pergunta (ADR-0014).
/// </summary>
public static partial class Referencias
{
    /// <summary>Os ids dos trechos citados, na ordem em que aparecem na pergunta.</summary>
    public static IReadOnlyList<string> Na(string pergunta)
    {
        var achados = new List<(int Posicao, string Id)>();

        // Os itens da NR-29 com três níveis ou mais. "29.16" é uma seção inteira,
        // com dezenas de itens: aí quem resolve é a busca.
        foreach (Match item in ItemDaNr().Matches(pergunta))
        {
            achados.Add((item.Index, "nr-29:" + string.Join('.', item.Value.Split('.').Take(3))));
        }

        foreach (Match anexo in AnexoDaNr().Matches(pergunta))
        {
            achados.Add((anexo.Index, "nr-29:anexo-" + anexo.Groups["numero"].Value.ToLowerInvariant()));
        }

        // "art. 7º da CLT" não é o Art. 7º da Lei dos Portos: se a pergunta fala
        // de outra lei, os artigos ficam para a busca.
        var outraLei = Lei().Matches(pergunta).Any(l => l.Groups["numero"].Value.Replace(".", "", StringComparison.Ordinal) != "12815");

        if (!outraLei)
        {
            foreach (Match artigo in ArtigoDaLei().Matches(pergunta))
            {
                var letra = artigo.Groups["letra"].Success ? "-" + artigo.Groups["letra"].Value.ToLowerInvariant() : "";
                achados.Add((artigo.Index, $"lei-12815:art-{artigo.Groups["numero"].Value}{letra}"));
            }
        }

        return [.. achados.OrderBy(a => a.Posicao).Select(a => a.Id).Distinct(StringComparer.Ordinal)];
    }

    [GeneratedRegex(@"(?<![\d.])29(\.\d+){2,}(?![\d])")]
    private static partial Regex ItemDaNr();

    [GeneratedRegex(@"\banexo\s+(?<numero>[ivx]+)\b", RegexOptions.IgnoreCase)]
    private static partial Regex AnexoDaNr();

    [GeneratedRegex(@"\bart(igo|\.)?\s*(?<numero>\d+)\s*[º°o]?(\s*-\s*(?<letra>[a-z])\b)?", RegexOptions.IgnoreCase)]
    private static partial Regex ArtigoDaLei();

    [GeneratedRegex(@"\blei\s*(n[º°o.]*\s*)?(?<numero>\d[\d.]*\d)", RegexOptions.IgnoreCase)]
    private static partial Regex Lei();
}
