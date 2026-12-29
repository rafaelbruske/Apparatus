# Captura de tela

Módulo de captura de tela no estilo do Lightshot: o usuário escolhe uma área, anota e copia, salva ou imprime. Fica em
**Configurações → Captura de tela** e é opt-in (vem desligado). Adicionado depois da Fase 8; a gravação de tela é o próximo passo
planejado (veja o fim deste arquivo).

## Como funciona para o usuário

1. O atalho (padrão **Print Screen**) congela cada monitor e escurece a imagem.
2. Antes de escolher a área, **a janela sob o mouse aparece destacada** (clara, com contorno azul e o tamanho): **um clique a seleciona
   inteira**. A barra de tarefas também vale, e um clique na área de trabalho seleciona o monitor todo. Pega o que está na tela: se algo cobre
   parte da janela, sai junto; de uma janela que passa para outro monitor, só a parte deste.
   Arrastar escolhe uma área livre (vira área quando passa de 4 px **nos dois sentidos**; antes disso ainda é um clique, mesmo que a mão tenha
   andado um pouco para um lado). Arrastar pelas bordas e cantos ajusta; arrastar por dentro move. **Com uma ferramenta de anotação escolhida, a área
   fica fixa:** os quadradinhos somem, dá para desenhar rente à borda e um clique fora da área, neste monitor ou no outro, não faz nada (se um texto
   estava sendo digitado, ele é gravado). Desmarcar a ferramenta (ou "Voltar", no modo de texto) devolve o redimensionamento e a escolha de uma área
   nova. Para escolher e para desenhar, o ponteiro é uma
   **cruz própria**, branca com contorno preto, que se destaca em qualquer fundo; mover, redimensionar e digitar usam os ponteiros do Windows.
3. Uma única barra ao lado da área reúne tudo: lápis, linha, seta, retângulo, **desfoque**, marca-texto, texto, cor, **conta-gotas** | imprimir, copiar,
   **copiar o texto**, salvar, desfazer, fechar. Cada botão tem uma dica com o nome e o atalho (aparece 250 ms depois de o mouse parar sobre ele).
   À esquerda, o botão de **mover** (quatro setas): arraste por ele para tirar a barra do caminho, o que importa com a tela inteira selecionada,
   quando ela fica por cima da imagem. Ela fica onde foi deixada, também ao trocar para a barra de texto ou de desfoque, sempre inteira dentro do
   monitor (não passa para o outro, que tem a própria janela de captura). Uma área nova volta a posicioná-la sozinha, e a captura seguinte também.
4. Teclas: `Ctrl+C` copia, `Ctrl+T` copia o texto da imagem, `Ctrl+S` salva, `Ctrl+P` imprime, `Ctrl+Z` desfaz, `Delete` apaga o desenho selecionado,
   `Esc` fecha (antes disso, cancela o conta-gotas, o texto sendo digitado ou o popup da cor, se houver).

### Copiar o texto da imagem (OCR)

O botão com um "T" entre cantos troca a barra por: voltar | **Idioma da leitura** | **Copiar texto**. Só o "Copiar texto" lê a área e **copia como texto**;
a captura fecha, como no "Copiar". `Ctrl+T` copia direto, no último idioma escolhido. Se não achar texto,
a captura **continua aberta** e uma mensagem no alto da tela diz isso (uma notificação do Windows ficaria escondida atrás desta janela).

- **Como lê:** pelo motor que acompanha o Windows (`Windows.Media.Ocr`), **neste computador**: a imagem não sai do PC e não há pacote novo. Cada idioma
  precisa do recurso "reconhecimento óptico de caracteres" instalado (Configurações → Hora e idioma → Idioma e região). Sem nenhum, a mensagem diz onde instalar.
- **Idioma:** a lista mostra os idiomas com o reconhecimento instalado. "Automático" (o padrão) usa os idiomas do perfil do usuário no Windows. A escolha fica salva (`CaptureOcrLanguage`) e também
  está na página de configurações. Se o idioma escolhido for desinstalado, volta a valer o automático (`OcrText.PickLanguage`).
- **De onde lê:** da imagem como foi capturada, **sem os desenhos** por cima (setas, marca-texto e textos inseridos não atrapalham nem entram no resultado).
  A exceção são as áreas **desfocadas**: elas são apagadas antes da leitura, então o texto copiado nunca entrega o que o usuário escondeu.
