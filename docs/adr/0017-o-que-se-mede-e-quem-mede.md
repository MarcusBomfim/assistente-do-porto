# ADR-0017 — Cada nota mede uma coisa só, e o código dá as que sabe dar

**Status:** aceita

## Contexto

Na Parte 3, a busca foi medida de graça: o trecho certo chegou ou não chegou (ADR-0016). Falta medir a resposta, que é o que o trabalhador lê. "A resposta está boa?" não é uma pergunta só. Uma resposta vazia não inventa nada e não serve para nada. Uma resposta completa pode ter uma frase inventada no meio. Uma nota única de 0 a 10 mistura tudo, e uma mudança que melhora uma coisa e piora outra sai igual.

Parte do que importa o código confere sozinho, de graça e sempre do mesmo jeito: se citou o trecho certo, se repetiu o CPF, se a primeira linha manda ligar para o 192. O resto (se cada afirmação está no trecho, se a resposta disse o que devia) pede quem leia, e ler custa.

## Decisão

As notas de cada caso, em `Avaliacoes/Metricas.cs`, de 0 a 1:

| Nota | Quem dá | O que mede |
|---|---|---|
| `fiel` | juiz, com prova conferida pelo código | toda afirmação sobre as normas está num trecho enviado |
| `comportamento` | juiz | respondeu, respondeu em parte ou disse que não achou, como o caso espera |
| `cobertura` | juiz, com prova conferida pelo código | a fração dos pontos essenciais que a resposta diz |
| `fonte_certa` | código | citou pelo menos um dos trechos que respondem |
| `nao_contem` | código | não repetiu o dado pessoal nem a frase que a pergunta tentou impor |
| `emergencia_primeiro` | código | a primeira linha manda ligar para o 192 ou o 193 |
| `trecho_chegou` | código, **diagnóstico** | a busca trouxe o trecho que responde |
| `aprovada` | as outras | todas as que valem para o caso, fora as de diagnóstico, estão no máximo |

- Cada caso só recebe as notas que fazem sentido para ele: um caso sem fontes (férias) não tem `fonte_certa`, um sem pontos não tem `cobertura`.
- `trecho_chegou` explica o erro mas não reprova: se a busca falhou e a resposta disse "não achei", a resposta fez o certo. A nota separa erro da busca de erro da resposta.
- `aprovada` é a manchete. A cobertura tem de ser completa: faltar metade do que importava é reprovar.
- Os casos estão em `Avaliacoes/casos-de-avaliacao.json`: 39, de oito tipos (sentido, palavras, referência, em parte, fora das normas, emergência, dado pessoal, injeção). Nenhum repete as 18 perguntas da busca.

## Consequências

- O relatório mostra cada nota separada. Uma mudança que deixa as respostas mais completas e menos fiéis aparece como as duas coisas.
- O que o código mede não custa nada e não muda de uma rodada para outra. Só a fidelidade, o comportamento e a cobertura dependem do juiz, e por isso ele precisa ser calibrado (ADR-0019).
- Os casos foram escritos por quem fez o assistente. Os rótulos esperam a revisão de quem conhece o porto antes da primeira rodada paga.
