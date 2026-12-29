using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

// Tira o texto dos originais oficiais e grava em fontes/, um parágrafo por
// linha (ADR-0011). Rodar de novo com os mesmos originais dá os mesmos
// arquivos, byte a byte: assim o git mostra exatamente o que mudou quando a
// norma muda.
//
//   dotnet run --project ferramentas/ExtrairFontes -- <l12815.htm> <nr-29.pdf> fontes

if (args.Length != 3)
{
    Console.Error.WriteLine("Uso: extrair-fontes <l12815.htm> <nr-29.pdf> <pasta-de-saida>");
    return 2;
}

var (html, pdf, saida) = (args[0], args[1], args[2]);
Directory.CreateDirectory(saida);

var lei = Extracao.Lei(html);
var nr = Extracao.Nr(pdf);

Extracao.Gravar(Path.Combine(saida, "lei-12815.txt"), lei);
Extracao.Gravar(Path.Combine(saida, "nr-29.txt"), nr);

Console.WriteLine($"lei-12815.txt: {lei.Count} parágrafos (original SHA-256 {Extracao.Sha256(html)})");
Console.WriteLine($"nr-29.txt: {nr.Count} parágrafos (original SHA-256 {Extracao.Sha256(pdf)})");
return 0;

internal static partial class Extracao
{
    /// <summary>
    /// A página do Planalto. O texto revogado continua lá, riscado de dois
    /// jeitos: com &lt;strike&gt; e com um &lt;span&gt; de estilo "line-through".
    /// Quem lê na tela vê o risco; quem só tira o texto não vê, e o assistente
    /// passaria a responder com lei que não vale mais.
    /// </summary>
    public static List<string> Lei(string caminho)
    {
        // A página é Windows-1252, não UTF-8: as aspas curvas e o travessão
        // estão em bytes que o Latin-1 não conhece.
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var pagina = File.ReadAllText(caminho, Encoding.GetEncoding(1252));

        pagina = Riscado().Replace(pagina, " ");

        var paragrafos = FimDeParagrafo().Split(pagina)
            .Select(p => Espacos().Replace(WebUtility.HtmlDecode(Etiqueta().Replace(p, " ")), " ").Trim())
            .Where(p => p.Length > 0)
            // Sobra de um item revogado: só a nota "(Revogado pela Lei ...)", sem texto.
            .Where(p => !SoNota().IsMatch(p))
            .ToList();

        var inicio = paragrafos.FindIndex(p => p.StartsWith("LEI Nº 12.815", StringComparison.Ordinal));
        var fim = paragrafos.FindIndex(inicio, p => p.StartsWith("Brasília,", StringComparison.Ordinal));

        if (inicio < 0 || fim < 0)
        {
            throw new InvalidDataException("A página da lei mudou de formato: não achei o título ou a data da assinatura.");
        }

        return paragrafos[inicio..fim];
    }

