# Notch

Painel que desce do centro da borda de cima da tela quando o mouse para ali, com cartões de atalhos e informações. Fica em
**Configurações → Notch** e é opt-in (vem desligado). Primeira versão feita em 15/12/2026, a pedido do dono; o que ficou para depois está em
`docs/PENDENCIAS.md`.

## Como funciona para o usuário

1. Com o notch ligado, leve o ponteiro até a borda de cima, perto do meio da tela, e deixe-o parado por cerca de meio segundo (ajustável de 150 ms
   a 3 s). O painel desce deslizando, escuro, com os cantos de baixo arredondados.
2. O painel recolhe sozinho quando o ponteiro se afasta (uma folga de 12 px em volta e 350 ms de espera, para um escorregão não fechar).
3. **Não abre** com o botão do mouse apertado (arrastar uma janela, clicar numa aba do navegador no topo), nem enquanto um jogo, um vídeo em
   tela cheia ou uma apresentação ocupa a tela. Um clique na faixa do topo faz o notch esperar o ponteiro sair da faixa antes de abrir de novo.
4. Clicar num cartão **não tira o foco** do programa em uso: o painel nunca é ativado.
5. O painel tem **páginas**, indicadas por **pontinhos empilhados na lateral esquerda**; a roda do mouse (para baixo avança) ou o clique nos
   pontinhos troca de página, com a página nova subindo de baixo (e descendo de cima ao voltar). No canto de baixo à esquerda fica o **lápis** e no
   canto de baixo à direita a **engrenagem**. O lápis liga o **modo de edição** (abaixo); a engrenagem abre Configurações → Notch.
6. **Dicas:** ao passar o mouse sobre um botão ou cartão, o nome (em negrito) e uma frase sobre o que ele faz aparecem na **faixa central de baixo**
   do painel, em vez de uma dica flutuante. Por isso os cartões pequenos (busca, captura) mostram só o ícone.

### Cartões

Grade de 8 colunas por até 3 linhas por página, até 5 páginas. Cada tipo aceita alguns tamanhos.

| Cartão | O que faz |
|---|---|
| Timer | Contagem regressiva (25 min de início): iniciar/pausar, zerar, ±5 min. Ao chegar a zero, uma notificação do Windows. Continua contando com o painel fechado. |
| Mídia que está tocando | Título, artista, capa, barra de progresso e anterior/tocar/próxima, da sessão de mídia do Windows (Spotify, navegadores, players). |
| Área de transferência | Os últimos itens do histórico do Apparatus; clicar copia de novo. |
| Relógio | Analógico (2×2) ou digital. |
| Data | Dia, mês e dia da semana. |
| Contador | + e −; clicar no número zera. O valor vale só enquanto o Apparatus roda. |
| Espaço em disco | Livre e total de uma unidade. |
| Busca, Captura de tela, Configurações | Atalhos para o lançador, a captura e as configurações (o cartão "Configurações" não vem mais no padrão: a engrenagem do canto o substitui). |
| Uma das suas ações | Roda uma ação salva (guardada pelo identificador da ação, o mesmo em todos os computadores). |

### Modo de edição (lápis), protótipo de 16/12/2026

O próprio painel vira o editor: os cartões param de funcionar, ganham contorno tracejado e uma alça, e o painel fica aberto até a pessoa terminar.

- **Arrastar** um cartão muda o lugar dele na ordem; os outros se ajeitam enquanto se arrasta, e uma moldura na cor de destaque mostra onde ele cai.
- **Soltar numa bolinha** da lateral leva o cartão para aquela página; o **+** abaixo delas cria uma página.
- **×** remove; o botão no canto de baixo passa para o próximo tamanho que o tipo aceita e que cabe na página.
- **Adicionar** abre o catálogo dentro do painel (para "Uma das suas ações", depois se escolhe a ação; o disco entra como `C:`).
- **Concluir** salva; **Cancelar** descarta tudo. Depois de qualquer um dos dois o painel mantém a altura da edição até fechar, para os botões não
  saírem de baixo do ponteiro.

