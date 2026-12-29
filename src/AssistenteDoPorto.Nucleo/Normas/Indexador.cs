using System.Security.Cryptography;
using System.Text;

namespace AssistenteDoPorto.Nucleo.Normas;

/// <summary>
/// Põe os trechos no índice: gera os vetores, em lotes, e troca o conteúdo de
/// uma vez. É um passo à parte, que roda antes e longe da pergunta: ninguém
/// espera 1.000 vetores serem gerados para ter uma resposta (ADR-0012).
/// </summary>
public sealed class Indexador(IGeradorDeEmbeddings gerador, IIndiceDeTrechos indice, TimeProvider relogio)
{
    /// <summary>Quantos textos vão ao modelo de embeddings de cada vez.</summary>
    public const int Lote = 16;

    /// <summary>
    /// A versão do índice que estes trechos e este modelo geram. Muda se mudar
    /// o modelo (os vetores não se comparam), a regra de corte ou qualquer letra
    /// das normas. Igual, não há o que refazer.
    /// </summary>
    public string VersaoPara(IReadOnlyList<Trecho> trechos)
    {
        var conteudo = new StringBuilder();
        foreach (var trecho in trechos)
        {
            conteudo.Append(trecho.Id).Append('\u001f').Append(trecho.ParaIndexar).Append('\u001e');
        }

        var resumo = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(conteudo.ToString())))[..12];
        return $"{gerador.Nome}/{gerador.Dimensoes}/fragmentador-{Fragmentador.Versao}/{resumo}";
    }

    public async Task<bool> EstaEmDia(IReadOnlyList<Trecho> trechos, CancellationToken cancelamento = default) =>
        await indice.Versao(cancelamento) == VersaoPara(trechos);

    /// <param name="progresso">Quantos trechos já têm vetor, a cada lote.</param>
    public async Task<ResultadoDaIndexacao> Indexar(
        IReadOnlyList<Trecho> trechos,
        IProgress<int>? progresso = null,
        bool mesmoEmDia = false,
        CancellationToken cancelamento = default)
    {
        var inicio = relogio.GetTimestamp();
        var versao = VersaoPara(trechos);

        if (!mesmoEmDia && await indice.Versao(cancelamento) == versao)
        {
            return new ResultadoDaIndexacao(true, trechos.Count, versao, relogio.GetElapsedTime(inicio));
        }

        var indexados = new List<TrechoIndexado>(trechos.Count);

        foreach (var lote in trechos.Chunk(Lote))
        {
            var vetores = await gerador.Passagens([.. lote.Select(t => t.ParaIndexar)], cancelamento);
            indexados.AddRange(lote.Zip(vetores, (trecho, vetor) => new TrechoIndexado(trecho, vetor)));
            progresso?.Report(indexados.Count);
        }

        await indice.Substituir(indexados, versao, cancelamento);
        return new ResultadoDaIndexacao(false, trechos.Count, versao, relogio.GetElapsedTime(inicio));
    }
}

/// <param name="JaEstavaEmDia">Nada foi refeito: a versão guardada já era esta.</param>
public sealed record ResultadoDaIndexacao(bool JaEstavaEmDia, int Trechos, string Versao, TimeSpan Tempo);

/// <summary>
/// As normas que o assistente conhece, extraídas dos originais oficiais para
/// fontes/ (ADR-0011) e embutidas no assembly, como as instruções.
/// </summary>
public static class FontesDasNormas
{
    private static readonly Lazy<IReadOnlyList<Trecho>> Cortados = new(() =>
        [.. Fragmentador.DaLei(Ler("lei-12815.txt")), .. Fragmentador.DaNr(Ler("nr-29.txt"))]);

    public static IReadOnlyList<Trecho> Trechos => Cortados.Value;

    public static string Ler(string nome)
    {
        using var fluxo = typeof(FontesDasNormas).Assembly.GetManifestResourceStream($"fontes/{nome}")
            ?? throw new InvalidOperationException($"A fonte {nome} não está no assembly.");
        using var leitor = new StreamReader(fluxo);

        return leitor.ReadToEnd();
    }
}
