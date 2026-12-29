# ADR-0021 — A rodada mostra o plano antes de gastar, grava cada caso e retoma de onde parou

**Status:** aceita

## Contexto

Uma rodada faz dezenas de pedidos pagos. A rede cai, a API fica sobrecarregada, o limite de uso estoura, alguém aperta Ctrl+C. Uma rodada que perde tudo quando cai paga duas vezes. Uma que conta a falha como nota zero mede a rede, não o assistente. E uma que roda sem dizer quanto vai custar tira de quem paga a decisão de pagar.

## Decisão

- **Plano antes, `--confirmar` para gastar.** Sem `--confirmar`, `--avaliar` e `--calibrar-juiz` mostram quantos casos e quantos pedidos, e a estimativa de custo medida em rodadas anteriores. Antes da primeira rodada não há medida: o plano manda rodar o piloto (`--limite 8`, um caso de cada tipo), que mede o custo de verdade.
- **O formato é o das ferramentas que já existem.** Em `.claude/hillclimb/norma/`: `_state.json` (as métricas e a divisão), e uma pasta por variante (`baseline`, `v1`...), com `results.jsonl`, `errors.jsonl` e `traces/<caso>_rep<n>.json`. O relatório em HTML da skill `claude-api` e o `/claude-api hillclimb` leem isso sem adaptação. Uma pasta com outro nome o relatório ignora; por isso o nome da variante é conferido.
- **A resposta é a do /norma.** A rodada chama a mesma `ConsultaAsNormas` que o terminal usa: mede o que o trabalhador recebe, e não uma cópia que pode ficar diferente.
- **Cada caso é gravado assim que termina, e um caso com nota não se refaz.** A chave é (caso, repetição).
- **A resposta é guardada antes do juiz** (`respostas.jsonl`). Se o juiz falhar, a próxima rodada julga a resposta guardada sem pagar outra.
- **Falha não é nota zero.** O que não deu nota vai para `errors.jsonl`, com a classe (`api_error`, `timeout`, `judge_error`, `judge_substitution`), as tentativas e o que já foi cobrado, e não ocupa o lugar do caso: a próxima rodada tenta de novo. Quando o caso ganha nota, a falha passa para `errors-superados.jsonl`, onde o custo continua contado.
- **Fora da média, mas contadas:** resposta cortada no limite de tokens (`truncated`) e resposta da reserva de recusa (`outro_modelo`, ADR-0004). Nenhuma das duas é do modelo avaliado respondendo inteiro.
- **Quem respondeu é conferido.** Um veredito de outro modelo que não o juiz calibrado vira falha, e não nota.
- **Erro passageiro espera e tenta de novo:** limite de uso, API fora, sem conexão; até 3 tentativas, com espera de 2 s, 4 s... cada uma sorteada entre a metade e uma vez e meia, para os casos que falharam juntos não voltarem juntos. **Erro que vale para todos para a rodada:** sem credencial, sem crédito, pedido inválido.
- **Teto por caso:** 5 minutos para a resposta, o juiz e as esperas. Passou, vira falha e o próximo segue.
- 4 casos ao mesmo tempo, por padrão (`--paralelos`).

## Consequências

- Vão para o Git as notas (`results.jsonl`, `errors.jsonl`, `_state.json`); as conversas e as respostas inteiras ficam na máquina (`.gitignore`). A Parte 8 usa as notas guardadas para o CI comparar.
- Interromper com Ctrl+C não perde nada do que terminou. Rodar o mesmo comando continua.
- O custo de uma falha não some: está no arquivo de falhas, ou no de superadas.
