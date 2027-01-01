# Validar as receitas no Fabric e no Databricks

Nenhuma receita foi executada em Spark, Fabric ou Databricks até agora. O que existe é revisão com a documentação oficial, teste do texto gerado e análise de sintaxe. Este roteiro leva cada receita ao nível “executado no runtime”, com dados fictícios. Ele também ainda não foi executado.

Use um ambiente de teste. Os comandos abaixo substituem e depois apagam somente tabelas e pastas com o prefixo `cc_`.

## 1 · Criar os dados

**Notebook Spark, no Fabric ou no Databricks.** No Fabric, anexe um Lakehouse de teste como padrão. No Databricks, escolha antes o catálogo e o schema de teste. Cole em uma célula Python e ajuste `pasta`.

```python
from datetime import datetime

# No Databricks: "/Volumes/<catálogo>/<schema>/<volume>/cc_pedidos_parquet"
pasta = "Files/cc_pedidos_parquet"

def criar(nome, colunas, linhas):
    spark.createDataFrame(linhas, colunas).write.mode("overwrite").saveAsTable(nome)

criar("cc_pedidos", "loja_id INT, pedido_id INT, valor INT, status STRING, criado_em TIMESTAMP", [
    (1, 17, 10, "aberto", datetime(2024, 1, 1, 9, 0)),
    (1, 17, 12, "pago", datetime(2024, 1, 2, 9, 0)),
    (2, 17, 15, "aberto", datetime(2024, 1, 2, 10, 0)),
    (2, None, 3, "pago", None),
    (2, None, 4, None, datetime(2024, 1, 3, 11, 0)),
])
criar("cc_lojas", "loja_id INT, nome STRING", [(1, "Centro")])
criar("cc_acentos", "`região` STRING, `número` INT", [("Sul", 1), ("Sul", 2), ("Norte", 3)])
criar("cc_origem", "loja_id INT, pedido_id INT, status STRING, total INT", [(1, 17, "pago", 12), (3, 19, "aberto", 30)])
criar("cc_destino", "loja_id INT, pedido_id INT, status STRING, total INT", [(1, 17, "aberto", 10), (2, 18, "pago", 20)])
spark.table("cc_pedidos").write.mode("overwrite").parquet(pasta)
```

**SQL analytics endpoint.** Ele enxerga as tabelas que o notebook criou no Lakehouse. A atualização pode levar alguns minutos.

**Fabric Warehouse.** Crie a tabela no editor SQL do Warehouse.

```sql
CREATE TABLE dbo.cc_pedidos (loja_id INT, pedido_id INT, valor INT, status VARCHAR(20), criado_em DATETIME2(6));

INSERT INTO dbo.cc_pedidos (loja_id, pedido_id, valor, status, criado_em) VALUES
  (1, 17, 10, 'aberto', '2024-01-01T09:00:00'),
  (1, 17, 12, 'pago', '2024-01-02T09:00:00'),
  (2, 17, 15, 'aberto', '2024-01-02T10:00:00'),
  (2, NULL, 3, 'pago', NULL),
  (2, NULL, 4, NULL, '2024-01-03T11:00:00');
```

## 2 · Gerar, colar e comparar

Gere cada código no próprio aplicativo, com os valores da tabela, e cole no tipo de célula que a prévia indica. Em T-SQL, use `dbo.cc_pedidos`. Repita para cada linguagem que a receita oferece no destino. A ordem das linhas só importa onde está escrito.

| Receita | Valores | Resultado esperado |
| --- | --- | --- |
| Ver a versão do Spark | Nenhum | O número do Spark da sessão |
| Ler uma tabela | `cc_pedidos`, sem limite e depois com limite 2 | 5 linhas. Depois, 2 |
| Ler arquivos Parquet | O texto de `pasta` | 5 linhas |
| Ver o esquema de uma tabela | `cc_pedidos` | As 5 colunas com os tipos criados acima |
| Contar nulos por coluna | `pedido_id, status, criado_em` | 2, 1 e 1 |
| Encontrar chaves duplicadas | Chaves `loja_id, pedido_id` | (1, 17) com 2 linhas e (2, nulo) com 2 linhas |
| Encontrar chaves duplicadas | Chave `pedido_id` | 17 com 3 linhas e nulo com 2 linhas |
| Encontrar chaves duplicadas | `cc_acentos`, chave `região` | Sul com 2 linhas |
| Manter a última versão por chave | Chaves `loja_id, pedido_id`, ordem `criado_em`, desempate `valor` | 3 linhas, com valor 12, 15 e 4, sem coluna auxiliar |
| Encontrar chaves sem correspondência | Esquerda `cc_pedidos`, direita `cc_lojas`, chave `loja_id` | As 3 linhas da loja 2 |
| Contar registros por dia | Coluna `criado_em` | 1, 2 e 1 linhas de 1º a 3 de janeiro de 2024 e 1 linha sem data |
| Listar os valores mais frequentes | Coluna `loja_id`, 5 valores | Primeiro a loja 2 com 3 linhas, depois a loja 1 com 2 |
| Consultar o histórico Delta | `cc_pedidos` | Ao menos a versão 0, com a criação da tabela |

### MERGE

Na receita **Atualizar e inserir por chave no Delta**, use origem `cc_origem`, destino `cc_destino`, chaves `loja_id, pedido_id` e campos `status, total`.

1. Copie e execute o diagnóstico. Ele deve voltar vazio.
2. Copie e execute o código de escrita. O destino deve ficar com (1, 17, pago, 12), (2, 18, pago, 20) e (3, 19, aberto, 30).
3. Execute de novo. As linhas continuam iguais.
4. Repita uma chave na origem com `spark.table("cc_origem").limit(1).write.mode("append").saveAsTable("cc_origem")`. O diagnóstico deve mostrar essa chave do lado da origem, e o MERGE deve falhar sem mudar o destino.

## 3 · Registrar

Uma linha por combinação executada. Não registre nomes de workspace, endereços, e-mails nem dados reais.

| Data | Plataforma e runtime | Receita | Saída | Resultado |
| --- | --- | --- | --- | --- |
| | | | | |

Só a combinação executada muda de nível. Um resultado no Fabric não vale para o Databricks, nem uma versão do runtime vale para outra.

## 4 · Apagar os dados de teste

```python
for nome in ["cc_pedidos", "cc_lojas", "cc_acentos", "cc_origem", "cc_destino"]:
    spark.sql(f"DROP TABLE IF EXISTS {nome}")

notebookutils.fs.rm(pasta, True)  # No Databricks: dbutils.fs.rm(pasta, True)
```

No Warehouse, execute `DROP TABLE IF EXISTS dbo.cc_pedidos;`.
