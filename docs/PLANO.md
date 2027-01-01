# Plano de entregas

## Objetivo da versão 0.1

Com um notebook aberto, obter código adequado ao destino e ao cenário em poucos segundos, sem abrir navegador ou sair do teclado. Guardar uma solução própria e encontrá-la depois com a mesma facilidade. O critério principal é a tarefa concluída com código correto na área de transferência.

**Situação** — o P0 está implementado na branch `feat/p0-v0.1`. Um item marcado tem evidência em [Progresso](PROGRESSO.md). O que depende de outra pessoa ou de outro ambiente continua em aberto, com o roteiro para repetir.

## P0 · Primeira versão utilizável

### P0.1 · Do atalho à cópia

- [x] Criar solução, projetos, testes, regras de ignore e um script reproduzível de publicação para Windows x64.
- [x] Abrir pela bandeja e pelo atalho, permitir trocar o atalho, tratar conflito e segunda execução. Sair libera ambos. Esc oculta a janela.
- [x] Implementar o contrato em um primeiro fluxo real com `spark.version` e `quality.duplicates`. Usar JSON local, busca por título e aliases, preenchimento, troca de variante e cópia. Testar as quatro saídas e as seis rejeições da [receita de referência](exemplos/duplicadas.json).
- [x] Gerar uma primeira pasta autocontida. Colar em um editor vazio o resultado de “versão spark” e “duplicadas” com uma chave composta. Verificar foco e se a cópia ajustada corresponde à prévia. Registrar eventual impedimento de teste visual.

**Saída** — demonstrar a paleta funcionando em Windows. Continuar com o restante do P0 na mesma sessão quando possível. Não esperar aprovação intermediária para implementar o plano.

### P0.2 · Catálogo e busca

- [x] Completar as [12 tarefas e 33 variantes](CATALOGO.md) com textos e código próprios, efeitos, destinos, pré-requisitos, casos positivos e negativos. Uma tarefa por resultado.
- [x] Implementar o índice em memória, preferência de plataforma, filtros removíveis, sinônimos, erros de digitação, favoritos, recentes e o estado sem resultado. Executar os [44 casos de busca](exemplos/busca.json) e medir [relevância e latência](BUSCA.md).
- [x] Implementar validação dos tipos, preservação de campos entre saídas, tratamento dos nulos e desempate explícito. Testar campos com acentos e colagem de listas do Excel.
- [x] Incluir MERGE com diagnóstico e revisão de escrita separados. Com endpoint de leitura selecionado, o MERGE não pode aparecer em busca, favoritos ou recentes. Não oferecer uma variante de outro destino como se fosse compatível.

### P0.3 · Minhas receitas e preferências

- [x] Criar, editar, duplicar, parametrizar e excluir uma receita pessoal. Permitir salvar texto simples e criar uma cópia editável de receita de fábrica. Preservar código literal com chaves.
- [x] Reindexar após salvar sem reiniciar. Persistir atalho, preferência de destino, formato preferido, favoritos e recentes. Permitir limpar recentes. Não persistir valores preenchidos no uso diário.
- [x] Testar gravação interrompida, JSON corrompido, colisão de ID, pasta sem escrita, alteração de pasta e atualização manual com preservação de `data/`.

### P0.4 · Qualidade e distribuição

- [x] Executar build e testes em Release. Conferir navegação pelo teclado, escalas e monitores. Medir tamanho do pacote, abertura fria, memória em repouso e tempos de busca. Documentar medições ausentes de forma explícita.
- [x] Gerar `artifacts/CodeCookbook-win-x64.zip` de uma publicação limpa. Conferir catálogo e licença, extrair em outra pasta e testar. Verificar ausência de dados pessoais e arquivos de desenvolvimento.
- [ ] Repetir o teste do pacote com a rede desligada, em um Windows sem .NET. O processo não carrega bibliotecas de rede nem abre conexões, mas esse cenário ainda não foi executado.
- [x] Atualizar README com instruções reais de uso, compilação, testes e limitações. Registrar progresso, comandos, resultados, evidências e próximos passos em `docs/PROGRESSO.md`. Indicar no relatório onde estão o EXE extraído e o ZIP.
- [x] Separar o que foi testado automaticamente, o que foi observado no Windows e o que foi executado em Fabric ou Databricks. Se um ambiente não estiver disponível, listar o cenário pendente e o roteiro para reproduzi-lo.

## Roteiro de aceitação

A1 a A6, A8 e A10 foram cumpridos no executável publicado. Em A7 falta repetir sem rede. A9 está pendente. Os resultados estão em [Progresso](PROGRESSO.md#critérios-de-aceite).

| Teste | Procedimento | Critério |
| --- | --- | --- |
| A1 · Abertura | No editor, chamar a paleta e digitar imediatamente | Nenhuma tecla perdida. Abrir de novo não cria segundo ícone. |
| A2 · Cópia rápida | Usar `versao spark` com PySpark preferido e Enter | Texto exato `spark.version`. Paleta oculta e ícone disponível. |
| A3 · Chave composta | Buscar `duplicdas`, inserir `bronze.pedidos` e `loja_id, pedido_id`, alternar as saídas compatíveis | Mesmos campos. SQL agrupa por duas chaves. Ctrl + Enter copia somente o código visível. |
| A4 · Contexto | Usar Databricks com Scala, depois Fabric com endpoint T-SQL, mantendo a consulta `parquet` | Primeiro aparece a leitura em Scala. Depois aparece a opção de limpar o filtro, sem inventar uma equivalência T-SQL. |
| A5 · Proteção | Escolher MERGE no Notebook, informar mesma origem e destino, corrigir e revisar | Primeiro caso bloqueado. Depois, diagnóstico separado e cópia da escrita apenas a pedido. Nenhuma execução. |
| A6 · Privacidade | Usar tabela fictícia, fechar, verificar arquivos e reabrir | A tabela informada, o código gerado e a consulta de busca não aparecem em logs ou histórico do app. |
| A7 · Portabilidade | Criar receita, favoritar, sair, mover pasta, abrir sem internet | Atalho, receita e favorito preservados. Nenhuma instalação ou permissão de administrador solicitada. |
| A8 · Recuperação | Simular falha no clipboard e JSON pessoal ilegível | Manter parâmetros para nova tentativa e carregar outras receitas sem sobrescrever o arquivo danificado. |
| A9 · Usabilidade | Pedir a alguém que não conhece a UI para achar duplicidades e salvar uma receita sem explicar os atalhos | Registrar tempo, passos e dificuldades. Alvo de até 5 s para copiar uma receita conhecida sem campos e até 20 s para a parametrizada com nomes disponíveis, após familiarização. |
| A10 · Atualização | Extrair pacote novo e migrar a pasta pessoal com o app fechado | Receitas e preferências recuperadas. Arquivos antigos preservados até a confirmação. |

## Depois do P0

**P1** — priorizar pelo uso observado. Importar e exportar pacotes JSON com prévia de conflitos, adicionar receitas específicas de cada plataforma, escolher cópia com ou sem magia de célula, salvar conjuntos de parâmetros somente por opção explícita e automatizar testes e pacotes de release no GitHub.

**P2** — avaliar busca local semântica somente se os testes mostrarem falhas de vocabulário. Avaliar novos dialetos, outras arquiteturas de CPU e compartilhamento por repositório separado. Manter a consulta offline. Conexões a dados, execução de código, conta obrigatória e captura automática do clipboard ficam fora do objetivo atual.