- **O texto:** as palavras que o motor acha são **postas em linhas pela posição na imagem** (`OcrText.Lines`), porque o motor às vezes corta uma linha em pedaços e devolve cada pedaço à parte (num código colorido, devolveu a primeira palavra de todas as linhas juntas e depois o resto de cada uma). Colunas bem separadas ficam separadas por tabulação. Em letra de largura fixa (código, terminal) o motor também corta a palavra no ponto e no ponto e vírgula; ali só se escreve espaço onde há um espaço de verdade. Depois, sem linhas em branco nem espaços nas pontas (`OcrText.Join`, testado). Entre dois ideogramas chineses ou
  japoneses o motor põe um espaço que o texto não tem; ele é tirado. Uma área com algum lado abaixo de 40 pixels (o mínimo do motor) é ampliada por um
  número inteiro de vezes antes de ler (`OcrText.UpscaleFactor`). **Letra pequena é lida duas vezes:** se as palavras achadas têm menos de 16 px de altura (código em editor, por exemplo), a área é ampliada 2 ou 3 vezes e lida de novo, e vale a segunda leitura (`OcrText.ReadAgainFactor`); numa captura de código de 13 px isso trocou "uslng" por "using" e "Col lections" por "Collections".
- **Na janela de configurações (página "Captura de tela"):** a seção "Copiar o texto da imagem (OCR)" explica o funcionamento, lista os **idiomas com o reconhecimento instalado** neste computador (marca o que será usado e cita os idiomas da lista do Windows que não o têm), tem o botão que abre `ms-settings:regionlanguage` (Idioma e região) e o "Atualizar lista", para reler depois de instalar um idioma. Mostra também o comando `Add-WindowsCapability -Online -Name "Language.OCR~~~en-US~0.0.1.0"` (PowerShell como administrador) porque a tela de Idioma e região do Windows 11 **não mostra o OCR** (conferido numa captura de tela de 09/12/2026). Depois do comando o Windows pede **reinicialização** (`Reboot required: yes` no `CBS.log`) e só então o idioma aparece. O motor criado a partir dos idiomas do usuário **só usa idiomas que estão em "Idiomas preferidos"**: um idioma com OCR instalado mas fora dessa lista só é usado se o usuário o escolher, e a página o marca assim (`CaptureOcr.ListLanguages`).
- **Fora por decisão:** nenhum atalho global próprio (não toma tecla do sistema nem envia dados) e nenhum OCR na captura automática.

### Desfoque (senhas e dados sigilosos)

Arraste um retângulo sobre o que quer esconder. Ao escolher a ferramenta, a barra troca por: voltar, desfazer | **Intensidade** (1 a 100 %, padrão 60) |
**Proteger senha**.

- **O desfoque joga o detalhe fora, não só embaça.** A área é reduzida a quadrados (de 3 px em 1 %, 20 px em 60 %, 32 px em 100 %) com a cor média de
  cada um, e a imagem é refeita só a partir dessas médias (`Redaction.Blur`). Não há como "desembaçar", mas **nas intensidades baixas ainda dá para
  adivinhar um texto**: em 10 %, no teste, a senha ficou quase legível.
- **Proteger senha** (`Redaction.Conceal`) é o modo para credenciais: um mosaico em que **nada vem do que está embaixo**. Os tons são inventados a partir da
  posição de cada quadrado; só a cor de fundo é tirada da borda da área. Nem o tamanho da senha dá para deduzir. A intensidade fica desabilitada.
- Mudar a intensidade ou a caixa também muda a área desfocada que estiver **selecionada**, para ver o efeito na hora.
- Vale para tudo que sai da captura: copiar, salvar, imprimir e copiar o texto. A intensidade e a opção ficam lembradas (`CaptureBlurStrength`,
  `CaptureBlurProtect`).

### Conta-gotas

Dois caminhos, os dois com uma **lupa** (11 × 11 pixels ampliados e o código HEX) que segue o mouse, em qualquer monitor; o clique pega a cor da imagem
capturada, sem o escurecimento e sem os desenhos. `Esc` ou o botão direito cancelam.

- **Botão do conta-gotas, na barra:** abre um popup com a amostra da cor e os códigos **HEX, RGB, HSL, HSV e CMYK**, cada um com botão de copiar, e os
  botões "Usar para desenhar", "Pegar outra" e "Fechar". Copiar um código não fecha a captura. Com o popup aberto, e sobre a barra, o ponteiro é o normal.
