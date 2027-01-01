# Contrato de receitas · v1

## Uma tarefa, várias saídas

[duplicadas.json](exemplos/duplicadas.json) é uma especificação consumível pelos testes. Contém uma definição de tarefa, as quatro saídas completas esperadas para a mesma entrada e seis entradas que devem ser recusadas. Manter o exemplo como referência independente dos resultados calculados pelo programa.

| Campo | Regra |
| --- | --- |
| `schemaVersion`, `id`, `revision` | Versão do formato, identificador imutável e revisão da receita. Uma revisão de título não perde favoritos. |
| `title`, `summary`, `category`, `aliases`, `tags` | Título em forma de ação, efeito esperado, grupo de navegação e termos pesquisáveis. Os opcionais de uma receita pessoal podem receber valores vazios. |
| `effect` | `read` para leitura, `write` para mudança de dados e `unknown` para conteúdo pessoal não classificado. Nunca anunciar segurança inferida do texto. |
| `parameters` | Lista ordenada de campos com ID, rótulo, tipo, obrigatoriedade, exemplo e restrições. Exemplo é dica visual, sem preenchimento implícito. |
| `variants` | Uma saída por combinação de destino e formato. Informar `output`, `targets` e um `template`, ou referência explícita com um invólucro permitido. |
| `checks` e `reject` | Exemplos positivos com resultado exato e entradas negativas. Dados de teste de autoria, fora do índice de busca. Aceitar sua ausência em receitas pessoais. |

**Destinos** — `fabric.notebook`, `fabric.endpoint`, `fabric.warehouse` e `databricks.notebook`. Receitas pessoais sem plataforma podem declarar `generic` e devem aparecer como “Sem destino definido”. Não tratá-las como compatíveis com um destino estritamente filtrado.

**Saídas** — `pyspark`, `spark-sql`, `python-sql`, `scala` e `tsql`. Para esta versão, “PySQL” é alias de SQL em Python. Manter a preferência de linguagem independente da plataforma. Uma receita de leitura pode ter saída distinta para cada dialeto. Não fazer tradução automática por substituição textual.

## Parâmetros e renderização

1. Parsear uma única vez o corpo em segmentos literais e marcadores delimitados por `{{campo|formato}}`. Não avaliar expressões, loops, imports, scripts ou funções do arquivo. Um trecho pessoal simples entra em modo literal por padrão, inclusive se contiver chaves de Python, JSON ou Jinja. Ativar o modo de modelo explicitamente ao parametrizar.
2. Validar IDs únicos, referências, tipos, combinações de destino e saída e formatos conhecidos. Rejeitar referências circulares e qualquer variante com marcador desconhecido. Não permitir nome de arquivo ou caminho de saída derivado do título digitado.
3. Cada parâmetro é preenchido uma vez, mesmo quando usado várias vezes. Ao trocar variante, reutilizar os valores compatíveis por ID e tipo. Validar novamente para o dialeto atual. Não carregar valores de outra receita ao mudar de tarefa.
4. Renderizar em uma passagem, sem reinterpretar o conteúdo digitado como modelo. A prévia e a cópia consomem a mesma string pronta. Se houver campo inválido, destacar o primeiro, explicar a correção e impedir cópia da saída anterior. Nunca exportar uma saída parcial como código pronto.
5. Rodar casos de referência normalizando apenas CRLF/LF nos testes. Uma mudança legítima de saída requer revisão da expectativa. Não gerar o esperado pelo próprio renderizador testado.

### Tipos mínimos

| Tipo | Entrada e validação propostas para P0 |
| --- | --- |
| `table` | Nome qualificado separado por ponto. Aplicar as regras de cada segmento, sem aceitar segmento vazio. Permitir de 1 a 4 partes no Spark do Fabric, 1 a 3 no Databricks e 1 a 2 em T-SQL nesta entrega. Conferir a convenção do destino na ajuda. |
| `column` | Identificador simples, sem expressões, asteriscos ou qualificadores. |
| `columns` | Uma ou mais colunas, separadas por vírgula, tabulação ou quebra de linha. Aceitar colagem de uma linha do Excel e ignorar uma quebra final. Aparar espaços externos, preservar ordem, rejeitar vazios internos, repetições sem distinguir caixa e nomes reservados na receita. |
| `integer` | Número inteiro com limites estabelecidos pela receita. Para o ranking usar 1 a 1.000. Para a leitura deixar limite opcional com variante de trecho controlada, nunca inserir a palavra “null” no SQL. |
| `path` | Tratar como texto de caminho, sem executar nem acessar. Aceitar espaços, barras e caminho OneLake ou Volume. Escapar por linguagem. Rejeitar quebras de linha e controles. Não usar para guardar credenciais. |

A primeira versão adota nomes simples com letras, dígitos após o primeiro caractere e sublinhado, incluindo letras acentuadas. É um recorte do produto. Para nomes fora dessa faixa, mostrar a limitação sem alterar o valor. Adiar identificadores com espaços internos, pontos literais, crases ou colchetes até haver testes próprios. Valores com nomes reservados da linguagem são delimitados como identificadores pelo formato.

### Formatos do exemplo

- `sparkTable` e `sparkColumns` delimitam **cada** segmento ou coluna com crases. `tsqlTable` e `tsqlColumns` usam colchetes. Tabela é unida por ponto, lista por vírgula e espaço.
- `sparkTablePy` produz o identificador Spark qualificado dentro de uma string Python com aspas duplas. `pyColumns` produz uma sequência de nomes simples como literais Python separados por vírgula e espaço.
- `sparkSqlPython` usa o SQL já renderizado de `deriveFrom` como uma única string Python escapada. No exemplo, o nome de atribuição está em `binding`. É metadado fixo validado como identificador Python, sem avaliação de código. Para o MERGE, dispensar atribuição. Nunca gerar uma f-string com o texto do usuário.
- Para os demais formatos, definir conversores pequenos e tipados com exemplos, incluindo Scala. Para cláusulas opcionais e listas de atribuição no MERGE, usar construtores conhecidos da aplicação. Nenhum formato deve aceitar SQL arbitrário como nome de campo.
- No editor pessoal, a ação “Transformar em parâmetro” deve destacar se o trecho já contém aspas ou delimitadores. Mostrar o resultado antes de salvar. Preservar os literais originais em caso de cancelamento.

## Teste semântico de duplicadas

| loja_id | pedido_id | valor |
| --- | --- | --- |
| 1 | 17 | 10 |
| 1 | 17 | 12 |
| 2 | 17 | 15 |
| 2 | NULL | 3 |
| 2 | NULL | 4 |

Com as duas chaves, a saída esperada em qualquer ordem é `(1, 17, 2)` e `(2, NULL, 2)`. A loja 2 com pedido 17 não entra. Com a chave única `pedido_id`, o grupo 17 passa a ter três linhas. Esse teste detecta a perda de uma coluna da chave e o uso indevido de contagem de coluna anulável.

## Evidência de compatibilidade

Registrar separadamente por destino, versão e formato os níveis “revisado”, “renderização testada” e “executado no runtime”. Uma comparação de strings comprova apenas renderização. Para marcar execução, usar dados fictícios em ambiente de teste autorizado e guardar data, versão, entrada e resultado sem credenciais ou identificadores privados. O aplicativo distribuído permanece offline em todos os níveis.
