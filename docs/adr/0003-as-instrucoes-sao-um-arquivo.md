# ADR-0003 — As instruções do sistema são um arquivo, e não mudam a cada pedido

**Status:** aceita

## Contexto

As instruções do sistema (`system`) dizem quem o assistente é, para quem fala e o que não deve fazer. É texto em português para ser lido, discutido e mudado com cuidado, como uma norma. Escondido numa string no meio do C#, ele fica difícil de revisar e fácil de mudar sem perceber.

Além disso, o cache de prompt (Parte 8) funciona por prefixo: só reaproveita o que for idêntico, byte a byte, desde o começo do pedido. Uma data, uma hora ou um nome no começo das instruções muda o prefixo a cada pedido e anula o cache.

## Decisão

- As instruções ficam em `src/AssistenteDoPorto.Nucleo/instrucoes-do-sistema.md`, embutido no assembly como recurso.
- O texto é estático: nada de data, hora, nome do usuário ou outra coisa que mude por pedido. O que for variável vai no fim, na mensagem do usuário.
- Ele é escrito para o modelo de agora: diz o objetivo e o porquê das regras, sem ordens em maiúsculas. Os modelos atuais seguem bem instruções em tom normal e exageram quando gritadas.
- Ele diz o que o assistente ainda não sabe: nesta parte, nenhum documento oficial é consultado. Isso muda na Parte 3.

Um teste confere que o texto carrega e que não tem data.

## Consequências

- Mudar o comportamento do assistente é um diff de texto, fácil de revisar.
- Na Parte 4, as avaliações medem o efeito de cada mudança nas instruções. Até lá, mudança de instrução é palpite.
