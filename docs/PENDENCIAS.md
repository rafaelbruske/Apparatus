# O que ainda falta

Estado: Fases 0 a 7 concluídas (veja `PLANO.md`). Esta lista reúne o que ficou de fora, com o motivo, o que é preciso para fazer e, quando
for o caso, a decisão que cabe ao dono do projeto. Atualizada em 22/12/2026.

## 1. Decisões que dependem de você

### 1.1 Uso do Apparatus em janelas em modo administrador
**Problema.** O Windows (UIPI) não entrega a um programa comum as teclas digitadas em uma janela elevada (Gerenciador de Tarefas,
instaladores, terminais "como administrador"). Enquanto uma delas está em primeiro plano, a expansão de snippets, a gravação de
macros e a tecla Windows do Apparatus não a alcançam. A tecla Windows cai para o menu do Windows (comportamento seguro), e o resto
volta sozinho ao sair da janela elevada. Hoje: **não implementado**.

**Opções:**
| Opção | O que é | Custo / risco |
|---|---|---|
| A. UIAccess | Um executável com `uiAccess="true"` no manifesto, que o Windows deixa ver janelas elevadas sem ser administrador. | Exige assinatura com certificado **confiável para o computador** e instalação em pasta protegida (`Program Files`). O instalador atual é por usuário (`%LOCALAPPDATA%`), então seria preciso um segundo instalador (MSI, com administrador) e um certificado de verdade (veja `ASSINATURA.md`). Não dá para testar sem eles. |
| B. Executar como administrador | Uma tarefa agendada de nível mais alto, no logon, sem UAC a cada vez. | Tudo o que o Apparatus inicia (ações, extensões, aplicativos abertos pelo launcher) passaria a rodar elevado, a menos que se implemente o lançamento "deselevado" (token do Explorer). Arrastar e soltar entre janelas comuns e elevadas deixa de funcionar. Muda a postura de segurança. |
| C. Não fazer nada (atual) | | As funções de teclado só deixam de valer enquanto a janela elevada está em primeiro plano. |

**Recomendação:** ficar na C até haver um certificado de assinatura; então fazer a A. A B só se a limitação incomodar muito, e
com o lançamento deselevado implementado antes.

### 1.2 Assinatura de código
Sem ela o SmartScreen avisa na primeira execução do instalador e a opção A acima é impossível. Veja `ASSINATURA.md` (como funciona,
custos, caminhos). Decisão: assinar ou não, e com qual serviço.

## 2. Verificação que ainda não foi feita com cliques reais
O roteiro numerado, para marcar o que já foi testado, está em `TESTES-PENDENTES.md`.

**Já confirmado pelo dono do projeto, no app instalado (0.7.4, 21/11/2026):** `Alt+Space` abre a busca; regravar o atalho em
Configurações → Atalho do launcher não abre mais o menu do sistema da janela (Restaurar/Mover/Tamanho).

O que o código e os testes cobrem está nas fases; o que **nunca foi exercitado com mouse e teclado de verdade**:
- Menu Iniciar do Apparatus: arrastar tiles (reordenar e mover entre seções), menu de contexto dos tiles, diálogos de renomear e
  "nova seção", menu de energia, ordem de rolagem com a roda do mouse.
- Configurações: cartões de ajustes da barra de tarefas (gravam no registro de verdade; só leitura foi vista), reiniciar o Explorer,
  seletores de arquivo e pasta, diálogos de importar backup e gravar macro.
- Ações e atalhos: o fluxo de "Gravar uma macro do teclado" pela interface (o gravador foi testado por teclas reais, a janela não).
- Launcher: `Ctrl+D`, `Shift+Del`, `Enter` em resultados de extensão e da área de transferência, `Ctrl+P` para fixar.
- Tray: o menu de contexto.
- **Assistente de IA** (branch `feature/assistente-ia`): roteiro manual em `docs/FASE8.md`. Já medido com provedor real pelo executor das perguntas de referência (24/11/2026: Groq 21/21 e 21/21, Gemini 19/21 com o prompt novo; ver `docs/ASSISTENTE-IA.md`). **Ainda não verificado:** respostas dentro do launcher com chave real, clique do mouse nos cartões, DPI alto, `run_my_action` real, cartão "Alternativa moderna" na tela e a mudança do tamanho do instalador (0.8.0 já inclui o assistente; comparar com os 80 MB). Acompanhar: o Gemini às vezes responde `propose_action` onde bastava `open_url`.
- **Opção "manter a janela aberta" no modo IA** (`AssistantKeepOpen`): implementada e coberta por teste unitário (padrão, clonagem, backup), mas **não verificada na tela**. O script `tests/Apparatus.UI/ai-keep-open.ps1` (atalho, Tab e um Bloco de Notas que toma o foco) abre o launcher e entra no modo IA, mas em 23/11/2026 o launcher não se escondeu nem sem a opção e sem o modo IA, com o app iniciado de um perfil descartável pelas ferramentas; o resultado não prova nada. Falta confirmar à mão (clicar fora com a opção desligada e ligada, atalho com a janela sem foco, botão ×) ou descobrir por que o teste não vê o launcher esconder.
- **O teste de snippets** (`tests/Apparatus.E2E.Snippets`) não pôde ser repetido na última rodada (a janela de teste não conseguiu o
  primeiro plano; ele aborta sem digitar). Passou 12/12 antes da fase 7.

