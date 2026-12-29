# ADR-0014 — As duas buscas se juntam pela posição, e o que a pergunta cita vem primeiro

**Status:** aceita

## Contexto

A busca por sentido acha "o vigia tem direito a uma cadeira?" no item que fala de "assento com encosto", sem nenhuma palavra em comum. A busca por palavras acha "29.16.3" e "portaló", que o modelo de embeddings não distingue bem. Cada uma acerta onde a outra erra, e a pergunta é como juntar as duas.

As notas não se comparam: o cosseno vai de 0,79 a 0,87, e o `ts_rank_cd` vai de 0,001 a 0,5. Somar ou tirar média exigiria calibrar pesos, que mudam com o modelo e com o texto.

E há a pergunta que já diz o endereço: "o que diz o item 29.16.3?". Nas duas buscas, o 29.16.3 disputa com todo trecho que fala de contêiner, e na medição ele chegou a ficar em 5º lugar.

## Decisão

- **Fusão por posição recíproca (RRF):** cada trecho soma `1 / (60 + posição)` em cada busca em que aparece. As notas são ignoradas, e só a ordem conta. Quem aparece nas duas buscas passa quem aparece numa só. O K = 60 vem do artigo original (Cormack et al., 2009) e não foi ajustado aqui.
- Cada busca traz 20 candidatos, e vão 6 trechos para o modelo.
- **Referência primeiro:** `Referencias.Na` acha na pergunta "item 29.x.y", "art. N", "artigo Nº-A" e "anexo III". Esses trechos vêm na frente, com todas as partes, e marcados como "a pergunta citou". O resto da lista vem da fusão, sem repetir. Um artigo de outra lei ("art. 7º da Lei 8.213") não conta.
- `ModoDeBusca` deixa medir cada peça sozinha (Completa, Híbrida, Sentido, Palavras), e o `/busca` mostra a posição de cada trecho em cada busca.

## Consequências

- Na medição (ADR-0016), a busca completa tem o melhor acerto até o 3º e até o 6º, e empata no MRR com a busca só por sentido. A referência levou o "item 29.16.3" do 5º lugar para o 1º.
- A busca só por sentido acerta mais vezes em 1º lugar (61%) e erra mais no total (78% até o 6º). A fusão troca um pouco do 1º lugar por menos perguntas perdidas, e com 6 trechos no pedido isso compensa.
- Uma pergunta que cita "o item 29.16" (dois níveis, uma seção inteira) não vira referência: seria um pedido com dezenas de trechos.
