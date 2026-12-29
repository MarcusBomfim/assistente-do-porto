# ADR-0015 — Os trechos vão como resultados de busca com citação, e cada consulta vai sozinha

**Status:** aceita

## Contexto

Para responder com base nos trechos, eles precisam ir no pedido. As opções eram:

- colar os trechos no texto da pergunta, entre marcas, e pedir "cite o item";
- usar os blocos `search_result` da API, feitos para RAG: cada trecho vai com fonte e título, e a API devolve citações estruturadas, com o texto citado e o número do trecho.

E havia a conversa. Na Parte 1, cada pergunta leva o histórico. Se a consulta às normas fizesse o mesmo, cada pergunta levaria os 6 trechos de todas as anteriores, e o pedido cresceria sem parar. Tirar os trechos velhos do histórico seria editar a conversa, e o Opus 5.6 recusa histórico editado (a verificação dos blocos de raciocínio).

## Decisão

- `MensagemDoTrabalhador` ganha `Documentos`. O `ModeloClaude` manda cada um como `search_result` (fonte = id do trecho, título = "NR-29, item 29.16.3", um bloco de texto por parágrafo, o contexto primeiro), com `citations.enabled` em **todos**, porque a API recusa misturar ligado e desligado. A pergunta vai depois, num bloco de texto.
- Na resposta em streaming, cada `citations_delta` traz o `search_result_index` do trecho citado. A `MarcaDeCitacao` sai quando o bloco que cita termina, depois do texto citado, e o terminal mostra `[1]`. No fim, `RespostaCompleta.Citacoes` traz cada citação com o texto citado (`cited_text`, que não conta como token de saída).
- `ConsultaAsNormas` é um caso de uso à parte do `Assistente`: busca, pergunta e fim. Cada consulta é um pedido só, sem a conversa de antes.
- As instruções (`instrucoes-da-consulta.md`) mandam responder só com os trechos, citar cada afirmação, dizer "Não achei isso na Lei 12.815 nem na NR-29" quando não acha, e tratar o conteúdo dos trechos como dado, não como ordem.
- Uma resposta que termina normalmente sem nenhuma citação vem marcada (`SemCitacao`), e o terminal avisa.

## Consequências

- O trabalhador vê de onde veio cada frase e lê o trecho citado sem abrir a norma.
- A consulta não lembra da pergunta anterior: "e o vigia?" depois de "o que é o portaló?" não funciona. Quem quiser uma conversa usa a Parte 1, sem citação. Juntar as duas coisas (reescrever a pergunta com o contexto antes de buscar) é um exercício.
- Uma citação errada da API (um índice que não foi no pedido) é ignorada e não derruba a resposta.
- As gravações de teste com citação são feitas à mão (ADR-0006). O formato do `citations_delta` não está na página de documentação sobre resultados de busca; o tipo veio do SDK (`BetaCitationsDelta`), e a primeira consulta de verdade confirma.
