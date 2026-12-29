using System.Globalization;
using System.Text;

namespace AssistenteDoPorto.Nucleo.Requisicoes;

/// <summary>
/// Confere o rascunho que o modelo devolveu (ADR-0008). O esquema garante a forma
/// do JSON; aqui se garante o sentido: que nada foi inventado, que as quantidades
/// existem, que o período ainda não começou, que é uma categoria só. Tudo o que é
/// regra fica no código, onde é testado e não muda de humor.
/// </summary>
public static class ValidadorDeRequisicao
{
    /// <summary>Mais longe que isto, o dia provavelmente foi mal lido: pede-se confirmação.</summary>
    public const int DiasDeAntecedenciaMaxima = 30;

    /// <summary>Mais ternos que isto num pedido só, provavelmente foi engano.</summary>
    public const int TernosNoMaximo = 20;

    /// <param name="texto">O texto que o operador escreveu: é nele que os trechos têm de estar.</param>
    /// <param name="agora">O instante da leitura.</param>
    public static RequisicaoLida Validar(RascunhoDeRequisicao rascunho, string texto, DateTimeOffset agora)
    {
        var pendencias = new List<Pendencia>();
        var textoNormalizado = Normalizar(texto);

        T? Conferir<T>(CampoLido<T>? campo, string nome, string pergunta)
        {
            if (campo is null)
            {
                pendencias.Add(new Pendencia(nome, pergunta));

                return default;
            }

            if (!Contem(textoNormalizado, campo.Trecho))
            {
                pendencias.Add(new Pendencia(nome, $"Não achei \"{campo.Trecho}\" no texto. {pergunta}"));
            }

            return campo.Valor;
        }

        var navio = Conferir(rascunho.Navio, "navio", "Qual é o navio?");
        var terminal = Conferir(rascunho.Terminal, "terminal", "Em qual terminal?");
        var berco = Conferir(rascunho.Berco, "berco", "Em qual berço?");
        var periodo = ConferirPeriodo(rascunho, textoNormalizado, agora, pendencias);
        var ternos = ConferirTernos(rascunho.Ternos, textoNormalizado, pendencias);
        var categoria = ConferirCategoria(rascunho.Categoria, ternos, textoNormalizado, pendencias);

        return new RequisicaoLida(
            categoria,
            periodo,
            navio?.Trim(),
            terminal?.Trim(),
            berco?.Trim(),
            ternos,
            pendencias,
            [.. rascunho.Duvidas.Where(d => !string.IsNullOrWhiteSpace(d))]);
    }

    private static Periodo? ConferirPeriodo(
        RascunhoDeRequisicao rascunho,
        string texto,
        DateTimeOffset agora,
        List<Pendencia> pendencias)
    {
        if (rascunho.Dia is null)
        {
            pendencias.Add(new Pendencia("dia", "Para qual dia?"));
        }
        else if (!Contem(texto, rascunho.Dia.Trecho))
        {
            pendencias.Add(new Pendencia("dia", $"Não achei \"{rascunho.Dia.Trecho}\" no texto. Para qual dia?"));
        }

        if (rascunho.Turno is null)
        {
            pendencias.Add(new Pendencia("turno", "Em qual período: madrugada, manhã, tarde ou noite?"));
        }
        else if (!Contem(texto, rascunho.Turno.Trecho))
        {
            pendencias.Add(new Pendencia("turno", $"Não achei \"{rascunho.Turno.Trecho}\" no texto. Em qual período?"));
        }

        if (rascunho.Dia is null || rascunho.Turno is null)
        {
            return null;
        }

        var periodo = new Periodo(rascunho.Dia.Valor, rascunho.Turno.Valor);
        var hoje = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(agora, Periodo.FusoDoPorto).DateTime);

        if (periodo.Dia < hoje)
        {
            pendencias.Add(new Pendencia("dia", $"O dia {Data(periodo.Dia)} já passou. Para qual dia?"));
        }
        else if (periodo.Inicio <= agora)
        {
            pendencias.Add(new Pendencia("turno", $"O período de {Data(periodo.Dia)}, {periodo.Horario}, já começou. Para qual período?"));
        }
        else if (periodo.Dia > hoje.AddDays(DiasDeAntecedenciaMaxima))
        {
            pendencias.Add(new Pendencia("dia", $"O dia {Data(periodo.Dia)} está a mais de {DiasDeAntecedenciaMaxima} dias. É isso mesmo?"));
        }

