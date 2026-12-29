using System.Globalization;
using AssistenteDoPorto.Nucleo.Normas;
using Npgsql;

namespace AssistenteDoPorto.Terminal;

/// <summary>Os comandos da Parte 3 que rodam uma vez e fecham: indexar e medir a busca.</summary>
internal static class Ferramentas
{
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

    public static async Task<int> Indexar(MontagemDasNormas montagem)
    {
        if (montagem.Gerador is null)
        {
            Console.Error.WriteLine(montagem.ProblemaDoModelo);
            return 1;
        }

        var trechos = FontesDasNormas.Trechos;
        var indexador = new Indexador(montagem.Gerador, montagem.Indice, TimeProvider.System);
        var progresso = new Progress<int>(feitos => Console.Write(string.Format(Br, "\r[{0} de {1} trechos com vetor]", feitos, trechos.Count)));

        try
        {
            var resultado = await indexador.Indexar(trechos, progresso);
            Console.WriteLine();
            Console.WriteLine(resultado.JaEstavaEmDia
                ? string.Format(Br, "O índice já estava em dia: {0} trechos, versão {1}. Nada a refazer.", resultado.Trechos, resultado.Versao)
                : string.Format(Br, "{0} trechos indexados em {1:0.0} s, versão {2}. Cortados no limite do modelo: {3}.", resultado.Trechos, resultado.Tempo.TotalSeconds, resultado.Versao, montagem.Gerador.TextosCortados));
            return 0;
        }
        catch (NpgsqlException erro)
        {
            Console.Error.WriteLine($"O banco das normas não respondeu ({erro.Message}). Suba com: docker compose up -d");
            return 1;
        }
    }

    public static async Task<int> MedirBusca(MontagemDasNormas montagem, NormasDaSessao? normas)
    {
        if (normas is null)
        {
            Console.Error.WriteLine(montagem.ProblemaDoModelo);
            return 1;
        }

        if (await normas.Problema(CancellationToken.None) is { } problema)
        {
            Console.Error.WriteLine(problema);
            return 1;
        }

        var medidor = new MedidorDaBusca(normas.Busca);
        var medicoes = new List<MedicaoDaBusca>();

        foreach (var modo in Enum.GetValues<ModoDeBusca>())
        {
            medicoes.Add(await medidor.Medir(PerguntaDeReferencia.Todas, modo));
        }

        Console.WriteLine(ApresentacaoDasNormas.Medicao(medicoes, normas.Consulta.TrechosPorPergunta));
        return 0;
    }
}
