# Apparatus

[English](README.md) · **Português**

Um utilitário para Windows 11 que reúne, em um só programa residente na bandeja:

- **Launcher** (estilo Raycast): `Alt+Space` (configurável) abre uma caixa que pesquisa aplicativos, arquivos, configurações do Windows, histórico da área de transferência, snippets, ações e extensões, e faz contas e conversões.
- **Snippets** (estilo TextExpander): `;email` vira o seu e-mail em qualquer programa, com variáveis (`{date}`, `{clipboard}`, `{cursor}`) e campos preenchíveis.
- **Ações e macros** (estilo AutoHotkey): atalhos globais ou por programa (inclusive no teclado numérico) que abrem coisas, enviam teclas, gerenciam janelas, controlam volume e brilho e mudam a resolução e a escala de um monitor. Para abrir um programa, digite o nome e escolha entre os aplicativos instalados, ou informe o caminho; dá também para escolher o monitor e a posição em que a janela abre. Macros podem ser **gravadas** pelo teclado.
- **Menu Iniciar próprio** (estilo StartAllBack): fixados em seções, todos os aplicativos, pesquisa, atalhos e energia, aberto pela tecla Windows ou pelo botão Iniciar. A barra de tarefas continua sendo a do Windows.
- **Captura de tela** (estilo Lightshot): `Print Screen` congela a tela, você arrasta a área (ou clica numa janela destacada para pegá-la inteira) e anota (lápis, linha, seta, retângulo, marca-texto, texto; o que foi desenhado muda de lugar arrastando pela moldura) numa única barra (que pode ser arrastada para outro lugar), desfoca senhas e outros dados sigilosos (com um modo "proteger senha" que não deixa nada recuperável), pega qualquer cor da tela com os códigos HEX, RGB, HSL, HSV e CMYK, e então copia, salva, imprime ou copia o texto que está na imagem (o reconhecimento é feito no seu PC, pelo motor que acompanha o Windows, no idioma que você escolher). Opcional; ao ligar, o Apparatus desliga a opção do Windows que abre a Ferramenta de Captura no `Print Screen`, e ao desligar ou desinstalar ele a devolve. Veja [docs/CAPTURA.md](docs/CAPTURA.md).
- **Notch**: deixe o ponteiro parado por meio segundo no meio de uma borda da tela (a de cima por padrão; a de baixo ou uma lateral, onde não estiver a barra de tarefas) e um painel escuro aparece com os cartões que você escolher, em páginas; ele também pode ficar fixo enquanto a área de trabalho estiver à mostra, ou mostrar antes só um puxador pequeno, para não abrir sem querer. Cartões: timer, mídia que está tocando com controles, histórico da área de transferência, relógio, data, contador, espaço em disco, uma nota rápida, uma lista de tarefas, o desempenho do PC (CPU, memória, placa de vídeo e rede), a previsão do tempo, um agendador para desligar o PC e atalhos para a busca, a captura de tela, as configurações, uma das suas ações ou qualquer aplicativo instalado. O lápis transforma o painel no próprio editor: arrastar, mudar o tamanho, remover e adicionar cartões. Nunca tira o foco do programa em uso e não aparece com um jogo, um vídeo em tela cheia ou uma apresentação na tela. Opcional, vem desligado. Veja [docs/NOTCH.md](docs/NOTCH.md).
- **Ajustes da barra de tarefas** do Windows 11 pelo registro do seu usuário, cada um com desfazer exato.

Nada é injetado no Explorer nem em outros programas: o Apparatus usa só APIs públicas do Windows, por isso uma atualização do Windows não o quebra em silêncio. Se a substituição do menu Iniciar parar de funcionar depois de uma atualização, o **menu do Windows volta sozinho** (veja abaixo).

## Instalar

```powershell
dotnet tool install -g vpk --version 1.2.161
.\build\release.ps1
```

A versão vem do `<Version>` do [`Directory.Build.props`](Directory.Build.props), o único lugar onde ela está escrita.

