using System.Globalization;
using System.Text;

namespace AssistenteDoPorto.Nucleo.Normas;

/// <summary>
/// Como a busca por palavras do índice em memória enxerga um texto: minúsculas,
/// sem acento, sem pontuação e sem as palavras que aparecem em tudo ("de", "o",
/// "que"). O Postgres faz o mesmo com a configuração portugues_sem_acento, e
/// ainda reduz cada palavra ao radical ("estivadores" e "estivador" viram
/// "estiv"); aqui, não (ADR-0013).
/// </summary>
public static class Palavras
{
    private static readonly HashSet<string> Vazias =
    [
        "a", "o", "as", "os", "um", "uma", "uns", "umas", "de", "do", "da", "dos", "das", "em", "no", "na", "nos", "nas",
        "por", "pelo", "pela", "pelos", "pelas", "para", "pra", "com", "sem", "e", "ou", "que", "se", "ao", "aos",
        "eu", "voce", "ele", "ela", "isso", "isto", "esse", "essa", "este", "esta", "qual", "quais", "como", "quando",
        "onde", "quem", "ser", "sao", "foi", "tem", "ter", "ha", "nao", "sim", "mais", "muito", "meu", "minha", "seu", "sua",
    ];

    /// <summary>As palavras do texto, normalizadas, na ordem; inclui as palavras vazias.</summary>
    public static IEnumerable<string> Separar(string texto)
    {
        var palavra = new StringBuilder();
        var normalizado = texto.Normalize(NormalizationForm.FormKD);

        for (var i = 0; i < normalizado.Length; i++)
        {
            var letra = normalizado[i];

            if (CharUnicodeInfo.GetUnicodeCategory(letra) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            // "29.16.3" é uma palavra só, como no Postgres: separado em "29",
            // "16" e "3", o número do item bateria com qualquer trecho.
            var pontoEntreNumeros = letra == '.' && palavra.Length > 0 && char.IsDigit(palavra[^1])
                && i + 1 < normalizado.Length && char.IsDigit(normalizado[i + 1]);

            if (char.IsLetterOrDigit(letra) || pontoEntreNumeros)
            {
                palavra.Append(char.ToLowerInvariant(letra));
            }
            else if (palavra.Length > 0)
            {
                yield return palavra.ToString();
                palavra.Clear();
            }
        }

        if (palavra.Length > 0)
        {
            yield return palavra.ToString();
        }
    }

    /// <summary>As palavras que contam para a busca: sem as vazias.</summary>
    public static IEnumerable<string> QueContam(string texto) => Separar(texto).Where(p => !Vazias.Contains(p));
}
