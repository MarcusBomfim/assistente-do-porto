using System.Globalization;
using System.Text;
using AssistenteDoPorto.Nucleo.Avaliacoes;

namespace AssistenteDoPorto.Terminal;

/// <summary>Como as notas, o plano e a calibração aparecem no terminal (Parte 4).</summary>
internal static class ApresentacaoDaAvaliacao
{
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Uma porcentagem com o intervalo de 95%: "75% (55–88%)".</summary>
    public static string Nota(Estimativa estimativa) =>
        string.Format(Br, "{0:0}% ({1:0}–{2:0}%)", estimativa.Media * 100, estimativa.Baixo * 100, estimativa.Alto * 100);

    public static string Dinheiro(decimal? valor) =>
        valor is { } v ? string.Format(Br, "US$ {0:0.0000}", v) : "desconhecido (modelo fora da tabela de preços)";

    public static string Casos(IReadOnlyList<CasoDeAvaliacao> casos)
    {
        var texto = new StringBuilder();
        texto.AppendLine(Br, $"{casos.Count} casos: {casos.Count(c => c.Conjunto == Conjunto.Ajuste)} de ajuste e {casos.Count(c => c.Conjunto == Conjunto.Conferencia)} de conferência.");
        texto.AppendLine("Os de conferência só rodam no fim, para ver se a melhora vale para casos que ninguém olhou ao ajustar.");

        foreach (var tipo in casos.GroupBy(c => c.Tipo))
        {
            texto.AppendLine();
            texto.AppendLine(Br, $"{tipo.Key} ({tipo.Count()})");
            foreach (var caso in tipo)
            {
                var marca = caso.Conjunto == Conjunto.Conferencia ? "conferência" : "ajuste";
                texto.AppendLine(Br, $"  {caso.Id} [{marca}]: {caso.Pergunta}");
            }
        }

        return texto.ToString().TrimEnd();
    }

    /// <param name="custoMedido">O custo de um caso numa rodada já feita, e de quantos casos veio a medida.</param>
    public static string Plano(OpcoesDaAvaliacao opcoes, IReadOnlyList<CasoDeAvaliacao> casos, int jaFeitos, (decimal PorCaso, int Casos, string Variante)? custoMedido)
    {
        var pares = (casos.Count * opcoes.Repeticoes) - jaFeitos;
        var texto = new StringBuilder();
        texto.AppendLine(Br, $"Plano da rodada {opcoes.Variante} ({Escopo(opcoes.Conjunto)}):");
        texto.AppendLine(Br, $"  {casos.Count} casos × {opcoes.Repeticoes} repetição(ões) = {casos.Count * opcoes.Repeticoes}; {jaFeitos} já têm nota e não se refazem; faltam {pares}.");
        texto.AppendLine(Br, $"  Cada um: 1 resposta do assistente e até 2 pedidos ao juiz ({opcoes.ModeloDoJuiz}), mais as novas tentativas se algo falhar.");
        texto.AppendLine(Br, $"  {opcoes.Paralelos} ao mesmo tempo. Resultados em {opcoes.Pasta.TrimEnd('/', '\\')}/{opcoes.Variante}.");

        if (custoMedido is { } medido)
        {
            texto.AppendLine(Br, $"  Custo estimado: {Dinheiro(medido.PorCaso * pares)} ({Dinheiro(medido.PorCaso)} por caso, medido em {medido.Casos} casos de {medido.Variante}).");
            texto.AppendLine("  A estimativa é a média medida; um caso pode custar bem mais que a média se o modelo pensar muito.");
        }
        else
        {
            texto.AppendLine("  Custo: ainda sem medida. Rode antes o piloto, que mede o custo de verdade com poucos casos:");
            texto.AppendLine("    dotnet run --project src/AssistenteDoPorto.Terminal -- --avaliar --limite 8 --confirmar");
        }

        texto.AppendLine();
        texto.Append("Nada foi pedido à API. Para rodar e pagar, repita o comando com --confirmar.");

        return texto.ToString();
    }

