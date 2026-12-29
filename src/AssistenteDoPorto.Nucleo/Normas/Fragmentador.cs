using System.Globalization;
using System.Text.RegularExpressions;

namespace AssistenteDoPorto.Nucleo.Normas;

/// <summary>
/// Corta as normas em trechos seguindo a estrutura que elas já têm (ADR-0011):
/// a lei em artigos, a NR-29 em itens. Cortar a cada N caracteres partiria um
/// artigo no meio de um inciso, e o trecho achado não diria nada sozinho.
/// </summary>
public static partial class Fragmentador
{
    /// <summary>
    /// Mude quando a regra de corte mudar: a versão entra na versão do índice, e
    /// o índice antigo deixa de valer (ADR-0012).
    /// </summary>
    public const int Versao = 1;

    /// <summary>
    /// O texto de um trecho cabe nisto. O modelo de embeddings lê até 512 tokens
    /// e ignora o resto sem avisar; em português, 1.500 caracteres dão perto de
    /// 400 tokens, com folga para o título e o contexto.
    /// </summary>
    public const int Limite = 1500;

    private const string NomeDaLei = "Lei 12.815/2013";
    private const string NomeDaNr = "NR-29";

    /// <summary>A Lei dos Portos, um parágrafo por linha (fontes/lei-12815.txt).</summary>
    public static IReadOnlyList<Trecho> DaLei(string texto)
    {
        var linhas = Linhas(texto);
        var trechos = new List<Trecho>();
        string? capitulo = null, secao = null, subsecao = null;
        Artigo? artigo = null;

        if (linhas.FirstOrDefault(l => l.StartsWith("Dispõe sobre", StringComparison.Ordinal)) is { } ementa)
        {
            trechos.Add(new Trecho("lei-12815:ementa", NomeDaLei, "ementa", "", ementa));
        }

        for (var i = 0; i < linhas.Count; i++)
        {
            var linha = linhas[i];

            if (Titulo(linhas, ref i, "CAPÍTULO ") is { } novoCapitulo)
            {
                Fechar();
                (capitulo, secao, subsecao) = (novoCapitulo, null, null);
            }
            else if (Titulo(linhas, ref i, "Seção ") is { } novaSecao)
            {
                Fechar();
                (secao, subsecao) = (novaSecao, null);
            }
            else if (Titulo(linhas, ref i, "Subseção ") is { } novaSubsecao)
            {
                Fechar();
                subsecao = novaSubsecao;
            }
            else if (ComecoDeArtigo().Match(linha) is { Success: true } achado)
            {
                Fechar();
                var numero = achado.Groups["numero"].Value;
                var contexto = string.Join("; ", new[] { capitulo, secao, subsecao }.Where(t => t is not null));
                artigo = new Artigo($"Art. {numero}", "art-" + Slug(numero), contexto, [linha]);
            }
            else
            {
                // Antes do Art. 1º só há o cabeçalho e a ementa, que já virou trecho.
                artigo?.Paragrafos.Add(linha);
            }
        }

        Fechar();
        return trechos;

        void Fechar()
        {
            if (artigo is null)
            {
                return;
            }

            var blocos = artigo.Paragrafos.Select(p => new Bloco(p, [p])).ToList();
            trechos.AddRange(Empacotar($"lei-12815:{artigo.Id}", NomeDaLei, artigo.Contexto, artigo.Paragrafos[0], blocos,
                (_, _, parte, partes) => partes == 1 ? artigo.Rotulo : $"{artigo.Rotulo} (parte {parte} de {partes})"));
            artigo = null;
        }
    }

