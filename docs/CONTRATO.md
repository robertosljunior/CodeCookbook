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
| `review` | Obrigatório nas escritas do catálogo. Traz as precondições a conferir, um aviso e, se houver, um diagnóstico com variantes próprias que só leem. |
| `checks` e `reject` | Exemplos positivos com resultado exato e entradas negativas. `expectDiagnostic` guarda o texto exato do diagnóstico. Dados de teste de autoria, fora do índice de busca. Aceitar sua ausência em receitas pessoais. |

**Destinos** — `fabric.python` (notebook Python sem Spark), `fabric.notebook` (notebook Spark), `fabric.endpoint`, `fabric.warehouse` e `databricks.notebook`. Receitas pessoais sem plataforma podem declarar `generic` e devem aparecer como “Sem destino definido”. Não tratá-las como compatíveis com um destino estritamente filtrado.

**Saídas** — `python` (sem Spark, no destino `fabric.python`), `pyspark`, `spark-sql`, `python-sql`, `scala` e `tsql`. Receitas pessoais também aceitam `text`, mostrada como “Outra linguagem”. Para esta versão, “PySQL” é alias de SQL em Python. Manter a preferência de linguagem independente da plataforma. Uma receita de leitura pode ter saída distinta para cada dialeto. Não fazer tradução automática por substituição textual.

## Parâmetros e renderização

1. Parsear uma única vez o corpo em segmentos literais e marcadores delimitados por `{{campo|formato}}`. Não avaliar expressões, loops, imports, scripts ou funções do arquivo. Um trecho pessoal simples entra em modo literal por padrão, inclusive se contiver chaves de Python, JSON ou Jinja. Ativar o modo de modelo explicitamente ao parametrizar. Nesse modo, `{{!campo|formato}}` representa o texto literal `{{campo|formato}}`.
2. Validar IDs únicos, referências, tipos, combinações de destino e saída e formatos conhecidos. Rejeitar referências circulares e qualquer variante com marcador desconhecido. Não permitir nome de arquivo ou caminho de saída derivado do título digitado.
3. Cada parâmetro é preenchido uma vez, mesmo quando usado várias vezes. Ao trocar variante, reutilizar os valores compatíveis por ID e tipo. Validar novamente para o dialeto atual. Não carregar valores de outra receita ao mudar de tarefa.
4. Renderizar em uma passagem, sem reinterpretar o conteúdo digitado como modelo. A prévia e a cópia consomem a mesma string pronta. Se houver campo inválido, destacar o primeiro, explicar a correção e impedir cópia da saída anterior. Nunca exportar uma saída parcial como código pronto.
5. Rodar casos de referência normalizando apenas CRLF/LF nos testes. Uma mudança legítima de saída requer revisão da expectativa. Não gerar o esperado pelo próprio renderizador testado.

### Tipos mínimos

| Tipo | Entrada e validação |
| --- | --- |
| `table` | Nome qualificado separado por ponto. Aplicar as regras de cada segmento, sem aceitar segmento vazio. Permitir de 1 a 4 partes no Spark do Fabric, 1 a 3 no Databricks e 1 a 2 em T-SQL nesta entrega. A ajuda mostra a convenção do destino. |
| `column` | Identificador simples, sem expressões, asteriscos ou qualificadores. |
| `columns` | Uma ou mais colunas, separadas por vírgula, tabulação ou quebra de linha. Aceitar colagem de uma linha do Excel e ignorar uma quebra final. Aparar espaços externos, preservar ordem, rejeitar vazios internos, repetições sem distinguir caixa e nomes reservados na receita. |
| `integer` | Número inteiro com limites estabelecidos pela receita. Negativos só quando `min` permitir. Recusar zero à esquerda, que um número não guarda. Para o ranking usar 1 a 1.000. Para a leitura deixar limite opcional com variante de trecho controlada, nunca inserir a palavra “null” no SQL. |
| `path` | Tratar como texto de caminho, sem executar nem acessar. Aceitar espaços, barras e caminho OneLake ou Volume. Escapar por linguagem. Rejeitar quebras de linha e controles. Não usar para guardar credenciais. |
| `text` | Texto livre de uma linha, escapado por linguagem. Os espaços das pontas fazem parte do valor. Aceito somente em receitas pessoais. |

