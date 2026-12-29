namespace AssistenteDoPorto.Nucleo.Normas;

/// <summary>
/// A porta para o modelo de embeddings (ADR-0012): transforma um texto num
/// vetor, e textos de sentido parecido em vetores próximos. O núcleo não sabe
/// que modelo é nem onde ele roda; o adaptador AssistenteDoPorto.Embeddings
/// roda o multilingual-e5-small na própria máquina.
/// </summary>
public interface IGeradorDeEmbeddings
{
    /// <summary>Entra na versão do índice: vetores de modelos diferentes não se comparam.</summary>
    string Nome { get; }

    int Dimensoes { get; }

    /// <summary>
    /// Os vetores dos trechos das normas. Pergunta e passagem são geradas de
    /// jeitos diferentes: o e5 foi treinado com "query: " e "passage: " na frente.
    /// </summary>
    Task<IReadOnlyList<float[]>> Passagens(IReadOnlyList<string> textos, CancellationToken cancelamento);

    Task<float[]> Pergunta(string texto, CancellationToken cancelamento);
}

/// <summary>
/// A porta para onde os trechos ficam guardados (ADR-0013). Duas buscas, e
/// cada uma acha o que a outra perde: por sentido acha "posso trabalhar em
/// outra função?" no artigo que fala de "desempenhar quaisquer das atividades";
/// por palavras acha "29.16.3" e "portaló", que um vetor não distingue bem.
/// </summary>
public interface IIndiceDeTrechos
{
    /// <summary>A versão do que está guardado (ADR-0012), ou nulo se o índice está vazio.</summary>
    Task<string?> Versao(CancellationToken cancelamento);

    /// <summary>Troca tudo o que está guardado, de uma vez: quem busca no meio vê o índice velho ou o novo, nunca a mistura.</summary>
    Task Substituir(IReadOnlyList<TrechoIndexado> trechos, string versao, CancellationToken cancelamento);

    /// <summary>Os trechos de vetor mais perto do vetor da pergunta, do mais perto ao mais longe.</summary>
    Task<IReadOnlyList<Achado>> PorSentido(float[] vetor, int quantos, CancellationToken cancelamento);

    /// <summary>Os trechos com mais palavras da pergunta, as raras pesando mais.</summary>
    Task<IReadOnlyList<Achado>> PorPalavras(string consulta, int quantos, CancellationToken cancelamento);

    /// <summary>
    /// Os trechos destes ids, com todas as partes ("nr-29:29.16.3" traz também
    /// "nr-29:29.16.3#2"), na ordem dos ids. Para quando a pergunta já diz o
    /// endereço: "o que diz o item 29.16.3?" não precisa de busca (ADR-0014).
    /// </summary>
    Task<IReadOnlyList<Trecho>> PorReferencia(IReadOnlyList<string> ids, CancellationToken cancelamento);
}

public sealed record TrechoIndexado(Trecho Trecho, float[] Vetor);

/// <param name="Pontos">
/// A nota de uma busca só. Não se compara com a da outra: a semelhança de
/// cosseno vai de -1 a 1, a nota de palavras não tem teto. Por isso a fusão usa
/// a posição, e não a nota (ADR-0014).
/// </param>
public sealed record Achado(Trecho Trecho, double Pontos);
