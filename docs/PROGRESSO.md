# Progresso

Situação em 1º de janeiro de 2027. O P0 foi desenvolvido na branch `feat/p0-v0.1` e incorporado à `main`.

O P0 está implementado. O aplicativo abre pela bandeja e pelo atalho, encontra as 12 tarefas, preenche, mostra e copia as 33 variantes, guarda receitas pessoais e roda de uma pasta portátil no Windows x64. Os testes automáticos e o roteiro de ponta a ponta no Windows passam.

Algumas conferências dependem de pessoas ou de ambientes que esta sessão não tinha: o teste com alguém que não conhece a interface, a execução das receitas no Fabric e no Databricks e a abertura em um Windows recém-instalado, sem rede. Elas estão em [Pendências](#pendências).

## O que foi entregue

| Etapa | Resultado |
| --- | --- |
| P0.1 · Do atalho à cópia | Solução com núcleo separado da interface, bandeja, atalho global configurável, instância única, formulário, prévia, cópia e pacote portátil. |
| P0.2 · Catálogo e busca | 12 tarefas e 33 variantes, filtros, sinônimos em português e inglês, erros de digitação, favoritos, recentes e MERGE com revisão e diagnóstico separados. |
| P0.3 · Minhas receitas e preferências | Criar, editar, duplicar, parametrizar e excluir. Gravação segura, recuperação de arquivos ilegíveis e preferências na pasta `data`. |
| P0.4 · Qualidade e distribuição | Testes em Release, medições, roteiro no Windows, pasta e ZIP autocontidos, documentação. |

## Critérios de aceite

O [roteiro de aceitação](PLANO.md#roteiro-de-aceitação) foi percorrido no executável publicado, com teclado, foco, bandeja e área de transferência reais.

| Teste | Situação | Evidência |
| --- | --- | --- |
| A1 · Abertura | Cumprido | Nenhuma letra perdida ao digitar 90 ms depois do atalho. A segunda execução usa a mesma instância. Em um teste automático, 16 inicializações simultâneas deixam uma só. |
| A2 · Cópia rápida | Cumprido | `versao spark` e Enter copiam exatamente `spark.version`. O foco volta ao editor, e Ctrl + V cola o texto. |
| A3 · Chave composta | Cumprido | `duplicdas` leva à receita. Os dois campos continuam ao trocar entre as quatro saídas, e a cópia é igual à prévia. |
| A4 · Contexto | Cumprido | Databricks com Scala mostra a leitura em Scala. O endpoint SQL mostra a lista vazia com a opção de limpar os filtros. |
| A5 · Proteção | Cumprido | Origem igual ao destino é recusada. O diagnóstico sai separado, e a escrita só é copiada no botão da revisão. |
| A6 · Privacidade | Cumprido | Nenhum valor digitado, busca ou código gerado aparece nos arquivos de `data`. |
| A7 · Portabilidade | Cumprido em parte | Pasta movida mantém atalho, receita e favorito, sem instalação nem administrador. O processo não abre conexões, mas falta repetir com a rede desligada. |
| A8 · Recuperação | Cumprido | Área de transferência ocupada mantém os campos e oferece nova tentativa. JSON ilegível é avisado, preservado e não impede o uso. |
| A9 · Usabilidade | **Pendente** | Precisa de uma pessoa que não conheça a interface. |
| A10 · Atualização | Cumprido | Receitas, favorito, atalho e tema voltam iguais na pasta nova. A pasta antiga não muda. |

## Resultados dos testes

| Conjunto | Resultado |
| --- | --- |
| Núcleo: contrato, catálogo, renderização, busca e parametrização | 571 de 571 |
| Windows: armazenamento, paleta, editor, preferências e temas | 189 de 189 |
| Casos de [busca.json](exemplos/busca.json), incluídos no núcleo | 30 de 30 em primeiro lugar e 14 de 14 cenários de filtro |
| Roteiro de ponta a ponta no executável publicado | 21 de 21 etapas |
| Pacote: versão do runtime, receitas, licenças, ausência de dados pessoais e ZIP extraído igual ao original | Conferido pelo script, no PowerShell 7 e no Windows PowerShell 5.1 |

Depois de pronto, o aplicativo passou por uma revisão em cinco frentes, feita por agentes de IA que não participaram da implementação: busca às cegas, núcleo, experiência, janelas e requisitos. Cada achado foi conferido por um segundo agente. Os confirmados foram corrigidos, com teste automático sempre que o caso permitia. O código dessas correções passou por uma nova leitura, que encontrou mais oito defeitos, também corrigidos e cobertos por testes.

### Medições

Em um notebook com Core i5-7200U de 2 núcleos e 32 GB, Windows 11 e .NET 10.0.16. Durante as medições, outros programas ocupavam quase todo o processador.

| Medida | Resultado | Meta |
| --- | --- | --- |
| Do atalho até a busca em foco, 24 vezes no executável publicado | mediana 55 ms, p95 121 ms, pior 123 ms | p95 de 150 ms, cumprida |
| Busca no motor com 5.000 receitas | p95 46 ms | p95 de 50 ms, cumprida |
| Da tecla à lista na tela com 5.000 receitas | p95 1.026 ms, com 95% do processador em uso por outros programas | p95 de 100 ms, **não comprovada** |
| Abertura do programa, com os arquivos já na memória | 4,9 s até a busca em foco na primeira vez, 4,3 s até o aviso da bandeja ao reabrir | Sem meta |
| Memória privada em repouso | 123 MB | Sem meta |
| Processador em repouso na bandeja | 0 ms em 64 s | Sem meta |
| Pacote | 157,0 MB na pasta, 65,6 MB no ZIP | Sem meta |

Com o computador livre, uma versão anterior levou 90 ms da tecla à lista e cerca de 2 s para abrir. Os detalhes e as condições estão em [Busca](BUSCA.md#desempenho).

## Onde cada coisa foi verificada

**Testes automáticos.** O que as receitas geram, a validação dos campos, a busca, os filtros, a gravação de arquivos e o comportamento da paleta, do editor e das preferências. Parte desses testes usa as janelas reais, desenhadas fora da tela. Eles cobrem telas baixas, contraste dos dois temas, rolagem, foco e tecla repetida.

**Observado no Windows.** Windows 11 Pro, com teclado, bandeja e área de transferência reais, em dois monitores com escalas de 100% e 125%. As escalas de 150% e 200% foram conferidas em imagens geradas, não em um monitor com essa configuração. Navegação pelo teclado, nomes para leitor de tela e contorno de foco foram conferidos. Um leitor de tela real e um tema de contraste do Windows não foram usados.

**Fabric e Databricks.** Nada foi executado. O código das 33 variantes está no nível “renderização testada”: o texto é comparado com o esperado, a sintaxe foi analisada e o conteúdo foi conferido com a documentação oficial.

- T-SQL: o teste automático usa o analisador da Microsoft para o Fabric Data Warehouse.
- Python, Spark SQL e Scala: uma conferência feita fora do teste automático analisou 420 arquivos gerados, sem falhas. Os de Python passaram pelo analisador da própria linguagem. Os de Spark SQL, pelas gramáticas oficiais do Spark 3.5.5 e 4.1.1 e do Delta 3.2 e 4.2. Os de Scala, pelo scalameta. Erros colocados de propósito foram recusados.

## Como repetir

Na raiz do repositório, com o SDK do .NET 10 no Windows.

```powershell
dotnet build -c Release
dotnet test -c Release --no-build
powershell -ExecutionPolicy Bypass -File scripts\publicar.ps1

$aceite = 'tests\CodeCookbook.Acceptance\bin\Release\net10.0-windows\CodeCookbook.Acceptance.exe'
& $aceite interface artifacts\publish\CodeCookbook artifacts\evidencias
& $aceite galeria artifacts\galeria
& $aceite saidas artifacts\saidas
& $aceite desempenho
```

| Comando | O que faz |
| --- | --- |
| `interface` | Abre uma cópia do aplicativo e percorre o roteiro com teclado, foco, bandeja e área de transferência reais. Não mexa no computador enquanto ele roda, por cerca de um minuto. |
| `galeria` | Desenha os estados da interface em PNG, nos dois temas, sem mostrar janelas. |
| `saidas` | Grava o código de todas as variantes com entradas fictícias. |
| `desempenho` | Mede a busca no motor e na janela com 5.000 receitas sintéticas. Rode com o computador livre. |

## Pendências

1. **Teste com uma pessoa (A9).** Peça a alguém que não conhece o aplicativo para achar duplicidades e salvar uma receita, sem explicar os atalhos. Anote tempo, passos e dificuldades. Os [três percursos](EXPERIENCIA.md#três-percursos-para-testar-com-alguém) servem de roteiro.
2. **Execução no Fabric e no Databricks.** O [roteiro de validação](VALIDACAO.md) cria os dados fictícios, diz o resultado esperado de cada receita e como registrar a execução.
3. **Windows limpo e sem rede.** Extraia o ZIP em um computador ou máquina virtual sem .NET, com a rede desligada. Abra `CodeCookbook.exe`, copie `spark.version`, crie uma receita e reabra.
4. **Abertura a frio.** Reinicie o computador e meça do duplo clique até a busca aparecer. Os tempos desta página são com os arquivos já na memória.
5. **Leitor de tela e alto contraste.** Repita o primeiro percurso com o Narrador e com um tema de contraste do Windows.
6. **Tempo da tecla à lista com o computador livre.** Feche os outros programas e rode `desempenho janela`. A meta é p95 de até 100 ms com 5.000 receitas.
7. **Assinatura digital.** Sem ela, o Windows pode avisar que protegeu o computador na primeira abertura.

## Decisões que mudaram a proposta

- A busca roda por inteiro a cada tecla, sem cancelamento. Ela é rápida o bastante, e assim a lista, a prévia e a cópia nunca divergem.
- A paleta é montada uma vez, na abertura, e depois só aparece e some.
- Receitas sem destino definido não entram em um filtro de destino, porque o aplicativo não sabe onde elas rodam.
- O pacote leva uma pasta com as bibliotecas, sem executável único, como a proposta já previa.

Os motivos de cada escolha técnica estão em [Arquitetura](ARQUITETURA.md#decisões-da-implementação).

## Próximos passos

1. Resolver as pendências 1 a 3 e a 6 e ajustar o que elas mostrarem.
2. Registrar no catálogo a data, o runtime e o nível “executado” das receitas validadas.
3. Decidir quando publicar a primeira release. Nenhuma foi publicada.
4. Começar o [P1](PLANO.md#depois-do-p0) pelo que o uso mostrar.
