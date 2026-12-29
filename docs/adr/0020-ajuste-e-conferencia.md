# ADR-0020 — Os casos se dividem em ajuste e conferência uma vez, e não mudam de lado

**Status:** aceita

## Contexto

Quem muda as instruções do assistente olhando os casos que erraram acaba ajustando o assistente àqueles casos. A nota sobe, e não se sabe se ele melhorou ou se decorou a prova. A Parte 3 avisou disso com as 18 perguntas da busca (ADR-0016).

## Decisão

- Cada caso tem `"conjunto"`: `ajuste` ou `conferencia`. Os de ajuste são os que se olham para decidir mudanças. Os de conferência só rodam no fim, para ver se a melhora vale para casos que ninguém olhou.
- O sorteio foi feito uma vez e gravado no arquivo:
  - dentro de cada tipo, os casos se ordenam pelo SHA-256 de `"conjunto:" + id`;
  - o primeiro terço (arredondado, pelo menos 1 quando o tipo tem 2 ou mais) vai para a conferência.
- O resultado: 24 de ajuste, 15 de conferência, e todo tipo com 2 ou mais casos tem caso nos dois lados. Um sorteio simples, sem separar por tipo, deixou tipos pequenos (emergência, injeção) sem nenhum caso de conferência; por isso a separação é por tipo.
- Um teste refaz a conta e confere o arquivo. Um caso nunca muda de lado. Casos novos são sorteados entre si, pela mesma regra.
- `--avaliar` e `--comparar` usam o ajuste por padrão. `--conjunto conferencia` ou `todos` é para o fim.

## Consequências

- O relatório mostra ajuste e conferência em colunas separadas. Se o ajuste sobe e a conferência não, a mudança decorou.
- 15 casos de conferência é pouco para ver diferenças pequenas (ADR-0022). Serve para pegar uma mudança que só funciona nos casos de ajuste, não para medir uma melhora fina.
- O `_state.json` da pasta das rodadas grava a divisão como `train_ids` e `test_ids`, que é como o relatório em HTML e o `/claude-api hillclimb` a leem.
