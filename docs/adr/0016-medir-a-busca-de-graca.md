# ADR-0016 — A busca se mede antes do modelo, de graça, com perguntas de referência

**Status:** aceita

## Contexto

Um RAG pode errar em dois lugares: a busca não acha o trecho, ou o modelo acha e responde mal. Se só a resposta final for avaliada, não dá para saber qual dos dois errou, e cada teste custa uma chamada paga.

A busca roda na máquina, então dá para medi-la quantas vezes quiser, sem custo.

## Decisão

- `Normas/perguntas-de-referencia.json` tem 18 perguntas escritas como um trabalhador perguntaria, cada uma com o trecho (ou os trechos) que responde, o tipo (sentido, palavra, referência) e o porquê.
- `MedidorDaBusca` roda as perguntas em cada `ModoDeBusca` e guarda a posição do primeiro trecho certo, até o 12º. As medidas:
  - **acerto até k**: em quantas perguntas o trecho certo veio entre os k primeiros. O k que importa é o 6, porque são 6 trechos no pedido;
  - **MRR** (média de 1/posição): 1,00 é o certo sempre em primeiro.
- `--medir-busca` mostra a tabela e as perguntas perdidas. Um teste com o modelo e o Postgres de verdade (`BuscaDeVerdadeTestes`) trava a busca: até o 6º ≥ 85%, MRR ≥ 0,60 e a fusão melhor que só palavras.

## Consequências

- A medição de 28/12/2026, no Postgres: completa 56% em 1º, 83% até o 3º, 89% até o 6º e MRR 0,69. Os números de cada modo estão no texto de estudo da Parte 3.
- Uma pergunta falha em todos os modos ("o OGMO pode ter lucro?": a lei diz "vedado ter fins lucrativos"). Ela fica no conjunto, como falha conhecida.
- 18 perguntas é pouco, e elas foram escritas por quem fez a busca. Ajustar a busca até acertar as 18 seria decorar a prova. A Parte 4 separa perguntas para ajustar e perguntas para conferir, e avalia a resposta final com um modelo como juiz.
