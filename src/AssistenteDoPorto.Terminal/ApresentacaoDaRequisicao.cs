using System.Globalization;
using System.Text;
using AssistenteDoPorto.Nucleo.Requisicoes;

namespace AssistenteDoPorto.Terminal;

/// <summary>Escreve a requisição lida do jeito que o operador confere: o que entendeu, e o que falta.</summary>
internal static class ApresentacaoDaRequisicao
{
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

    public static string Escrever(RequisicaoLida requisicao)
    {
        var texto = new StringBuilder();
        string OuFalta(string? valor) => valor ?? "(falta)";

        texto.AppendLine(Br, $"Categoria: {OuFalta(requisicao.Categoria is { } categoria ? CatalogoDeFuncoes.Nome(categoria) : null)}");
        texto.AppendLine(Br, $"Período: {OuFalta(requisicao.Periodo is { } periodo ? Periodo(periodo) : null)}");
        texto.AppendLine(Br, $"Navio: {OuFalta(requisicao.Navio)}");
        texto.AppendLine(Br, $"Local: {OuFalta(requisicao.Terminal)}, berço {OuFalta(requisicao.Berco)}");

        if (requisicao.Ternos.Count == 0)
        {
            texto.AppendLine("Ternos: (falta)");
        }

        foreach (var terno in requisicao.Ternos)
        {
            texto.AppendLine(Br, $"Terno {terno.Numero}: {Vagas(terno.Vagas)}");
        }

        if (requisicao.Ternos.Count > 1)
        {
            texto.AppendLine(Br, $"No total: {Vagas(requisicao.VagasPorFuncao)}");
        }

        foreach (var duvida in requisicao.Duvidas)
        {
            texto.AppendLine(Br, $"Dúvida do leitor: {duvida}");
        }

        if (requisicao.Pronta)
        {
            texto.AppendLine();
            texto.AppendLine("Requisição pronta. Nesta parte ela não vai para lugar nenhum: gravar fica para a Parte 6, com a sua aprovação.");
        }
        else
        {
            texto.AppendLine();
            texto.AppendLine(requisicao.Pendencias.Count == 1 ? "Falta uma coisa:" : $"Faltam {requisicao.Pendencias.Count} coisas:");

            foreach (var pendencia in requisicao.Pendencias)
            {
                texto.AppendLine(Br, $"- {pendencia.Pergunta}");
            }
        }

        return texto.ToString().TrimEnd();
    }

    private static string Periodo(Periodo periodo)
    {
        var turno = periodo.Turno switch
        {
            Turno.Madrugada => "madrugada",
            Turno.Manha => "manhã",
            Turno.Tarde => "tarde",
            Turno.Noite => "noite",
            _ => throw new ArgumentOutOfRangeException(nameof(periodo)),
        };

        return $"{periodo.Dia.ToString("dd/MM/yyyy (dddd)", Br)}, {turno}, {periodo.Horario}";
    }

    private static string Vagas(IEnumerable<Vaga> vagas) =>
        string.Join(", ", vagas.Select(v => $"{v.Quantidade} × {v.Funcao.ToLowerInvariant()}"));
}