- **"Pegar cor da tela", dentro da paleta de cores:** a cor clicada vira direto a cor dos desenhos.

Na paleta, ao lado desse botão, fica a **cor personalizada** (a bolinha com o lápis): um clique desenha com ela e abre um seletor (espectro e código HEX)
para trocá-la. As cores pegas da tela para desenhar também ficam guardadas nela (`CaptureCustomColor`), para não se perderem ao trocar de cor.

### Mover e apagar o que foi desenhado

- Todo desenho, texto ou área desfocada ganha uma **moldura** (como a borda da área): a do último item fica visível; a dos outros aparece quando o mouse
  passa sobre eles, em qualquer ponto (onde um está dentro do outro, a do menor).
- **Arrastar pela borda da moldura** muda o item de lugar, com ou sem ferramenta escolhida. Só a borda conta, para dar para desenhar dentro de um
  retângulo que já está ali. Um desfoque movido passa a esconder o que está no lugar novo.
- **`Delete`** apaga o item selecionado; **`Ctrl+Z`** desfaz, um passo por vez, inclusive uma mudança de lugar ou uma exclusão.
- A moldura nunca sai na imagem copiada ou salva. Não há redimensionamento de itens.

### Modo de texto

Ao escolher **texto**, a barra troca por: voltar, **desfazer** | negrito, itálico, sublinhado, cor | tamanho, fonte | rótulo
“Ctrl + Enter finaliza a edição”. O botão de voltar retorna à barra de ferramentas.

- **Enter quebra a linha; Ctrl+Enter** grava o texto na imagem e fecha a edição. `Esc` cancela o texto que está sendo digitado.
- **Desfazer** tira o texto que está sendo digitado ou, se não houver, o último desenho ou texto inserido (um clique por item).
- `Ctrl+B`, `Ctrl+I` e `Ctrl+U` valem com a ferramenta de texto escolhida, com ou sem caixa aberta, como os botões B, I e U. Abrir a caixa exige o
  mouse. `Ctrl+Enter` grava o texto também com o foco em um botão da barra. A caixa de edição não mostra o sublinhado; ele aparece quando o texto é confirmado.
- Fontes: Segoe UI, Arial, Calibri, Verdana, Georgia, Times New Roman, Courier New, Consolas, Comic Sans MS e Impact; tamanhos de 12 a 72.
  As escolhas valem só durante a captura aberta; a cor é lembrada entre capturas (`CaptureColor`).
- `Delete`, com um texto sendo digitado, apaga letras, não o item.

### Salvamento

- **Notificação depois de salvar** (`CaptureNotifyOnSave`): desligada por padrão. Erros são avisados sempre.
- **Pasta** (`CaptureSaveFolder`; vazia = `Imagens\Screenshots`) e **captura automática** (`CaptureQuickHotkey`, padrão **Shift+Print Screen**).
  A captura automática **não abre a tela de seleção e não pede confirmação**: ao pressionar o atalho, salva na hora uma imagem na pasta,
  com o nome padrão (se o nome já existir, ganha “ (2)”, “ (3)”…). Sem a notificação ligada, é silenciosa.
  Com o atalho normal, a seleção abre e **Salvar** usa a janela de salvar do Windows (que só abre em Imagens; o seletor de arquivos do
  Windows não aceita uma pasta qualquer).
- **Flash** (`CaptureAutoFlash`, ligado por padrão): um clarão branco que some em ~200 ms sobre o(s) monitor(es) capturado(s), para a captura
  automática não ser silenciosa. É uma janela própria, transparente ao mouse e sem foco (`FlashWindow`, em `Apparatus.Native/ScreenFlash.cs`), criada
  **depois** da leitura da tela, então não aparece na imagem. A opção desliga o efeito.
- **O que a captura automática salva** (`CaptureAutoAllMonitors`): por padrão, **apenas o monitor focado**, o da janela que tem o foco
  (se não houver uma, como com a área de trabalho em foco ou uma janela minimizada, vale o monitor sob o mouse). A outra opção junta
  **todos os monitores numa imagem só** (o retângulo que cobre a área virtual inteira).
- **Formato e qualidade** (`CaptureFormat`, `CaptureQuality`): PNG por padrão, ou JPEG; qualidade de 1 a 100, padrão **90**. A qualidade só
  age no JPEG (o PNG é sem perdas e a ignora). Vale para a captura automática e define o tipo oferecido primeiro na janela de salvar; se o
  usuário escolher “.jpg” ali, grava JPEG com a mesma qualidade. Copiar e imprimir não mudam (a imagem vai por PNG).
