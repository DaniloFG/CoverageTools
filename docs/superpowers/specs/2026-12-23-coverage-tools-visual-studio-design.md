# Coverage Tools para o Visual Studio — design

Data: 2026-12-23
Pedido: issue #3 ("ter essa ferramenta no marketplace do Visual Studio além do VS Code").
Status: decidido por quem escreve este texto, por delegação do dono; a implementação segue junto.

## 1. O que é

O mesmo produto do VS Code, no Visual Studio 2022 e 2026: um **acumulador** de cobertura. Ele acha os
projetos de teste da solução ou da pasta aberta, roda a cobertura de todos, de alguns ou de um ponto do
Solution Explorer, lê sozinho os relatórios que outras execuções gravam, soma tudo por projeto e mostra o
resultado sem que rodar o projeto B apague o projeto A.

Público: quem desenvolve em .NET no Visual Studio, inclusive em soluções que também têm front-end com Jest
ou Vitest e scripts em Python.

## 2. Objetivos e limites

Objetivos:

1. Paridade de motor com o VS Code: mesmos projetos achados, mesmos comandos executados, mesmos números. Os
   totais são os da ferramenta de teste, nunca aproximados.
2. Rodar cobertura de VSTest e de Microsoft.Testing.Platform, Jest, Vitest, outras ferramentas de Node (por
   `c8`), pytest e unittest, e o comando próprio do usuário.
3. Mostrar a cobertura numa janela própria (árvore com barra e percentual) e no editor (faixa colorida ao
   lado das linhas, com dica de texto; fundo colorido opcional).
4. Detectar relatórios Cobertura, Istanbul JSON e LCOV gravados por execuções feitas fora da extensão.
5. Ser leve: nada na thread da interface além de desenhar; nenhum processo residente; em repouso, custo zero
   além do observador de arquivos.
6. Publicação automática no Visual Studio Marketplace, sob o publisher `DaniloFG`, a cada merge na `main` que
   mexa no que vai no pacote, com um release no GitHub.
7. Prova em Visual Studio de verdade, em CI, nas versões 2022 e 2026, com captura de tela.

Fora desta versão: persistir a cobertura entre sessões, Visual Studio 2019 ou anterior, projetos .NET
Framework de formato antigo (não SDK-style), que o `dotnet test` não constrói, cobertura por teste, C++.

## 3. Decisões

| Tema | Decisão | Por quê |
|---|---|---|
| Modelo de extensão | VSSDK, dentro do processo, C# em `net472`, MEF no editor | É o único modelo que dá, nas duas versões, janela, margem no editor, menus do Solution Explorer e opções. O modelo novo, fora do processo, não oferece margem própria no editor em todo o intervalo suportado |
| Motor | Reescrito em C# (`netstandard2.0`), sem dependência do Visual Studio | Levar o motor em Node obrigaria a embutir o `node.exe` (dezenas de MB) ou a exigir Node de quem só usa .NET, e manteria um processo residente |
| Paridade dos dois motores | Arquivos de referência ("golden") gerados pelo motor TypeScript e conferidos pelos testes dos dois lados | Uma mudança num motor reprova o outro até ser levada para lá. É o que segura o custo de ter dois motores |
| Interface | WPF escrito em C#, sem XAML | Compila também no Linux, onde a maior parte do trabalho e dos testes roda |
| Projeto do pacote | SDK-style, com `VSSDKBuildToolsAutoSetup` | Suportado pelo `Microsoft.VSSDK.BuildTools` atual; conferido no pacote 18.13 |
| Versões | `[17.0,19.0)`, `amd64` e `arm64`; compila contra o SDK 17.0 | Compilar contra a versão mais antiga é o que garante que nada mais novo é usado sem querer |
| Marcação de linhas | Verde: coberta; vermelho: não coberta; amarelo: coberta com ramo não exercido. Cores em Fontes e Cores | Mesmo significado das ferramentas de cobertura; o usuário pode trocar |

## 4. Estrutura

```
visualstudio/
  Directory.Build.props, CoverageTools.VisualStudio.sln, README.md (página do Marketplace), CHANGELOG.md
  src/CoverageTools.Core/            netstandard2.0: o motor, sem Visual Studio
  src/CoverageTools.VisualStudio/    net472: o pacote VSIX
  tests/CoverageTools.Core.Tests/    net8.0 e net10.0: unidade, referência e ponta a ponta nas amostras
  tests/CoverageTools.VisualStudio.Tests/             net472: a lógica das telas, em Windows
  tests/CoverageTools.VisualStudio.IntegrationTests/  net472: Visual Studio real, dirigido por DTE e automação de interface
  tests/golden/                      gerado por `test/unit/golden.test.ts`
```

`CoverageTools.Core` tem uma pasta por módulo do motor TypeScript, com os mesmos nomes: `Model`, `Merge`,
`Store`, `Glob`, `Format`, `Settings`, `Picker`, `Parsers/`, `Adapters/`, `Discovery`, `Runner/`, `Watcher/`.
O módulo TypeScript é a especificação do módulo C#: mesmo comportamento, mesmos textos ao usuário, mesmos
limites. Acima deles, `CoverageEngine` é a fachada que a camada do Visual Studio usa: descoberta, fila de
execuções, observador e acumulado, com eventos. Ela faz o papel de `extension.ts` e de `src/vscode/`, sem
nenhum tipo de editor, e por isso é testada de ponta a ponta no Linux.