**Instale com um duplo clique no `Setup.exe`, no Explorador de Arquivos.** Não o execute a partir de um terminal ou de ferramentas de dentro do aplicativo Claude: o que roda ali fica em uma cópia privada que o Windows não enxerga (veja `docs/PENDENCIAS.md`). O instalador sai em `artifacts\releases\ApparatusApp-win-Setup.exe` (cerca de 80 MB). Ele instala em `%LOCALAPPDATA%\ApparatusApp` e não precisa de administrador. Suas configurações e dados ficam em `%APPDATA%\Apparatus` e `%LOCALAPPDATA%\Apparatus`, **fora** da pasta de instalação: desinstalar ou atualizar não os apaga.

Na primeira vez que o Apparatus é usado no computador, abre a janela **Primeira configuração**: atalho na área de trabalho (o instalador só cria o do menu Iniciar), atualizações automáticas e os módulos Área de transferência, Captura de tela, Notch e Menu Iniciar do Apparatus. Tudo vem desligado; marcar um módulo o liga e abre a página dele. Atualizar ou reinstalar por cima não mostra a janela de novo (`Apparatus.exe --setup` a reabre, com o app fechado).

Sem assinatura de código, o SmartScreen avisa na primeira execução ("Mais informações → Executar assim mesmo"). Para assinar, passe `-SignParams` ao script.

O Apparatus se atualiza pelas releases publicadas no GitHub deste projeto: em Configurações → Atualizações e dados, clique em **Verificar agora** ou ligue **Atualizações automáticas** (vem desligado; diariamente, semanalmente ou mensalmente). Ele pergunta a `api.github.com` qual é a release mais recente e compara com a versão instalada no seu PC; o GitHub vê só o pedido comum (seu endereço IP), não a sua versão. O Apparatus avisa quando há versão nova, você decide quando instalar, e uma barra mostra o andamento do download. Para instalar uma versão gerada por você, rode o `Setup.exe` dela. **Quem publica um fork** precisa trocar o endereço em `src/Apparatus.Core/Settings/UpdateSources.cs`; sem isso, os usuários do fork recebem o programa oficial como "atualização".

Para rodar a partir do código: `dotnet run --project src/Apparatus.App`.

## Usar o menu Iniciar do Apparatus

1. Clique com o botão direito no ícone da bandeja e marque **"Tecla Windows abre o menu do Apparatus"** (ou em Configurações → Menu Iniciar do Apparatus).
2. Toque na tecla Windows, ou clique no botão Iniciar. `Win+E`, `Win+D` e as demais combinações continuam como sempre. `Ctrl+Esc` abre o menu original quando você quiser.
3. Para fixar algo: pesquise e pressione `Ctrl+P` (também no launcher), ou use o botão direito.

### O menu do Windows volta sozinho se algo der errado

O Apparatus vigia a si mesmo e devolve o menu ao Windows, sem você fazer nada, quando:

- **o programa trava ou fecha**: sem ele, o gancho de teclado some e a tecla Windows volta ao Windows na hora; se só a interface travar, os atalhos deixam de ser interceptados em 2 segundos;
- **o menu do Apparatus não aparece** em até 1,5 s depois do toque: o Apparatus abre o do Windows (`Ctrl+Esc`);
- **o Windows foi atualizado e o menu dele abre junto com o do Apparatus** (visto de verdade: o Apparatus reconhece o menu do Windows 11 26300, que é uma janela "Pesquisar" do `SearchHost`) (a técnica que esconde a tecla do Windows deixou de funcionar): na primeira ocorrência depois de uma atualização, ou na segunda seguida em um Windows já verificado, a substituição é **desligada** e o motivo aparece em Configurações, com o botão "Tentar de novo";
- **um jogo em tela cheia exclusiva ou uma apresentação** está no primeiro plano: o Windows decide.

### Janelas em modo administrador

O Windows impede que um programa comum veja as teclas digitadas em janelas elevadas. Enquanto uma delas está em primeiro plano, a expansão de snippets, a gravação de macros e a tecla Windows do Apparatus não a alcançam (a tecla Windows cai para o menu do Windows, como acima). Veja `docs/FASE7.md` para as opções.

## Segurança e privacidade