- **Nome padrão**: `Screenshot AAAA-MM-DD HH-mm-ss.png` (ou `.jpg`).

### Assistente de IA

A IA conhece a captura: o prompt a descreve, `open_apparatus_screen` aceita a tela `capture` (abre esta página) e `assistant-eval.json` tem duas
perguntas sobre ela. Veja `docs/ASSISTENTE-IA.md`. A medição com um provedor real ainda não foi feita (`docs/PENDENCIAS.md`).

Fora por decisão: envio para a nuvem, compartilhamento e busca de imagem. WebP foi analisado e adiado: o Windows não tem codificador, então
exigiria o libwebp (BSD-3) como DLL nativa, com aviso de terceiros.

## A Ferramenta de Captura do Windows

No Windows 11, Print Screen abre a Ferramenta de Captura por padrão. Se os dois respondessem à mesma tecla, abririam juntos.
Por isso, **ativar a captura do Apparatus desliga a opção do Windows** “Usar o botão Print Screen para abrir a captura de tela”
(Configurações → Acessibilidade → Teclado), e a página avisa isso antes do usuário ligar.

- Valor: `HKCU\Control Panel\Keyboard\PrintScreenKeyForSnippingEnabled` (DWORD, 1 = a Ferramenta de Captura abre).
- É gravado pelo `TweakService` (o mesmo dos ajustes da barra de tarefas), que **guarda o valor original** na primeira alteração e o restaura
  exatamente ao desativar (inclusive “o valor não existia”). O ajuste é interno (`TweakCatalog.Internal`): não aparece na página de ajustes
  do Windows, e “Desfazer tudo” de lá não mexe nele.
- Ao iniciar, com a captura ativa, o Apparatus confere se o Windows não ligou a opção de novo e a desliga outra vez.
- **Desinstalar devolve a opção (23/12/2026):** o gancho de desinstalação restaura o que o app mudou por conta própria
  (`TweakService.RestoreInternal`, a partir de `windows-tweaks-backup.json`), mesmo com a captura ligada; os ajustes escolhidos na página do Windows
  ficam. A versão portátil não tem desinstalação: desligue a captura antes de apagar a pasta. Quem já ficou com a opção desligada por uma versão
  anterior e não tem mais o registro (dados apagados, por exemplo) liga-a de novo nas Configurações do Windows. **Verificado:** testes unitários.
  **Não verificado:** uma desinstalação real.
- `Win+Shift+S` continua sendo da Ferramenta de Captura: é um atalho reservado do sistema, que não dá para tomar.
- Se o registro do atalho falha com erro 1409 (outro programa tem a tecla), a mensagem cita o programa de captura em execução
  (Lightshot, ShareX, Greenshot…), e o ajuste do Windows é devolvido ao valor anterior: nada fica pela metade.
  Ao desligar a opção do Windows, o sistema solta a tecla um instante depois, por isso o registro tenta de novo algumas vezes.

## Arquitetura