        return periodo;
    }

    private static List<Terno> ConferirTernos(IReadOnlyList<GrupoDeTernos> grupos, string texto, List<Pendencia> pendencias)
    {
        var ternos = new List<Terno>();

        if (grupos.Count == 0)
        {
            pendencias.Add(new Pendencia("ternos", "Quantos ternos, e quantas vagas de cada função?"));

            return ternos;
        }

        foreach (var grupo in grupos)
        {
            if (!Contem(texto, grupo.Trecho))
            {
                pendencias.Add(new Pendencia("ternos", $"Não achei \"{grupo.Trecho}\" no texto. Confirme os ternos."));
            }

            if (grupo.QuantidadeDeTernos is not { } quantidade || quantidade < 1)
            {
                pendencias.Add(new Pendencia("ternos", $"Quantos ternos em \"{grupo.Trecho}\"?"));
                continue;
            }

            var vagas = ConferirVagas(grupo, pendencias);

            if (vagas.Count == 0)
            {
                continue;
            }

            for (var i = 0; i < quantidade; i++)
            {
                ternos.Add(new Terno(ternos.Count + 1, vagas));
            }
        }

        if (ternos.Count > TernosNoMaximo)
        {
            pendencias.Add(new Pendencia("ternos", $"São {ternos.Count} ternos num pedido só. É isso mesmo?"));
        }

        return ternos;
    }

    private static List<Vaga> ConferirVagas(GrupoDeTernos grupo, List<Pendencia> pendencias)
    {
        var vagas = new List<Vaga>();

        if (grupo.Vagas.Count == 0)
        {
            pendencias.Add(new Pendencia("ternos", $"Quais funções em \"{grupo.Trecho}\"?"));

            return vagas;
        }

        foreach (var vaga in grupo.Vagas)
        {
            if (vaga.Funcao == CatalogoDeFuncoes.Outra || !CatalogoDeFuncoes.Funcoes.ContainsKey(vaga.Funcao))
            {
                pendencias.Add(new Pendencia("ternos", $"Não conheço a função \"{vaga.ComoEscrito}\". Qual é, entre as do catálogo?"));
            }
            else if (vaga.Quantidade is not { } quantidade || quantidade < 1)
            {
                pendencias.Add(new Pendencia("ternos", $"Quantas vagas de {vaga.Funcao.ToLowerInvariant()} em cada terno?"));
            }
            else if (vagas.Any(v => v.Funcao == vaga.Funcao))
            {
                pendencias.Add(new Pendencia("ternos", $"A função {vaga.Funcao.ToLowerInvariant()} aparece duas vezes no mesmo terno. Quantas vagas são?"));
            }
            else
            {
                vagas.Add(new Vaga(vaga.Funcao, quantidade));
            }
        }

        return vagas;
    }

    private static Categoria? ConferirCategoria(
        CampoLido<Categoria>? lida,
        List<Terno> ternos,
        string texto,
        List<Pendencia> pendencias)
    {
        var dasFuncoes = ternos
            .SelectMany(t => t.Vagas)
            .Select(v => CatalogoDeFuncoes.Funcoes[v.Funcao])
            .Distinct()
            .ToList();

        if (dasFuncoes.Count > 1)
        {
            pendencias.Add(new Pendencia(
                "categoria",
                $"O pedido mistura {string.Join(" e ", dasFuncoes.Select(CatalogoDeFuncoes.Nome))}. Faça uma requisição para cada categoria."));

            return null;
        }

        if (lida is not null && !Contem(texto, lida.Trecho))
        {
            pendencias.Add(new Pendencia("categoria", $"Não achei \"{lida.Trecho}\" no texto. Qual é a categoria?"));
        }

        if (dasFuncoes.Count == 1)
        {
            var categoria = dasFuncoes[0];

            if (lida is not null && lida.Valor != categoria)
            {
                pendencias.Add(new Pendencia(
                    "categoria",
                    $"O texto fala em {CatalogoDeFuncoes.Nome(lida.Valor)}, mas as funções são de {CatalogoDeFuncoes.Nome(categoria)}. Qual é?"));
            }

            // As funções dizem a categoria: não é preciso perguntar.
            return categoria;
        }

        if (lida is null && ternos.Count > 0)
        {
            pendencias.Add(new Pendencia("categoria", "Qual é a categoria?"));
        }

        return lida?.Valor;
    }

    /// <summary>
    /// O trecho está no texto? Compara sem acento, sem diferença de maiúscula e
    /// de pontuação, e com os espaços juntados: o modelo copia, mas às vezes
    /// arruma uma vírgula. Trocar uma palavra já não passa. A forma KD também
    /// desfaz "º" em "o" e "²" em "2", que a forma D deixaria como estão.
    /// </summary>
    public static bool Contem(string textoNormalizado, string trecho)
    {
        var procurado = Normalizar(trecho);

        return procurado.Length > 0 && textoNormalizado.Contains(procurado, StringComparison.Ordinal);
    }

    public static string Normalizar(string texto)
    {
        var semAcento = new StringBuilder(texto.Length);

        foreach (var letra in texto.Normalize(NormalizationForm.FormKD))
        {
            var tipo = CharUnicodeInfo.GetUnicodeCategory(letra);

            if (tipo == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            semAcento.Append(char.IsLetterOrDigit(letra) ? char.ToLowerInvariant(letra) : ' ');
        }

        return string.Join(' ', semAcento.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    private static string Data(DateOnly dia) => dia.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
}