    /// <summary>A NR-29, um item, alínea ou termo por linha (fontes/nr-29.txt).</summary>
    public static IReadOnlyList<Trecho> DaNr(string texto)
    {
        var linhas = Linhas(texto);
        var trechos = new List<Trecho>();
        var secao = "";
        string? grupo = null;
        var blocos = new List<Bloco>();

        for (var i = 0; i < linhas.Count; i++)
        {
            var linha = linhas[i];

            if (linha.StartsWith("ANEXO ", StringComparison.Ordinal))
            {
                Fechar();
                i = Anexo(linhas, i, trechos);
                continue;
            }

            if (linha == "Glossário")
            {
                Fechar();
                Glossario(linhas.Skip(i + 1), trechos);
                break;
            }

            if (ComecoDeItem().Match(linha) is { Success: true } item)
            {
                var numero = item.Groups["numero"].Value;
                var partes = numero.Split('.');

                // "29.16 Operações com contêineres" é o título da seção, não um item.
                if (partes.Length == 2)
                {
                    Fechar();
                    secao = linha;
                    continue;
                }

                var chave = string.Join('.', partes.Take(3));
                if (chave != grupo)
                {
                    Fechar();
                    grupo = chave;
                }

                blocos.Add(new Bloco(numero, [linha]));
            }
            else if (blocos.Count > 0)
            {
                // Alínea ou inciso: vai junto do item de cima.
                blocos[^1].Linhas.Add(linha);
            }
        }

        Fechar();
        return trechos;

        void Fechar()
        {
            if (grupo is null || blocos.Count == 0)
            {
                return;
            }

            trechos.AddRange(Empacotar($"nr-29:{grupo}", NomeDaNr, secao, blocos[0].Linhas[0], blocos,
                (primeiro, ultimo, _, _) => primeiro == ultimo ? $"item {primeiro}" : $"itens {primeiro} a {ultimo}"));
            (grupo, blocos) = (null, []);
        }
    }

    /// <summary>Um anexo vira um trecho (ou mais, se for grande). Devolve a última linha que ele ocupa.</summary>
    private static int Anexo(List<string> linhas, int inicio, List<Trecho> trechos)
    {
        var fim = inicio + 1;
        while (fim < linhas.Count && !linhas[fim].StartsWith("ANEXO ", StringComparison.Ordinal) && linhas[fim] != "Glossário")
        {
            fim++;
        }

        // O título vem em maiúsculas e pode quebrar em mais de uma linha ("... DO AMBIENTE" / "FRIO").
        var nome = linhas[inicio];
        var corpo = inicio + 1;
        var titulo = new List<string>();
        while (corpo < fim && linhas[corpo].Any(char.IsLetter) && !linhas[corpo].Any(char.IsLower))
        {
            titulo.Add(linhas[corpo++]);
        }

        var conteudo = linhas[corpo..fim].Select(l => new Bloco(l, [l])).ToList();
        var rotulo = $"Anexo {nome["ANEXO ".Length..]}";

        if (conteudo.Count > 0)
        {
            trechos.AddRange(Empacotar($"nr-29:{Slug(nome)}", NomeDaNr, $"{nome} - {string.Join(' ', titulo)}", "", conteudo,
                (_, _, parte, partes) => partes == 1 ? rotulo : $"{rotulo} (parte {parte} de {partes})"));
        }

        return fim - 1;
    }

    /// <summary>Cada termo do glossário é um trecho: "o que é vigia de portaló?" acha a definição sozinha.</summary>
    private static void Glossario(IEnumerable<string> linhas, List<Trecho> trechos)
    {
        foreach (var linha in linhas)
        {
            var separador = linha.IndexOf(" - ", StringComparison.Ordinal);
            var termo = separador > 0 ? linha[..separador] : linha;

            trechos.Add(new Trecho($"nr-29:glossario:{Slug(termo)}", NomeDaNr, $"Glossário, {termo}", "Glossário da NR-29", linha));
        }
    }

