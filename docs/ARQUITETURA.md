# Arquitetura proposta para Windows

## Escolha inicial

**C# com .NET 10 LTS e WPF** para Windows x64. A necessidade central é uma janela acionada pelo teclado, integrada à bandeja e à área de transferência. WPF permite criar uma paleta nativa com suporte a foco, DPI e acessibilidade. Usar `System.Windows.Forms.NotifyIcon` para a bandeja e `RegisterHotKey` para o atalho. O núcleo pode ser testado sem carregar a interface.

O custo da escolha é restringir o cliente inicial ao Windows e incluir o runtime no pacote. Medir tamanho, memória e tempo de inicialização. Se surgir demanda por outra plataforma, preservar o núcleo e reavaliar a interface. Evitar um servidor local, WebView ou dependência de Python, Spark, Java e autenticação para o usuário final.

## Limites entre módulos

| Projeto sugerido | Responsabilidade |
| --- | --- |
| `src/CodeCookbook.Core` | Modelo de receita, leitura do contrato, compatibilidade, consulta, ranking, validação, renderização e casos de uso. Alvo `net10.0`. |
| `src/CodeCookbook.Windows` | Aplicação WPF `net10.0-windows` com suporte a Windows Forms, estado da paleta, editor, bandeja, atalho, área de transferência e persistência em disco. |
| `catalog/` | Receitas originais de fábrica em JSON versionado. Copiar como recursos de distribuição em `catalog/`. |
| `tests/` | Testes do núcleo, do contrato e dos serviços com dublês. Testes específicos do Windows ficam separados. |
| `scripts/` | Publicação repetível e validação do ZIP. |
| `artifacts/` | Saída local ignorada pelo Git. Gerar o pacote de uma pasta de publicação limpa. |

Não criar um projeto por funcionalidade. Começar com os dois projetos de produção e testes. Dependências de infraestrutura entram por funções ou interfaces pequenas quando forem necessárias para testar falhas reais.

## Ciclo de vida

1. Resolver a raiz pelo diretório do executável, sem depender do diretório atual do terminal ou de um atalho. Determinar modo de escrita e inicializar configuração, catálogo e índice local.
2. Manter uma instância por sessão do usuário. Segunda execução solicita abertura da existente por canal local limitado ao usuário, sem repassar código ou argumentos arbitrários. Testar duas inicializações simultâneas.
3. Registrar o atalho em uma janela com identificador estável, suportar conflito e desfazer o registro ao sair. Não instalar captura global de teclado. Manter um caminho de abertura pela bandeja quando o atalho falhar. Evitar repetição ao manter a tecla pressionada.
4. Abrir a janela sem console, limitar à área útil do monitor ativo e garantir foco no campo. Não encerrar o aplicativo ao ocultá-la. Tratar retomada, mudança de monitor e reinício do Explorer.
5. Escrever texto Unicode na área de transferência por ação explícita na thread de UI apropriada. Em caso de ocupação, tentar novamente por intervalo breve e limitado. Ocultar somente após confirmar sucesso. Registrar apenas o ID no histórico.
6. Em Sair, liberar ícone, atalho e mecanismo de instância única. Garantir que seja possível reabrir o aplicativo imediatamente.

## Pasta distribuída

```text
CodeCookbook/
  CodeCookbook.exe
  ... bibliotecas e runtime do publish ...
  LICENSE
  catalog/                    receitas distribuídas
  data/                       criado no primeiro uso com escrita
    settings.json             preferências e atalho
    favorites.json            IDs
    recent.json               IDs de até 20 cópias, sem parâmetros
    recipes/                  um JSON por receita pessoal
```

- Publicar uma **pasta autocontida em ZIP**, sem instalador, elevação ou runtime à parte. O usuário move a pasta inteira. Não prometer executável único. Não gravar preferências da aplicação no Registro ou em AppData em modo portátil. Não criar inicialização automática por padrão.
- Usar UTF-8, IDs próprios para receitas pessoais e escrita com temporário e substituição na mesma pasta. Evitar perda em falha de gravação e manter cópia anterior na migração de formato. Se a versão for mais nova que a suportada, não regravar o arquivo.
- Catálogo de fábrica somente para leitura na UI. Personalizar cria cópia independente. Se um JSON estiver corrompido, isolar o item, manter o original e indicar como localizar o arquivo. Deduplicar IDs. Proteger os demais itens da falha.
- Se a pasta for somente leitura, permitir pesquisa e cópia e indicar que alterações não serão salvas. Oferecer mover a pasta para local gravável. Nunca fingir que salvou.
- Atualização manual sugerida — fechar o app, extrair a versão nova em pasta limpa, copiar `data/` da anterior e testar abertura. Manter a cópia antiga até confirmar. Não incluir `data/` no pacote de release, nem em commits, anexos ou diagnósticos.
- Dados locais são texto legível. Não guardar segredos em receitas. Sem sincronização, telemetria, monitoramento de clipboard ou log de código, consultas e parâmetros. O histórico do Windows pode reter o conteúdo copiado conforme as preferências do usuário.

## Construção e publicação

Como ponto de partida, na raiz da futura solução com SDK 10 em Windows, validar e ajustar os comandos à estrutura criada.

```powershell
dotnet --list-sdks
dotnet restore
dotnet build -c Release --no-restore
dotnet test -c Release --no-build
dotnet publish .\src\CodeCookbook.Windows\CodeCookbook.Windows.csproj -c Release -r win-x64 --self-contained true -p:PublishTrimmed=false -o .\artifacts\publish\CodeCookbook
```

O script de empacotamento deve incluir os arquivos de licença aplicáveis, conferir as receitas, rejeitar dados pessoais e compactar o diretório limpo em `artifacts/CodeCookbook-win-x64.zip`. Testar o conteúdo extraído, inclusive em caminho com espaço e acento. A máquina de desenvolvimento precisa de SDK. Para a máquina de uso, validar a execução offline sem SDK nem runtime global em uma instalação limpa do Windows. Registrar caso o binário ainda não esteja assinado.

## Referências

[Suporte do .NET](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core) · [Publicação do .NET](https://learn.microsoft.com/en-us/dotnet/core/deploying/) · [NotifyIcon](https://learn.microsoft.com/en-us/dotnet/api/system.windows.forms.notifyicon) · [RegisterHotKey](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-registerhotkey)