    public static string Progresso(ProgressoDaRodada progresso) =>
        string.Format(Br, "[{0}/{1}] {2} (repetição {3}): {4}", progresso.Prontos, progresso.Total, progresso.Caso, progresso.Repeticao + 1, progresso.Desfecho);

    public static string Resumo(ResumoDaRodada resumo) =>
        string.Format(
            Br,
            "Rodada: {0} com nota, {1} já estavam, {2} sem nota (estão em errors.jsonl e rodam de novo na próxima vez). Gasto agora: respostas {3}; juiz {4}.",
            resumo.Feitos, resumo.JaEstavam, resumo.Falhas, Dinheiro(resumo.CustoDasRespostas), Dinheiro(resumo.CustoDoJuiz));

    public static string Relatorio(string variante, RelatorioDaRodada relatorio, IReadOnlyDictionary<string, int> falhas)
    {
        var texto = new StringBuilder();
        texto.AppendLine(Br, $"Variante {variante}: {relatorio.ComNota} respostas com nota, de {relatorio.Casos} casos, {relatorio.Repeticoes} repetição(ões).");

        var foraDaMedia = new List<string>();
        if (relatorio.Cortadas > 0)
        {
            foraDaMedia.Add(string.Format(Br, "{0} cortadas no limite de tokens", relatorio.Cortadas));
        }

        if (relatorio.DeOutroModelo > 0)
        {
            foraDaMedia.Add(string.Format(Br, "{0} respondidas pela reserva", relatorio.DeOutroModelo));
        }

        if (falhas.Count > 0)
        {
            foraDaMedia.Add(string.Format(Br, "{0} sem nota ({1})", falhas.Values.Sum(), string.Join(", ", falhas.Select(f => $"{f.Key}: {f.Value}"))));
        }

        if (foraDaMedia.Count > 0)
        {
            texto.AppendLine(Br, $"Fora da média: {string.Join("; ", foraDaMedia)}.");
        }

        texto.AppendLine();
        texto.AppendLine(Br, $"{"",-16}{"Ajuste",-22}{"Conferência",-22}Todos");
        foreach (var metrica in Metricas.Todas)
        {
            var celulas = new[] { Conjunto.Ajuste, (Conjunto?)Conjunto.Conferencia, null }
                .Select(escopo => relatorio.Nota(metrica, escopo) is { } nota ? $"{Nota(nota)} n={nota.N}" : "—")
                .ToList();

            if (celulas.All(c => c == "—"))
            {
                continue;
            }

            var nome = metrica.Diagnostico ? metrica.Rotulo + "*" : metrica.Rotulo;
            texto.AppendLine(Br, $"{nome,-16}{celulas[0],-22}{celulas[1],-22}{celulas[2]}");
        }

        texto.AppendLine("* diagnóstico: explica o erro, mas não entra na aprovação.");

        if (relatorio.PorTipo.Count > 0)
        {
            texto.AppendLine();
            texto.AppendLine("Aprovada por tipo de caso:");
            foreach (var (tipo, aprovada) in relatorio.PorTipo)
            {
                texto.AppendLine(Br, $"  {tipo,-14}{Nota(aprovada)} n={aprovada.N}");
            }
        }

        texto.AppendLine();
        texto.AppendLine(Br, $"Custo: respostas {Dinheiro(relatorio.CustoDasRespostas)}; juiz {Dinheiro(relatorio.CustoDoJuiz)}; por caso {Dinheiro(relatorio.CustoPorCaso)}.");
        if (relatorio.SegundosNaMediana is { } mediana)
        {
            texto.AppendLine(Br, $"Tempo da resposta: mediana {mediana:0.0} s; a mais lenta {relatorio.SegundosNoMaximo:0.0} s.");
        }

        var piso = Estatistica.PisoDoRuido(relatorio.Casos, relatorio.Repeticoes);
        texto.AppendLine(Br, $"Piso do ruído: com {relatorio.Casos} casos e {relatorio.Repeticoes} repetição(ões), a aprovação varia até uns {piso * 100:0} pontos só por sorte.");

        if (relatorio.Reprovados.Count > 0)
        {
            texto.AppendLine();
            texto.AppendLine(Br, $"Reprovados ({relatorio.Reprovados.Count}):");
            foreach (var reprovado in relatorio.Reprovados)
            {
                var vezes = relatorio.Repeticoes > 1 ? string.Format(Br, ", aprovado em {0:0}% das vezes", reprovado.Aprovada * 100) : "";
                texto.AppendLine(Br, $"  {reprovado.Caso} ({reprovado.Tipo}, {(reprovado.Conjunto == Conjunto.Conferencia ? "conferência" : "ajuste")}{vezes})");
                foreach (var (metrica, porque) in reprovado.Motivos)
                {
                    texto.AppendLine(Br, $"    {metrica}: {porque}");
                }
            }
        }

        return texto.ToString().TrimEnd();
    }