Os cartões continuam sem posição fixa: cada um ocupa o primeiro espaço livre, na ordem. Por isso não dá para deixar buracos, e um lugar pedido que
nenhuma ordem alcança deixa o cartão onde estava.

### Configurações → Notch

Liga/desliga; tempo parado para abrir; largura da faixa no topo; telas (todas ou só a principal); **"Mostrar por alguns segundos"** (para ver
como ficou, mesmo com o notch desligado); e a lista de páginas e cartões, com adicionar, remover, subir/descer, trocar o tamanho e escolher a
unidade (disco) ou a ação. Os cartões ocupam o primeiro espaço livre, na ordem da lista. O grupo "Notch" também entra na cópia de ajustes entre
computadores (Backup e sincronização).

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
- **Edição:** `NotchEditor` (Core, com testes) trabalha numa cópia das páginas e garante que todo cartão continue com lugar (tirar ou reordenar pode
  deixar um sem espaço, pela regra do primeiro espaço livre). A camada de edição fica em `NotchWindow.Edit.cs`.
  - **Arraste com eventos de ponteiro**, não com `GridView`: a reordenação dele só vale para itens de tamanho uniforme, e o `ItemsRepeater` não traz
    arraste. Uma ideia avaliada em 16/12/2026 sugeria um dos dois; o resto dela (editar no próprio painel, ×, "Adicionar", prévia, "Concluir") foi seguido.
  - **Catálogo dentro do painel**, não num popup: a janela nunca é ativada.
- **Mídia:** `Windows.Media.Control` (sem pacote novo), consultada só com o painel aberto.
- Teste: `Apparatus.exe --notch` mostra o painel e o mantém na tela principal, sem depender do ponteiro.

## Verificação do modo de edição (16/12/2026, perfil isolado, mouse automatizado, monitor principal a 100 %)

- **Visto na tela:** o lápis liga a edição; arrastar um cartão reordena, com a moldura de destino; trocar o tamanho; remover; abrir o catálogo e
  adicionar um contador; levar um cartão à segunda página pela bolinha; **Concluir** grava em `settings.json` e **Cancelar** não grava.
- **Defeito achado e corrigido nesse teste:** reconstruir o painel já montado derrubava o app (o texto da dica ainda pertencia ao rodapé antigo). Na
  versão anterior o mesmo caminho era o de abrir o notch depois de mudar uma configuração.
- **Não verificado:** adicionar "Uma das suas ações" e disco; a bolinha **+**; soltar fora do painel; cartões de mídia e de área de transferência
  durante a edição; "Mostrar por alguns segundos" seguido do lápis; a data no cartão 2×1 depois de diminuir a letra; segunda tela e DPI acima de
  100 %; o app instalado.

## Como foi verificado (15/12/2026, perfil isolado)

- **Testes automáticos:** layout, gatilho, cronômetro, relógio, formatação, telas e ajustes (ida e volta em JSON, arquivo antigo sem o notch).
- **Na tela (mouse de verdade, com o PC liberado pelo dono):** o painel **não** abre com o ponteiro parado por menos de meio segundo, abre depois,
  continua aberto com o ponteiro dentro e recolhe ao sair; o clique no timer funciona sem trocar a janela em primeiro plano; a roda do mouse e os
  pontinhos trocam de página; o lápis abre Configurações já na página Notch; adicionar, nova página e restaurar gravam o que se espera em
  `settings.json`.
- **Não verificado:** cartão de mídia com algo tocando (só "Nada tocando" foi visto); cartão da área de transferência com itens; ação do usuário;
  captura pelo cartão; nota do timer chegando a zero; segunda tela, DPI diferente de 100 % e tela com outra tela logo acima; jogo ou vídeo em
  tela cheia; o app instalado; o desempenho (memória) com o recurso ligado.