| Parte | Onde | Papel |
|---|---|---|
| Modelo e geometria | `Apparatus.Core/Capture/CaptureModel.cs` | `RectD` (com `Union`), `CaptureTarget` (`RegionTarget`, `MonitorTarget`, `WindowTarget`), `CapturedFrame`, `IFrameSource`, `SelectionGeometry` (acerto de alças, mover/redimensionar, posição da barra), `ArrowGeometry`, `CaptureImageFormats`, `CaptureNaming`, `KnownCaptureTools`. Tudo puro e testado (`CaptureTests`). |
| Ponteiro | `Apparatus.Core/Capture/Crosshair.cs`, `Apparatus.Native/Pointers.cs`, `Apparatus.App/CaptureCursor.cs` | O desenho e o tamanho da cruz (testados, `CrosshairTests`), o cursor do Windows criado a partir dele e a entrega ao WinUI. |
| Flash | `Apparatus.Native/ScreenFlash.cs` | `FlashWindow`: janela branca em camadas (WS_EX_LAYERED, sem foco, transparente ao mouse) cuja opacidade o `CaptureService` reduz a cada 16 ms. |
| Janela sob o mouse | `Apparatus.Core/Capture/WindowPick.cs`, `Apparatus.Native/ScreenWindows.cs` | `ScreenWindows.List`: as janelas visíveis, da frente para trás, anotadas junto com a foto da tela. `WindowPick.Under`: qual está sob o ponto, ignorando as invisíveis e as que o mouse atravessa (overlays de placa de vídeo), e o pedaço dela neste monitor (testado, `WindowPickTests`). |
| Leitura da tela | `Apparatus.Native/ScreenCapture.cs` | `GdiFrameSource`: um `BitBlt` do retângulo da área virtual (pixels físicos, DPI por monitor) e `ForegroundWindowCenter` (qual monitor tem o foco). |
| Codificação | `Apparatus.App/CaptureImage.cs` | BGRA → PNG ou JPEG (com qualidade) pelo `BitmapEncoder`. |
| Leitura do texto | `Apparatus.App/CaptureOcr.cs`, `Apparatus.Core/Capture/OcrText.cs` | `CaptureOcr`: `OcrEngine` do Windows sobre a área (BGRA → `SoftwareBitmap`, ampliada se fina demais). `OcrText`: o fator de ampliação e a montagem do texto, puros e testados (`OcrTextTests`). |
| Janela de seleção | `Apparatus.App/CaptureOverlayWindow.cs` | Uma janela sem borda por monitor, com a imagem congelada, seleção, anotações (XAML), as barras, as dicas e as ações. As partes `.Blur`, `.Colors`, `.Items` e `.Ocr` cuidam do desfoque, do conta-gotas, de mover/apagar itens e da barra de idioma. |
| Itens desenhados | `Apparatus.Core/Capture/AnnotationBoard.cs` | A lista dos itens, qual está selecionado, o acerto na borda da moldura, mover (sem sumir da área), apagar e o histórico do "desfazer" (testado). |
| Desfoque e cores | `Apparatus.Core/Capture/Redaction.cs`, `ColorCodes.cs` | O desfoque, a cobertura de "proteger senha" e o apagamento antes do OCR; a cor de um pixel, a lupa e os códigos (testados, `CaptureAnnotationTests`). |
| Serviço e sessão | `Apparatus.App/CaptureService.cs` | `CaptureService`: atalhos (ids `0xA991` e `0xA992`), ajuste do Windows, ativar/desativar, captura automática. `CaptureSession`: congela todos os monitores e abre as janelas. |
| Configurações | `SettingsView.Capture.cs` + página `Page_capture` | Interruptor, atalhos (aceitam Print Screen sozinha), pasta, formato, qualidade, escopo, “Capturar agora”. |

Configurações em `AppSettings`: `CaptureEnabled`, `CaptureHotkey` (`PrintScreen`), `CaptureColor`, `CaptureFormat` (`png`), `CaptureQuality` (90),
`CaptureNotifyOnSave` (falso), `CaptureAutoFlash` (verdadeiro), `CaptureSaveFolder`, `CaptureQuickHotkey` (`Shift+PrintScreen`), `CaptureAutoAllMonitors` (falso),
`CaptureCustomColor` (`#FF4FA3`), `CaptureOcrLanguage` (vazio = automático), `CaptureBlurStrength` (60), `CaptureBlurProtect` (falso).
Entram no backup como as demais. Nenhum pacote NuGet novo foi preciso: tudo usa APIs do Windows já disponíveis (GDI, WinRT de imagem, WinUI).

Decisões de implementação:

- **Imagem congelada**: todos os monitores são lidos *antes* de qualquer janela aparecer, então as janelas não saem na foto e nada se mexe
  enquanto o usuário escolhe.
- **Uma janela por monitor** (em vez de uma gigante): cada monitor tem seu DPI, e o XAML trabalha em DIPs por janela. A seleção fica em um
  monitor; começar outra seleção em outro monitor descarta a primeira.
- **Resultado**: `RenderTargetBitmap` do palco (imagem + anotações, sem a barra e as alças) na resolução física do monitor, recortado na
  seleção. A cópia usa `DataPackage.SetBitmap`; imprimir salva um PNG temporário e usa o verbo `print` do Windows.
- **Área de transferência ocupada** (desde 28/11/2026): só um programa por vez a abre, e históricos, gerenciadores e acesso remoto a abrem logo
  depois de uma cópia. Se o Windows recusar a gravação (`0x800401D0`), o app tenta de novo por cerca de 1 s (`ClipboardRetry`, no Core; pausas de 20 a
  250 ms), repetindo só o passo recusado. Se continuar ocupada, a notificação diz isso e a captura continua aberta. Toda cópia que o app faz para o
  usuário passa por `ClipboardWriter` (captura, resultado de cálculo, resposta do assistente, extensão, snippet e histórico com `Ctrl+Enter`).