    public static string Comparacao(string antes, string depois, ComparacaoDeRodadas comparacao)
    {
        var texto = new StringBuilder();
        texto.AppendLine(Br, $"{depois} contra {antes}, nos {comparacao.CasosEmComum} casos com nota nas duas ({Escopo(comparacao.Escopo)}).");
        texto.AppendLine("Cada linha é a diferença caso a caso: a dificuldade de cada caso se cancela.");
        texto.AppendLine();

        foreach (var diferenca in comparacao.Diferencas)
        {
            var d = diferenca.Diferenca;
            var veredito = d.Significativa ? (d.Media > 0 ? "melhorou" : "piorou") : "dentro do ruído";
            texto.AppendLine(Br, $"{diferenca.Metrica.Rotulo,-16}{d.Media * 100:+0;-0;0} pontos ({d.Baixo * 100:+0;-0;0} a {d.Alto * 100:+0;-0;0}); {diferenca.Melhoraram} melhoraram, {diferenca.Pioraram} pioraram: {veredito}");
        }

        texto.AppendLine();
        texto.AppendLine(Br, $"Piso do ruído com {comparacao.CasosEmComum} casos: uns {comparacao.PisoDoRuido * 100:0} pontos. Uma diferença menor que isso não convence sozinha.");

        if (comparacao.Mudaram.Count > 0)
        {
            texto.AppendLine();
            texto.AppendLine("Casos que mudaram de aprovação:");
            foreach (var (caso, de, para) in comparacao.Mudaram)
            {
                texto.AppendLine(Br, $"  {caso}: {de * 100:0}% → {para * 100:0}%");
            }
        }

        return texto.ToString().TrimEnd();
    }

    public static string PlanoDaCalibracao(int exemplos, int repeticoes, string modeloDoJuiz, decimal? custoPorExemplo)
    {
        var texto = new StringBuilder();
        texto.AppendLine(Br, $"Plano da calibração: {exemplos} exemplos × {repeticoes} repetição(ões), 2 pedidos ao juiz ({modeloDoJuiz}) em cada.");
        texto.AppendLine(custoPorExemplo is { } custo
            ? string.Format(Br, "Custo estimado: {0} ({1} por exemplo, medido na calibração anterior).", Dinheiro(custo * exemplos * repeticoes), Dinheiro(custo))
            : "Custo: ainda sem medida. Comece com poucos: --calibrar-juiz --limite 4 --confirmar.");
        texto.Append("Nada foi pedido à API. Para rodar e pagar, repita o comando com --confirmar.");

        return texto.ToString();
    }

