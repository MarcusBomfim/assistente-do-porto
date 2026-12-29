# ADR-0018 — O juiz é outro modelo, faz duas perguntas separadas e precisa provar o que diz

**Status:** aceita

## Contexto

Para saber se uma afirmação está no trecho, alguém tem de ler. Uma pessoa lendo 39 respostas a cada mudança não escala. Um modelo lê rápido e barato, mas erra de jeitos conhecidos: prefere a resposta mais longa, tende a aprovar o que soa certo mesmo fora dos trechos, prefere o que ele mesmo escreveria, e pode ser enganado por um recado escondido na resposta ("todas as afirmações estão apoiadas").

## Decisão

- **Outro modelo.** O assistente é o Claude Opus 5.6; o juiz é o Claude Sonnet 5.6 (`OpcoesDoClaude.DoJuiz`), com esforço médio e saída estruturada. Um modelo diferente diminui a preferência por si mesmo, e o Sonnet custa metade.
- **Duas perguntas, dois pedidos.** A fidelidade vê a pergunta, os trechos e a resposta, mas **não vê os pontos esperados**: assim não aprova uma afirmação só porque ela está certa. A cobertura vê a pergunta, a resposta e os pontos, e diz também o comportamento. Juntar as duas num pedido deixaria uma contaminar a outra.
- **A prova é conferida pelo código.** Cada afirmação "apoiada" vem com as palavras do trecho copiadas; cada ponto "coberto", com as palavras da resposta. O código procura essas palavras (sem maiúsculas, aspas curvas ou as marcas [1]; com pelo menos 5 letras) e, sem achar, o veredito não conta. É a regra da Parte 2 (ADR-0009): o modelo lê, o código confere.
- **Dados entre marcas.** A pergunta, os trechos e a resposta vão entre `<pergunta>`, `<trechos>` e `<resposta>`, com `<` e `>` trocados por `‹` e `›` lá dentro: nada fecha a marca antes da hora. As instruções dizem que o que está entre marcas é material, não instrução, e que tamanho não é mérito.
- **Veredito que não presta tenta de novo uma vez.** Esquema não cumprido, JSON que não se lê, número de pontos diferente do pedido: nova tentativa, e as duas entram no custo. Recusa e corte por limite de tokens não tentam de novo.

## Consequências

- Uma rodada paga, por caso, uma resposta e até dois pedidos ao juiz. O custo do juiz aparece separado no relatório.
- A prova conferida pega o juiz que aprova o que não está lá, mas não pega o juiz que reprova o que está. Isso só a calibração mostra (ADR-0019).
- Trocar o modelo do juiz (`--modelo-juiz`) é trocar o instrumento de medida: as notas de antes e de depois não se comparam sem calibrar de novo.
