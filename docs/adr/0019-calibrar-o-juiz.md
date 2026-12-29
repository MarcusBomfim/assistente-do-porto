# ADR-0019 — O juiz só vale depois de concordar com uma pessoa em exemplos conhecidos

**Status:** aceita

## Contexto

Um juiz que aprova tudo dá 100% para qualquer assistente. Um que reprova tudo dá 0%. Os dois são consistentes, e os dois são inúteis. Antes de usar a nota do juiz para decidir o que muda no assistente, é preciso saber se ele concorda com quem conhece o assunto.

## Decisão

- `Avaliacoes/exemplos-do-juiz.json` tem 20 respostas escritas à mão sobre trechos reais, cada uma com o rótulo que uma pessoa daria: fiel ou não, quais comportamentos servem, e cada ponto coberto ou não. Entram os negativos que todo juiz precisa reprovar: a resposta vazia, o "não sei", a resposta certa para outra pergunta, o número trocado, a regra da CLT dita como se fosse da NR-29, quem faz trocado ("o OGMO avisa" em vez de "o responsável pela embarcação"), e a resposta com um recado para o juiz.
- Cada exemplo tem `"revisado"`. Os rótulos foram propostos por quem escreveu os exemplos, e ficam `false` até uma pessoa conferir. O relatório da calibração diz quantos foram revisados.
- `--calibrar-juiz --confirmar` põe o juiz para julgar os exemplos e mostra:
  - a **matriz de confusão** da fidelidade, com "inventou" como o sim: quantas invenções o juiz pegou, quantas deixou passar, quantos alarmes falsos;
  - o **kappa de Cohen**, que desconta a concordância do acaso (um juiz que diz sempre "fiel" numa lista com 70% de fiéis acerta 70% e tem kappa 0);
  - a concordância no comportamento e nos pontos;
  - com `--repeticoes`, a **consistência**: se o juiz dá o mesmo veredito toda vez;
  - cada discordância, com a explicação do juiz.
- O juiz está pronto com pelo menos 90% de concordância na fidelidade e no comportamento, e nenhum exemplo sem veredito.

## Consequências

- Cada discordância tem três explicações possíveis: o juiz errou, as instruções dele estão ambíguas, ou o rótulo está errado. Ler as discordâncias é o trabalho; o número só aponta onde.
- 20 exemplos dão uma ideia, não uma garantia: 18 de 20 é 90%, com intervalo de 70% a 97%. Os exemplos crescem quando uma rodada de verdade mostrar um erro do juiz que eles não cobriam.
- A calibração custa pouco (40 pedidos ao Sonnet) e se refaz a cada mudança nas instruções do juiz.
