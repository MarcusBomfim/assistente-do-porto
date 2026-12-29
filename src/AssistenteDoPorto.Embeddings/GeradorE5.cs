using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.Tokenizers;
using AssistenteDoPorto.Nucleo.Normas;

namespace AssistenteDoPorto.Embeddings;

/// <summary>
/// O multilingual-e5-small rodando na própria máquina (ADR-0012): de graça,
/// sem rede e sem mandar o texto de ninguém para fora. Cada texto vira um
/// vetor de 384 números em quatro passos, todos aqui à vista:
/// 1. o tokenizador corta o texto em pedaços de palavra e dá um número a cada um;
/// 2. o modelo devolve um vetor por pedaço, já olhando os vizinhos;
/// 3. a média dos vetores dos pedaços vira o vetor do texto;
/// 4. o vetor é normalizado para tamanho 1, e o cosseno vira um produto simples.
/// </summary>
public sealed class GeradorE5 : IGeradorDeEmbeddings, IDisposable
{
    /// <summary>O modelo lê no máximo isto, contando o começo e o fim. O que passa é cortado.</summary>
    public const int MaximoDeTokens = 512;

    // Os números especiais do XLM-RoBERTa, de onde o e5 veio (veja Numeros).
    internal const long Inicio = 0;
    internal const long Preenchimento = 1;
    internal const long Fim = 2;
    internal const long Desconhecido = 3;

    // Carregado no primeiro uso: abrir o modelo leva um segundo, e quem só
    // conversa não precisa dele.
    private readonly Lazy<InferenceSession> _sessao;
    private readonly SentencePieceTokenizer _tokenizador;
    private bool PedeTiposDeToken => _sessao.Value.InputMetadata.ContainsKey("token_type_ids");

    public GeradorE5(string pasta)
    {
        var modelo = Path.Combine(pasta, "model.onnx");
        var vocabulario = Path.Combine(pasta, "sentencepiece.bpe.model");

        if (!File.Exists(modelo) || !File.Exists(vocabulario))
        {
            throw new FileNotFoundException(
                $"O modelo de embeddings não está em {pasta}. Baixe com: powershell -ExecutionPolicy Bypass -File ferramentas/baixar-modelo.ps1");
        }

        using (var fluxo = File.OpenRead(vocabulario))
        {
            _tokenizador = SentencePieceTokenizer.Create(fluxo, addBeginningOfSentence: false, addEndOfSentence: false);
        }

        _sessao = new Lazy<InferenceSession>(() =>
            new InferenceSession(modelo, new SessionOptions { GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL }));
    }

    public string Nome => "multilingual-e5-small";

    public int Dimensoes => 384;

    /// <summary>Quantos textos passaram do limite e foram cortados desde que o gerador abriu.</summary>
    public int TextosCortados => Volatile.Read(ref _cortados);

    private int _cortados;

    public Task<IReadOnlyList<float[]>> Passagens(IReadOnlyList<string> textos, CancellationToken cancelamento) =>
        Task.Run<IReadOnlyList<float[]>>(() => Gerar([.. textos.Select(t => "passage: " + t)], cancelamento), cancelamento);

    public async Task<float[]> Pergunta(string texto, CancellationToken cancelamento) =>
        (await Task.Run(() => Gerar(["query: " + texto], cancelamento), cancelamento))[0];

