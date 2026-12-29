namespace AssistenteDoPorto.Nucleo.Normas;

/// <summary>
/// Um pedaço de uma norma, do tamanho certo para buscar e para citar: um artigo
/// da lei, um item da NR-29, um termo do glossário (ADR-0011).
/// </summary>
/// <param name="Id">Estável entre indexações: "nr-29:29.16.3", "lei-12815:art-40#2".</param>
/// <param name="Norma">O nome que o trabalhador conhece: "NR-29", "Lei 12.815/2013".</param>
/// <param name="Referencia">Onde está, para conferir no texto oficial: "item 29.16.3", "Art. 40".</param>
/// <param name="Contexto">
/// O que está acima do trecho e ele não repete: o capítulo, a seção, o começo do
/// artigo. "§ 2º ... será feita exclusivamente dentre trabalhadores" sozinho não
/// diz de que artigo é; com o contexto, diz.
/// </param>
/// <param name="Texto">O texto da norma, um parágrafo por linha, sem mudar nada.</param>
public sealed record Trecho(string Id, string Norma, string Referencia, string Contexto, string Texto)
{
    /// <summary>O título do trecho, como aparece na resposta e nas fontes.</summary>
    public string Titulo => $"{Norma}, {Referencia}";

    /// <summary>
    /// O que se indexa: o título e o contexto vêm junto do texto. A busca por
    /// palavras acha "art. 40" e "estiva" mesmo quando o parágrafo não repete;
    /// a busca por sentido entende do que o parágrafo trata.
    /// </summary>
    public string ParaIndexar => Contexto.Length > 0 ? $"{Titulo}. {Contexto}\n{Texto}" : $"{Titulo}.\n{Texto}";
}
