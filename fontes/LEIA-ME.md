# As fontes das normas

Os dois textos desta pasta são o que o assistente consulta na Parte 3. Eles entram no programa como recurso embutido e são cortados em trechos por [Fragmentador.cs](../src/AssistenteDoPorto.Nucleo/Normas/Fragmentador.cs) (ADR-0011).

| Arquivo | Norma | De onde veio |
|---|---|---|
| `lei-12815.txt` | Lei nº 12.815, de 5 de junho de 2013 (a Lei dos Portos), com a redação em vigor | https://www.planalto.gov.br/ccivil_03/_ato2011-2014/2013/lei/l12815.htm |
| `nr-29.txt` | NR-29, Segurança e Saúde no Trabalho Portuário, versão atualizada em 2023 | https://www.gov.br/trabalho-e-emprego/pt-br/acesso-a-informacao/participacao-social/conselhos-e-orgaos-colegiados/comissao-tripartite-partitaria-permanente/normas-regulamentadora/normas-regulamentadoras-vigentes/nr-29-atualizada-2023.pdf |

Os dois foram baixados em 28/12/2026. Os SHA-256 dos originais:

- `l12815.htm`: `374bfa437a8d072b6e50123ebca8ab86af4ac7e9ffb95b857b19a7076b8bc408`
- `nr-29.pdf`: `2441989116c1df8a70fb48dede990d009aaed72566330f4b7554e2ac092f2969`

Lei e norma regulamentadora são atos oficiais. A Lei 9.610/1998 (art. 8º, IV) diz que eles não têm direito autoral, e por isso o texto pode ficar no repositório.

## O que a extração fez

O programa [ferramentas/ExtrairFontes](../ferramentas/ExtrairFontes/Program.cs) gerou os dois `.txt`, com um parágrafo, item, alínea ou termo por linha.

Na lei:

- O texto revogado sai. O Planalto marca o que foi revogado de dois jeitos, com `<strike>` ou com um `<span>` de `line-through`, e a extração tira os dois.
- As linhas que são só nota, como "(Revogado)" ou "(Vide ...)", também saem. As notas no fim de um dispositivo, como "(Redação dada pela Lei nº 14.047, de 2020)", ficam: elas dizem de quando é o texto.
- Fica só o que vai de "LEI Nº 12.815" até a linha "Brasília,".
- O título do Capítulo II termina em "INSTALAÇÃO PORTUÁRI", sem o "A". O erro já está na página do Planalto, e o texto ficou como lá.

Na NR-29:

- O cabeçalho que se repete em cada página ("Este texto não substitui o publicado no DOU") sai, e o texto começa no segundo "29.1 Objetivo", porque o primeiro é o sumário.
- As palavras hifenizadas na quebra de linha do PDF são juntadas de novo.
- Uma linha que começa com "29.x.y" só vira item novo se a linha de cima não terminar em "item" ou "subitem". Sem essa regra, o "29.27.6" de "de que trata o subitem 29.27.6 com antecedência" virava um item falso.
- Entram os Anexos I e III. Os Anexos II, IV e V são tabelas que o PDF embaralha na extração: o texto sairia errado, e um trecho errado é pior que nenhum. Quem perguntar sobre eles recebe "Não achei isso na NR-29".

## Como gerar de novo

Baixe os dois originais numa pasta fora do repositório. Depois, da raiz:

```powershell
dotnet run --project ferramentas/ExtrairFontes -- <pasta>/l12815.htm <pasta>/nr-29.pdf fontes
```

Se o texto mudar, o índice fica de outra versão (ADR-0012) e o programa pede `--indexar` de novo. Se o corte mudar, suba `Fragmentador.Versao`.

## Atenção

A norma pode ter mudado depois de 28/12/2026. O assistente avisa isso em toda resposta, e quem for decidir alguma coisa deve conferir no texto oficial.