- **Dicas próprias**: a dica padrão do XAML leva cerca de 1 s para aparecer e parecia que não existia; a barra usa uma dica própria de 250 ms.
- **Cruz própria**: a "Seleção de precisão" padrão do Windows inverte as cores sob ela; sobre o branco escurecido pela captura (cinza 127) sai
  em 128 e some. O tamanho é o do ponteiro escolhido no Windows (`CursorBaseSize`) vezes a escala do monitor. O WinUI só cria sozinho os
  ponteiros do sistema, então o `HCURSOR` entra por `IInputCursorStaticsInterop` (Windows App SDK); se algo falhar, fica a cruz do Windows e o
  motivo vai para o registro.
- **A janela de captura não desativa o "maximizar"** (desde 28/11/2026): sem moldura e sem o botão de maximizar (`IsMaximizable = false`, estilo
  `0x14080000`), a janela travava enquanto a seleção mudava, com pausas de 70 a 85 ms. Com o botão (`0x14090000`) as pausas sumiram; ele não aparece
  na tela. **Não reativar essa linha** sem medir de novo. A causa foi isolada por medição num programa fora do Apparatus; o motivo interno do Windows,
  do WinUI ou do driver não é conhecido, e só foi visto neste PC (Windows 11 26300, AMD RX 9070 XT, 3440×1440 a 160 Hz).
- **Foco do mouse**: o `PointerReleased` aplica a última posição antes de encerrar, porque movimentos rápidos podem não gerar eventos intermediários.
- **Fim do gesto** (16/12/2026): o Windows pode encerrar um aperto do botão sem avisar que ele foi solto (captura do ponteiro perdida ou cancelada, ou um
  movimento que já chega com o botão solto). Todos esses caminhos terminam o gesto como se o botão tivesse sido solto (`FinishGesture`): antes, o clique
  se perdia.
- **O que vai para o registro** (16/12/2026): uma linha por aperto sobre a imagem, com monitor, posição, o que estava fazendo (área nova e janela
  oferecida, mover, redimensionar, desenhar), como terminou, duração, quantos movimentos, o maior salto entre dois deles e em quanto tempo, quantas vezes o
  ponteiro cruzou o ponto de partida e o intervalo desde o aperto anterior; quando não termina pelo caminho normal, a linha é um aviso (`WARN`) e diz o
  programa que estava na frente. No fechamento, a duração e o número de apertos. O início da captura e cada aperto também dizem se o notch estava aberto, fechado ou desligado. Só posições, tamanhos e nome de processo: nada do conteúdo da tela.
  No máximo 40 linhas por captura.
- Anotações são elementos XAML recortados pela seleção. Mover um desenho é deslocar o elemento (`TranslateTransform`); mover um desfoque é gerá-lo de
  novo a partir do que está embaixo, em pixels inteiros arredondados para fora, para não sobrar uma linha legível na borda.

## Preparado para a gravação de tela (futuro)

O que já está no lugar:

- `CaptureTarget` já descreve **região**, **monitor** e **janela** (`WindowTarget` mede a janela pelo quadro visível do DWM, sem as bordas invisíveis).
  A gravação usa os mesmos alvos; o usuário escolhe “tela inteira” (`MonitorTarget`) ou “janela de um aplicativo” (`WindowTarget`).
- `IFrameSource` devolve um quadro (`CapturedFrame`) de um alvo. Para gravar, ganha um irmão que entrega uma **sequência** de quadros
  (`IFrameStream`), sem mexer no resto. O `GdiFrameSource` serve para foto; a gravação deve usar **Windows.Graphics.Capture**
  (`GraphicsCaptureItem` criado a partir de um `HMONITOR` ou `HWND`), que é eficiente e também pega conteúdo que o GDI devolve preto
  (janelas aceleradas por GPU, por exemplo).
- `CaptureService` ganha um terceiro atalho (iniciar/parar) com o mesmo mecanismo de registro e mensagens de conflito; `RecordingBanner`
  (já usado na gravação de teclado) serve de indicador “gravando”.
- Codificação: `Windows.Media.Transcoding`/`MediaStreamSource` com H.264 em MP4, sem dependências novas.

Fora de propósito por ora: áudio e envio para a nuvem.

## Testes e verificação