A primeira versão adota nomes simples com letras, dígitos após o primeiro caractere e sublinhado, incluindo letras acentuadas. É um recorte do produto. Para nomes fora dessa faixa, mostrar a limitação sem alterar o valor. Adiar identificadores com espaços internos, pontos literais, crases ou colchetes até haver testes próprios. Valores com nomes reservados da linguagem são delimitados como identificadores pelo formato.

Espaços e marcas invisíveis nas pontas são removidos, com exceção dos espaços de `text`, que só geram um aviso. Um caractere invisível no meio, uma marca de direção de texto ou metade de um par UTF-16 é recusado, porque faria o código exibido diferir do copiado.

Um valor válido também pode merecer conferência, como um caminho do Windows, um caminho de outra plataforma, um curinga ou duas tabelas que talvez sejam a mesma. O aviso aparece junto do campo e não impede a cópia.

### Ajustes por campo

| Propriedade | Para que serve |
| --- | --- |
| `required` | `true` por padrão. Um campo opcional só pode usar formatos que aceitam ausência. Vazio, ele faz a cláusula inteira sumir. |
| `example`, `help` | Dica dentro do campo e uma linha de ajuda. Uma tabela sem `help` mostra a convenção de nomes do destino atual. |
| `byTarget` | Exemplo e ajuda próprios de um destino, como o formato de caminho de cada plataforma. |
| `min`, `max` | Limites de `integer`. Sem `min`, começa em 1. Um `max` menor que o mínimo invalida a receita. |
| `maxParts` | Limite de partes de `table` quando o comando aceita menos que o destino. |
| `distinctFrom` | Campos declarados antes com os quais este não pode coincidir. Tabelas são comparadas pelo nome e listas item a item, sem diferenciar maiúsculas. |
| `reserved` | Colunas que a própria receita cria e que não podem ser informadas. |

### Ajustes por saída

| Propriedade | Para que serve |
| --- | --- |
| `mode` | `template` ou `literal`. Sem ele, o catálogo usa modelo. Uma receita pessoal usa texto literal, a menos que tenha campos. |
| `deriveFrom`, `wrapper`, `binding` | SQL de outra saída dentro de `spark.sql("...")`. `binding` é o nome que recebe o resultado e pode faltar. A origem precisa ter modelo próprio e cobrir os mesmos destinos. |
| `note` | Observação curta desta saída, mostrada acima do código. |

### Formatos

A lista é fechada. Um marcador com outro nome, com um tipo de campo que o formato não aceita ou em uma saída errada invalida a receita. O mesmo vale para um marcador quase certo que cite um campo da receita, como `{{ tabela }}` ou `{{tabela|spark_table}}`, porque ele sairia como texto no código copiado. SQL em Python usa o modelo de Spark SQL da mesma receita.

