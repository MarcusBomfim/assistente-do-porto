# ADR-0009 — O que é do modelo e o que é do código

**Status:** aceita

## Contexto

Ler "dois ternos de estiva amanhã cedo, cada um com seis estivadores e um sinaleiro" exige entender português do jeito que o operador escreve. Isso é com o modelo. Mas boa parte do trabalho em volta é cálculo, regra ou conta, que o código faz melhor: sem custo, sem variação e com teste.

## Decisão

**Do modelo:** entender o texto e dizer o que ele pede, com o trecho de onde tirou.

**Do código:**

- **A data de referência.** O modelo não sabe que dia é hoje. A mensagem traz "Data de referência, no horário de Brasília: terça-feira, 22/12/2026, 14:05", calculada pelo fuso `America/Sao_Paulo` e não pelo da máquina: às 2h30 em UTC do dia 23 ainda é dia 22 no porto. Ela vai na mensagem, e não nas instruções, para as instruções não mudarem a cada pedido (ADR-0003).
- **Os ternos.** O modelo devolve grupos ("2 ternos com 6 estivadores cada": um grupo, quantidade 2), como o operador fala. O código expande e numera: terno 1, terno 2. Pedir ao modelo que repita o mesmo terno várias vezes é pedir tokens de saída para nada e abrir espaço para um terno sair diferente do outro.
- **A categoria.** Se as funções são todas de uma categoria, o código deduz a categoria sem perguntar.
- **Todas as regras** do ADR-0007.

**Como pedir:**

- **O texto do operador vai entre `<requisicao>` e `</requisicao>`**, separado da data de referência, e as instruções dizem que o que está ali é dado a ser lido, não ordem a seguir. É uma primeira defesa contra injeção de prompt; a Parte 7 trata o assunto a fundo, porque marcas não são garantia.
- **Esforço `low`.** É uma leitura curta e repetida, que não pede raciocínio longo. A Parte 4 mede se a qualidade aguenta ou se vale subir.
- **Sem streaming.** O JSON só serve inteiro, e a resposta é curta: o adaptador usa `Create`, que espera o fim. O teto (`max_tokens` de 16 mil) tem folga, porque a saída que não cumpre o esquema também conta para o limite.
- **Uma nova tentativa, só para falha de esquema ou JSON que não se lê.** Recusa e corte não se resolvem repetindo o mesmo pedido. O custo da leitura soma as duas tentativas.
- **Completar é ler de novo.** Quando falta alguma coisa, o operador completa numa linha; o texto completo (o original mais o complemento) é lido do zero. Não há histórico de conversa: cada leitura é independente e conferida contra o texto inteiro.

## Consequências

- O modelo faz uma coisa só, e os testes do código cobrem o resto sem custo.
- A leitura repetida custa a leitura inteira de novo. Para requisições curtas, é barato e simples; se crescer, o cache de prompt da Parte 8 barateia as instruções e o esquema.