- `CaptureTests` (Core, 45 casos): geometria da seleção (alças, mover, redimensionar, inverter, tamanho mínimo, limites), posição da barra,
  setas, união dos monitores, nome de arquivo e caminho único, formato e qualidade, reconhecimento de programas de captura, Print Screen como
  atalho válido, padrões das configurações e o ajuste do Windows (aplica, restaura exatamente, não é afetado pelo “desfazer tudo”).
- **Verificado à mão** (build local e build publicado, perfil isolado `APPARATUS_PROFILE_DIR`, 2 monitores de 1920×1080): atalho, seleção nos
  dois monitores, mover/redimensionar pela alça, barra e ordem dos botões, lápis, retângulo, seta, marca-texto e texto (várias linhas,
  Ctrl+Enter, desfazer), dicas, cópia (imagem do tamanho exato da seleção, sem o escurecimento), janela de salvar acima da sobreposição
  (com JPEG como tipo inicial quando configurado), `Esc`, ativar/desativar com o valor do Windows em 1 (vira 0 e volta a 1), captura
  automática (monitor focado 1920×1080, todos 3840×1080, PNG e JPEG nas qualidades 90 e 30), o flash (brilho do monitor focado medido durante a
  captura, arquivo salvo sem o flash, nada com a opção desligada) e a página de configurações.
- **Cópia com a área de transferência ocupada** (28/11/2026; builds locais, perfil isolado, 1 monitor de 3440×1440; captura iniciada pelas
  configurações, seleção e clique em copiar com o mouse, um script ocupando a área de transferência). **Versão anterior:** ocupada antes do clique, a
  cópia falhou no `SetContent`; com um monitor simulado que a abre assim que algo é copiado, falhou no `Flush` (o erro do uso real) e a imagem sumiu ao
  encerrar o app. **Com a nova tentativa:** livre, copiou sem aviso; ocupada por 0,8 s ou pelo monitor simulado, copiou (o registro mostra 5 ou 6
  recusas); ocupada por 5 s, mostrou o erro "ocupada por outro programa" no registro e a captura ficou aberta; a imagem continuou lá depois de encerrar o
  app. **Não verificado:** o texto da notificação na tela, o app instalado e as outras cinco formas de copiar (só compiladas e cobertas pelos testes de
  `ClipboardRetry`).
- **Fluidez da seleção** (28/11/2026; build de teste com medição de quadros, perfil isolado, 1 monitor de 3440×1440 a 160 Hz, 14 capturas
  alternando com e sem a correção do "maximizar": arrasto com o mouse e seleção crescendo sozinha). **Sem a correção:** pausas nas 7 capturas (35 a
  41 em 3 s no arrasto; 1 a 5 crescendo sozinha). **Com ela:** nenhuma pausa longa nas 7; ao todo 7 quadros isolados, com média de 20 a 25 ms por
  captura (o normal são 6,3 ms). A janela continua do tamanho exato da tela, também depois de mandada maximizar e restaurar por programa.
  O dono testou com o mouse a mesma correção num build local e achou a seleção fluida.
  **Não verificado:** o app instalado, `Win+↑` no teclado e outro monitor ou outra placa.
- **Desfoque, conta-gotas, mover itens e idioma do OCR (11/12/2026;** build local, perfil isolado, 2 monitores de 1920×1080 a 100 %, mouse e teclado
  automatizados sobre uma janela de teste com dados falsos): desfoque em 60 % e em 10 %; "proteger senha"; a imagem copiada leva o desfoque e não leva a
  moldura; "copiar texto" em inglês leu a janela **sem** a senha e o token cobertos; mover retângulo, texto e área desfocada; `Delete` e `Ctrl+Z`; lupa,
  popup com os cinco códigos, copiar o RGB, "usar para desenhar", "pegar cor da tela" da paleta, `Esc` cancelando o conta-gotas sem fechar a captura e
  cor pega no segundo monitor; a lista de idiomas (Automático, Inglês, Português) e a escolha aparecendo nas configurações. **Não verificado:** escala
  acima de 100 %, salvar e imprimir com desfoque (usam a mesma imagem do copiar), mover lápis e marca-texto, a moldura ao passar o mouse num item que
  não é o último, desfoque numa área do tamanho da tela (fluidez), a posição do popup quando a cor vem do outro monitor (ajustada depois do teste) e o
  app instalado.
  **Ajustes do mesmo dia, depois do teste do dono** (ponteiro normal com o popup da cor e sobre a barra, moldura ao passar em qualquer ponto do item,
  desfoque a partir de 1 %, um botão só de OCR): compilados, com a regra da moldura testada no Core; **não vistos na tela** (o dono vai testar).
