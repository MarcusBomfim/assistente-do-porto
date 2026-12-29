using AssistenteDoPorto.Nucleo.Avaliacoes;

namespace AssistenteDoPorto.Terminal;

/// <summary>O que a Parte 4 faz pela linha de comando.</summary>
internal enum ComandoDaAvaliacao
{
    /// <summary>Roda os casos e dá as notas. Sem --confirmar, só mostra o plano e o custo.</summary>
    Avaliar,

    /// <summary>As contas de uma rodada já feita. Lê os arquivos: não custa nada.</summary>
    Relatorio,

    /// <summary>Duas rodadas, caso a caso. Não custa nada.</summary>
    Comparar,

    /// <summary>Põe o juiz para julgar os exemplos rotulados. Sem --confirmar, só o plano.</summary>
    CalibrarJuiz,

    /// <summary>Lista os casos de avaliação. Não custa nada.</summary>
    Casos,
}

/// <summary>Quais casos: o padrão depende do comando (o ajuste, para avaliar e comparar).</summary>
internal enum EscopoDosCasos
{
    Padrao,
    Ajuste,
    Conferencia,
    Todos,
}

/// <param name="Confirmar">Sem isto, nada que custa é feito: o programa mostra o plano e para.</param>
/// <param name="Limite">Só os primeiros N casos, um de cada tipo por vez: o piloto que mede o custo.</param>
/// <param name="Variantes">Para comparar: as duas variantes, a de antes e a de depois.</param>
internal sealed record OpcoesDaAvaliacao(
    ComandoDaAvaliacao Comando,
    bool Confirmar = false,
    string Variante = "baseline",
    EscopoDosCasos Escopo = EscopoDosCasos.Padrao,
    int Repeticoes = 1,
    int? Limite = null,
    int Paralelos = 4,
    string ModeloDoJuiz = "claude-sonnet-5-6",
    string Pasta = RegistroEmArquivos.PastaPadrao,
    (string Antes, string Depois)? Variantes = null)
{
    /// <summary>O conjunto de casos de fato: nulo quer dizer todos.</summary>
    public Conjunto? Conjunto => Escopo switch
    {
        EscopoDosCasos.Ajuste => Nucleo.Avaliacoes.Conjunto.Ajuste,
        EscopoDosCasos.Conferencia => Nucleo.Avaliacoes.Conjunto.Conferencia,
        EscopoDosCasos.Todos => null,
        _ => Comando is ComandoDaAvaliacao.Avaliar or ComandoDaAvaliacao.Comparar ? Nucleo.Avaliacoes.Conjunto.Ajuste : null,
    };

    /// <summary>Os casos que este comando usa, já filtrados e cortados pelo limite.</summary>
    public IReadOnlyList<CasoDeAvaliacao> Casos(IReadOnlyList<CasoDeAvaliacao> todos)
    {
        var doConjunto = todos.Where(c => Conjunto is null || c.Conjunto == Conjunto).ToList();

        return Limite is { } limite ? CasoDeAvaliacao.Espalhar(doConjunto, limite) : doConjunto;
    }
}