- O histórico da área de transferência é opcional, só de texto, e fica **criptografado** (AES-GCM, chave protegida pelo DPAPI do Windows); ele nunca é gravado em claro.
- Extensões são programas que rodam com as suas permissões e nunca rodam sem você ativá-las. Nas configurações dá para adicionar as que vêm com o app (entre elas, CPF e CNPJ de teste, consulta de CEP pelo viacep.com.br e qual programa está usando uma porta), criar uma nova, excluir, e compartilhar ou importar em arquivos `.zip`; o que é importado chega desativado. Digitar o gatilho seguido de `help` mostra a ajuda de uma extensão na própria busca. Uma extensão pode também executar com a janela aberta, mostrando o andamento e o resultado, e pedir dados (inclusive senhas) num formulário.
- Ações importadas podem executar programas: importe só o que for de confiança.
- A gravação de macros ignora campos de senha do Windows, mas **não** detecta os de navegadores.
- O **assistente de IA** é opcional e vem desligado. Ligado, o que você digita depois do `Tab` no launcher é enviado ao provedor que você escolheu (ou ao Ollama local, que não sai do PC); os nomes das suas ações só vão se você permitir. A chave de API fica criptografada pelo DPAPI em `assistant.keys`, fora das configurações, do backup e da pasta de sincronização. O assistente só *sugere*: nada roda sem você clicar no cartão. Veja `docs/ASSISTENTE-IA.md`.
- As **temperaturas no notch** são opcionais (vêm desligadas) e são a única parte que pede administrador: ligar instala um pequeno serviço do Windows, que só lê os sensores e responde. Nada sai do PC. A temperatura do processador precisa também do driver [PawnIO](https://pawnio.eu), instalado por você. Veja `docs/NOTCH.md`.
- O **cartão de previsão do tempo do notch** não envia nada até você escolher uma cidade: o nome que você buscar vai para o [Open-Meteo](https://open-meteo.com) (gratuito para uso não comercial, dados sob CC BY 4.0) e, depois, só as coordenadas aproximadas da cidade, enquanto o cartão está na tela. Veja `docs/NOTCH.md`.
- O backup `.apparatus` e a pasta de sincronização não incluem o histórico da área de transferência. A sincronização mescla snippets e ações entre computadores (cada um pode valer em todos, nos escolhidos ou só neste; os ajustes são de cada computador e copiados quando você pede), por uma pasta que o seu programa de nuvem já leva ou direto pelo seu Google Drive (só a pasta oculta do próprio aplicativo; a credencial do Google é você quem cria): o que mudou nos dois lados vira uma pergunta, e ações vindas de outro computador que abrem, executam ou digitam algo ficam desligadas até você aprovar. A pasta de sincronização pode ser **criptografada com uma senha sua** (opcional, desligada por padrão); o backup exportado à mão não é criptografado. Veja `docs/SINCRONIZACAO.md`.

## Mais

`docs/PLANO.md` descreve o plano e as decisões; `docs/FASE0-RESULTADOS.md` a `docs/FASE7.md` o que cada fase entregou, como foi verificado e o que ficou de fora. `docs/EXTENSOES.md` explica como escrever uma extensão e `docs/CAPTURA.md` documenta o módulo de captura de tela e `docs/NOTCH.md` o notch. `docs/PENDENCIAS.md` lista o que ainda falta (inclusive o uso em janelas de administrador) e `docs/ASSINATURA.md` explica a assinatura de código.

## Testes

```powershell
dotnet test tests/Apparatus.Core.Tests          # unitários
dotnet run --project tests/Apparatus.E2E.Start  # integração segura (registro de teste, botão Iniciar, gancho)
```

Há também verificações que pressionam teclas e clicam de verdade (snippets, tecla Windows, botão Iniciar, plano de emergência, gravação de macros); cada uma avisa no próprio cabeçalho do código o que faz e que você não deve mexer no teclado e no mouse enquanto ela roda.

## Contribuir e licença

Veja [`CONTRIBUTING.pt-BR.md`](CONTRIBUTING.pt-BR.md) ([English](CONTRIBUTING.md)). O projeto é liberado sob a [Licença BSD Zero Cláusula](LICENSE.pt-BR.md) (0BSD; o texto legal é o [`LICENSE`](LICENSE), em inglês): você pode usar, copiar, modificar e distribuir para qualquer finalidade, sem precisar dar créditos.
