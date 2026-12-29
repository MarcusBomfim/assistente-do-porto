# ADR-0011 — As normas entram como texto conferido e são cortadas pela estrutura delas

**Status:** aceita

## Contexto

O assistente vai responder sobre a Lei 12.815 e a NR-29. A lei chega como página HTML do Planalto, com o texto revogado riscado no meio do que vale. A NR chega como PDF, com cabeçalho em toda página, palavras hifenizadas na quebra de linha e tabelas que se embaralham quando o texto é extraído.

A busca não acha documentos inteiros: acha pedaços. O jeito mais comum de cortar é por tamanho fixo (500 caracteres, com sobreposição). Numa norma, isso corta um item no meio, junta o fim de um artigo com o começo do outro e cria um trecho que ninguém consegue citar.

## Decisão

- Um programa à parte, `ferramentas/ExtrairFontes`, transforma os originais em `fontes/lei-12815.txt` e `fontes/nr-29.txt`, com um parágrafo por linha. O texto revogado sai, e os anexos que viram tabela embaralhada (II, IV e V) ficam de fora. Os `.txt` vão para o git, e o `fontes/LEIA-ME.md` diz de onde vieram, quando, com que SHA-256 e o que foi tirado.
- `Fragmentador` corta pela estrutura:
  - Na lei, um trecho por artigo, com o capítulo, a seção e a subseção no contexto.
  - Na NR, um trecho por grupo de três níveis ("29.16.3" leva junto o "29.16.3.1", o "29.16.3.2" e as alíneas), com o título da seção no contexto.
  - Os anexos entram pelo título, e o glossário com um trecho por termo.
- Um trecho grande demais (o `Limite` é de 1.500 caracteres) vira partes, cortadas entre parágrafos, nunca no meio de um. Da segunda parte em diante, o contexto leva o começo do artigo ou do item ("Art. 40. O trabalho portuário de capatazia…"), e assim o "§ 5º" solto continua dizendo de onde é.
- Cada trecho tem um id estável que diz onde ele está: `lei-12815:art-40#2`, `nr-29:29.16.3`, `nr-29:glossario:portalo`. A busca por referência e a medição usam esse id.
- `Fragmentador.Versao` sobe sempre que o corte muda: o índice antigo fica de outra versão (ADR-0012).

## Consequências

- 411 trechos (97 da lei e 314 da NR), com média de 467 caracteres. O maior tem 1.487.
- Uma citação aponta sempre para um lugar que existe na norma, e o trabalhador consegue conferir.
- A extração é a parte mais frágil: uma mudança no layout do PDF ou da página quebra regras como "linha que começa com 29.x.y é item novo". Os testes do `Fragmentador` rodam nas normas de verdade e pegam isso.
- O que ficou de fora (os três anexos) não é achado. O assistente responde "não achei", em vez de citar uma tabela errada.
