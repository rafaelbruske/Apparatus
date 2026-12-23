# Notch

Painel que sai de uma borda da tela (de cima, por padrão) quando o mouse para no meio dela, com cartões de atalhos e informações. Fica em
**Configurações → Notch** e é opt-in (vem desligado). Primeira versão feita em 15/12/2026, a pedido do dono; o que ficou para depois está em
`docs/PENDENCIAS.md`.

## Como funciona para o usuário

1. Com o notch ligado, leve o ponteiro até a borda de cima, perto do meio da tela, e deixe-o parado por cerca de meio segundo (ajustável de 150 ms
   a 3 s). O painel desce deslizando, escuro, com os cantos de baixo arredondados.
2. O painel recolhe sozinho quando o ponteiro se afasta (uma folga de 12 px em volta e 350 ms de espera, para um escorregão não fechar).
3. **Não abre** com o botão do mouse apertado (arrastar uma janela, clicar numa aba do navegador no topo), nem numa tela ocupada por um jogo ou vídeo em
   tela cheia (as outras continuam com o notch; o modo de apresentação vale para todas). Um clique na faixa do topo faz o notch esperar o ponteiro sair da faixa antes de abrir de novo.
4. Clicar num cartão **não tira o foco** do programa em uso: o painel nunca é ativado.
5. O painel tem **páginas**, indicadas por **pontinhos empilhados na lateral esquerda**; a roda do mouse (para baixo avança) ou o clique nos
   pontinhos troca de página, com a página nova subindo de baixo (e descendo de cima ao voltar). No canto de baixo à esquerda fica o **lápis** e no
   canto de baixo à direita a **engrenagem**. O lápis liga o **modo de edição** (abaixo); a engrenagem abre Configurações → Notch.
6. **Dicas:** ao passar o mouse sobre um botão ou cartão, o nome (em negrito) e uma frase sobre o que ele faz aparecem na **faixa central de baixo**
   do painel, em vez de uma dica flutuante. Por isso os cartões pequenos (busca, captura) mostram só o ícone. Todo cartão tem dica no corpo
   inteiro; um botão ou item dentro dele tem a sua, e ao sair dele volta a do cartão (conferido na tela em 16/12/2026, passando o mouse por cada tipo
   menos o de ação salva).

### Cartões

Grade de 8 colunas por 2 linhas por página, até 5 páginas. O painel tem sempre o mesmo tamanho (760 × 236 a 100 %), com poucos ou muitos cartões, no uso
normal e na edição (decisão do dono, 16/12/2026). Cartões que um arquivo antigo guardava numa terceira linha passam para a página seguinte. Cada tipo aceita alguns tamanhos.

| Cartão | O que faz |
|---|---|
| Timer | Contagem regressiva (25 min de início): iniciar/pausar, zerar, ±5 min. Ao chegar a zero, uma notificação do Windows. Continua contando com o painel fechado. |
| Mídia que está tocando | Título, artista, capa, barra de progresso com o tempo tocado e o total da faixa, e anterior/tocar/próxima, da sessão de mídia do Windows (Spotify, navegadores, players). Só aparece o que o programa **publica** para o Windows (o mesmo que o controle de volume mostra): um player que não se registra ali não aparece. Título, artista e álbum aparecem cada um com seu ícone, em fonte um pouco maior, e no cartão 2×2 cada um pode ocupar até 2 linhas quando é longo (nos cartões de uma linha, o álbum vem depois do artista, tudo numa linha). O Windows **não informa o ano**: ele só aparece se o player o puser no título do álbum ("Álbum (2019)"). A capa é o fundo do cartão, desfocada; o nível se escolhe no lápis (abaixo). |
| Área de transferência | Os últimos itens do histórico do Apparatus; clicar copia de novo. |
| Relógio | Analógico (2×2) ou digital. |
| Data | Dia, mês e dia da semana. |
| Contador | + e −; clicar no número zera. O valor vale só enquanto o Apparatus roda. |
| Espaço em disco | Livre e total de uma unidade, com o ícone de disco. A unidade é escolhida na edição do painel. |
| Busca, Captura de tela, Configurações | Atalhos para o lançador, a captura e as configurações (o cartão "Configurações" não vem mais no padrão: a engrenagem do canto o substitui). |
| Nota rápida | Um texto livre, guardado ao digitar. Uma só nota, mostrada por todos os cartões de nota. |
| Tarefas | Lista curta: escrever e Enter acrescenta; clicar marca; × apaga; o botão do alto limpa as concluídas. Uma só lista, até 50 itens. |
| Desempenho do PC | Uso de CPU e memória; no cartão alto, também placa de vídeo e velocidade da rede. Lido só com o cartão à mostra, sem administrador. Com as temperaturas ligadas (abaixo), mostra também os °C. A placa de vídeo aparece como "—" enquanto o Windows não informar uso acima de zero (drivers antigos, como o de uma GeForce G210, nunca informam). |
| Previsão do tempo | O tempo agora na cidade escolhida em Configurações → Notch ou na edição do painel (lupa); no cartão alto, também os dois dias seguintes. |
| Uma das suas ações | Roda uma ação salva (guardada pelo identificador da ação, o mesmo em todos os computadores). |
| Desligar o PC | Agenda o desligamento do Windows: **Daqui a** um tempo (`30`, `45 min`, `1:30`, `1h30`; de 1 minuto a 24 horas) ou **Às** um horário (`17:30`, `17h30`, `17`; a próxima vez que o relógio marcar, hoje ou amanhã). Com algo agendado, o cartão mostra a hora e quanto falta, com **Cancelar**. Só no tamanho 2×2. |
| Abrir um aplicativo | O ícone de um aplicativo instalado (ou de um programa pelo caminho); clicar abre o programa e recolhe o painel. No tamanho largo mostra também o nome. Sem aplicativo escolhido, clicar abre Configurações → Notch. |