    private float[][] Gerar(IReadOnlyList<string> textos, CancellationToken cancelamento)
    {
        cancelamento.ThrowIfCancellationRequested();

        var sequencias = textos.Select(t => Numeros(_tokenizador.EncodeToIds(t, considerPreTokenization: true, considerNormalization: true))).ToList();
        Interlocked.Add(ref _cortados, sequencias.Count(s => s.Cortado));

        // Todas as sequências do lote com o mesmo tamanho: as curtas ganham
        // preenchimento, e a máscara diz ao modelo para não olhar para ele.
        var largura = sequencias.Max(s => s.Ids.Length);
        var ids = new long[textos.Count * largura];
        var mascara = new long[textos.Count * largura];

        for (var i = 0; i < sequencias.Count; i++)
        {
            Array.Fill(ids, Preenchimento, i * largura, largura);
            sequencias[i].Ids.CopyTo(ids, i * largura);
            Array.Fill(mascara, 1L, i * largura, sequencias[i].Ids.Length);
        }

        long[] forma = [textos.Count, largura];
        var nomes = new List<string> { "input_ids", "attention_mask" };
        var entradas = new List<OrtValue>
        {
            OrtValue.CreateTensorValueFromMemory(ids, forma),
            OrtValue.CreateTensorValueFromMemory(mascara, forma),
        };

        // Alguns ONNX exportados do BERT pedem também os tipos de token (todos 0 aqui).
        if (PedeTiposDeToken)
        {
            nomes.Add("token_type_ids");
            entradas.Add(OrtValue.CreateTensorValueFromMemory(new long[ids.Length], forma));
        }

        try
        {
            using var opcoes = new RunOptions();
            using var saidas = _sessao.Value.Run(opcoes, nomes, entradas, ["last_hidden_state"]);
            var estados = saidas[0].GetTensorDataAsSpan<float>();

            var vetores = new float[textos.Count][];
            for (var i = 0; i < vetores.Length; i++)
            {
                vetores[i] = Media(estados, mascara, i, largura, Dimensoes);
            }

            return vetores;
        }
        finally
        {
            foreach (var entrada in entradas)
            {
                entrada.Dispose();
            }
        }
    }

    /// <summary>
    /// O tokenizador numera os pedaços como o SentencePiece (0 = desconhecido,
    /// 1 = começo, 2 = fim), mas o modelo foi treinado com a numeração do
    /// fairseq (0 = começo, 1 = preenchimento, 2 = fim, 3 = desconhecido): cada
    /// pedaço comum fica um número acima. Esquecer isso não dá erro nenhum; só
    /// vetores que não querem dizer nada, e uma busca que acha qualquer coisa.
    /// </summary>
    internal static (long[] Ids, bool Cortado) Numeros(IReadOnlyList<int> pedacos)
    {
        var cabem = Math.Min(pedacos.Count, MaximoDeTokens - 2);
        var ids = new long[cabem + 2];

        ids[0] = Inicio;
        for (var i = 0; i < cabem; i++)
        {
            ids[i + 1] = pedacos[i] == 0 ? Desconhecido : pedacos[i] + 1;
        }

        ids[^1] = Fim;
        return (ids, pedacos.Count > cabem);
    }

    /// <summary>
    /// A média dos vetores dos pedaços de verdade (máscara 1), normalizada para
    /// tamanho 1. É assim que o e5 foi treinado: outro jeito (só o primeiro
    /// vetor, por exemplo) dá vetores piores.
    /// </summary>
    internal static float[] Media(ReadOnlySpan<float> estados, long[] mascara, int linha, int largura, int dimensoes)
    {
        var vetor = new float[dimensoes];
        var contados = 0;

        for (var t = 0; t < largura; t++)
        {
            if (mascara[(linha * largura) + t] == 0)
            {
                continue;
            }

            contados++;
            var inicio = ((linha * largura) + t) * dimensoes;
            for (var d = 0; d < dimensoes; d++)
            {
                vetor[d] += estados[inicio + d];
            }
        }

        var norma = 0.0;
        for (var d = 0; d < dimensoes; d++)
        {
            vetor[d] /= contados;
            norma += vetor[d] * vetor[d];
        }

        norma = Math.Sqrt(norma);
        for (var d = 0; d < dimensoes; d++)
        {
            vetor[d] = (float)(vetor[d] / norma);
        }

        return vetor;
    }

    public void Dispose()
    {
        if (_sessao.IsValueCreated)
        {
            _sessao.Value.Dispose();
        }
    }
}