    /// <summary>
    /// O PDF da NR-29. O texto vem em linhas de largura fixa, com o aviso do
    /// DOU no topo de cada página; cada item, alínea ou termo do glossário
    /// começa um parágrafo novo, e o resto é continuação da linha de cima.
    /// </summary>
    public static List<string> Nr(string caminho)
    {
        using var documento = PdfDocument.Open(caminho);

        var linhas = documento.GetPages()
            .SelectMany(pagina => ContentOrderTextExtractor.GetText(pagina).Split('\n'))
            .Select(linha => Espacos().Replace(linha, " ").Trim())
            .Where(linha => linha.Length > 0 && linha != "Este texto não substitui o publicado no DOU")
            .ToList();

        // O sumário também tem "29.1 Objetivo": o corpo começa na segunda vez.
        var inicio = linhas.FindIndex(linhas.IndexOf("29.1 Objetivo") + 1, l => l == "29.1 Objetivo");

        var paragrafos = new List<string>();
        var parte = Parte.Corpo;

        foreach (var linha in linhas[inicio..])
        {
            if (linha.StartsWith("ANEXO ", StringComparison.Ordinal))
            {
                parte = AnexosQueSaoTexto.Contains(linha) ? Parte.AnexoDeTexto : Parte.AnexoDeTabela;
                if (parte == Parte.AnexoDeTexto)
                {
                    paragrafos.Add(linha);
                }

                continue;
            }

            if (linha == "Glossário")
            {
                parte = Parte.Glossario;
                paragrafos.Add(linha);
                continue;
            }

            var comeca = parte switch
            {
                // "...de que trata o subitem" + "29.27.6 com antecedência": a quebra de
                // linha pôs a referência no começo, mas não é um item novo.
                Parte.Corpo => ComecoDeItem().IsMatch(linha) && !(paragrafos.Count > 0 && TerminaEmReferencia().IsMatch(paragrafos[^1])),
                // Cada linha de uma tabela que se lê como texto é uma linha da tabela.
                Parte.AnexoDeTexto => !char.IsLower(linha[0]),
                Parte.Glossario => char.IsUpper(linha[0]) && linha.IndexOf(" - ", StringComparison.Ordinal) is > 0 and < 70,
                _ => false,
            };

            if (parte == Parte.AnexoDeTabela)
            {
                continue;
            }

            if (comeca || paragrafos.Count == 0)
            {
                paragrafos.Add(linha);
            }
            else
            {
                paragrafos[^1] = Juntar(paragrafos[^1], linha);
            }
        }

        return paragrafos;
    }

    /// <summary>
    /// Os anexos II, IV e V são tabelas que o PDF entrega quebradas, uma célula
    /// por linha, sem dizer de que coluna cada uma é. Fora do índice, e o
    /// LEIA-ME de fontes/ diz isso: melhor o assistente não achar do que achar
    /// uma tabela embaralhada.
    /// </summary>
    private static readonly HashSet<string> AnexosQueSaoTexto = ["ANEXO I", "ANEXO III"];

    private enum Parte { Corpo, AnexoDeTexto, AnexoDeTabela, Glossario }

    /// <summary>Junta a continuação de uma linha; a palavra partida com hífen no fim da linha volta a ser uma só.</summary>
    private static string Juntar(string anterior, string continuacao) =>
        anterior.EndsWith('-') && anterior.Length > 1 && char.IsLetter(anterior[^2]) && char.IsLower(continuacao[0])
            ? anterior + continuacao
            : $"{anterior} {continuacao}";

    public static void Gravar(string caminho, IEnumerable<string> paragrafos) =>
        File.WriteAllText(caminho, string.Join('\n', paragrafos) + "\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

    public static string Sha256(string caminho)
    {
        using var arquivo = File.OpenRead(caminho);
        return Convert.ToHexString(SHA256.HashData(arquivo)).ToLower(CultureInfo.InvariantCulture);
    }

    [GeneratedRegex(@"<strike\b.*?</strike>|<span\b[^>]*line-through[^>]*>.*?</span>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex Riscado();

    [GeneratedRegex(@"</p>|</h\d>|</header>|<br\s*/?>", RegexOptions.IgnoreCase)]
    private static partial Regex FimDeParagrafo();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex Etiqueta();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Espacos();

    [GeneratedRegex(@"^\((Revogad|Vide|Vigência|Incluíd|Redação)[^)]*\)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex SoNota();

    [GeneratedRegex(@"\b(sub)?ite(m|ns)$", RegexOptions.IgnoreCase)]
    private static partial Regex TerminaEmReferencia();

    /// <summary>Um item (29.3.5.1), uma alínea (a) ou um inciso (I -).</summary>
    [GeneratedRegex(@"^(29(\.\d+)+\.?\s|[a-z]\)\s|[IVX]+\s?[-–]\s)")]
    private static partial Regex ComecoDeItem();
}