### Desligar o PC
- O cartão usa o próprio `shutdown.exe` do Windows (`/s /t <segundos>`, pelo caminho completo da pasta do sistema, sem janela): **quem conta o tempo é o
  Windows**, então o desligamento acontece mesmo se o Apparatus for fechado. O horário agendado fica em `notch-shutdown.json` (pasta de dados do
  usuário, fora do backup e da sincronização) só para o cartão se lembrar dele ao abrir de novo.
- **Atenção:** com tempo maior que zero o Windows força o fechamento dos programas abertos, **sem perguntar se quer salvar**. O cartão avisa disso
  enquanto há algo agendado.
- **Aviso antes de desligar (opcional):** o botão com um sino, no alto do cartão, passa por *sem aviso*, 1, 5, 10 e 15 minutos antes. Com um aviso
  escolhido, o Apparatus manda uma notificação do Windows ("O PC vai desligar… faltam N min") naquele momento, **mesmo com o painel fechado** (quem
  espera é o `NotchService`, não o cartão). A escolha é lembrada para a próxima vez e vem em *sem aviso*. Se o desligamento está mais perto que o
  aviso pedido (15 min de aviso para daqui a 10), não há aviso e o cartão mostra "Sem aviso". Fechando e abrindo o Apparatus com algo agendado, o
  aviso ainda por vir é rearmado; o que passou com o programa fechado não é dado depois. Cancelar o desligamento cancela o aviso. Com o aviso já dado,
  o cartão mostra "Avisado". A notificação é do tipo balão da bandeja, que não tem botões:
  em vez disso, **clicar nela cancela o desligamento** (o texto diz "Clique aqui para cancelar") e o próprio Windows confirma ("Logoff cancelado"); o Apparatus só avisa se o cancelamento falhar.
  Se o desligamento já não existir quando se clica (passou ou foi cancelado), o clique não faz nada. Um botão de verdade exigiria outro tipo de
  notificação (do Windows App SDK, com registro do aplicativo), não feito. O Windows liga o clique ao ícone, não a uma notificação: vale o clique da
  última notificação mostrada.
- Agendar de novo troca o desligamento anterior (o cartão cancela o que estava marcado e marca o novo). **Cancelar** roda `shutdown /a`.
- Limite conhecido: se o desligamento for cancelado por fora (`shutdown /a` no terminal), o cartão não percebe e continua mostrando a contagem
  até a hora passar.

### Cartão de mídia: capa de fundo (17/12/2026)
- A capa é sempre o fundo do cartão inteiro, desfocada, com título, artista, álbum, tempos, barra e botões por cima. (Houve, nos instaladores de teste 13 a 15,
  um modo com a capa pequena ao lado do texto e uma escolha entre os dois; foi retirado a pedido do dono.)
- **Nível do desfoque**, por cartão, no modo de edição: o cartão ganha uma engrenagem (canto de baixo, à esquerda) que abre "Desfoque da capa do cartão de
  mídia" com 20 (padrão), 40, 60, 80 e 100 %. Fica no argumento do cartão (vazio é 20 %; `cover:80` é 80 %; um `cover` salvo pelos testes antigos também vale
  20 %; `NotchMediaLook` no núcleo, com testes), então segue o Concluir/Cancelar da edição e a cópia de ajustes junto com os cartões. Não há opção em
  Configurações → Notch.
- O desfoque não usa biblioteca de efeitos: a capa é decodificada com poucos pixels de largura (160 px a 0 % até 8 px a 100 %, caindo por um fator constante a
  cada passo) e esticada sobre o cartão, onde a ampliação suave faz o borrão. Fica com metade da opacidade sobre o fundo escuro do painel, o que também
  escurece a imagem para o texto continuar legível. O fundo é do próprio cartão arredondado, então mantém os cantos.
