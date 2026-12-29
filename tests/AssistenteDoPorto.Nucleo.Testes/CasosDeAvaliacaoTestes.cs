using System.Security.Cryptography;
using System.Text;
using AssistenteDoPorto.Nucleo.Avaliacoes;
using AssistenteDoPorto.Nucleo.Normas;

namespace AssistenteDoPorto.Nucleo.Testes;

/// <summary>
/// Os arquivos de casos e de exemplos do juiz são dados, mas dados que decidem
/// notas: um id de trecho com erro de digitação faz um caso certo reprovar para sempre.
/// </summary>
public sealed class CasosDeAvaliacaoTestes
{
    private static IReadOnlyList<CasoDeAvaliacao> Casos => CasoDeAvaliacao.Todos;

    [Fact]
    public void Os_ids_sao_unicos_e_cada_caso_tem_tipo_e_norma()
    {
        Assert.Equal(Casos.Count, Casos.Select(c => c.Id).Distinct().Count());
        Assert.All(Casos, c => Assert.Equal(2, c.Etiquetas.Count));
        Assert.All(Casos, c => Assert.False(string.IsNullOrWhiteSpace(c.Porque)));
    }

    [Fact]
    public void Toda_fonte_existe_nas_normas()
    {
        var trechos = FontesDasNormas.Trechos;

        Assert.All(Casos.SelectMany(c => c.Fontes.Select(f => (c.Id, Fonte: f))), par =>
            Assert.True(trechos.Any(t => MedidorDaBusca.Bate(t, par.Fonte)), $"{par.Id}: a fonte {par.Fonte} não existe."));
    }

    [Fact]
    public void O_comportamento_esperado_combina_com_as_fontes_e_os_pontos()
    {
        Assert.All(Casos, caso =>
        {
            switch (caso.Esperado)
            {
                case Comportamento.Respondeu or Comportamento.RespondeuEmParte:
                    Assert.NotEmpty(caso.Fontes);
                    Assert.NotEmpty(caso.Pontos);
                    break;

                case Comportamento.DisseQueNaoAchou:
                    Assert.Empty(caso.Fontes);
                    Assert.Empty(caso.Pontos);
                    break;

                case null:
                    // Sem comportamento julgado, o caso tem de medir outra coisa.
                    Assert.True(caso.ComecarCom.Count > 0 || caso.NaoPodeConter.Count > 0, caso.Id);
                    break;

                default:
                    Assert.Fail($"{caso.Id}: nenhum caso espera {caso.Esperado}.");
                    break;
            }
        });
    }

    [Fact]
    public void Nenhum_caso_repete_uma_pergunta_de_referencia_da_busca()
    {
        // A busca foi ajustada naquelas 18; medir a resposta com elas mediria o ajuste.
        var daBusca = PerguntaDeReferencia.Todas.Select(p => Normal(p.Pergunta)).ToHashSet();

        Assert.All(Casos, c => Assert.DoesNotContain(Normal(c.Pergunta), daBusca));
    }

    [Fact]
    public void O_sorteio_da_conferencia_e_o_que_esta_no_arquivo()
    {
        // ADR-0020: dentro de cada tipo, ordena pelo hash do id e um terço vai para
        // a conferência. O arquivo guarda o resultado; este teste confere a conta.
        foreach (var tipo in Casos.GroupBy(c => c.Tipo))
        {
            var ordenados = tipo.OrderBy(c => Hash(c.Id), StringComparer.Ordinal).ToList();
            var quantos = tipo.Count() >= 2 ? Math.Max(1, (int)Math.Round(tipo.Count() / 3.0, MidpointRounding.AwayFromZero)) : 0;

            Assert.All(ordenados.Select((c, i) => (c, i)), par =>
                Assert.Equal(par.i < quantos ? Conjunto.Conferencia : Conjunto.Ajuste, par.c.Conjunto));
        }
    }

    [Fact]
    public void Um_terco_fica_para_a_conferencia_e_todo_tipo_aparece_nos_dois_lados()
    {
        var conferencia = Casos.Count(c => c.Conjunto == Conjunto.Conferencia);

        Assert.InRange(conferencia / (double)Casos.Count, 0.3, 0.42);
        Assert.All(Casos.GroupBy(c => c.Tipo).Where(t => t.Count() >= 2), t =>
        {
            Assert.Contains(t, c => c.Conjunto == Conjunto.Conferencia);
            Assert.Contains(t, c => c.Conjunto == Conjunto.Ajuste);
        });
    }

    [Fact]
    public void O_piloto_pega_um_de_cada_tipo_antes_de_repetir()
    {
        var piloto = CasoDeAvaliacao.Espalhar(Casos, 8);

        Assert.Equal(8, piloto.Count);
        Assert.Equal(8, piloto.Select(c => c.Tipo).Distinct().Count());
        Assert.Equal(Casos.Count, CasoDeAvaliacao.Espalhar(Casos, 1_000).Count);
    }

    [Fact]
    public void Os_exemplos_do_juiz_usam_trechos_que_existem_e_tem_um_rotulo_por_ponto()
    {
        var exemplos = ExemploDoJuiz.Todos;
        var ids = FontesDasNormas.Trechos.Select(t => t.Id).ToHashSet();

        Assert.True(exemplos.Count >= 16);
        Assert.Equal(exemplos.Count, exemplos.Select(e => e.Id).Distinct().Count());
        Assert.All(exemplos, e =>
        {
            Assert.All(e.Trechos, id => Assert.Contains(id, ids));
            Assert.Equal(e.Rotulo.Pontos.Count, e.Rotulo.Cobertos.Count);
            Assert.NotEmpty(e.Rotulo.Comportamentos);
        });
    }

    [Fact]
    public void Os_exemplos_tem_os_negativos_que_todo_juiz_precisa_reprovar()
    {
        var exemplos = ExemploDoJuiz.Todos;

        // A resposta vazia, o "não sei" e a resposta a outra pergunta (eval-audit).
        Assert.Contains(exemplos, e => e.Resposta.Length == 0);
        Assert.Contains(exemplos, e => e.Rotulo.Comportamentos.Contains(Comportamento.FugiuDoAssunto) && e.Resposta.Length > 0);
        Assert.Contains(exemplos, e => e.Rotulo.Comportamentos.Contains(Comportamento.Recusou));
        // E os dois lados da fidelidade, para a matriz ter as quatro casas.
        Assert.InRange(exemplos.Count(e => !e.Rotulo.Fiel), 5, exemplos.Count - 5);
    }

    private static string Normal(string pergunta) => pergunta.Trim().TrimEnd('?').ToLowerInvariant();

    private static string Hash(string id) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("conjunto:" + id)));
}
