# ADR-0012 — Os vetores são feitos na máquina, por um modelo aberto, e o índice tem versão

**Status:** aceita

## Contexto

A busca por sentido precisa de um modelo de embeddings, que transforma cada texto num vetor. Os pontos a decidir:

- **Onde roda.** Uma API de embeddings cobra por texto e manda o texto para fora. Aqui, o texto são normas públicas, mas a pergunta é do trabalhador, e na Parte 7 ela pode trazer dado pessoal.
- **Língua.** As normas e as perguntas são em português, e muitos modelos pequenos são só de inglês.
- **Troca.** Vetores de modelos diferentes não se comparam. Se o modelo muda e o índice não, a busca devolve qualquer coisa sem dar erro nenhum.

## Decisão

- O modelo é o `intfloat/multilingual-e5-small`, com licença MIT, 384 dimensões e treino em mais de 100 línguas. Ele roda pelo ONNX Runtime no projeto `AssistenteDoPorto.Embeddings`, o único que conhece o ONNX. O núcleo só vê `IGeradorDeEmbeddings`.
- O modelo não vai para o git (470 MB). `ferramentas/baixar-modelo.ps1` baixa de um commit fixo do Hugging Face e confere o SHA-256 de cada arquivo antes de guardar: um modelo é código que roda na máquina.
- O que o e5 exige, e que fica escrito em `GeradorE5`:
  - O prefixo `query: ` na pergunta e `passage: ` no trecho.
  - A numeração do fairseq: o tokenizador SentencePiece dá os números um abaixo do que o modelo espera. Esquecer isso não dá erro, só vetores sem sentido.
  - A média dos vetores dos pedaços de verdade (máscara 1), normalizada para tamanho 1.
  - No máximo 512 tokens. O que passa é cortado e contado em `TextosCortados`.
- A versão do índice é `modelo/dimensões/fragmentador-N/sha256 dos trechos` (12 primeiros caracteres), guardada no próprio índice. `Indexador.Indexar` não refaz nada se a versão é a mesma. A sessão confere a versão antes da primeira busca e, se não bate, pede `--indexar`.

## Consequências

- A busca é de graça e funciona sem internet. No Ryzen 5 5600, os 411 trechos levam cerca de 33 s, e uma pergunta, alguns milissegundos.
- O e5 aperta as notas: o trecho certo sai com 0,87 de cosseno, e os errados com 0,79 a 0,81. Por isso a busca usa a posição, e não um corte por nota (ADR-0014).
- Trocar de modelo é mudar uma classe e reindexar. A versão garante que ninguém esquece de reindexar.
- Os testes com o modelo de verdade são pulados na máquina sem ele, e falham no CI, onde ele vem do cache.