- Com as 3 informações em até 2 linhas cada, o texto é o que cede: a barra e os botões ficam no lugar (o cartão usa linhas de grade, e o texto ocupa o que sobra).
- O tempo tocado e o total da faixa aparecem também no cartão 2×2 (nos de uma linha já apareciam como "1:23 / 3:45").

### Digitar no painel (nota e tarefas)

O painel nunca toma o foco, e sem o foco um campo de texto não recebe o teclado. Por isso, **só ao clicar num campo** o painel passa a ser a
janela ativa: ele fica aberto enquanto se digita e devolve o foco ao programa anterior com **Esc**, ao trocar de página ou ao recolher. Clicar em
outra janela também encerra a digitação. A nota e as tarefas ficam em `notch-notes.json`, na pasta de configuração, e **não entram no backup nem
na sincronização**.

### Previsão do tempo e o que sai do PC

Nada é enviado até o usuário buscar uma cidade, em Configurações → Notch ou no lápis do painel. A busca manda o nome digitado ao **Open-Meteo**; depois vão só as
coordenadas, arredondadas a duas casas (cerca de 1 km), no máximo a cada 30 minutos e apenas com o cartão à mostra. Sem chave e sem conta. O
serviço é gratuito para uso não comercial e os dados são CC BY 4.0, por isso o crédito aparece nas configurações e na dica do cartão.

### Modo de edição (lápis), protótipo de 16/12/2026

O próprio painel vira o editor: os cartões param de funcionar, ganham contorno tracejado e uma alça, e o painel fica aberto até a pessoa terminar.

- **Arrastar** um cartão leva-o para **qualquer lugar vazio** da grade onde ele caiba (por exemplo, um cartão de uma linha embaixo de outro), e uma
  moldura na cor de destaque mostra onde ele cai. Os outros ficam onde estão; só os que estiverem no caminho vão para o lugar livre mais próximo, e voltam
  se o cartão apenas passar por cima deles.
- **Segurar o cartão na borda de cima ou de baixo** (ou além dela) por meio segundo passa para a página anterior ou seguinte que tenha lugar, levando
  o cartão; passando da primeira ou da última, cria uma página. Continuando ali, segue virando. **Soltar numa bolinha** da lateral também leva o
  cartão para aquela página.
- **×** remove; o botão no canto de baixo passa para o próximo tamanho que o tipo aceita e que cabe na página.
- **Adicionar** abre o catálogo dentro do painel, em 2 linhas de 9 (cabem 18 tipos; hoje são 17). Para "Uma das suas ações", "Espaço em disco" e "Abrir um
  aplicativo", depois se escolhe a ação, a unidade ou o aplicativo (lista que se filtra ao digitar; Enter escolhe o primeiro, ou aceita o caminho de um
  programa em disco local). Um cartão de disco já no painel tem um botão para trocar de unidade, um cartão de ação, um para trocar a ação, e um
  cartão de aplicativo, um para trocar o aplicativo. O **cartão do tempo** tem um botão com uma
  lupa que abre, no próprio painel, a busca de cidade (digitar o nome, Enter, escolher na lista); a cidade escolhida só vale ao **Concluir**,
  como os cartões, e **Cancelar** a descarta. Também continua possível escolher em Configurações → Notch.
- O **botão de página**, ao lado de "Adicionar", leva a página à mostra para antes ou depois, ou a remove junto com os cartões dela (a única
  página não sai). "Cancelar" traz tudo de volta.
- Se o notch for **desligado** nas configurações durante a edição, ela é cancelada. Se os **cartões** mudarem por fora (backup ou sincronização), a edição recomeça deles (e a
  faixa de baixo avisa), para o "Concluir" não desfazer a mudança.
- **Concluir** salva; **Cancelar** descarta tudo.

**Posição própria (18/12/2026).** Antes cada cartão ocupava o primeiro espaço livre, na ordem, e não dava para deixar vãos. Agora cada um guarda a
coluna e a linha (`NotchCard.Column`/`Row`); quem não as tem (layout salvo antes, ou cartão recém-adicionado) vai para o primeiro espaço livre, então
um notch já montado aparece igual. Onde os outros não têm para onde ir, o cartão fica no último lugar válido. Remover um cartão não mexe nos demais.
Ao trocar de tamanho o cartão cresce em volta de onde está; se não der, os do caminho abrem espaço; só em último caso a página é reorganizada.
Depois de um arraste a lista das configurações mostra os cartões na ordem em que são lidos no painel.

### Configurações → Notch

Liga/desliga; tempo parado para abrir; largura da faixa no topo; telas (todas ou só a principal); o puxador (abaixo); **"Mostrar por alguns segundos"** (para ver
como ficou, mesmo com o notch desligado); temperaturas; e a cidade do tempo. **Os cartões não se configuram aqui** (18/12/2026, a pedido do dono): a
lista de páginas e cartões saiu, e tudo se faz no próprio painel, pelo lápis. Com ela saiu também o "Restaurar o padrão".
O grupo "Notch" também entra na cópia de ajustes entre
computadores (Backup e sincronização).