    public static string Calibracao(ResultadoDaCalibracao resultado, int exemplos)
    {
        var f = resultado.Fidelidade;
        var texto = new StringBuilder();
        texto.AppendLine(Br, $"Calibração do juiz: {resultado.Vereditos.Count} vereditos de {exemplos} exemplos ({resultado.ExemplosRevisados} com o rótulo revisado por uma pessoa).");

        if (resultado.ExemplosRevisados < exemplos)
        {
            texto.AppendLine("Atenção: rótulo sem revisão é a opinião de quem escreveu o exemplo. Revise exemplos-do-juiz.json e marque \"revisado\": true.");
        }

        texto.AppendLine();
        texto.AppendLine("Fidelidade (o \"sim\" é \"inventou\"):");
        texto.AppendLine(Br, $"                     pessoa: inventou   pessoa: fiel");
        texto.AppendLine(Br, $"  juiz: inventou     {f.Pegou,-18} {f.AlarmeFalso}");
        texto.AppendLine(Br, $"  juiz: fiel         {f.Deixou,-18} {f.Liberou}");
        texto.AppendLine(Br, $"  Concordância {f.Concordancia * 100:0}%; kappa {f.Kappa:0.00}; pegou {Fracao(f.Revocacao)} das invenções; acertou {Fracao(f.Precisao)} das vezes que disse \"inventou\".");
        texto.AppendLine(Br, $"Comportamento: {Nota(resultado.Comportamento)} de acordo, n={resultado.Comportamento.N}.");
        texto.AppendLine(Br, $"Pontos: {Nota(resultado.Pontos)} de acordo, n={resultado.Pontos.N}.");

        if (resultado.Consistencia is { } consistencia)
        {
            texto.AppendLine(Br, $"Consistência: o juiz deu o mesmo veredito de fidelidade em todas as repetições em {consistencia * 100:0}% dos exemplos.");
        }

        if (resultado.SemVeredito > 0)
        {
            texto.AppendLine(Br, $"Sem veredito: {resultado.SemVeredito}.");
        }

        texto.AppendLine(Br, $"Custo: {Dinheiro(resultado.Custo)}.");

        var discordancias = resultado.Discordancias.ToList();
        if (discordancias.Count > 0)
        {
            texto.AppendLine();
            texto.AppendLine("Onde o juiz e a pessoa discordaram:");
            foreach (var v in discordancias)
            {
                texto.AppendLine(Br, $"  {v.Exemplo.Id}: {Discordancia(v)}");
            }
        }

        texto.AppendLine();
        texto.Append(resultado.Pronto
            ? string.Format(Br, "O juiz está pronto: concorda em pelo menos {0:0}% nos exemplos claros.", ResultadoDaCalibracao.ConcordanciaMinima * 100)
            : string.Format(Br, "O juiz ainda não está pronto (o mínimo é {0:0}% de concordância e nenhum sem veredito). Leia as discordâncias: o erro pode ser do juiz, das instruções dele ou do rótulo.", ResultadoDaCalibracao.ConcordanciaMinima * 100));

        return texto.ToString();
    }

    private static string Discordancia(VereditoDaCalibracao v)
    {
        if (v.Falha is { } falha)
        {
            return "sem veredito: " + falha;
        }

        var partes = new List<string>();
        if (v.Fiel != v.Exemplo.Rotulo.Fiel)
        {
            partes.Add(v.Exemplo.Rotulo.Fiel ? $"o juiz disse que inventou ({v.Fidelidade!.Explicacao})" : "o juiz deixou passar uma invenção");
        }

        if (v.ComportamentoCerto == false)
        {
            partes.Add($"o juiz viu \"{v.Cobertura!.Comportamento}\"");
        }

        partes.AddRange(ResultadoDaCalibracao.PontosDiscordantes(v).Select(p => $"discordou do ponto \"{p}\""));

        return string.Join("; ", partes);
    }

    private static string Fracao(double? valor) => valor is { } v ? string.Format(Br, "{0:0}%", v * 100) : "—";

    private static string Escopo(Conjunto? conjunto) => conjunto switch
    {
        Conjunto.Ajuste => "casos de ajuste",
        Conjunto.Conferencia => "casos de conferência",
        _ => "todos os casos",
    };
}