## 2.1 Incidente de 22/11/2026: instalação que só existia dentro do sandbox do Claude
O 0.7.2/0.7.4 "instalado" nesta sessão foi executado por uma ferramenta do aplicativo Claude, que roda dentro de um pacote MSIX:
tudo o que ele gravou em `%LOCALAPPDATA%`, `%APPDATA%` e `HKCU` (pasta do programa, "iniciar com o Windows", entrada em "Aplicativos
instalados", dados e configurações) ficou numa cópia privada, em `%LOCALAPPDATA%\Packages\Claude_*\LocalCache`, invisível para o
Windows. Por isso, depois do reinício: o atalho "não encontrava o programa", o app não aparecia em Aplicativos instalados e não
abria com o Windows. Nada foi desinstalado pelo Windows.
- **Os dados do usuário (configurações, snippets, ações, fixados) estão nessa cópia privada**; as pastas reais têm só o que um
  Apparatus aberto fora do sandbox criou (padrões). `build\migrar-dados.ps1 -Aplicar`, rodado num PowerShell do próprio usuário,
  guarda um backup das pastas reais e copia a cópia privada sobre elas. Depois, instalar com um duplo clique no `Setup.exe`.
- Corrigido junto, na 0.7.5: o início automático é refeito sozinho se a configuração está ligada mas a entrada sumiu ou aponta
  para outro lugar (`AutoStart.Reconcile`, só em cópia instalada); e um erro ao sair (`SingleInstance.Dispose` chamado duas vezes).
- Regra para o futuro: instaladores e verificações de instalação "de verdade" devem ser feitos pelo usuário, fora do aplicativo Claude.

## 2.2 Ideias para depois (assistente)
- **Markdown nas respostas** (versão mínima: negrito, listas, `código`): desejado, não feito.
- **Histórico de conversas em disco:** sem interesse agora; teria de ser criptografado como o da área de transferência.
- **Modo "JSON no texto"** para modelos locais pequenos (Ollama): ideia futura.
- **Janela de chat própria:** descartada; a opção `AssistantKeepOpen` cobre a necessidade.
- Mais pares clássico → moderno no catálogo (`ncpa.cpl`, disco), ao custo de aumentar o prompt.

## 2.3 Janela de configurações (em andamento)
- **Feito:** `SettingsView`, `SnippetsView` e `ActionsView` (UserControls) são páginas de uma **janela própria do Windows**, a `SettingsWindow`
  (barra de título, minimizar, maximizar, item na barra de tarefas, 1280×780), com uma barra lateral por grupo (Apparatus, Módulos, Menu
  Iniciar, Assistente de IA, Windows). Entre 24/11 e 25/11/2026 elas ficaram dentro do launcher (commit 4611f66); em 25/11 voltaram a uma janela
  separada, como antes. O launcher só pesquisa e conversa: `Ctrl+,`, a engrenagem do rodapé, a bandeja e os comandos o escondem e abrem a janela.
  Sair de uma página com edição não salva (trocar de página ou fechar a janela) pergunta antes; gravar uma macro esconde a janela e a mostra de novo;
  "Capturar agora" a minimiza. Os comandos "Novo snippet", "Nova ação" e as propostas do assistente abrem a página certa.
- **Verificado (25/11/2026, build local, perfil isolado):** a janela abre pelo `--settings` com a barra lateral e a página Geral; `Esc` não a fecha;
  `tests/Apparatus.UI/browse-without-edits.ps1` passa para snippets e ações (controle com diálogo, 0 diálogos ao navegar).
  **Não verificado desde a mudança:** abrir pela engrenagem, por `Ctrl+,` e pela bandeja; fechar com edição pendente; gravação de atalho e de macro;
  seletores de arquivo; "Capturar agora"; DPI alto; o app instalado.
- **Barra de título e ícones (25/11/2026):** a janela usa a barra de título integrada (Mica, ícone e título à esquerda, botões do sistema sem
  cor); os itens da barra lateral voltaram a ter ícone (os glifos estavam vazios no código; agora escritos como escapes Unicode).
- **Snippets e Ações em tela cheia (25/11/2026):** ao abrir uma dessas páginas o menu lateral das configurações some e a lista da própria página ganha um botão "Voltar" no topo, que leva à última página de configurações aberta (pergunta antes se há edição não salva). Verificado pela automação (menu lateral some, o botão aparece, Voltar o traz de volta e seleciona "Geral"; `browse-without-edits.ps1` passa nas duas telas). As listas das duas páginas têm a mesma largura (360 px; a de snippets tinha 340), então o botão, a busca e a coluna de detalhe ficam nas mesmas posições (medido). Não verificado: o teclado e a busca (`Ctrl+F`) a partir dessas páginas, já que a caixa fica escondida com o menu.
- **Alinhamento das páginas (25/11/2026):** as páginas de configurações começavam a distâncias diferentes do menu lateral (de 414 a 452 px, porque o painel com `MaxWidth` tomava a largura do conteúdo de cada página). Agora ficam numa coluna de no máximo 760 px, centralizada por duas colunas laterais iguais: todas começam no mesmo ponto (medido nas 12 páginas). Snippets e Ações não mudaram.
- **Busca nas configurações (25/11/2026):** a caixa acima da barra lateral (`Ctrl+F`) **filtra** a janela: a barra lateral passa a mostrar só as
  páginas que têm alguma configuração com as palavras digitadas (com a contagem de blocos ao lado, e sem os títulos de grupo vazios) e cada
  página mostra só os **blocos** (um título e o cartão abaixo dele) que as têm. A página tem de ter todas as palavras, no bloco ou no título da
  página (digitar o nome de uma página mantém a página inteira). Sem diferenciar maiúsculas nem acentos (`SettingsSearch`, testado em
  `SettingsSearchTests`); os blocos são lidos do XAML de `SettingsView`, então uma configuração nova é achada sozinha. `Enter` abre a
  primeira página, a seta para baixo entra na barra lateral, `Esc` limpa. Se a página aberta não tem nada, vai para a primeira **página de
  configurações** que tem (menos a partir de Snippets e Ações, para não perguntar sobre edições não salvas no meio da digitação). Snippets e
  Ações entram só por palavras-chave fixas. A primeira versão (lista de sugestões) abria a página já na primeira seta, por isso foi trocada.
  **Verificado** pela automação (barra lateral filtrada, contagens, página só com o bloco, limpar restaura). **Não verificado:** o teclado real
  (seta e `Enter`) e a aparência. O filtro é por bloco: um cartão grande aparece inteiro mesmo que só um campo combine. As palavras achadas ficam **marcadas** (fundo âmbar) nos textos e nos cabeçalhos dos controles (`SettingsSearch.FindRanges` calcula as posições no texto original, ignorando acentos; marcas saem ao limpar a busca). Verificado numa captura; não verificado em tema claro.
- **Correções (26/11/2026):**
  - **A digitação não abre mais Snippets nem Ações** (antes, "macro" ou "gatilho" tiravam o menu lateral e a caixa de busca no meio da palavra):
    elas só abrem por `Enter` ou clique (`SettingsSearch.PageToJumpTo`, testado). Quando nenhuma configuração tem as palavras, a página mostra um
    aviso, que diz qual das duas `Enter` abre.
  - **Página vazia depois do "Voltar":** abrir Snippets ou Ações encerra a busca, e um pedido de fora para mostrar uma página (launcher, bandeja,
    comandos) também.
  - **Atalho do launcher durante a gravação de macro:** voltou a ser ignorado (a proteção sumiu na separação da janela, em 25/11). E se a gravação
    falhar ao começar, a janela escondida agora volta.
  - **`browse-without-edits.ps1`:** podia pegar a janela de pré-aquecimento do launcher; agora espera a janela de configurações e a lista.
  - **Verificado** (build local, perfil isolado, automação de interface): "macro", "gatilho" e "zzzz" digitados letra a letra, o botão de busca da
    caixa (mesmo evento do `Enter`), "Voltar", a engrenagem do launcher com um filtro ativo; o atalho ignorado durante a gravação e de volta
    depois; o `browse-without-edits.ps1` 5 vezes em cada página, sem falha. **Não verificado:** a tecla `Enter` real, a bandeja, a falha ao iniciar
    a gravação e o app instalado.
  - Ao digitar, a página pode mudar a cada letra (os começos da palavra também combinam); o "Voltar" leva à última que ficou aberta, não à
    de antes da busca.
- **Dica "Ctrl+F" por toda a janela (26/11/2026, achada pelo dono no 0.9.9):** o WinUI mostra por padrão a dica do atalho de um `KeyboardAccelerator` sobre o
  elemento que o registra, aqui a raiz da janela, então ela aparecia onde o mouse parasse. Corrigido com `KeyboardAcceleratorPlacementMode = Hidden`.
  **Verificado** (build local, mouse automatizado): a dica aparecia no menu lateral, na margem e num cartão e deixou de aparecer; `Ctrl+F` continua levando à
  caixa de busca. **Não verificado:** no app instalado.
- **"Pasta de build" no app instalado (26/11/2026, visto na captura do dono):** sem fonte de atualização (o padrão), Sobre e "Atualizações e dados" diziam que o
  app instalado rodava de uma pasta de build, porque a detecção passava pelo `UpdateManager`, que só existe com uma fonte. Agora a versão instalada vem do
  localizador do Velopack. **Verificado** no pacote 0.9.10, numa cópia do `Portable.zip` (mesma disposição de uma instalação) com perfil isolado e sem fonte:
  as duas páginas mostram a versão instalada; a build local continua dizendo "pasta de build". **Não verificado:** no app instalado pelo `Setup.exe`.
- **Corretor ortográfico desligado no app inteiro (26/11/2026, pedido do dono):** o sublinhado vermelho marcava nomes e termos que o dicionário não conhece
  ("Flutter"). Em `App.xaml.cs`, toda `TextBox` que recebe o foco tem `IsSpellCheckEnabled = false` (o corretor só atua enquanto se digita). Escolhido o foco, e não
  um estilo em `App.xaml`, porque assim alcança também as caixas que vivem dentro de outros controles (a lista editável "Categoria" e a busca das configurações) e as
  criadas no código. **Verificado** (build local, perfil isolado, registro temporário depois removido): Nome, Tags, Categoria, busca e conteúdo dos snippets, busca e
  fonte de atualizações das configurações, launcher e menu Iniciar passaram de ligado para desligado ao receber o foco (o conteúdo já estava desligado).
  **Não verificado:** a ausência do sublinhado digitando de verdade (preencher por automação não o faz aparecer, nem antes da mudança), a tela de Ações e as
  janelas de diálogo, que usam o mesmo mecanismo.
- **Cursor invisível no tema claro (26/11/2026, achado pelo dono):** no launcher (busca e conversa) o cursor de texto saía branco sobre fundo claro. Causa, medida: o
  WinUI desenha o cursor como o inverso do que está sob a caixa, levando em conta a opacidade; as caixas do launcher e do menu Iniciar são transparentes sobre o acrílico.
  A correção é uma superfície quase opaca só no tema claro (`LauncherSearchSurfaceBrush` e `StartSearchSurfaceBrush` em `App.xaml`: branco a 90%; no escuro nada
  muda; no alto contraste, a cor de janela do sistema). A linha de busca do launcher fica um pouco menos translúcida no tema claro. **Verificado** (build local, perfil
  isolado, tema forçado por um código temporário depois removido, brilho do cursor medido na tela, 0 = preto): launcher claro de 255 sobre 240 para 47 sobre 252; menu
  Iniciar claro de 142 sobre 245 para 47 sobre 252; escuro igual ao de antes nas duas janelas. **Não verificado:** o app instalado, o tema do Windows realmente em claro,
  o menu Iniciar com o tema próprio diferente do do sistema, o alto contraste e DPI alto. A caixa de texto das anotações da captura de tela também é translúcida
  (fundo preto a 25%) e pode ter o cursor pouco visível sobre imagem clara: não testada.
- **Falta:** redesenhar Snippets e Ações como lista + pré-visualização + `Ctrl+K`; página das Configurações do Windows (catálogo do
  assistente) e links diretos de páginas para o assistente; categorias Privacidade, Atalhos de teclado e Avançado.

### Página "Sobre" (25/11/2026)
- Configurações → **Sobre** mostra a versão, a licença do Apparatus (0BSD) e o link do repositório, e a seção **Licenças de código aberto**
  com os 25 componentes de terceiros do instalador. Cada linha traz "Nome (vVersão)", "Autor · Licença" e "Ver licença"; clicar abre um diálogo com
  o aviso de copyright, o texto completo da licença (rolável, em fonte monoespaçada) e os links do repositório e do NuGet. Se a pasta
  `licenses\` existe ao lado do programa (instalado), há o botão "Abrir a pasta com os avisos completos". Dados em `third-party-licenses.json`
  (embutido no Core, `ThirdPartyLicenses`), mantidos junto com `THIRD-PARTY-NOTICES.md`; um teste confere que as duas listas concordam.
- **Verificado** na tela (build de depuração, perfil isolado): o item no menu lateral, a lista, o diálogo do Velopack e o do Windows App SDK,
  e que o Esc fecha só o diálogo. **Não verificado:** os links abrindo no navegador, o botão da pasta de licenças (só existe no instalado),
  DPI alto e o teclado (Tab/Enter nas linhas).
- **Falta:** os termos de uso para o usuário final exigidos pela licença do Windows App SDK (diálogo de primeiro uso); veja `THIRD-PARTY-NOTICES.md`.

### Captura de tela (25/11/2026)

Implementada (ver `docs/CAPTURA.md`): seleção com anotações e modo de texto, captura automática (Shift+Print Screen), PNG/JPEG com qualidade,
ajuste do Print Screen do Windows com desfazer exato. Verificada à mão em 2 monitores de 100 %; o que não foi verificado está listado no próprio documento.

- **Cruz invisível sobre branco (27/11/2026, achada pelo dono num dos PCs; corrigido):** com a "Seleção de precisão" padrão, que inverte as cores,
  a cruz sobre o branco escurecido saía em 128 sobre 127. A captura passou a ter cruz própria, branca com contorno preto (`docs/CAPTURA.md`).
  **Verificado** (build local e pacote 0.9.20 em cópia portátil, perfil isolado, mouse automatizado, monitor a 100 %): em duas capturas seguidas, o
  Windows mostra a cruz nova sem seleção, fora dela e desenhando com o lápis; mover e redimensionar seguem com os ponteiros do Windows. **Não
  verificado:** o app instalado, escala acima de 100 %, ponteiro ampliado nas opções de acessibilidade e o outro PC do dono.

- **Redimensionar atrapalhava o desenho junto à borda (08/12/2026, pedido do dono; corrigido):** a faixa de 7 unidades em torno da borda redimensionava
  mesmo com uma ferramenta escolhida. Agora só redimensiona sem ferramenta (`SelectionGeometry.HitTest(..., canResize)`, com testes) e os quadradinhos
  somem enquanto há ferramenta. O dono testou o 0.9.27 e pediu que um clique fora da área, com ferramenta, também não fizesse nada (antes começava uma
  área nova): desde o 0.9.28 ele é ignorado, no mesmo monitor e no outro, e o teclado volta para a janela da área. Com isso saiu a folga do 0.9.27, em que
  um clique poucos pixels além da borda ainda desenhava. **Verificado** (build local, perfil isolado, mouse automatizado, 2 monitores a 100 %): com o
  retângulo, cliques longe, a 4 px da borda, acima dela e no outro monitor não mudaram a área nem desenharam, e o foco voltou ao primeiro monitor; com
  texto, clique fora não abre caixa e grava a que estava aberta; sem ferramenta, arrastar fora continua criando uma área nova. **Não verificado:**
  `Ctrl+Z` e `Ctrl+C` de verdade depois do clique no outro monitor, escala acima de 100 % e o app instalado.

- **Copiar o texto da imagem, OCR (09/12/2026, branch `feature/captura-ocr`):** botão na barra (e `Ctrl+T`) que lê a área com o motor do Windows
  (`Windows.Media.Ocr`) e copia o texto; sem texto, a captura fica aberta com um aviso. Detalhes em `docs/CAPTURA.md`. **Verificado:** 35 testes novos
  (991 no total) e a compilação; a classe `CaptureOcr` rodou num programa de prova fora do app, com imagens geradas (idioma Português do Brasil, o único
  instalado aqui): texto escuro no claro de 11 a 28 px, claro no escuro, faixa de 20 px (ampliada) e imagem sem texto (aviso). Leu tudo, com erros
  pequenos de reconhecimento em texto de 14 px (um "do" lido "dc" e um "R$" que sumiu; com 11, 16 e 28 px saiu certo), então **o resultado não é
  perfeito e vale conferir o texto colado**. **Código pequeno (10/12/2026):** numa imagem de 287 x 232 px com `using ...;` de ~13 px (claro no escuro), a primeira versão devolveu as palavras fora de ordem (todos os "using" juntos, depois o resto das linhas) e com "uslng"; agora as palavras são postas em linhas pela posição e a área é lida de novo ampliada 2x, e saíram as 13 linhas certas, com erros que restam do motor ("Movimentacao" certo, mas "Netz" por "NetZ", `;` e "IO" que faltam em duas linhas). Não adiantou inverter as cores nem ampliar 3x. **Seção do OCR nas configurações (10/12/2026):** explicação, lista de idiomas instalados (`OcrEngine.AvailableRecognizerLanguages`; aqui só Português (Brasil), que a prova listou certo), botão para `ms-settings:regionlanguage` e "Atualizar lista". **Não verificado:** a página na tela (layout, quebra de linha, tema claro, escala 150 %/175 %), o botão abrir mesmo as configurações, a lista com mais de um idioma, **Achado do dono, mesmo dia:** o recurso de OCR não aparece na tela de idiomas do Windows 11; o comando `Add-WindowsCapability` rodou com sucesso mas o inglês não apareceu, nem no Apparatus nem nas configurações. O `CBS.log` mostra o pacote `LanguageFeatures-OCR-en-us` instalado com "Reboot required: yes" e `C:\Windows\OCR` ainda só com `pt-br`; `OcrEngine.AvailableRecognizerLanguages` só listava pt-BR, ou seja, **falta reiniciar o Windows** (a reinicialização ainda não foi feita nem conferida). O texto da página foi corrigido (o comando é o caminho; reiniciar; o idioma também precisa estar em "Idiomas preferidos" para ser usado, e a lista agora marca os que estão fora dela). Não verificado: o inglês aparecer na lista depois de reiniciar. **Visto pelo dono (14/12/2026):** o inglês aparece na lista do Apparatus. **Não verificado:** o botão e `Ctrl+T` na tela da captura (mouse e teclado reais), o aviso de "sem
  texto", texto de verdade da tela (fontes e antisserrilhado de outros programas), outros idiomas, escala acima de 100 % e o app instalado.

- **Desfoque, conta-gotas, mover desenhos e idioma do OCR (11/12/2026, a pedido do dono; feito, branch `feature/captura-anotacoes`):** detalhes e o
  que foi verificado em `docs/CAPTURA.md`. **Não feito:** o conta-gotas fora da tela de captura (um comando no launcher, por exemplo). **Atenção:** o desfoque nas intensidades baixas deixa o texto quase
  legível; para senhas vale o padrão (60 %) ou "Proteger senha". **Não verificado:** escala acima de 100 %, salvar e imprimir com desfoque, mover lápis e
  marca-texto, desfoque numa área do tamanho da tela e o app instalado. O prompt do assistente passou a citar os recursos novos, sem medição com IA de verdade.
  **Ajustes depois do teste do dono, mesmo dia:** ponteiro normal com o popup da cor aberto e sobre a barra; moldura ao passar em qualquer ponto do item
  (o arraste continua pela borda); desfoque a partir de 1 %; o botão de idioma saiu e o botão do OCR abre a barra, com "Copiar texto" (`Ctrl+T` segue
  copiando direto). **Não verificados na tela** por quem fez; o dono vai testar.
  **Cor personalizada na paleta e ícone no "Pegar cor da tela" (11/12/2026):** compilados e com os testes passando; **não vistos na tela**.

Pendências do módulo (atualizado em 25/11/2026):

*Assistente de IA*
- **Feito (25/11/2026):** o prompt do assistente cita a captura (e traz um exemplo "como tiro um print?"), a tela `capture` entrou na lista fechada
  `AssistantTools.Screens` (o esquema da ferramenta agora é gerado dessa lista), o `ResultExecutor` abre a página, e há duas perguntas novas em
  `assistant-eval.json` (23 no total). Coberto por testes offline.
- **Pendente: rodar as 23 perguntas com um provedor real** (o teste opt-in `Integration_RealProvider_...`, com `APPARATUS_TEST_GEMINI_KEY` ou
  `APPARATUS_TEST_GROQ_KEY`) para medir se a IA realmente passa a sugerir a captura e se o prompt maior não piorou as outras. Nada disso foi medido com IA de verdade.

*Segurança e ciclo de vida*
- **Desinstalar com a captura ligada deixava a opção do Windows desligada** (confirmado numa desinstalação em 22/12/2026; corrigido em 23/12/2026, 0.9.38):
  o gancho de desinstalação devolve a opção (`docs/CAPTURA.md`). **Falta verificar** numa desinstalação real. Continua de fora: a versão portátil (não há
  desinstalação) e a captura desligada por um `settings.json` trocado ou apagado, sem passar pela chave das configurações: a opção só volta ao ligar e
  desligar a captura.
- Se o Windows religar a opção sozinho (atualização, política), o Apparatus a desliga de novo só ao iniciar.

*Uso e verificação*
- Verificar: impressão, monitores com DPI diferente de 100 %, uso só com teclado, o app **instalado** (os testes foram em build local e publicado, perfil isolado)
  e a tecla Print Screen sozinha com o Lightshot fechado (ele a segura; os testes usaram outra tecla).
- **A dica da barra** (nome e atalho do botão) foi refeita porque a padrão do XAML leva ~1 s; a falha total relatada não foi reproduzida. Confirmar no app instalado.
- O flash da captura automática foi medido em 2 monitores (brilho sobe e volta em ~300 ms, o arquivo salvo não o contém); não foi visto em DPI alto.

*Limites do módulo*
- Um texto já inserido não pode ser reescrito: só movido ou apagado.
- Fonte e tamanho do modo de texto não são lembrados entre capturas (a cor é).
- A leitura da tela usa GDI: conteúdo protegido ou em tela cheia exclusiva pode sair preto (a gravação, com Windows.Graphics.Capture, resolveria).
- A janela de salvar só abre em Imagens (limite do seletor do Windows); a pasta configurada vale para a captura automática.

*Futuro*
- **Gravação de tela** (monitor inteiro ou janela de um aplicativo): planejada sobre `CaptureTarget`/`IFrameSource` com Windows.Graphics.Capture.

## 2.4 Menu Iniciar no estilo clássico (24/11/2026)
- O menu Iniciar do Apparatus passou ao layout de duas colunas (como o do StartAllBack): à esquerda os apps fixados e os mais usados
  ("Usados recentemente"), "Todos os programas" e a busca embaixo; à direita o usuário e os locais do sistema (Documentos, Imagens,
  Músicas, Downloads, Itens recentes, Este Computador, Painel de Controle, Configurações, Windows Update, Executar…, Configurações do
  Apparatus) e o menu Desligar. Os dados dos fixados (seções) continuam os mesmos.
- **Deixou de existir na tela (código removido, dados mantidos):** blocos em grade, arrastar para reordenar ou mover entre seções, botão
  "Nova seção", renomear/mover/excluir seção pelo menu da seção, barra rápida do rodapé e o ajuste "Itens por linha" (escondido nas
  configurações). Mover para uma seção e criar seção continuam no menu de contexto de um item fixado.
- **Verificado:** o menu abre com os elementos esperados nas duas colunas (automação de interface). **Não verificado:** aparência,
  clique e teclado reais, DPI alto, menu de contexto e o menu Desligar na nova posição.

## 2.5 Tarefas dos aplicativos no menu Iniciar (24/11/2026)
- Cada app com "tarefas" na lista de atalhos do Windows (Nova janela, Nova janela privativa, Nova sessão…) ganha um botão `›` na linha, no menu
  Iniciar, que mostra essas tarefas. O Apparatus lê o arquivo `%APPDATA%\Microsoft\Windows\Recent\CustomDestinations\<hash>.customDestinations-ms`
  do app (nome = CRC-64 do AppUserModelID em maiúsculas, UTF-16) e usa a primeira categoria, que são as tarefas (`JumpLists`, `JumpTaskReader`).
- **Limites:** só as tarefas (não os "recentes/frequentes" do app); só apps que gravaram a lista (um app que nunca a criou não mostra o botão);
  apps clássicos identificados por caminho (sem AppUserModelID) podem não ter arquivo; os itens usam um ícone genérico; sem teclado
  (só clique). **Verificado:** o botão aparece e o menu lista as tarefas do AnyDesk (automação); o hash confere com os arquivos de Chrome, Edge e
  Firefox desta máquina. **Não verificado:** executar uma tarefa, Chrome/Edge/Firefox na tela, aparência.

## 2.6 Menu de contexto clássico (24/11/2026)
- Configurações → Windows → "Menu de contexto do Windows": um interruptor liga o menu clássico do botão direito (cria a chave
  `HKCU\Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32` com o valor padrão vazio) ou volta ao do Windows 11 (apaga a
  chave `{86ca1aa0-...}`). Depois de mudar, pergunta se reinicia o Explorer ("Reiniciar" ou "Mais tarde"). Classe `ClassicContextMenu`.
- **Verificado** pela automação de interface num perfil descartável: ligar cria a chave com valor vazio, desligar a apaga, o diálogo aparece; o
  Explorer não foi reiniciado. **Não verificado:** o efeito no menu depois de reiniciar o Explorer.

## 3. Funcionalidades que ficaram de fora
- **Barra de tarefas própria (AppBar, módulo A2).** Deliberadamente não feita: a bandeja do sistema não tem API pública para ser
  hospedada, a barra original precisa ser escondida e quebra a cada atualização do Windows. O plano a marcava como opcional.
- **Gravação de macros com o mouse** (não existe passo de clique) e **Win+clique** (o gancho de teclado não vê o mouse).
- **Toque e caneta** no botão Iniciar ficam com o Windows (só o mouse é interceptado).
- **Localização:** toda a interface está em português do Brasil, fixa no código.
- **Barras de tarefas secundárias** (outros monitores) têm o botão Iniciar localizado, mas nunca foram testadas.

## 4. Instalador e distribuição
- O `Setup.exe` não está assinado (SmartScreen avisa).
- Defeito do Velopack 1.2.161: `Setup.exe --silent -- <argumentos>` dá erro interno. Não use argumentos para o programa. Verificar se
  versões novas corrigem.
- Depois de uma instalação **silenciosa** o programa não é iniciado sozinho (a instalação comum o inicia).
- Para atualizações é preciso **hospedar** a pasta de release (uma pasta de rede/nuvem sincronizada ou um endereço web); o app só
  consulta a fonte escolhida em Configurações → Atualizações.
- **Versão em um só lugar (26/11/2026):** `<Version>` do `Directory.Build.props` (começou em 0.9.16). O `release.ps1` e o `verify-release.ps1` a usam quando não
  recebem `-Version` (`build\get-version.ps1`), o workflow de release recusa outro número e o teste `AppVersionTests` reprova um `.csproj` com
  versão própria. **Verificado:** nesta máquina (testes, instalador 0.9.16 gerado e conferido). No GitHub, a primeira release (`v0.9.29`, 08/12/2026) saiu com esse número.
- **Release no GitHub (25/11/2026; pelo botão desde 08/12/2026):** `.github/workflows/release.yml` roda num Windows do GitHub quando o dono clica em **Run
  workflow**, na aba Actions, na `master`, e digita a versão do código. Ele recusa versão que já tem tag, roda os testes, gera o instalador com o
  `release.ps1` (que **falha se faltar licença**), confere o resultado com o `build/verify-release.ps1` e só então **publica** a release (sem rascunho),
  criando a tag, com notas dos pull requests e todos os arquivos de `artifacts\releases`. O envio de tag, que era o jeito original, saiu (decisão do dono):
  publicava sem confirmação e nunca tinha rodado. Guia, ordem dos passos e o que fazer quando falha em `docs/LANCAMENTO.md`.
  **Verificado no GitHub:** a primeira release, `v0.9.29`, saiu completa pelo botão (tag, seis arquivos, notas por rótulo), e o dono atualizou o app da
  0.9.28 para ela. O workflow sem o gatilho de tag já publicou releases depois disso (a partir da `v0.9.30`). **Não verificado:** instalar pelo `Setup.exe`
  de lá e o botão recusando uma execução no GitHub. Com publicação direta, uma falha no último passo deixa uma release pela metade: apague a release e a tag e refaça.
  **Ideia (sem decisão):** pacote delta com `vpk download github`.
- **Verificação dos pull requests (25/11/2026):** `.github/workflows/ci.yml` ("Verificar" / trabalho "Compilar e testar") compila o app e os projetos E2E, roda os
  testes unitários, confere a sintaxe dos scripts de `build\` e ensaia o instalador (`release.ps1` + `verify-release.ps1` com versão descartável) em cada pull
  request para a `master`. Guia em `docs/VERIFICACAO-PR.md`. **Verificado:** os passos do arquivo, extraídos e executados aqui na ordem, passam; o passo de
  sintaxe falha num script quebrado; e **no GitHub** a execução completa deu verde em cerca de 3 min 15 s (798 testes, ensaio do instalador gerando o `Setup.exe` de 82 MB).
  A primeira execução falhou num teste de extensões por tempo esgotado (limite de 3 s, agora 15 s). Em 26/11/2026 o dono marcou "Compilar e testar" como
  verificação obrigatória na proteção da `master`. **Não verificado:** que o instalador gerado lá instala e abre, e ver a regra barrar um pull request vermelho.
- **Dependabot (26/11/2026):** `.github/dependabot.yml` pede as atualizações das ações dos workflows uma vez por mês e, nos pacotes NuGet, só as correções de
  segurança (`open-pull-requests-limit: 0`); os alertas e os "security updates" já estavam ligados pelo dono no GitHub. Os dois pontos que faltavam foram
  tratados: o teste `VpkVersionTests` reprova quando a versão do `vpk` (workflows, `release.ps1` e READMEs) difere do pacote `Velopack`; a atualização das
  listas de licenças num pull request de NuGet continua manual, de propósito. Como lidar com cada pull request: `docs/VERIFICACAO-PR.md`.
  **Verificado:** o YAML lê sem erro (PyYAML) e o teste passa, e falha com uma versão diferente. **Não verificado:** o arquivo contra o esquema do GitHub e o
  Dependabot em ação, o que só acontece depois do merge na `master` (conferir em Insights → Dependency graph → Dependabot).
- **Atualização pelo GitHub (25/11/2026):** o app usa o `GithubSource` do Velopack, que pergunta à API qual é a release mais recente e compara
  localmente, sem enviar a versão instalada. **Verificado:** o pedido real da biblioteca, medido num servidor de gravação, e (08/12/2026, pelo dono) o app
  instalado na 0.9.28 se atualizando para a 0.9.29. Detalhes em `docs/LANCAMENTO.md`.
- **Repositório fixo, barra de download e primeira configuração (22/12/2026, 0.9.37):** o campo "De onde vêm as atualizações" e o botão "Usar o GitHub"
  saíram; entraram "Atualizações automáticas" com a frequência, a barra de progresso, o "Atalho na área de trabalho" (o instalador deixou de criá-lo) e a
  janela "Primeira configuração" (só quando não há `settings.json` e o app está instalado, ou com `--setup`). **Verificado:** os testes
  (`UpdateSettingsTests`, `UpdateScheduleTests`, `DesktopShortcutTests`), a compilação, a janela de primeira configuração e a página do Notch aberta por ela
  (perfil isolado), e (pelo dono) o 0.9.37-teste.1 instalado do zero. Na atualização real do 0.9.37-teste.3 para a 0.9.37 (23/12/2026, pelo dono), a barra
  acompanhou o download e o atalho da área de trabalho, excluído antes à mão, não foi recriado. **Não verificado:** se um atalho que existe continua lá depois
  de uma atualização. Na versão portátil não há atalho do menu Iniciar para copiar, então marcar o atalho mostra um erro.
- Tamanho: 177 MB instalado, 80 MB o instalador. `Microsoft.Windows.SDK.NET.dll` (24 MB) é o maior arquivo e não é reduzível sem
  cortes arriscados do WinUI.

### Modelos de issue e de pull request (25/11/2026)
- `.github/ISSUE_TEMPLATE/` (formulário de erro, formulário de sugestão e `config.yml` que desliga a issue em branco) e
  `.github/PULL_REQUEST_TEMPLATE.md`, todos bilíngues (campos em inglês e português, já que o projeto aceita os dois idiomas). O de erro pede área,
  versão do Apparatus (Configurações → Sobre), versão do Windows (`winver`), passos, esperado, log de `%LOCALAPPDATA%\Apparatus\logs` e avisa para não
  colar chaves nem texto copiado; o de sugestão pede o problema antes da solução e confere os princípios do projeto; o de pull request segue as regras do
  `CONTRIBUTING.md` (testes, docs em dois idiomas, recursos novos desligados, pacotes de terceiros, "o que não testei").
- **Verificado:** o YAML dos três arquivos lê sem erro, sem `id` nem opção repetidos. **Não verificado:** a aparência no GitHub, que só reconhece os modelos
  depois de estarem na `master` (conferir em *New issue* e ao abrir um pull request).
- **Depende de você:** o link "Vulnerabilidade de segurança" do `config.yml` só funciona se o **relatório privado de vulnerabilidade** estiver ligado em
  Settings → Security do repositório; senão a página dá 404. Ligue-o ou tire esse item do `config.yml`.
- **`SECURITY.md` e `SECURITY.pt-BR.md`** (na raiz, como os README e os CONTRIBUTING): como relatar em particular, o que enviar, o que esperar (sem
  prazo garantido, projeto de uma pessoa), só a última versão recebe correção, o que conta como vulnerabilidade (as promessas do projeto: chave da IA,
  nada executa sem clique, nada sai do PC sem o usuário ligar) e os limites conhecidos da seção 5 abaixo, que não contam. Se esses limites mudarem,
  atualize os dois arquivos. Um `CODE_OF_CONDUCT.md` foi descartado. **Não verificado:** a aba Security do GitHub exibindo o arquivo (só depois do push
  na `master`).

## 5. Segurança e privacidade, limites conhecidos
- Extensões rodam com as suas permissões, sem isolamento; a proteção é a ativação explícita.
- O backup `.apparatus` exportado à mão e as cópias de segurança da sincronização **não são criptografados**; a pasta de sincronização só é se
  você definir uma senha (podem conter ações e textos de snippets).
- A gravação de macros não detecta campos de senha de navegadores.
- O histórico da área de transferência é protegido contra outras contas e discos roubados, não contra um programa rodando como você.
- Favoritos de arquivo não são validados (se o arquivo for movido, o `Enter` mostra um erro).

## 6. Pequenos defeitos e ideias
- **Extensões: execução na janela e formulários (11/12/2026, a pedido do dono; feito):** `"execution": "foreground"` mostra
  andamento, sucesso ou erro no launcher; a ação `form` substitui prompts em console (o `done` passou a aceitar `ok` e
  `message`). Detalhes em `docs/EXTENSOES.md`. **Verificado:** numa cópia do app, com um banco simulado: formulário com senha
  errada e certa, execução com sucesso e com erro, `Esc`, e a senha não vai para o log. **Não verificado:** tema claro, o formulário aberto
  pelo menu Iniciar e o campo do tipo `choice` na tela.
- **Ajuda das extensões na busca (11/12/2026, a pedido do dono; feito):** `gatilho help` mostra o `AJUDA.md` da extensão no lugar dos
  resultados, com rolagem, e `gatilho comando help` mostra `ajuda\<comando>.md`; detalhes em `docs/EXTENSOES.md`. O código aparece com cor e fundo, conferido na tela só no tema escuro. **Não feito:** links clicáveis, tabelas e selecionar o texto para copiar. Quem já
  tinha instalado uma extensão incluída só ganha a ajuda dela com "Restaurar original" (o cartão passa a aparecer como "alterada").
- **Clicar na notificação de versão nova não fazia nada (10/12/2026, relatado pelo dono; corrigido):** o ícone da bandeja ignorava o clique
  em notificações. Agora abre Configurações → Atualizações e dados. **Verificado:** num perfil isolado, enviando ao app a mensagem que o Windows
  manda no clique. **Não verificado:** o clique de verdade na notificação, o clique pela central de notificações e a versão instalada.
  Os outros avisos (sincronização, atalho em uso, captura salva) continuam sem ação ao clicar.
- **Notch, puxador (22/12/2026):** o dono confirmou o funcionamento no 0.9.36-teste.4; **não verificado** caso a caso: as quatro bordas, escala acima
  de 100 % e segundo monitor. Os tempos (120 ms para abrir, 600 ms para sumir) e o tamanho são fixos; ajustar se o dono achar ruim.
- **Notch, posição e área de trabalho (18/12/2026), o que não foi visto na tela:** a posição "parte inferior" (a barra de tarefas do PC de teste está
  lá; só testes de unidade); mover a barra de tarefas com o notch ligado; a redução em tela baixa (150 %); em pé, as escolhas de cidade, aplicativo, disco
  e ação, as páginas e a lateral direita no lápis; o segundo monitor (o dono confirmou em 22/12 só a abertura nele com tela inteira no outro); jogo em tela cheia com o painel fixo. A barra de tarefas com "ocultar
  automaticamente" conta como estando na borda dela.
- **Notch (primeira parte feita em 15/12/2026; detalhes, o que foi visto na tela e o que não foi em `docs/NOTCH.md`).** **Edição pelo lápis:** protótipo feito em 16/12/2026
  (arrastar, mudar de página pelas bordas, tamanho, remover, adicionar, concluir e cancelar). No mesmo dia saíram as falhas anotadas nele: trocar a
  ação de um cartão, reordenar e apagar páginas pelo painel, cancelar ao desligar o notch, a lista das configurações acompanhar o painel (e a
  edição recomeçar se os cartões mudarem nas configurações) e "Adicionar em página nova" no lugar do botão "Nova página", que não mostrava nada.
  Esses ajustes foram vistos na tela (ver `NOTCH.md`).
  **Depois disso (16/12/2026):** cartões de nota, tarefas, desempenho do PC e previsão do tempo (detalhes em `NOTCH.md`). Ficaram de fora:
  notas e tarefas no backup e na sincronização; escolher a
  unidade °F.
  **Cartões "Desligar o PC" e "Abrir um aplicativo" (17/12/2026):** feitos e testados em unidade (analisador de horário e duração, registro do agendado);
  vistos na tela só depois da liberação do dono (ver `NOTCH.md`). Fica de fora: perceber um desligamento cancelado por fora do cartão.
  Aviso opcional por notificação alguns minutos antes de desligar (1, 5, 10 ou 15): ver a seção "Desligar o PC" de `NOTCH.md`.
  **Temperaturas (16/12/2026):** feitas por um serviço do Windows opcional (ver `NOTCH.md`); instalar, ler e remover vistos funcionando.
  **Falta verificar:** o aviso de permissão (e a recusa), atualizar o serviço e a temperatura do processador com o driver PawnIO, que o
  Apparatus não instala. **Feito em 17/12/2026 e visto funcionando chamando o gancho à mão:** remover o serviço ao desinstalar o app (ver `NOTCH.md`; falta só desinstalar de verdade).
  **Não feito:** assinar os executáveis (sem certificado; `docs/ASSINATURA.md`). **Falta:** verificar o que a lista
  "Não verificado" de `NOTCH.md` aponta (mídia tocando, ação do usuário, segunda tela e DPI, jogo em tela cheia, memória). A curva de baixo é uma região
  sem suavização; se incomodar, o caminho é transparência por pixel, bem mais trabalho. **Registro original da ideia:**
- **Ideia original do "notch" (11/12/2026, do dono; ampliada em 15/12/2026):** ao encostar o mouse no centro da borda
  superior e deixá-lo cerca de meio segundo, um painel desce com animação, parecido com a barra que o Windows mostra ali ao arrastar uma janela.
  Nele ficariam widgets, informações e funções.
  - **Como faria:** o app observa a posição do mouse, sem janela invisível no topo (os cliques ali continuam normais); o painel recolhe quando o
    mouse sai.
  - **Cuidados:** não abrir sem querer (as abas do navegador ficam no topo: reagir só na borda, numa faixa estreita, e cancelar se houver clique),
    não abrir com o botão do mouse pressionado (para não brigar com a barra do Windows) nem em tela cheia (jogos, vídeos, apresentações).
  - **Formato (decisão do dono, 15/12/2026):** as bordas podem ser feitas da melhor forma que o WinUI 3 suportar. O caminho realista é um painel
    escuro de cantos inferiores arredondados; o WinUI 3 não faz janela de forma livre com borda suave, então os cantos podem ficar um pouco
    serrilhados. O notch de verdade, com curvas junto à borda, exigiria transparência por pixel e bem mais trabalho; fica fora.
  - **Conceito visual (duas imagens do dono, 15/12/2026):** painel com cartões arredondados numa grade, em **páginas** (pontinhos no canto inferior
    direito) e com um **lápis** no canto inferior esquerdo para editar. Há cartões pequenos (só ícone), largos (ícone e texto) e grandes (relógio
    analógico, mídia, timer, área de transferência). **Os ícones e as funções das imagens são só exemplos visuais.** Exemplos mostrados: timer de
    25:00, mídia (capa, faixa, progresso, anterior/pausa/próxima), área de transferência, anotações rápidas, atalhos (captura, conta-gotas, seleção,
    desenho, configurações, foguete), relógio analógico, lista de tarefas, espaço livre em disco, data, contador, microfone, imagens e calculadora.
    **Fora do escopo, por decisão do dono:** o cartão do café ("sempre acordado"), o link com o celular (Phone Link, que também não oferece integração
    a terceiros) e o QR code.
  - **Conteúdo possível:** o que está tocando, com play/pause e volume (pela API de mídia do Windows, que funciona com Spotify, navegador e outros);
    atalhos para ações, snippets e captura; últimos itens da área de transferência; relógio, calendário, timer, anotações e tarefas; espaço em disco;
    uma "prateleira" para soltar arquivos e arrastá-los depois para outro lugar.
  - **Personalização (pedido do dono):** um grupo próprio nas configurações, para ligar e desligar o notch, ajustar a faixa da borda (largura e
    tempo), o monitor e a aparência, e escolher os cartões, a ordem, o tamanho (1×1, 2×1, 2×2) e as páginas. O layout fica no `settings.json`, por
    computador. A lógica do layout vai para o `Apparatus.Core`, com testes. Modo de edição (arrastar e redimensionar cartões) é trabalho médio.
  - **Ideia futura: métricas do PC (do dono, 15/12/2026):**
    - **CPU, memória, disco e rede:** fácil, com os contadores do Windows (os mesmos do Gerenciador de Tarefas); só atualizar com o painel aberto,
      para não pesar. **GPU (uso):** viável, com os contadores "GPU Engine". **Temperatura da GPU NVIDIA:** fácil, pela biblioteca da NVIDIA que vem
      com o driver, sem administrador.
    - **Temperatura da CPU e demais sensores (decisão do dono, 15/12/2026): usar o pacote LibreHardwareMonitor, não o HWiNFO64.** O Windows não
      expõe a temperatura de forma confiável, e o dono escolheu embutir o LibreHardwareMonitor (biblioteca `LibreHardwareMonitorLib`). A integração com
      o HWiNFO64 (memória compartilhada e reinício automático a cada 12 horas) **foi descartada**. Feito em 16/12/2026 (serviço do Windows, ver
      `NOTCH.md`); o que se sabia antes: a leitura de vários sensores
      exige administrador e um driver, e o Apparatus roda sem elevação; o caminho provável é um processo auxiliar elevado, que pede a permissão do
      Windows e só roda com o recurso ligado, ou aceitar só os sensores que a biblioteca lê sem administrador. A licença do pacote (MPL 2.0) e a
      dependência entram em `THIRD-PARTY-NOTICES.md` e em `third-party-licenses.json` (e o instalador já tem ~80 MB: medir o acréscimo).
    - **HWMonitor (CPUID):** não tem integração pública para outros programas; não é viável.
  - **Ideia futura: previsão do tempo (do dono, 15/12/2026):** viável e fácil. O Open-Meteo é gratuito e não pede chave, e converte o nome da cidade em
    coordenadas. Seria opcional, ligado pelo usuário, com aviso de que a cidade é enviada a um serviço externo (como no assistente), e guardaria a
    resposta por uns 30 minutos.
  - **Riscos a medir num protótipo, antes do resto:** (1) a animação de descer, animando a altura da janela, sem travar; (2) abrir sem tirar o foco do
    que o usuário faz (sem ativar a janela, só ativar ao clicar, por exemplo, nas anotações); (3) a memória: o app está em cerca de 200 MB e uma
    janela WinUI não se libera por completo, então o painel seria criado uma vez, só com o notch ligado, e reutilizado; o custo real só sai da medição;
    (4) a convivência com a barra de encaixe do Windows 11 e com vários monitores.
  - **Ordem sugerida:** (1) protótipo do painel (formato, animação, gatilho, memória); (2) núcleo: layout, páginas, grupo nas configurações e
    widgets simples, com a mídia e os atalhos primeiro e desligado por padrão; (3) o resto dos widgets e o modo de edição; (4) métricas (CPU, memória, disco, rede e GPU) e,
    depois, as temperaturas e demais sensores com o LibreHardwareMonitor; (5) previsão do tempo.
- **Captura: selecionar uma janela com um clique (10/12/2026, a pedido do dono; feito):** detalhes em `docs/CAPTURA.md`. **Não feito:** capturar o
  conteúdo de uma janela coberta por outra e juntar uma janela que passa de um monitor para o outro.
- **Extensões pela tela: incluídas, criar, compartilhar e importar (10/12/2026, a pedido do dono; feito):** detalhes em `docs/EXTENSOES.md`; a lógica
  está em `ExtensionFiles` (Core, com testes). Excluir (para a Lixeira) fica no cartão de cada uma. **Não feito:** salvar o `.zip` direto num
  lugar escolhido (hoje é copiar e colar) e um catálogo baixado da internet. Quando uma versão nova do app muda uma extensão incluída, a cópia
  do usuário aparece como "alterada" mesmo sem ele ter mexido nela. O script de CPF e CNPJ existe em duas cópias iguais (`Samples/cpf-teste` e
  `Samples/cnpj-teste`), para cada extensão ser uma pasta completa: mude as duas juntas.
- **Extensões de CEP e de portas em uso (10/12/2026, a pedido do dono; feito):** `Samples/consulta-cep` e `Samples/portas-em-uso`. A de CEP depende
  do serviço gratuito ViaCEP e não busca o CEP a partir do endereço. A de portas lê o `netstat` e só copia o comando para encerrar um programa;
  para programas de outro usuário o Windows não informa o caminho do arquivo.
- **Passo "Resolução do monitor" (10/12/2026, a pedido do dono; feito):** detalhes em `docs/FASE3.md`. **Não resolvido:** a lista de resoluções é fixa
  (não é lida do monitor escolhido) e não há confirmação com volta automática como a das Configurações do Windows.
- **Abrir um aplicativo num monitor e posição (10/12/2026, a pedido do dono; feito):** detalhes em `docs/FASE3.md`. **Não resolvido:** um programa
  que já está aberto e não vem para a frente nem tem o nome do alvo (um app da Loja já aberto e em primeiro plano, por exemplo) não é
  encontrado, e o passo falha; a numeração dos monitores pode não ser a mesma das Configurações do Windows.
- **A busca da tela de ações mostrava sempre tudo (10/12/2026, relatado pelo dono; corrigido):** a tela tirava 30 da pontuação da
  categoria mesmo quando ela não combinava; como "não combina" vale `int.MinValue`, a conta dava a volta e virava uma pontuação enorme.
  Agora a tela e o launcher usam a mesma conta (`ActionsProvider.Match`). **Verificado:** testes (`ActionSearchTests`) e, na tela, busca
  por nome, por categoria, sem resultado e campo limpo.
- **O app fechava sozinho no editor de ações (10/12/2026, duas vezes no mesmo dia; contornado):** violação de acesso em
  `Microsoft.UI.Xaml.dll+0x49f57` (Windows App SDK 2.7.0), sem nada no log do app. O despejo, com os símbolos da Microsoft, mostrou:
  o mouse entra num item de lista, `CListViewBaseItemChrome::SetSelectionIndicatorBackground` pinta a barra do item selecionado, e a
  barra não existe. É um defeito do WinUI (microsoft-ui-xaml issue 10756, corrigido no PR 12402 em 29/10/2026; não sabemos em qual
  versão do SDK sai). **Contorno:** `ListViewItemSelectionIndicatorVisualEnabled = False` em `App.xaml`, para todas as listas; some a
  barrinha azul à esquerda do item selecionado e fica o fundo destacado. **Verificado:** no binário, com ela desligada o trecho que
  quebra é pulado. **Não reproduzido** de propósito, então falta o uso confirmar. Para guardar despejos de outra queda: `DumpType` 1 em
  `HKLM\SOFTWARE\Microsoft\Windows\Windows Error Reporting\LocalDumps\Apparatus.exe` (já ligado no PC do dono).
  - **Olhar no futuro (anotado em 10/12/2026):** o dono achou um resumo de busca dizendo que a correção saiu no Windows App SDK
    2.7.0 (17/11/2026) e está na 2.7.2 (08/12/2026). **Quanto à 2.7.0, não confere:** as quedas aconteceram com ela. **Nem à 2.7.2:** as
    [notas de versão](https://learn.microsoft.com/en-us/windows/apps/windows-app-sdk/release-notes/windows-app-sdk-2-0), lidas em
    10/12/2026, só trazem nela uma atualização do Windows ML, e nenhuma versão de 2.6.4 a 2.7.2 cita este defeito. Decisão do
    dono: manter o contorno por enquanto. Antes de tirá-lo, confirmar nas notas que a versão em uso tem a correção
    ([issue](https://github.com/microsoft/microsoft-ui-xaml/issues/10756),
    [PR da correção](https://github.com/microsoft/microsoft-ui-xaml/pull/12402)).
- **Volume por atalho não mostrava o indicador do Windows (10/12/2026, relatado pelo dono; corrigido):** o app mudava o volume
  pela API de áudio, e o Windows só mostra o indicador para as teclas de volume (o AutoHotkey fazia `Send {Volume_Up}`). Agora
  `AudioControl` aperta a tecla de volume (ou a de mudo), espera o Windows tratá-la e grava o valor exato. **Verificado** neste PC
  com um programa de teste chamando o mesmo código: aumentar e diminuir 5, definir 73, 100 e 0, mudo e volta, também com
  `Ctrl+Win` segurados, com os valores exatos e o indicador na tela. **Não verificado:** com uma janela em modo administrador à frente
  e com outro dispositivo de saída (fone USB ou Bluetooth).
- **Snippet longo saía garbado ou sumia no Bloco de Notas (09/12/2026):** o log mostrou que a expansão de `;setup` (271 caracteres, com quebras de linha) foi **digitada** (cerca de 553 teclas) em 7 de 9 tentativas, e só 2 foram coladas. Causas, todas corrigidas em `TextInjector.Paste`: (1) a colagem era recusada quando a área de transferência tinha algo além de texto, e **os três marcadores que o próprio app grava** (esconder do histórico e da nuvem) contavam como "algo além de texto"; (2) mesmo depois disso, quase toda cópia de texto traz formatos extras (o `Set-Clipboard` do PowerShell, por exemplo, junta `System.String`), então a regra "só texto puro" descartava o "123" do dono e o app digitava; agora **texto na área de transferência é sempre guardado e devolvido** e só uma área **sem texto** (imagem, arquivos) é descartada, a pedido do dono; (3) o `Ctrl+V` saía numa rajada só e o Bloco de Notas novo às vezes via o `V` sem o `Ctrl` e **digitava um "v"** em vez de colar (o documento ficava com 1 caractere), então agora são três envios com 20 ms de pausa e a tecla `Ctrl` esquerda. **Verificado com teclado real (09/12/2026, instalador de teste no Bloco de Notas novo, script em PowerShell com `SendInput`, texto "123" na área de transferência):** antes da última correção, 2 de 10 tentativas ficaram só com "v"; depois, **50 de 50** tentativas colaram os 271 caracteres certos e devolveram o "123" (30 com 70 ms entre as teclas, 20 com 30 ms), e 4 de 4 com uma imagem na área de transferência colaram o texto e descartaram a imagem. **Não reproduzido:** o `;` que sobrou no início numa das tentativas do dono (talvez o Bloco de Notas ainda processando a tecla); **não verificado:** outros programas, digitação humana de verdade e a digitação letra por letra (modo "Sempre digitar"), que continua garbando texto longo no Bloco de Notas por causa desconhecida (suspeitas: ritmo de 24 letras com 2 ms de pausa e o gancho de teclado do AutoHotkey da máquina do dono). **`;` sobrando no início (relato do dono, depois da correção acima):** não reproduzido em mais de 120 tentativas com teclado real (teclas a 70, 30 e 25 a 230 ms, com e sem as teclas se sobrepondo, e com os 24 núcleos ocupados), então a causa é só uma hipótese: o Bloco de Notas novo perde um dos 5 Backspaces que chegam numa rajada, ou ainda está tomando as últimas letras digitadas quando o apagar começa (qualquer Backspace perdido deixa o primeiro caractere, o `;`). Por sugestão do dono o app agora espera 40 ms antes de apagar, manda **um Backspace por vez com 6 ms entre eles** e espera 60 ms depois de apagar, antes de colar (custo: cerca de 130 ms por expansão). Com isso, 87 de 87 tentativas (fora a primeira de cada rodada, perdida pelo próprio script de teste) colaram certo; **isso só mostrava que o ajuste não estragou nada, mas o dono confirmou o resultado (09/12/2026): antes o `;` sobrava em 3 ou 4 de cerca de 10 tentativas à mão e, com o ajuste, não sobrou em cerca de 15**. Se voltar, o log não ajuda (as expansões com falha são iguais às boas): o próximo passo seria medir no Bloco de Notas quantos Backspaces chegam. A expansão não aparecer no Notepad++ foi outra causa: ele rodava como administrador (item 1.1).
- **Sincronização: ação recebida ligada sem aprovação (14/12/2026, achado numa revisão; corrigido):** três caminhos ligavam uma ação
  sem o "Aprovar neste computador": criada desligada num computador e ligada depois; esperando aprovação, desligada e religada na
  origem; e "Trazer de volta" depois de um sumiço em massa. A aprovação era deduzida (passos iguais aos da cópia daqui, ou
  aprovação já pendente); agora cada computador guarda os passos que aceitou (`SyncRecord.Approved`, nunca publicado).
  **Verificado:** testes unitários em `SyncEngineTests` (os três falhavam antes). **Não verificado:** na tela e entre dois
  computadores de verdade.
- **Sincronização: ajustes por computador e "Disponível em" (13/12/2026, a pedido do dono; detalhes em `docs/SINCRONIZACAO.md`):** feito.
  Ajustes e menu Iniciar deixaram de ser mesclados e passaram a ser copiados sob pedido; snippets e ações podem valer em todos os
  computadores, nos escolhidos ou só num. Corrige um defeito da primeira versão da mesclagem, em que ligar a captura num computador
  ligava nos outros. **Não verificado:** dois computadores de verdade; copiar na tela o ligar e os atalhos da captura e os fixados.
  **Não entrou:** perfis com nome ("Casa", "Trabalho"); copiar o ligar do menu Iniciar, das extensões e do assistente.
- **Sincronização: Google Drive direto (13/12/2026, a pedido do dono; detalhes em `docs/SINCRONIZACAO.md`):** feito e testado só contra um
  Google simulado. **Falta o dono** criar a credencial no Google Cloud Console (passo a passo no documento) e testar de verdade, em dois
  computadores. **Não verificado:** qualquer conexão real, "Entrar com o Google" e a espera na tela, escolher o arquivo de credenciais.
  **Em aberto:** embutir uma credencial no instalador oficial (hoje cada usuário cria a sua).
- **Sincronização: mesclagem automática pela pasta (13/12/2026, a pedido do dono; detalhes em `docs/SINCRONIZACAO.md`):** feita. Um
  arquivo por computador, vetores de versão, exclusões, conflitos, combinação na primeira vez, aprovação de ações recebidas, cópias de
  segurança e criptografia opcional. Os ajustes saíram da mesclagem no mesmo dia (item acima). Substitui o arquivo único `Apparatus.apparatus` (e as correções feitas nele no mesmo dia): quem usava
  precisa atualizar **todos** os computadores. **Não verificado:** dois computadores e uma nuvem de verdade; "Manter o daqui", "Manter os
  dois", "Trazer de volta", "Apagar em todos", "Trocar/Desligar senha" e escolher a pasta na tela; avisos na área de notificação;
  `Apparatus.E2E.Start --sync`. **Limitações:** pasta ainda não baixada pela nuvem parece vazia. **Falta:** WebDAV/OneDrive direto, se fizer falta.
- **Item fixado no menu Iniciar rodava outra ação depois de importar um backup (08/12/2026, achado ao planejar a sincronização; corrigido):**
  o fixado guardava o número local da ação, e no outro computador esse número podia ser de outra (num teste, "Abrir relatorio" executava
  "Desligar o PC"). Valia para "Importar backup" e "Importar da pasta". Agora os fixados são traduzidos ao importar (`docs/FASE6.md`).
  **Verificado:** testes unitários (`PinnedActionImportTests`, 6 dos 7 falhavam antes). **Não verificado:** na tela e entre dois computadores
  de verdade. **Não conserta fixados que uma importação antiga já deixou errados:** desafixe e fixe de novo.
- **"Não foi possível concluir a captura" ao copiar (28/11/2026, relatado pelo dono; corrigido):** o registro do app instalado mostrou 4 falhas
  (0.9.16, 0.9.18 e 0.9.24), todas `0x800401D0` no `Clipboard.Flush()`: outro programa estava com a área de transferência aberta, e o app desistia na
  primeira recusa. Agora tenta por cerca de 1 s nos seis pontos que copiam; nos cinco fora da captura, uma recusa antes ficava só no registro (e o
  snippet constava como copiado), e agora avisa. Detalhes e o que foi verificado em `docs/CAPTURA.md`. **Não se sabe** qual programa ocupa a área de
  transferência neste PC.
- **Seleção da captura travando ao crescer (28/11/2026, relatado pelo dono; corrigido):** pausas de 70 a 85 ms entre quadros enquanto a seleção
  mudava, até 41 num arrasto de 3 s (3440×1440 a 160 Hz, escala 100 %, placa AMD, Windows 11 26300). A mesma configuração saía fluida numa captura
  e travada na seguinte, mesmo sem mexer o mouse; a captura do Windows (`Win+Shift+S`, testada pelo dono) era fluida no mesmo PC.
  - **Causa**, isolada num programa mínimo fora do Apparatus (WinUI 3, Windows App SDK 2.7.0), somando as diferenças da captura e depois tirando
    uma de cada vez: janela **sem moldura** (estilos retirados) **e sem o botão de maximizar** (`IsMaximizable = false`). Com as duas coisas, pausas
    (na rodada decisiva, 5 de 5 execuções); faltando qualquer uma, nenhuma. O motivo interno (Windows, WinUI ou driver) **não é conhecido**.
  - **Não influenciam:** o "minimizar" desativado, a imagem lida da tela, outras janelas do processo, as peças da seleção, ocultar da troca de
    janelas, a forma de trazer para a frente, o tamanho 1 pixel menor ou maior, janela em camadas, ficar sempre no topo, o cursor próprio e a
    propriedade `NonRudeHWND`.
  - **Correção:** a janela de captura deixou de desativar o maximizar (`CaptureOverlayWindow`). Trocar o desenho do escurecimento e do contorno por
    peças simples foi tentado antes, não resolveu e **foi desfeito**. Verificação em `docs/CAPTURA.md`.
  - **Confirmado pelo dono** (28/11/2026), com o mouse, na cópia de teste (build local, perfil isolado): a seleção ficou fluida.
    **Instalador 0.9.25** gerado com esta correção e a da cópia: `verify-release.ps1` passou e a cópia portátil iniciou em segundo plano, num perfil
    isolado, sem erros no registro (a captura não foi aberta nesse pacote). **Falta:** o dono instalar e conferir no app instalado.
- **Snippet com acento na última tecla virava "vvocê" (02/12/2026, relatado pelo dono; corrigido na versão 0.9.26):** o gatilho `vocÊ` (digitado com
  `^` + `Shift+E`) expandia para `vvocê`. Causa: o hook engole a última tecla do gatilho, o acento ficava pendente no programa e o primeiro Backspace
  da limpeza só o cancelava, sobrando a primeira letra. **Reproduzido** com teclas reais (`E2E.Snippets`, novos casos 13 a 16: saíam `ttocê` e
  `iIRMÃ`) e **corrigido** deixando passar a última tecla quando ela completa um acento e apagando o gatilho inteiro. **Verificado:** os 4 casos
  passam, 893 testes. **Não verificado:** os casos 1 a 12 depois da mudança, outros programas além da caixa de texto do teste, outros layouts, o app
  instalado (a correção entra numa versão nova).
  - **Visto de passagem, não alterado:** quando a última tecla do gatilho usa `Shift` (como o `Ê`), a expansão espera cerca de 0,4 s. O hook segura
    o soltar do `Shift` enquanto expande e a espera por "modificadores soltos" só termina no limite de 400 ms; vale para qualquer gatilho assim, e
    antes da correção era igual (403 ms nos registros). Dá para melhorar sem risco de deixar o `Shift` preso? Não investigado.
- **Senha de macro visível na busca (14/12/2026; corrigido):** o resumo de uma ação mostrava a primeira linha do passo "Digitar texto". Agora mostra só
  "Digitar texto" no launcher, na lista de ações, na lista de passos e nos botões do assistente; o texto aparece apenas no campo do passo, no editor.
  **Verificado:** testes e, num perfil isolado, pela automação da tela (busca, lista de ações e de passos; o campo segue com o texto). **Não verificado:** o app
  instalado. **Continuam mostrando o conteúdo:** passos de comando e de PowerShell e os argumentos de "Abrir aplicativo" (não ponha senha neles), e as telas
  de aprovação e de conflito da sincronização, de propósito, para se ver o que a ação recebida faz. O campo do editor não mascara o texto.
- **Quebra de linha ao só copiar do histórico (15/12/2026; reforçado):** o caminho de só copiar trocava cada `\n` por `\r\n` sem ver que o texto já tinha
  `\r\n` (`\r\r\n`, em teoria uma linha em branco a mais). O dono testou (teste 34) e não viu linhas em branco nem duplicadas, com `Enter` e com `Ctrl+Enter`;
  mesmo assim a troca agora é `LineBreaks.ToWindows` (Core, com testes) nos três lugares que a faziam.
- **`Enter` no histórico da área de transferência colava texto errado no Bloco de Notas (15/12/2026, teste 33 do dono; corrigido):** `C:\Users\...\Temp` saía
  `C:pppp…`. O texto era digitado como teclas Unicode e o Bloco de Notas novo perde caracteres nisso; reproduzido num app de teste (um caminho saiu sem
  `Users\`). Agora o `Enter` do histórico cola pela área de transferência (`InsertMode.Paste`, como o rodapé diz: "↵ Colar"). **Verificado:** três colagens seguidas
  no Bloco de Notas, certas (antes, errada). **Não verificado:** pelo dono. Continua exposto ao mesmo problema, em tese: texto curto digitado (snippets de
  expansão automática e o passo `insert` das extensões, com menos de 120 caracteres e sem quebra de linha, que são digitados).
- **`Ctrl+D` no histórico da área de transferência (15/12/2026, teste 33 do dono; corrigido):** o item fixado ganhava a estrela, mas o rodapé seguia em "Fixar" e ele
  não subia ao topo. Agora fixados vêm primeiro (também ao filtrar), o rodapé troca para "Desafixar" e a seleção acompanha o item. **Verificado:** testes e, num
  app de teste, pela automação da tela. **Não verificado:** pelo dono.
- **Escolher o aplicativo digitando o nome (26/11/2026, pedido do dono):** o passo "Abrir aplicativo" exigia o caminho do `.exe` ou o identificador
  `shell:AppsFolder`. Agora a caixa sugere os aplicativos instalados enquanto se digita (`docs/FASE3.md`). **Verificado:** testes; num perfil isolado, pela automação
  da tela: digitar "relog" ofereceu "Relógio", escolhê-lo escreveu `shell:AppsFolder\…WindowsAlarms…` e o passo passou a "Abrir Relógio", um caminho digitado ficou
  como está, e navegar entre ações sem editar não pede para salvar (`browse-without-edits.ps1 -Switch --actions`). **Não verificado:** escolher com o teclado e o
  mouse de verdade (a automação selecionou o item), abrir de fato um app escolhido, "Executar como administrador" num app `shell:AppsFolder` (pode não valer
  para apps da Store) e o tema claro.
- **Ícones na lista de aplicativos sugeridos (27/11/2026, pedido do dono):** cada sugestão mostra o ícone do app, lido depois que a lista aparece, pelo mesmo
  `IconCache` do launcher; sem ícone, um genérico. **Verificado** (build local e pacote 0.9.22 em cópia portátil, perfil isolado, pela automação da tela, tema
  escuro): ao digitar "a", as 8 sugestões mostraram ícone (programas, apps da Store e um atalho `.url`) e escolher uma escreveu o alvo. **Não verificado:** o
  app instalado, o tema claro, o ícone genérico na tela e escala acima de 100 %.
- **Launcher cortado embaixo com escala alta (27/11/2026, achado pelo dono; corrigido):** num monitor 1080p a 175 % o rodapé com as dicas ficava fora da tela (no
  de 150 % cabia): o launcher abre a 16 % da altura e, com 8 resultados, precisa de 561 unidades das 569 da área útil. Agora ele começa mais alto quando precisa e,
  se nem a área útil inteira bastar, a lista rola e o rodapé continua à vista (`LauncherPlacement`, Core, com testes que incluem 175 %). **Verificado** (build
  local, perfil isolado, 2 monitores a 100 %, forçando a falta de espaço com 30 resultados): antes a janela ia até 1272 numa tela de 1080 e o rodapé sumia;
  depois, ocupa a tela e o rodapé aparece; com 8 e 12 resultados abre no mesmo lugar de antes. **Não verificado:** a 175 % de verdade, o modo da IA e o app
  instalado. **Pela conta, não testado:** a janela de campos de um snippet usa a mesma ideia de posição fixa e, a 175 % em 1080p, passaria da tela com 4 ou mais
  campos.
- **Captura de tela saía embaralhada com escala diferente de 100 % (27/11/2026, relato do dono; causa achada e corrigida em 14/12/2026):** a imagem saía com
  cópias lado a lado e linhas alternadas ao copiar, salvar e imprimir. O desenho final era pedido em pixels, mas o WinUI conta o tamanho pedido em unidades
  de tela e aplica a escala por cima (a 150 %, 2880 × 1620), e a imagem era lida como se tivesse 1920 de largura. **Verificado:** as duas imagens do dono,
  recortadas em 2880 e em 3360 pixels de largura (150 % e 175 %), voltam a ser coerentes; testes de `PictureSize`. **Verificado pelo dono (14/12/2026):** capturas na tela com escala
  maior que 100 % saem certas. A captura automática não passava por esse caminho.
- **Rodapé da conversa com a IA cortado a 150 % (15/12/2026, teste 46 do dono; ajustado):** a lista de atalhos ("Ctrl+Shift+C Copiar resposta") perdia o fim, porque a
  coluna do provedor e modelo ("Google Gemini · gemini-3.5-flash-lite") pegava a largura primeiro. Agora os atalhos têm a largura toda e o texto do provedor e modelo é que
  termina em "…" (`LauncherWindow.xaml`, `TextTrimming`). **Verificado:** pela automação da tela a 100 %, com um nome de modelo longo, os atalhos ficaram inteiros (390 px) e
  o texto do modelo encolheu para 87 px. **Não verificado:** a 150 % pelo dono. O nome do provedor também pode ser cortado se a janela for estreita.
- **"Disponível em" ao lado de "Categoria" em Ações e atalhos (15/12/2026, pedido do dono):** os dois campos agora ficam na mesma linha (`ActionsView.xaml`). **Verificado:**
  pela automação da tela, os dois campos têm a mesma altura na tela e o texto de ajuda aparece embaixo do segundo. **Não verificado:** pelo dono; a tela de Snippets
  continua com o campo em linha própria.
- **Número de resultados cortado na barra lateral das configurações (15/12/2026, pedido do dono; ajustado):** ao pesquisar, o número ao lado de nomes longos
  ("Conexão e comportamento", "Menu Iniciar do Apparatus") ficava cortado na borda. A coluna passou de 244 para 272 px e, como a 175 % ainda cortava (teste 46 do dono), para 288 px
  (`SettingsWindow.xaml` e `NavWidth`). **Verificado:** pela automação da tela a 100 %, a folga do número até a borda da linha era de 12 a 14 px nos dois nomes mais longos
  e com 272 px passou a ser de 37 a 42 px. **Não verificado:** a 150 %/175 % (o dono confere com 288 px). Não é uma solução de fundo: um nome mais longo no futuro voltaria a cortar o número.
- **Descartar na pergunta de "Alterações não salvas" não desfazia a edição (15/12/2026, teste 41 do dono; corrigido):** em Snippets e em Ações e atalhos, ao voltar
  às configurações e escolher "Descartar", a página era só marcada como sem alterações e os campos continuavam como estavam; ao reabrir a página o nome
  alterado aparecia. Agora `DiscardEdits` devolve o editor ao que está salvo (o mesmo que o botão "Descartar alterações"). **Verificado:** pela automação da
  tela, numa cópia com perfil isolado, nas duas páginas. **Não verificado:** pelo dono (teste 41). O `Esc` não volta das páginas Snippets e Ações e atalhos às
  configurações; o dono não vê problema por ora e vai pedir mudanças de layout e de funcionamento dessas duas telas e do menu Iniciar numa tarefa posterior.
- **Memória crescia a cada captura (15/12/2026, relato do dono; corrigido):** cada captura deixava cerca de 35 MB (2 monitores de 1920 x 1080) que não voltavam,
  porque a janela fechada fica alcançável no WinUI e segurava a foto da tela. Agora as imagens são soltas ao fechar (`ReleasePictures`): cerca de 4 MB por
  captura. Detalhes e números em `docs/CAPTURA.md`. Copiar (dez vezes): pico de 249 para 155 MB privados com a limpeza do heap depois de cada captura (`TrimMemoryLater`).
  **Não verificado:** salvar em arquivo, o app instalado no uso real (o dono viu 340 MB com a 0.9.36, antes da limpeza), e o que ainda segura a janela (a casca
  continua; não se achou o motivo). O repouso do app vazio é de uns 150 MB de conjunto de trabalho (53 MB privados), normal para WinUI 3 com o .NET incluído.
- **O app fechava ao escolher o idioma do OCR nas configurações (14/12/2026, relatado pelo dono; corrigido):** a escolha recriava a própria lista enquanto
  ela ainda a anunciava, e o WinUI encerra o programa nesse caso (`COMException` não tratada). Acontecia com qualquer idioma. **Verificado:** reproduzido num
  perfil isolado antes da correção; depois, três trocas seguidas pela automação da tela sem fechar. **Verificado pelo dono (14/12/2026):** escolher o inglês e ler um texto em inglês.
- **Atalhos do modo de texto da captura (14/12/2026, achado do dono; corrigido):** `Ctrl+B`, `Ctrl+I` e `Ctrl+U` só agiam com uma caixa de texto aberta, ao
  contrário dos botões; agora valem com a ferramenta de texto escolhida. `Ctrl+Enter` passou a gravar o texto também com o foco em um botão da barra.
  **Verificado:** com teclas reais num perfil isolado. **Verificado pelo dono (14/12/2026):** teste 24. Abrir a caixa de texto continua exigindo o mouse.
- **Ícone do aplicativo no item do passo (27/11/2026, pedido do dono):** o passo "Abrir aplicativo" mostra o ícone do que abre, ou o desenho padrão quando não
  há (`docs/FASE3.md`). **Verificado:** testes, compilação e na tela (build local, perfil isolado, tema escuro, automação): `calc.exe`, `notepad`, um app da
  Store e o caminho de um programa mostraram o ícone; um caminho que não existe e o passo "Aguardar" ficaram com o desenho padrão. **Não verificado:** o app
  instalado, o tema claro e escala acima de 100 %.
- **Dois ajustes na revisão do 0.9.23 (27/11/2026):** (1) uma ação salva sem o nome do app mostrava o endereço `shell:AppsFolder\…`; o nome agora é descoberto na
  hora de exibir (lista de ações, passos e launcher) sem ser gravado na ação, então não volta o falso aviso de alterações; (2) o ícone do que está sendo
  digitado só é procurado depois de uma pausa de 0,4 s, para um caminho de rede digitado pela metade não disparar uma busca por tecla. **Verificado:** testes; na
  tela, uma ação sem o nome mostrou "Abrir Relógio" na lista e no passo, navegar não pediu para salvar, e depois de digitar "notepad" depressa o passo ficou com
  o ícone do Bloco de Notas. **Não verificado:** o launcher na tela, um caminho de rede de verdade e a lista de aplicativos ainda carregando (a tela não se
  atualiza sozinha quando ela termina).
- **Falso "Alterações não salvas" em ação de abrir aplicativo (27/11/2026, achado na revisão do 0.9.18; corrigido):** só mostrar o passo gravava o `name` nele (ou o
  removia, se o app não estivesse na lista), então uma ação salva sem o nome aparecia como alterada. O `browse-without-edits.ps1` não pegava porque as ações de
  exemplo não apontam para um app da lista. Agora o nome só é gravado quando o alvo é alterado; uma ação salva sem ele passou a mostrar o caminho (depois
  resolvido só na exibição: veja "Dois ajustes na revisão do 0.9.23").
  **Verificado** (build local, perfil isolado com duas ações apontando para apps instalados sem `name`, pela automação da tela): antes, "Salvar" ficava ativo e o
  aviso aparecia ao trocar de ação; depois, não; trocar o alvo ainda mostra o nome do app, e um caminho aparece como caminho; `browse-without-edits.ps1` passou em
  Ações e Snippets. **Não verificado:** o app instalado.
- **Atalhos com o teclado numérico (26/11/2026, achado ao avaliar um script do AutoHotkey do dono; corrigido):** gravar `Ctrl+Win+Num4` guardava
  `Ctrl+Win+0x64`, que o app não sabia ler, e o editor dizia "Atalho inválido"; o mesmo valia para o atalho do launcher e os da captura. `HotkeySpec` passou a
  conhecer `Num0` a `Num9`, `NumAdd`, `NumSubtract`, `NumMultiply`, `NumDivide` e `NumDecimal` (e aceita os nomes do AutoHotkey, como `Numpad4`, na leitura);
  servem também no passo "Enviar teclas". Como no AutoHotkey, valem com o Num Lock ligado (desligado, as mesmas teclas são Home, Seta etc.). **Verificado:**
  testes, e num perfil isolado o app registrou no Windows 12 ações com esses atalhos (o Windows passou a recusá-los a outro programa enquanto o app estava
  aberto). O dono gravou `Ctrl+Win+Num7` no editor com o teclado de verdade, e o campo mostrou "Atalho livre" (captura enviada por ele). **Não verificado:**
  disparar a ação apertando as teclas, o `Shift` com o teclado numérico (o Windows troca a tecla por Home, Seta etc.) e um teclado ABNT2.
- Outras teclas sem nome em `HotkeySpec` (as extras do ABNT2 como `/?` e o `.` do teclado numérico, teclas de mídia, Scroll Lock) **ainda não podem ser atalho**: o
  editor mostra "Atalho inválido". Dar nome a elas resolve; aceitar qualquer código não serve, porque o gravador de macros conta com as teclas sem nome serem
  descartadas.
- **Importador de scripts do AutoHotkey 1.1 (ideia, sem decisão, 26/11/2026):** converteria atalhos de uma linha (`Run`, `Send` de mídia, volume e combinações),
  `Sleep`, blocos simples, textos automáticos (`::abc::`, como snippets) e `#IfWinActive` (escopo da ação), com prévia antes de criar, sem executar nada e
  avisando caminhos inexistentes e textos que pareçam senha. Funções, variáveis, laços, `DllCall` e `RegWrite` ficariam numa lista "fazer à mão". A base já
  existe: `ActionStore.ImportJson`.
- Alguns ícones de atalhos `.url` (por exemplo os do PostgreSQL) não carregam: o caminho tem barras `/` que o Windows não abre.
  Mostram o ícone padrão. Normalizar o caminho resolve.
- Quando a lista de aplicativos termina de carregar com uma pesquisa já digitada no menu Iniciar, os resultados não são atualizados.
- Ao abrir o menu pela primeira vez sem cache, os fixados iniciais dependem de a lista de aplicativos já ter carregado (há uma
  nova tentativa a cada 0,5 s por até 20 s).
- Arrastar de resultados de pesquisa ou da lista "Todos os aplicativos" direto para uma seção do menu (hoje: botão direito ou `Ctrl+P`).
- Ajustes da barra de tarefas que versões recentes do Windows protegem (Widgets, tamanho): o cartão avisa quando o valor não é mantido.
- Os avisos de compilação `PInvoke004` do CsWin32 e `CA1416` (`GetDpiForWindow`) em `Apparatus.Native` são antigos e inofensivos.
- **Captura: clique que não seleciona e seleção pulando de lado (relato do dono, 16/12/2026).** Sumiu ao reiniciar o app; o registro da época só tinha
  "Screen capture started". **Corrigido por leitura do código** (não reproduzido): o clique em que a mão andava 4 px ou mais só num sentido não
  selecionava nada, e o gesto encerrado pelo Windows sem o aviso de botão solto era descartado. **Sem explicação:** a seleção pulando de um lado para o
  outro e por que reiniciar resolveu. Se voltar, ler as linhas `Capture press` do registro: apertos a poucos milissegundos um do outro apontam para o
  botão do mouse; muitas "side changes" com um salto grande, para posição errada do ponteiro; menos apertos registrados do que cliques dados, para os
  cliques não chegarem à janela. O relato foi com o build de teste do notch: o registro diz se ele estava aberto no início da captura e em cada aperto.
- **Ícones serrilhados no launcher (16/12/2026, relatado pelo dono; corrigido):** duas causas. (1) O shell devolve parte dos ícones com a cor sem
  multiplicar pela transparência (147 de 192 apps medidos), e o `WriteableBitmap` espera multiplicada: as bordas saíam claras e irregulares. Agora o
  `IconAlpha` (Core, com testes) converte só os que vêm assim. (2) Todos eram pedidos em 48 px e reduzidos ao desenhar; o `IconCache` agora pede o
  tamanho desenhado (32 no launcher, 28 e 16 no menu Iniciar, 24 nas ações) vezes a escala do monitor. **Verificado** (16/12/2026, 100 %, perfil
  isolado): os 192 apps vêm no tamanho pedido e com a transparência certa em 16, 24, 28, 32, 42 e 48 px; no launcher, a mesma busca antes e depois
  mostrou bordas limpas; o dono confirmou a correção no 0.9.34-teste.9 instalado. **Não verificado:** o menu Iniciar e a tela de Ações na tela, escala acima de 100 %, telas com escalas diferentes (a lista
  fixa do menu Iniciar pode ficar com o tamanho da tela em que foi carregada) e tema claro.
- **Barras do notch saltavam ao diminuir (23/12/2026):** corrigido com o estilo `LevelBarStyle`; veja `NOTCH.md`. O dono confirmou no 0.9.37-teste.2. **Não verificado:** o tema claro.

## 7. Como retomar
- Compilar e testar: `dotnet build Apparatus.sln`; `dotnet test tests/Apparatus.Core.Tests` (1566 testes).
- Verificação segura: `dotnet run --project tests/Apparatus.E2E.Start`.
- Verificação com entrada real (mouse/teclado): `--inject-failsafe`, `--inject-win`, `--sync`, `--record` do mesmo projeto. **Nunca
  mande Esc para a área de trabalho**: ele interrompe a sessão do Claude Code. Rodar em segundo plano, com o PC parado.
- Instalador: `.\build\release.ps1 -Version x.y.z`.