## Puxador antes de abrir (22/12/2026, a pedido do dono)

O dono abria o painel sem querer com frequência. Com **Configurações → Notch → Mostrar um puxador antes de abrir** (`NotchShowHandle`, desligado),
o mouse parado na faixa só faz aparecer um puxador de 120×18 pontos no meio da borda (`NotchHandleShape`, janela `NotchHandleWindow`):

- O painel abre quando o ponteiro **desce até o puxador** e fica nele por 120 ms. As primeiras linhas da borda (6 pontos) não contam, porque o ponteiro
  que fez o puxador aparecer já está encostado ali.
- Os **cliques atravessam** o puxador (vão para o programa embaixo, como uma aba do navegador), e um clique perto dele o recolhe até o ponteiro sair da faixa.
- Ele some 600 ms depois que o ponteiro se afasta, e na hora com jogo ou vídeo em tela cheia naquela tela. Fixo na área de trabalho não usa puxador.
- Testes de unidade em `NotchHandleTests`; a janela foi criada e desenhada fora da tela. **Confirmado pelo dono** no 0.9.36-teste.4 instalado.

## Posição na tela e área de trabalho (18/12/2026, a pedido do dono)

**Posição** (`NotchPosition`): topo (padrão), esquerda, direita ou parte inferior. A borda que tem a **barra de tarefas** não pode ser escolhida
(`TaskbarInfo`, a mesma borda em todas as telas); se a barra for movida para onde o notch está, ele usa a primeira livre (topo, parte inferior,
esquerda, direita) até ela sair de lá. Uma borda encostada em outra tela também não serve naquela tela, porque o ponteiro passa por ela.

**Nas laterais** o painel fica em pé: grade de **2 colunas por 8 linhas** (`NotchGrid.Tall`), 264 por 852 pontos, com a faixa de baixo em duas partes:
a dica em cima, em até **quatro linhas** (22/12/2026, a pedido do dono: em duas o texto do tempo era cortado; conferido por ele no 0.9.36-teste.3 instalado), e os botões embaixo. Os cartões continuam **em pé** (um 2×1 segue com 2 de largura); os que têm 3 ou 4 de largura usam um tamanho de 2
(mídia 3×1 e 4×1 viram 2×2; área de transferência 3×1 vira 2×1; notas e tarefas viram 2×2). As laterais têm **arranjo próprio** (`NotchSidePages`):
até ser editado ali, é o do topo lido da esquerda para a direita e empilhado (`NotchLayout.Reflow`), e acompanha as mudanças do topo; depois do primeiro
**Concluir** numa lateral, são independentes. Em tela baixa demais para o painel (por exemplo, 1080p a 150 %), ele é reduzido por inteiro para caber.

**Área de trabalho** (`NotchPinOnDesktop`, desligado): enquanto nenhuma janela cobrir o lugar do painel na **tela principal**, ele fica fixo, mesmo com o
foco em outra tela. Aparece 400 ms depois de o lugar ficar livre e some 100 ms depois de coberto (`NotchPinRule`). Contam as janelas visíveis, não
minimizadas e não ocultadas pelo sistema, fora o papel de parede, a barra de tarefas, o próprio notch e sobreposições que deixam o clique passar
(`NotchNative.WindowsOverDesktop`, a cada 150 ms e só com a opção ligada). Jogo ou vídeo em tela cheia na tela principal, ou o modo de apresentação, o escondem. Um cartão que abre um
programa recolhe o painel, que só volta 2 s depois. Com o painel aberto ali, os cartões continuam atualizando.

## Temperaturas (opcional, 16/12/2026)

Em **Configurações → Notch → Temperaturas no notch** (desligado). Mostra a temperatura do processador e, no cartão alto, a da placa de vídeo, no
cartão "Desempenho do PC". Ler sensores exige administrador, e o Apparatus roda sem elevação; por isso a leitura fica num programa à parte,
`sensors\Apparatus.Sensors.exe`, instalado como **serviço do Windows** (`ApparatusSensors`).

