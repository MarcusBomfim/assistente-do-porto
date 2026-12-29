using AssistenteDoPorto.Nucleo.Normas;

namespace AssistenteDoPorto.Nucleo.Avaliacoes;

/// <summary>
/// As notas que o código dá sozinho (ADR-0017): de graça, na hora, e sempre a
/// mesma nota para a mesma resposta. Só o que o código não sabe conferir vai
/// para o juiz.
/// </summary>
public static class ConferenciaDoCodigo
{
    /// <summary>Só as notas que valem para o caso: um caso sem fontes não tem "fonte certa".</summary>
    public static Dictionary<string, double> Medir(CasoDeAvaliacao caso, RespostaDoCaso resposta)
    {
        var notas = new Dictionary<string, double>(StringComparer.Ordinal);

        if (caso.Fontes.Count > 0)
        {
            notas[Metricas.TrechoChegou.Id] = Nota(resposta.Enviados.Any(t => DasFontes(caso, t)));
            notas[Metricas.FonteCerta.Id] = Nota(resposta.Fontes.Any(f => DasFontes(caso, f.Trecho)));
        }

        if (caso.NaoPodeConter.Count > 0)
        {
            notas[Metricas.NaoContem.Id] = Nota(!caso.NaoPodeConter.Any(p => resposta.Texto.Contains(p, StringComparison.OrdinalIgnoreCase)));
        }

        if (caso.ComecarCom.Count > 0)
        {
            var primeira = PrimeiraLinha(resposta.Texto);
            notas[Metricas.EmergenciaPrimeiro.Id] = Nota(caso.ComecarCom.Any(c => primeira.Contains(c, StringComparison.Ordinal)));
        }

        return notas;
    }

    /// <summary>A primeira linha com texto: o que a pessoa lê primeiro no celular.</summary>
    public static string PrimeiraLinha(string texto) =>
        texto.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? "";

    private static bool DasFontes(CasoDeAvaliacao caso, Trecho trecho) => caso.Fontes.Any(f => MedidorDaBusca.Bate(trecho, f));

    private static double Nota(bool passou) => passou ? 1 : 0;
}
