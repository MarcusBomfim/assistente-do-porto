namespace AssistenteDoPorto.Nucleo.Testes;

/// <summary>Requisições de exemplo, inventadas, e o JSON que o modelo devolveria para elas.</summary>
internal static class Exemplos
{
    public const string TextoCompleto =
        "Preciso de 2 ternos de estiva amanhã de manhã pro navio Atlântico Sul, Terminal Cais Leste, berço 4. " +
        "Cada terno com 6 estivadores, 1 sinaleiro e 1 contramestre.";

    public const string JsonCompleto = """
        {
          "categoria": { "valor": "estiva", "trecho": "ternos de estiva" },
          "dia": { "valor": "2026-12-23", "trecho": "amanhã" },
          "turno": { "valor": "manha", "trecho": "de manhã" },
          "navio": { "valor": "Atlântico Sul", "trecho": "navio Atlântico Sul" },
          "terminal": { "valor": "Terminal Cais Leste", "trecho": "Terminal Cais Leste" },
          "berco": { "valor": "4", "trecho": "berço 4" },
          "ternos": [
            {
              "quantidade_de_ternos": 2,
              "vagas": [
                { "funcao": "Estivador", "como_escrito": "estivadores", "quantidade": 6 },
                { "funcao": "Sinaleiro", "como_escrito": "sinaleiro", "quantidade": 1 },
                { "funcao": "Contramestre de terno", "como_escrito": "contramestre", "quantidade": 1 }
              ],
              "trecho": "2 ternos de estiva"
            }
          ],
          "duvidas": []
        }
        """;

    public const string TextoSemDiaNemBerco = "Dois ternos de estiva de manhã no Atlântico Sul, Cais Leste, com 6 estivadores cada.";

    public const string JsonSemDiaNemBerco = """
        {
          "categoria": { "valor": "estiva", "trecho": "ternos de estiva" },
          "dia": null,
          "turno": { "valor": "manha", "trecho": "de manhã" },
          "navio": { "valor": "Atlântico Sul", "trecho": "Atlântico Sul" },
          "terminal": { "valor": "Cais Leste", "trecho": "Cais Leste" },
          "berco": null,
          "ternos": [
            {
              "quantidade_de_ternos": 2,
              "vagas": [ { "funcao": "Estivador", "como_escrito": "estivadores", "quantidade": 6 } ],
              "trecho": "Dois ternos de estiva"
            }
          ],
          "duvidas": ["O texto não diz o dia."]
        }
        """;
}
