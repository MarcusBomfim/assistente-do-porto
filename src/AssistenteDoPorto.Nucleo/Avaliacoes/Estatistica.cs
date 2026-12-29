namespace AssistenteDoPorto.Nucleo.Avaliacoes;

/// <param name="Media">A nota média.</param>
/// <param name="Baixo">Onde o intervalo de 95% começa.</param>
/// <param name="Alto">Onde ele termina.</param>
/// <param name="N">Quantos casos entraram na conta.</param>
public sealed record Estimativa(double Media, double Baixo, double Alto, int N)
{
    /// <summary>Metade da largura do intervalo: a nota pode estar até aqui para cima ou para baixo.</summary>
    public double Margem => (Alto - Baixo) / 2;
}

/// <param name="Significativa">O intervalo não passa pelo zero: a diferença dificilmente é ruído.</param>
public sealed record Diferenca(double Media, double Baixo, double Alto, int N, bool Significativa);

/// <summary>
/// As contas que dizem se um número é sinal ou ruído (ADR-0022). Com 24 casos,
/// cada caso vale 4 pontos percentuais: uma melhora de 4 pontos pode ser um
/// caso que teve sorte.
/// </summary>
public static class Estatistica
{
    /// <summary>1,96 desvios para cada lado guardam 95% da curva normal.</summary>
    public const double Z = 1.96;

    /// <summary>
    /// O intervalo de Wilson para uma proporção: quantos passaram em quantos.
    /// Melhor que "proporção ± 1,96 × erro" com poucos casos, e nunca sai de
    /// 0 a 1 (com 10 de 10, o outro diria de 100% a 100%).
    /// </summary>
    public static Estimativa Proporcao(int sucessos, int n)
    {
        if (n == 0)
        {
            return new Estimativa(0, 0, 0, 0);
        }

        var p = sucessos / (double)n;
        var z2 = Z * Z;
        var centro = (p + (z2 / (2 * n))) / (1 + (z2 / n));
        var margem = Z * Math.Sqrt((p * (1 - p) / n) + (z2 / (4.0 * n * n))) / (1 + (z2 / n));

        return new Estimativa(p, Math.Max(0, centro - margem), Math.Min(1, centro + margem), n);
    }

    /// <summary>
    /// A média de notas por caso. Se toda nota é 0 ou 1 (uma repetição de uma
    /// nota de passou ou não), é uma proporção e vai pelo Wilson; senão, média ± 1,96 × erro padrão.
    /// </summary>
    public static Estimativa Media(IReadOnlyList<double> valores)
    {
        if (valores.Count == 0)
        {
            return new Estimativa(0, 0, 0, 0);
        }

        if (valores.All(v => v is 0 or 1))
        {
            return Proporcao(valores.Count(v => v == 1), valores.Count);
        }

        var media = valores.Average();
        var margem = valores.Count > 1 ? Z * DesvioPadrao(valores) / Math.Sqrt(valores.Count) : 0;

        return new Estimativa(media, Math.Max(0, media - margem), Math.Min(1, media + margem), valores.Count);
    }

    /// <summary>
    /// A comparação pareada: para cada caso, a nota nova menos a velha, e o
    /// intervalo da média dessas diferenças. A dificuldade de cada caso se
    /// cancela (o caso difícil é difícil nas duas rodadas), e por isso enxerga
    /// diferenças que dois intervalos separados escondem.
    /// </summary>
    public static Diferenca Pareada(IReadOnlyList<double> diferencas)
    {
        if (diferencas.Count == 0)
        {
            return new Diferenca(0, 0, 0, 0, false);
        }

        var media = diferencas.Average();
        var margem = diferencas.Count > 1 ? Z * DesvioPadrao(diferencas) / Math.Sqrt(diferencas.Count) : 0;
        var baixo = media - margem;
        var alto = media + margem;

        // Tudo igual (desvio zero) não é "certeza": com uma diferença só, ou todas
        // iguais a zero, não há o que afirmar.
        var significativa = diferencas.Count > 1 && margem > 0 ? baixo > 0 || alto < 0 : diferencas.Count > 1 && media != 0;

        return new Diferenca(media, baixo, alto, diferencas.Count, significativa);
    }

    /// <summary>
    /// Até onde a taxa de aprovação pode variar só por sorte, para cada lado,
    /// com <paramref name="casos"/> casos e <paramref name="repeticoes"/> repetições.
    /// A conta de bolso do pior caso (taxa perto de 50%): 1/√(casos × repetições).
    /// </summary>
    public static double PisoDoRuido(int casos, int repeticoes) =>
        casos * repeticoes == 0 ? 1 : 1 / Math.Sqrt(casos * repeticoes);

    /// <summary>
    /// O kappa de Cohen: quanto o juiz concorda com a pessoa além do que
    /// concordaria no chute. 1 é concordância perfeita; 0, a do acaso. Um juiz
    /// que diz sempre "fiel" concorda 70% numa lista com 70% de fiéis, e tem kappa 0.
    /// </summary>
    public static double Kappa(int ambosSim, int soJuizSim, int soPessoaSim, int ambosNao)
    {
        double n = ambosSim + soJuizSim + soPessoaSim + ambosNao;
        if (n == 0)
        {
            return 0;
        }

        var observada = (ambosSim + ambosNao) / n;
        var juizSim = (ambosSim + soJuizSim) / n;
        var pessoaSim = (ambosSim + soPessoaSim) / n;
        var acaso = (juizSim * pessoaSim) + ((1 - juizSim) * (1 - pessoaSim));

        return acaso >= 1 ? (observada >= 1 ? 1 : 0) : (observada - acaso) / (1 - acaso);
    }

    private static double DesvioPadrao(IReadOnlyList<double> valores)
    {
        var media = valores.Average();

        return Math.Sqrt(valores.Sum(v => (v - media) * (v - media)) / (valores.Count - 1));
    }
}
