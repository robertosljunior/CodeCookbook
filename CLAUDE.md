# CodeCookbook · Guia de desenvolvimento

Este projeto é um utilitário portátil de Windows para buscar, adaptar, copiar e guardar código. A experiência principal ocorre no teclado. Trabalhe em português do Brasil nos textos do produto, na documentação e no relatório.

## Antes de implementar

1. Confirme o diretório efetivo da sessão, o remoto `robertosljunior/CodeCookbook`, a branch, o estado local e a base atual de `origin/main`. Preserve alterações do usuário e a licença MIT. Se a interface abriu uma worktree de desenvolvimento, pode usá-la. Evite trabalhar diretamente na main. Não faça reset destrutivo, limpeza de arquivos desconhecidos ou push forçado.
2. Leia [README](README.md), [plano de entregas](docs/PLANO.md), [experiência](docs/EXPERIENCIA.md), [busca](docs/BUSCA.md), [contrato](docs/CONTRATO.md), [catálogo](docs/CATALOGO.md) e [arquitetura](docs/ARQUITETURA.md). Consulte `docs/PROGRESSO.md` se já existir. Os JSON em [docs/exemplos](docs/exemplos) são entradas de teste.
3. Verifique Windows nativo e SDK .NET 10 para desenvolver a GUI. Registre impedimentos reais. Se faltar um pré-requisito, implemente e teste o que for possível sem ele. Não modifique configuração de autenticação nem solicite chaves de API.

## Execução sugerida para a primeira sessão

Implemente **P0.1 a P0.4**, nessa ordem. Entregue primeiro o fluxo de ponta a ponta com duas receitas reais. Exercite o aplicativo e corrija o que falhar. Depois complete a busca, a matriz de variantes, a biblioteca pessoal e o pacote. Evite gastar a sessão refazendo o planejamento. Se houver trabalho iniciado, retome do primeiro critério sem evidência de conclusão.

- C# e WPF sobre .NET 10. Núcleo testável separado da interface. ZIP autocontido para win-x64. Documente qualquer ajuste necessário na proposta técnica.
- Sem chamadas de IA pelo aplicativo, sem servidor e sem conexão ao ambiente de dados. Não execute snippets de receitas. Use apenas exemplos fictícios. Não copie conteúdo dos cookbooks.
- A preferência inicial é Fabric com PySpark. Uma restrição explícita nunca deve exibir saída incompatível. Formulário, prévia e cópia usam o mesmo resultado validado. Trate escrita de forma explícita. Mantenha o caminho comum sem confirmação extra.
- Teste os casos do repositório com o motor real. Não altere as expectativas para fazer uma falha desaparecer. Não afirme execução em Spark, Fabric, Databricks ou Windows sem evidência.
- Ignore `bin/`, `obj/`, `artifacts/`, `data/`, arquivos do editor, segredos e configurações pessoais. Não versionar executáveis, ZIP ou bibliotecas restauradas. Evite qualquer publicação de release sem solicitação.

## Encerramento da sessão

Atualize `docs/PROGRESSO.md` e os checkboxes sustentados pela evidência. Informe branch, alterações realizadas, testes executados e falhas, passos manuais pendentes, caminho absoluto do executável e do ZIP produzidos e como testar o fluxo de cópia em até um minuto. Se o tempo acabar, deixe o próximo passo reproduzível e explique a lacuna.