- **Uma permissão só:** ligar pede a permissão do Windows uma vez; o programa é copiado para `Arquivos de Programas\Apparatus Sensors` e o
  serviço é registrado. Reiniciar o app ou o PC não pede de novo. Pede outra vez quando o serviço muda numa atualização (botão "Atualizar o
  serviço") e para removê-lo (ao desligar).
- **Só responde:** o serviço escreve uma linha com as temperaturas em um pipe local (`\\.\pipe\Apparatus.Sensors`) e **nunca lê** o que o
  cliente manda. O pipe é de saída, recusa acesso pela rede e só a conta de quem instalou pode ler. Essa conta pode iniciar e consultar o serviço,
  não pará-lo nem alterá-lo.
- **Só quando usado:** o app inicia o serviço quando o cartão aparece; ele se encerra depois de 2 minutos sem pedidos.
- **Driver PawnIO:** a temperatura do **processador** precisa do driver [PawnIO](https://pawnio.eu/), de outro autor (namazso). O Apparatus **não o
  instala nem o distribui** (as páginas oficiais não dizem se o instalador pode ser redistribuído, e baixar e executar um instalador elevado seria
  um risco a mais); as configurações avisam quando ele falta e abrem o site oficial. A da **placa de vídeo** não precisa dele.
- **Licenças (17/12/2026):** os pacotes do serviço e os módulos do PawnIO estão no Sobre e em `THIRD-PARTY-NOTICES.md`; os dados do tempo do Open-Meteo entram
  também, como "Open-Meteo, dados do tempo" (CC BY 4.0, com o texto da licença), porque a licença pede a atribuição. Um teste confere que as duas listas coincidem.
- **Desinstalação (17/12/2026):** o gancho de desinstalação do Velopack (`OnBeforeUninstallFastCallback`, em `Program.cs`) chama
  `NotchTemperatures.RemoveForUninstall()`. Se o serviço ou a pasta em Arquivos de Programas existem, copia o programa que vem com o app para uma pasta própria no
  temporário (`ApparatusSensorsRemoval-<32 hex>`; a pasta do app é apagada logo depois, e a cópia instalada não apaga a si mesma) e a roda com
  `--uninstall` **com permissão de administrador** (o Windows pergunta, como ao instalar), **sem esperar** a resposta. Ela remove o serviço e a pasta instalada e,
  por fim, apaga a própria pasta temporária (um `cmd` de poucos segundos; só apaga uma pasta com exatamente esse nome, `SensorProtocol.IsRemovalFolder`).
  Se a pessoa recusar, ou demorar além do tempo que o Velopack dá ao gancho (cerca de 30 s), o serviço fica: `sc.exe delete ApparatusSensors` num terminal de
  administrador e apagar a pasta `Apparatus Sensors` em Arquivos de Programas. A atualização do app **não** passa por esse gancho. Desligar a chave antes de desinstalar continua funcionando.
  **Visto funcionando (17/12/2026, com a liberação do dono):** com o serviço do próprio dono instalado, rodei o gancho pela cópia de desenvolvimento
  (`Apparatus.exe --veloapp-uninstall 0.9.34`): terminou com código 0 sem esperar, o serviço e a pasta em Arquivos de Programas sumiram em segundos (o Windows
  desta máquina eleva sem perguntar, então o aviso de permissão não apareceu) e a pasta temporária se apagou sozinha. O gancho também apaga a entrada de
  início com o Windows, como previsto; depois a restaurei e reinstalei o serviço com a cópia do app instalado (mesma ACL, mesmo caminho, parado, sob demanda).
  **Não visto:** a desinstalação pelo Windows de um app realmente instalado (o gancho foi chamado à mão, não pelo `Update.exe`), a recusa do aviso de permissão e
  a espera de 30 s do Velopack.
- **Limite conhecido:** no momento em que a permissão é pedida, o programa que será elevado está na pasta do usuário (como todo o app), e sem
  assinatura de código o Windows mostra "editor desconhecido". Depois de instalado, o serviço só roda a cópia em Arquivos de Programas.
- **Outra conta no mesmo PC:** o serviço atende a conta que o instalou; outra conta precisa instalar de novo (e passa a ser a atendida).

Para mudar o serviço: aumentar `SensorProtocol.Revision`, senão quem já instalou não recebe a oferta de atualização. O serviço é publicado em um
arquivo só, aparado apenas no runtime do .NET (13 MB; o instalador cresceu cerca de 8 MB). `Apparatus.Sensors.exe --console` serve o mesmo pipe
sem administrador, para conferir a leitura.

## Como é feito

- **Núcleo (`Apparatus.Core/Notch`, com testes):** `NotchLayout` (catálogo de cartões, grade, normalização, edição), `NotchTrigger` (máquina de
  estados do gatilho: tempo parado, clique, botão apertado, folga ao fechar), `NotchScreens` (a borda de cima só vale se não houver outra tela
  logo acima) e `NotchOptions`/`NotchFormat`, `CountdownTimer`, `ClockAngles`. Os ajustes são `NotchEnabled`, `NotchOpenDelayMs`,
  `NotchZoneWidth`, `NotchScreens` e `NotchPages` em `AppSettings`.
- **Gatilho:** sem janela invisível no topo (os cliques ali seguem normais). `NotchService` consulta a posição do ponteiro a cada 60 ms, só
  enquanto o recurso está ligado; o estado de "tela ocupada" (`SHQueryUserNotificationState`) só é pedido quando o ponteiro está na faixa.
- **Janela (`NotchWindow`):** criada uma vez e reaproveitada (uma janela WinUI fechada continua viva); sem borda, acrílico, sempre no topo, **sem
  ativação** (`WS_EX_NOACTIVATE`) e fora da barra de tarefas e do Alt+Tab. A animação desliza a janela de cima da tela para dentro dela, de modo
  que só a parte dentro da tela aparece. O arredondamento de baixo é uma região (`SetWindowRgn`): o Windows não tem janela de forma livre com
  borda suave, então a curva **não tem suavização** (ver `PENDENCIAS.md`).
- **Edição:** `NotchEditor` (Core, com testes) trabalha numa cópia das páginas e garante que todo cartão continue com um lugar só seu
  (`NotchLayout.Arrange` e `TryPlace`). A camada de edição fica em `NotchWindow.Edit.cs`.
  - **Arraste próprio**, não o do `GridView`: a reordenação dele só vale para itens de tamanho uniforme, e o `ItemsRepeater` não traz arraste. Uma
    ideia avaliada em 16/12/2026 sugeria um dos dois; o resto dela (editar no próprio painel, ×, "Adicionar", prévia, "Concluir") foi seguido.
  - **O arraste segue o ponteiro do sistema** por um temporizador de 15 ms, não os eventos do cartão: eles param na borda de uma janela que nunca toma
    o foco, e o cartão muda de pai quando é erguido e quando a página vira. O tempo na borda é do `NotchEdgeDwell` e a escolha da página, do
    `NotchEditor.Flip` (os dois no Core, com testes).
  - **Catálogo dentro do painel**, não num popup: a janela nunca é ativada.
- **Mídia:** `Windows.Media.Control` (sem pacote novo), consultada só com o painel aberto.
- **Desempenho:** `GetSystemTimes`, `GlobalMemoryStatusEx`, as placas de rede com gateway e os contadores "GPU Engine" do Windows
  (`SystemSensors`, no `Native`); as contas (diferença entre leituras, soma por motor da GPU) são do `NotchMetrics`, no Core. Sem pacote novo.
- **Tempo:** `OpenMeteoClient` e `WeatherCache` no Core, com testes; nada de pacote novo.
- **Notas e tarefas:** `NotchNotebook` no Core, com testes.
- Teste: `Apparatus.exe --notch` mostra o painel e o mantém na tela principal, sem depender do ponteiro.

## Verificação das temperaturas (16/12/2026)

- **Conferido sem administrador (modo `--console`):** a placa de vídeo (GeForce G210) informa a temperatura; o processador (Ryzen 9 5900X) não, sem o
  driver e sem elevação; o pipe responde seguidas vezes, inclusive com um cliente que não fecha a conexão; instalar e remover sem administrador
  são recusados; o empacotamento passa em `verify-release.ps1`.
- **Visto com o serviço instalado (mesmo dia, pelo dono, na cópia de teste):** ligar a chave instalou o serviço; ele roda como sistema, é
  iniciado sem elevação, responde pelo pipe e um programa comum não consegue pará-lo; o cartão mostrou "53 °C" na placa de vídeo; o aviso do
  PawnIO apareceu nas configurações; desligar a chave removeu o serviço e a pasta.
- **Defeito achado e corrigido nesse teste:** a remoção era feita pela própria cópia instalada, que não consegue se apagar, e terminava como erro.
  Agora é feita pela cópia que veio com o app.
- **Este PC não pede confirmação:** o Windows está configurado para elevar administradores sem perguntar, então **o aviso de permissão não foi
  visto**, nem o que acontece ao recusá-lo.
- **Não verificado:** atualizar o serviço; o encerramento depois de 2 minutos sem uso; o PC reiniciado; uma conta sem administrador; a
  temperatura do processador com o PawnIO; o app instalado.

## Verificação da mídia com capa em todo o cartão (17/12/2026)
- **Visto pelo dono** (instalador de teste, BruskePlayer registrado no Windows): título, artista, capa, barra e botões no cartão 2×2; a capa em todo o
  cartão, desfocada, com os tempos tocado e total.
- **Visto pelo dono** (testes 14 e 15): a engrenagem, os ícones, as fontes maiores, o álbum e as 3 informações em até 2 linhas no cartão 2×2, com a barra e
  os botões no lugar, sobre a capa a 60 %.
- **Não visto na tela** (feito depois): o desfoque padrão de 20 % sem o outro modo, a lista só de níveis na engrenagem, o álbum depois do artista nos cartões de
  uma linha e o texto sobre capas claras com pouco desfoque.

## Barras que saltavam ao diminuir (23/12/2026, corrigido)

Relatado pelo dono na barra da CPU: quando o uso caía, o trecho colorido às vezes pulava para a frente e voltava. A causa é o visual padrão da `ProgressBar`
do WinUI: a barra já recebe o comprimento novo, menor, e a animação de reposicionamento a começa deslocada para a direita pela diferença, deslizando de volta.
As barras do notch (CPU, memória, placa de vídeo, disco e posição da música) passam a usar o estilo `LevelBarStyle` (`App.xaml`), com a mesma aparência e sem
animação. **Verificado:** compilação; num perfil isolado, as barras na tela com o comprimento certo; o dono confirmou a queda sem salto no 0.9.37-teste.2 instalado.
**Não verificado:** o tema claro.

## Tela cheia com duas telas (18/12/2026, corrigido)

**Relato do dono:** com um programa em tela inteira num monitor, o notch não abria no outro, mesmo com o foco lá. **Causa:** `SHQueryUserNotificationState`
responde "há algo em tela cheia" sem dizer onde. **Correção:** quando ele responde que sim, o app procura em quais telas (`NotchScreens.StepAside`): a janela
da frente cobre a tela inteira e não é só uma janela com barra de título maximizada (com a barra de tarefas oculta, essa também cobre tudo). Janelas sempre
no topo, de ferramenta ou de outra janela não contam como "estar na frente". Se nenhuma tela for encontrada, o notch continua afastado de todas, como antes.
**Confirmado pelo dono** em 22/12/2026, no 0.9.36-teste.2 instalado: com tela inteira num monitor, o notch abre no segundo.

## Verificação da posição e da área de trabalho (18/12/2026, perfil isolado, mouse automatizado, monitor principal a 100 %)

- Testes de unidade em `NotchDockTests` (borda efetiva, faixa, lugar do painel, grade em pé, arraste nela, regra da área de trabalho).
- Na tela: painel no topo, à esquerda (264×820, centralizado) e à direita; nas laterais, cartões em pé, lápis, arraste de um cartão para um espaço
  vazio embaixo e catálogo em três colunas; nas configurações, "Parte inferior" desativada com a barra de tarefas embaixo; fixo no topo e à esquerda com
  as janelas da tela principal minimizadas; recolhe quando uma janela cobre o lugar; abre pela borda com a janela por cima e fecha ao afastar o mouse.
- **Não visto na tela:** ver a lista em `PENDENCIAS.md`.

## Verificação da posição livre dos cartões (18/12/2026, perfil isolado, mouse automatizado, monitor principal a 100 %)

- **Visto na tela:** arrastar um cartão 2×1 para baixo de outro, os demais parados; levar um cartão ao canto oposto, vazio; soltar um sobre outro, que
  foi para o lado; **Concluir**, fechar e reabrir com os lugares salvos.
- **Não visto na tela:** trocar o tamanho e virar de página no arraste com as posições novas; o grupo Notch das configurações sem a lista de cartões.

## Verificação dos cartões "Desligar o PC" e "Abrir um aplicativo" (17/12/2026, perfil isolado, mouse e teclado automatizados, monitor principal a 100 %)
- **Visto na tela:** o catálogo mostra os 17 tipos em 2 linhas de 9; o cartão de desligar agenda "120" (daqui a 2 h; `shutdown /a` por fora devolveu 0, ou
  seja, o Windows tinha mesmo agendado, e o cancelou); o botão **Cancelar** do cartão, com o agendamento já cancelado por fora, deixa o cartão livre
  (o código 1116 do Windows conta como "nada agendado") e apaga `notch-shutdown.json`; no modo **Às**, "abc" mostra "Digite um horário, como 17:30.",
  e `23:59` + Enter agenda ("às 23:59", "faltam 8 h 46 min"); **Cancelar** no cartão com algo realmente agendado devolveu 1116 ao `shutdown /a` seguinte.
  O seletor de aplicativo abre com o campo em foco, "calc" lista "Calculadora", Enter escolhe, o cartão aparece com o ícone e o que se grava é
  `shell:AppsFolder\…WindowsCalculator…!App`; depois de Concluir, clicar no cartão abriu a Calculadora (fechada por PID ao fim).
- **Aviso antes de desligar (feito depois, 17/12/2026):** testado em unidade (escolhas, quando cabe, guardar e reencontrar o horário do aviso, a escolha
  que sobrevive ao desligamento). **Não visto na tela**: o sino no cartão, a notificação (e o cancelar clicando nela) aparecendo com o painel fechado, o rearme depois de reabrir o
  Apparatus e o texto "Sem aviso"/"Avisado" ainda não foram conferidos (o dono não liberou o teste na tela).
- **Não verificado:** o desligamento de verdade (nunca deixado correr); agendar com um desligamento anterior pendente (o caminho do código 1190); reabrir o
  Apparatus com algo agendado; o cartão de aplicativo largo (2×1) e o caminho de programa digitado; a escolha pelas Configurações → Notch; tentar
  abrir um aplicativo que sumiu (aviso); DPI acima de 100 %.

## Verificação da cidade pelo painel (17/12/2026, perfil isolado, mouse e teclado automatizados, monitor principal a 100 %)

- **Visto na tela:** a lupa do cartão do tempo abre a busca no painel, já com o campo pronto para digitar; "Curitiba" e Enter listam cinco cidades;
  escolher uma troca o cartão na hora, mas o arquivo só muda ao **Concluir** (gravou nome, região e coordenadas); **Cancelar** manteve a cidade
  anterior. O ícone testado antes (um alvo, depois um boneco de rua) foi trocado pela lupa.
- **Não verificado:** Esc dentro do campo; busca sem internet; a lista de cidades quando cai fora do espaço (só 5 a 6 resultados foram vistos);
  segunda tela e DPI acima de 100 %.

## Verificação do modo de edição (16/12/2026, perfil isolado, mouse automatizado, monitor principal a 100 %)

- **Visto na tela:** o lápis liga a edição; arrastar um cartão reordena, com a moldura de destino; trocar o tamanho; remover; abrir o catálogo e
  adicionar um contador; levar um cartão à segunda página pela bolinha; **Concluir** grava em `settings.json` e **Cancelar** não grava.
- **Defeito achado e corrigido nesse teste:** reconstruir o painel já montado derrubava o app (o texto da dica ainda pertencia ao rodapé antigo). Na
  versão anterior o mesmo caminho era o de abrir o notch depois de mudar uma configuração.
- **Visto pelo dono no 0.9.34-teste.5:** a edição funciona nas duas telas.
- **Depois dos ajustes do mesmo dia, visto na tela:** segurar na borda de baixo passa à página seguinte e cria outra; na de cima, volta duas páginas; o
  cartão continua à vista com o ponteiro fora do painel; o catálogo cabe inteiro em 2 linhas.
- **Tamanho fixo:** a janela mediu 760 × 236 com uma página de uma linha só.
- **Unidade do disco, visto na tela:** trocar um cartão de C: para D: e adicionar outro em D:; Concluir grava.
- **Não verificado:** adicionar "Uma das suas ações" pelo catálogo; criar uma página antes da primeira (só em teste unitário); cartões de mídia e de área de
  transferência durante a edição; "Mostrar por alguns segundos" seguido do lápis; a data no cartão 2×1 depois de diminuir a letra; DPI acima de 100 %.

## Verificação dos ajustes da edição (16/12/2026, perfil isolado, mouse automatizado, monitor principal a 100 %)

- **Visto na tela:** trocar a ação de um cartão; levar uma página para depois e concluir (gravado); apagar uma página e cancelar (voltou); com o
  painel em edição, "Adicionar em página nova" nas configurações faz a edição recomeçar, com o aviso na faixa; o que se conclui no painel aparece na
  lista das configurações; desligar o notch cancela a edição e fecha o painel. O botão "Restaurar o padrão" passou para uma linha própria, porque
  cortava na borda do cartão.

## Verificação dos cartões novos (16/12/2026, perfil isolado, mouse e teclado automatizados, monitor principal a 100 %)

- **Visto na tela:** nota digitada e gravada; duas tarefas criadas com Enter, uma marcada (vai para o fim, riscada); o painel toma o foco só ao
  clicar no campo e o devolve à janela anterior ao trocar de página; CPU, memória e rede; busca de cidade e cartão do tempo nos dois tamanhos.
- **Placa de vídeo:** neste PC (GeForce G210) o próprio Windows marca sempre 0 %; a leitura foi conferida à parte no contador do processador.
  O "—" foi feito depois desse teste e **não foi visto na tela**.
- **Não verificado:** Esc devolvendo o foco (não se manda Esc nesta máquina de teste); clicar em outra janela durante a digitação; o painel
  recolhendo depois de digitar (o teste usa o painel fixo); botão de limpar concluídas e o × das tarefas; GPU que informa uso; sem internet.

## Como foi verificado (15/12/2026, perfil isolado)

- **Testes automáticos:** layout, gatilho, cronômetro, relógio, formatação, telas e ajustes (ida e volta em JSON, arquivo antigo sem o notch).
- **Na tela (mouse de verdade, com o PC liberado pelo dono):** o painel **não** abre com o ponteiro parado por menos de meio segundo, abre depois,
  continua aberto com o ponteiro dentro e recolhe ao sair; o clique no timer funciona sem trocar a janela em primeiro plano; a roda do mouse e os
  pontinhos trocam de página; o lápis abre Configurações já na página Notch; adicionar, nova página e restaurar gravam o que se espera em
  `settings.json`.
- **Não verificado:** cartão de mídia com algo tocando (só "Nada tocando" foi visto); cartão da área de transferência com itens; ação do usuário;
  captura pelo cartão; nota do timer chegando a zero; segunda tela, DPI diferente de 100 % e tela com outra tela logo acima; jogo ou vídeo em
  tela cheia; o app instalado; o desempenho (memória) com o recurso ligado.