| Formato | Aceita | Vale em | Produz |
| --- | --- | --- | --- |
| `sparkTable` | `table` | Spark SQL, Python, Scala, outra linguagem | `` `bronze`.`pedidos` `` |
| `sparkColumns` | `column`, `columns` | Spark SQL, Python, Scala, outra linguagem | `` `loja_id`, `pedido_id` `` |
| `sparkName` | `table`, `column`, `columns` | Spark SQL, Python, Scala, outra linguagem | `bronze.pedidos`, com crases só no nome que precisa |
| `sparkNullCounts` | `column`, `columns` | Spark SQL | Uma contagem de nulos por coluna |
| `sparkAnyNull` | `column`, `columns` | Spark SQL | `` `loja_id` IS NULL OR `pedido_id` IS NULL `` |
| `sparkJoinOn` | `column`, `columns` | Spark SQL | Igualdades entre `e` e `d`, unidas por `AND` |
| `mergeOn` | `column`, `columns` | Spark SQL | Igualdades entre `destino` e `origem`, unidas por `AND` |
| `mergeSet` | `column`, `columns` | Spark SQL | Uma atribuição a partir de `origem` por coluna |
| `mergeSourceColumns` | `column`, `columns` | Spark SQL | As colunas com o prefixo `origem` |
| `sparkLimit` | `integer` | Spark SQL | Linha `LIMIT 100`, ou nada |
| `sparkString` | `path`, `text` | Spark SQL | Texto entre aspas simples, com escape por barra invertida |
| `sparkTablePy` | `table` | Python | ``"`bronze`.`pedidos`"`` |
| `pyColumns` | `column`, `columns` | Python | `"loja_id", "pedido_id"` |
| `pyString` | `path`, `text` | Python | Texto entre aspas duplas |
| `sparkTableScala` | `table` | Scala | ``"`bronze`.`pedidos`"`` |
| `scalaColumns` | `column`, `columns` | Scala | `"loja_id", "pedido_id"` |
| `scalaString` | `path`, `text` | Scala | Texto entre aspas duplas |
| `dfLimit` | `integer` | PySpark, Scala | `.limit(100)`, ou nada |
| `tsqlTable` | `table` | T-SQL, outra linguagem | `[bronze].[pedidos]` |
| `tsqlColumns` | `column`, `columns` | T-SQL, outra linguagem | `[loja_id], [pedido_id]` |
| `tsqlName` | `table`, `column`, `columns` | T-SQL, outra linguagem | `dbo.pedidos`, com colchetes só no nome que precisa |
| `tsqlNullCounts` | `column`, `columns` | T-SQL | Uma contagem de nulos por coluna |
| `tsqlTop` | `integer` | T-SQL | `TOP (100)`, ou nada |
| `tsqlString` | `path`, `text` | T-SQL | Texto entre aspas simples, com aspas dobradas |
| `integer` | `integer` | Todas | `100` |
| `plain` | Todos os tipos | Todas | O valor validado, sem delimitador |

- `sparkTable` e `sparkColumns` delimitam **cada** segmento ou coluna com crases. `tsqlTable` e `tsqlColumns` usam colchetes. Tabela é unida por ponto, lista por vírgula e espaço.
- `sparkName` e `tsqlName` atendem ao código colado sem delimitadores. Só delimitam um nome com acento ou que seja palavra reservada do dialeto.
- `plain` em um campo `text` ou `path` dentro de aspas não acrescenta escape. Por isso a aplicação recusa o valor que fecharia as aspas, criaria um escape ou abriria uma expressão em uma f-string ou em um texto interpolado do Scala. A regra vale também para aspas dentro de aspas, como em `df.filter("cidade = '...'")`.
- `sparkString` não vale em SQL em Python, porque o Python consumiria a barra antes do SQL. Nesse caso usar `deriveFrom` ou `pyString`.
- `sparkTablePy` produz o identificador Spark qualificado dentro de uma string Python com aspas duplas. `pyColumns` produz uma sequência de nomes simples como literais Python separados por vírgula e espaço.
- `sparkSqlPython` usa o SQL já renderizado de `deriveFrom` como uma única string Python escapada. No exemplo, o nome de atribuição está em `binding`. É metadado fixo validado como identificador Python, sem avaliação de código. Para o MERGE, dispensar atribuição. Nunca gerar uma f-string com o texto do usuário.
- Cada formato é um conversor pequeno e tipado, com exemplos nos testes. Para cláusulas opcionais e listas de atribuição no MERGE, usar construtores conhecidos da aplicação. Nenhum formato deve aceitar SQL arbitrário como nome de campo.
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

As 33 variantes estão no nível “renderização testada”. Nenhuma foi executada no runtime, e o [roteiro de validação](VALIDACAO.md) mostra como fazer isso.

Registrar separadamente por destino, versão e formato os níveis “revisado”, “renderização testada” e “executado no runtime”. Uma comparação de strings comprova apenas renderização. Para marcar execução, usar dados fictícios em ambiente de teste autorizado e guardar data, versão, entrada e resultado sem credenciais ou identificadores privados. O aplicativo distribuído permanece offline em todos os níveis.