    /// <summary>
    /// Junta os blocos em trechos de até <see cref="Limite"/> caracteres, sem
    /// partir um bloco. O que passa do limite vira mais de um trecho; do segundo
    /// em diante, o contexto leva o começo do primeiro bloco, para o trecho não
    /// ficar sem dono.
    /// </summary>
    private static IEnumerable<Trecho> Empacotar(
        string id,
        string norma,
        string contexto,
        string cabeca,
        List<Bloco> blocos,
        Func<string, string, int, int, string> referencia)
    {
        var partes = new List<List<Bloco>> { new() };
        var tamanho = 0;

        foreach (var bloco in blocos.SelectMany(Dividir))
        {
            if (tamanho > 0 && tamanho + bloco.Tamanho > Limite)
            {
                partes.Add([]);
                tamanho = 0;
            }

            partes[^1].Add(bloco);
            tamanho += bloco.Tamanho + 1;
        }

        for (var i = 0; i < partes.Count; i++)
        {
            var parte = partes[i];
            var contextoDaParte = i == 0 || cabeca.Length == 0 ? contexto : Juntar(contexto, Resumir(cabeca, 200));

            yield return new Trecho(
                partes.Count == 1 ? id : $"{id}#{i + 1}",
                norma,
                referencia(parte[0].Rotulo, parte[^1].Rotulo, i + 1, partes.Count),
                contextoDaParte,
                string.Join('\n', parte.SelectMany(b => b.Linhas)));
        }
    }

    /// <summary>Um bloco maior que o limite (um item com muitas alíneas) se divide pelas linhas.</summary>
    private static IEnumerable<Bloco> Dividir(Bloco bloco) =>
        bloco.Tamanho <= Limite ? [bloco] : bloco.Linhas.Select(l => new Bloco(bloco.Rotulo, [l]));

    /// <summary>Um título de capítulo ou seção é a linha "CAPÍTULO VI" e, logo abaixo, o nome dele.</summary>
    private static string? Titulo(List<string> linhas, ref int i, string comeco)
    {
        if (!linhas[i].StartsWith(comeco, StringComparison.Ordinal))
        {
            return null;
        }

        var titulo = linhas[i];
        if (i + 1 < linhas.Count && !ComecoDeArtigo().IsMatch(linhas[i + 1]) && !ComecoDeTitulo().IsMatch(linhas[i + 1]))
        {
            titulo = $"{titulo} - {linhas[++i]}";
        }

        return titulo;
    }

    private static List<string> Linhas(string texto) =>
        [.. texto.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0)];

    private static string Juntar(string a, string b) => a.Length == 0 ? b : $"{a}; {b}";

    /// <summary>Corta no fim de uma palavra, para o contexto não terminar no meio de uma.</summary>
    public static string Resumir(string texto, int maximo)
    {
        if (texto.Length <= maximo)
        {
            return texto;
        }

        var corte = texto.LastIndexOf(' ', maximo);
        return string.Concat(texto.AsSpan(0, corte > 0 ? corte : maximo), "…");
    }

    /// <summary>"5º-A" vira "5-a"; "ANEXO III" vira "anexo-iii"; "Vigia de portaló" vira "vigia-de-portalo".</summary>
    internal static string Slug(string texto) =>
        string.Join('-', Palavras.Separar(texto.Replace("º", "", StringComparison.Ordinal)));

    private sealed record Artigo(string Rotulo, string Id, string Contexto, List<string> Paragrafos);

    private sealed record Bloco(string Rotulo, List<string> Linhas)
    {
        public int Tamanho => Linhas.Sum(l => l.Length + 1) - 1;
    }

    [GeneratedRegex(@"^Art\. (?<numero>\d+º?(-[A-Z])?)\.?\s")]
    private static partial Regex ComecoDeArtigo();

    [GeneratedRegex(@"^(CAPÍTULO|Seção|Subseção) ")]
    private static partial Regex ComecoDeTitulo();

    [GeneratedRegex(@"^(?<numero>29(\.\d+)+)\.?\s")]
    private static partial Regex ComecoDeItem();
}