- **Não verificado**: impressão, monitores com DPI diferente de 100 %, a tecla Print Screen sozinha com o Lightshot fechado (nos testes ele a
  segurava; foi usado `Ctrl+Alt+F8`), o instalador com o app instalado, uso apenas com teclado nas barras.
- **Memória a cada captura (15/12/2026, relato do dono: o app foi de 270 para mais de 400 MB depois de alguns prints):** cada captura aberta deixava
  cerca de 35 MB que não voltavam (medido num app de teste com 2 monitores de 1920 x 1080, oito capturas, em repouso por 90 s: 53 MB privados no início,
  357 MB no fim). Uma janela de captura já fechada continua alcançável no WinUI (viva depois de uma coleta completa, conferido com uma referência fraca), e
  com ela a foto do monitor inteiro, guardada duas vezes (os pixels e a imagem mostrada). Agora `CaptureOverlayWindow.ReleasePictures` solta os pixels e
  esvazia a janela antes de fechá-la: depois da primeira captura (que reserva cerca de 50 MB, uma vez) cada nova fica em cerca de 4 MB; a parte gerenciada
  volta a 2–6 MB depois da coleta. Sobram a casca da janela e o que o WinUI guarda dela.
  **Copiar (15/12/2026, o dono instalou a 0.9.36 e o app passou de 340 MB depois de 10 capturas copiadas):** medido com seleção + `Ctrl+C`, dez vezes, num
  app Release de teste: não cresce sem parar, mas oscila de 171 a 249 MB privados e fica em cerca de 193 MB (53 MB em repouso), porque o .NET guarda o espaço
  dos objetos grandes (as fotos dos monitores e as cópias da renderização) enquanto ninguém o pede. Agora `CaptureService.TrimMemoryLater` coleta e compacta o
  heap 2 s depois de fechar cada captura: dez cópias ficam entre 122 e 155 MB privados (sem passar de 155 ao fim e em repouso). O resto acima do repouso é o
  custo único da primeira captura (janelas de tela cheia do WinUI, uns 75 MB) mais uns 2 MB por captura. **Não medido:** salvar em arquivo e o app instalado.
- **Escala diferente de 100 % (14/12/2026):** copiar, salvar e imprimir saíam embaralhados. `RenderTargetBitmap.RenderAsync` recebe o tamanho em
  unidades de tela e aplica a escala por cima; o código passava pixels. Agora pede em unidades de tela, lê o tamanho que saiu de fato e, se o
  arredondamento errar por um pixel, ajusta (`PictureSize.Fit`, no Core). A 100 % o pedido é o mesmo de antes. O dono conferiu na tela em 14/12/2026.
- **Clique que se perdia (16/12/2026;** build local, perfil isolado, 2 monitores de 1920×1080 a 100 %, mouse automatizado sobre uma janela de teste,
  conferido pelo registro): clique simples e clique com 10 px de tremida para o lado selecionaram a janela (586×393); arrasto de 300×200 deu essa área; os
  gestos terminaram por `Released`, sem avisos. Outra janela trazida à frente com o botão apertado **não** tirou a captura do ponteiro. **Não verificado:**
  os fins por captura perdida, cancelada, botão solto sem aviso e aperto sobre aperto (não consegui provocá-los), o segundo monitor, caneta ou toque e o
  app instalado.

**Barra móvel (23/12/2026, perfil isolado, mouse automatizado, monitor principal a 100 %).** Com o monitor inteiro selecionado, a barra foi
arrastada pelo botão e andou o mesmo que o mouse; continuou no lugar ao passar para a barra de texto; puxada além do canto, parou dentro da tela.
O dono confirmou o funcionamento no 0.9.37-teste.3 instalado.
**Não verificado:** o segundo monitor, caneta ou toque, a barra de desfoque e a do texto da imagem e escala acima de 100 %.

### Como testar sem atrapalhar

Use um perfil isolado (`APPARATUS_PROFILE_DIR`) e um atalho de teste (por exemplo `Ctrl+Alt+F8`) no `settings.json` desse perfil. O app instalado do
usuário pode estar aberto: **encerre só o processo de teste, pelo caminho do executável**, nunca pelo nome. Para mexer na opção do Windows
sem perder a configuração do usuário, force o valor para 1, teste e devolva o valor original (o que a máquina tinha antes).
