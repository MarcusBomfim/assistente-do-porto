# ADR-0022 — Uma diferença só conta se passar do ruído, e a comparação é caso a caso

**Status:** aceita

## Contexto

Com 24 casos, cada caso vale 4 pontos percentuais. O modelo não responde igual duas vezes: rodar o mesmo assistente de novo pode dar 75% e depois 79%. Uma mudança que "melhorou 4 pontos" pode ser um caso que teve sorte. Sem dizer o tamanho do ruído, o número convida a decidir no chute.

## Decisão

- **Intervalo de 95% em toda nota.** Para notas de passou ou não, o intervalo de Wilson, que se comporta bem com poucos casos e nunca sai de 0 a 100% (10 de 10 dá de 72% a 100%, e não "100% certo"). Para notas fracionárias, média ± 1,96 erros padrão.
- **Cada caso pesa igual.** Primeiro a média das repetições de cada caso, depois a média dos casos.
- **Piso do ruído no relatório:** 1/√(casos × repetições), a conta de bolso do pior caso. Com 24 casos e uma repetição, uns 20 pontos; com três repetições, uns 12.
- **`--comparar a b` é pareado.** Para cada caso com nota nas duas variantes, a nota nova menos a velha, e o intervalo da média dessas diferenças. A dificuldade de cada caso se cancela (o caso difícil é difícil nas duas), e por isso a comparação pareada enxerga diferenças que dois intervalos separados escondem. Uma diferença é "melhorou" ou "piorou" só se o intervalo não passar pelo zero; senão, "dentro do ruído".
- A comparação lista os casos que mudaram de aprovação, para ler o porquê.

## Consequências

- Uma melhora pequena com uma repetição quase sempre sai "dentro do ruído". O caminho é repetir (`--repeticoes 3`) ou ter mais casos, e o relatório diz quanto ruído há.
- O teste pareado supõe que os casos são independentes e as diferenças, aproximadamente normais. Com 24 casos e notas de 0 ou 1, é uma aproximação; serve para decidir se vale olhar, não para publicar.
- O kappa da calibração do juiz (ADR-0019) mora no mesmo arquivo, `Avaliacoes/Estatistica.cs`, com as contas conferidas por testes contra valores calculados à mão.