Dependências em execução: nenhuma além do que o Visual Studio já traz. XML por `System.Xml.XmlReader`, com DTD
ignorada e sem resolver entidade externa; JSON por `Newtonsoft.Json`, que o Visual Studio fornece e o pacote
não leva. O `c8` vai como conteúdo do pacote, igual ao do VS Code.

## 5. Comportamento próprio do Visual Studio

**Raízes.** Com solução aberta: a pasta da solução, mais a pasta de cada projeto da solução que fique fora dela.
Os projetos .NET são só os da solução (filtro `.slnf` incluído); Node e Python são os achados sob a pasta da
solução. Com pasta aberta: tudo sob a pasta, como no VS Code.

**Antes de rodar.** Documentos alterados são salvos, como o Visual Studio faz antes de compilar. Se a solução
está sendo compilada, a execução espera a compilação acabar.

**Ambiente do processo.** O `devenv.exe` define variáveis (`MSBuildSDKsPath`, `MSBuildExtensionsPath`,
`VisualStudioVersion` e parentes) que fazem o `dotnet` escolher o SDK errado. As execuções partem do ambiente
sem elas; as variáveis do usuário ficam.

**Comandos.** Em `Extensions > Coverage Tools`: rodar tudo, escolher projetos, parar, limpar, mostrar a janela,
ligar e desligar as marcas do editor, ir à próxima e à anterior linha não coberta. No botão direito do Solution
Explorer (solução, projeto, pasta, arquivo): `Run Coverage`, que só aparece onde há teste. A janela também está
em `View > Other Windows`. A barra da janela repete os comandos principais.

**Janela.** Total no topo, com barra e contagens; caixa de filtro; árvore por pasta, com pastas de filho único
juntadas; colunas de percentual com barra, linhas cobertas e total, e ramos; ordem por nome ou por percentual.
Enter ou duplo clique abre o arquivo na primeira linha não coberta. O título da janela traz o percentual total.
As cores seguem o tema, e a lista é virtualizada.

**Editor.** A faixa fica à esquerda do texto, com uma dica por linha ("Covered, 12 hits", "Not covered",
"Partially covered: 1 of 2 branches"). As marcas acompanham a edição por `ITrackingSpan`. Arquivo mais novo que
a execução continua marcado, como no VS Code.

**Avisos.** Falhas aparecem numa barra dentro da janela, com "Show Output"; nenhuma caixa de diálogo modal. O
andamento vai para a central de tarefas do Visual Studio, com botão de cancelar, e a saída das ferramentas para
o painel "Coverage Tools" da janela Output.

**Opções.** `Tools > Options > Coverage Tools`, com as mesmas opções do VS Code. Um repositório pode fixar as
suas no `.vscode/settings.json`, com as chaves `coverageTools.*` de sempre: quem usa os dois editores
configura uma vez só, e o comando próprio por pasta tem onde morar.

**Segurança.** Nenhum comando roda sem ação do usuário. Por isso o arquivo `.coverage` do Python, que precisa de
um interpretador para ser lido, não é convertido sozinho aqui: fora do VS Code não há um sinal confiável de que
a pasta é de confiança. Os relatórios em texto continuam sendo detectados. Nada de rede, nada de telemetria.

## 6. Leveza

| O quê | Teto |
|---|---|
| Trabalho na thread da interface ao carregar o pacote | 50 ms |
| `BeforeQueryStatus` de um comando | uma consulta a conjunto em memória |
| Atualizar a janela com 10 mil arquivos | 200 ms, sem nó de tela para linha fora da vista |
| Repouso | nenhum temporizador; só o observador de arquivos |
| Pacote | até 5 MB |

## 7. Verificação

1. **Unidade e referência**, no Linux e no Windows: módulo a módulo, com os arquivos de `tests/golden`.
2. **Ponta a ponta do motor**, no Linux: `CoverageEngine` sobre as pastas de `samples/`, com `dotnet`, `node` e
   `python` de verdade, conferindo os totais contra os da ferramenta.
3. **Visual Studio real**, no Windows, nas versões 2022 e 2026: instala o `.vsix` numa instância isolada, abre a
   solução de amostra, roda, confere os números na janela e as marcas no editor, detecta um relatório gravado
   por fora, cancela, e guarda capturas de tela.
4. **Pacote**: tamanho, conteúdo e versão conferidos antes de publicar.

## 8. Publicação

`publish-visualstudio.yml`, no molde do `publish-extension.yml`: em merge na `main` que toque `visualstudio/src/**`,
no README, no CHANGELOG ou no manifesto; versão automática a partir das tags `for-visual-studio-v*` (o prefixo não
começa com `v` de propósito: o fluxo do VS Code publica em qualquer tag `v*`); `VsixPublisher.exe` com o segredo
`VSCE_PAT`, que já publica o do VS Code; release com o `.vsix` anexado, sem tomar o lugar de "latest" do VS Code.
