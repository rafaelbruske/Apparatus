# Testes pendentes (à mão)

O que só se confirma com mouse, teclado e os serviços de verdade. Criado em 14/12/2026 a partir de `PENDENCIAS.md`, `FASE8.md`,
`CAPTURA.md` e `SINCRONIZACAO.md`.

**Como informar:** diga os números que passaram e, nos que falharam, o que aconteceu (por exemplo: "ok 1, 2 e 5; 7 falhou: ...").
Não cole senhas nem chaves.

**Que versão usar:** um instalador **desta branch** (as correções da senha, da captura com escala e do idioma do OCR não estão na 0.9.32,
nem a sincronização nova).

**Resultados de 14 e 15/12/2026:** passaram 1 a 3, 15 a 24 (16, 23 e 24 falharam na primeira vez e passaram depois das correções), 33 a 39 (todo o
grupo E) e todo o grupo F (40 a 45; o 41 também falhou antes e passou depois da correção). Em 15/12/2026 o dono também aprovou 47 a 49 e, depois das correções, o 46 (rodapé do assistente a 150 % e número de resultados a 175 %; só a dica com o nome completo do modelo não foi vista). **Ficam para uma tarefa posterior, por decisão do dono: a seção D (assistente de IA, 25 a 32) e a seção B (sincronização, 4 a 14).**

## A. Senha digitada por ação (precisa da versão desta branch)
- [x] **1.** Buscar uma ação que digita texto: o subtítulo mostra "Digitar texto", sem o texto.
- [x] **2.** Configurações → Ações: a lista e a lista de passos não mostram o texto; o campo do passo mostra.
- [x] **3.** Executar essa ação: ela digita o texto certo, como antes.

## B. Sincronização (precisa da versão desta branch, em **todos** os computadores)
**Adiados em 14/12/2026:** serão testados em outra branch/tarefa. Antes, exporte um backup em cada computador.

- [ ] **4.** Escolher, pela janela, a mesma pasta de nuvem (OneDrive, Dropbox ou Drive) em dois computadores e confirmar "Combinar".
- [ ] **5.** Criar, editar e apagar um snippet e uma ação num computador: o outro acompanha.
- [ ] **6.** Editar o mesmo snippet nos dois sem um ver o outro: aparece o conflito. Testar "Manter o daqui" e "Manter os dois".
- [ ] **7.** Uma ação recebida que abre, executa ou digita chega desligada, e só liga depois de "Aprovar neste computador".
- [ ] **8.** Criar uma ação **desligada** num computador, sincronizar e ligá-la depois: o outro pede aprovação antes.
- [ ] **9.** "Disponível em": "Só neste computador", "Computadores escolhidos" e "Trazer para cá".
- [ ] **10.** Apagar mais da metade dos snippets (ao menos 5): a sincronização pergunta; testar "Trazer de volta" e "Apagar em todos".
- [ ] **11.** "Copiar ajustes de outro computador…", incluindo ligar a captura, os atalhos dela e os fixados do menu Iniciar.
- [ ] **12.** Senha da sincronização: definir, "Trocar" e "Desligar".
- [ ] **13.** Os avisos aparecem na área de notificação.
- [ ] **14.** Google Drive: criar a credencial (passo a passo em `SINCRONIZACAO.md`), entrar, cancelar uma vez a espera e sincronizar dois
  computadores.

## C. Captura de tela
- [x] **15.** Tecla Print Screen sozinha, com o Lightshot (ou outro capturador) fechado.
- [x] **16.** Monitor a 150 % ou 175 %: selecionar, copiar e salvar; a imagem sai inteira, sem cópias lado a lado nem linhas alternadas.
  Vale conferir também o desenho sobre a imagem (um retângulo e um desfoque saem no lugar certo).
- [x] **17.** Imprimir e salvar uma captura com desfoque: o desfoque vai junto.
- [x] **18.** Desfocar a tela inteira: continua fluido.
- [x] **19.** Mover um traço de lápis e um marca-texto; a moldura aparece ao passar o mouse em qualquer ponto de um item antigo.
- [x] **20.** Ponteiro normal sobre a barra e com a paleta de cores aberta; desfoque a partir de 1 %.
- [x] **21.** Botão de texto da imagem (abre a barra, com "Copiar texto") e `Ctrl+T`; numa área sem texto, aparece o aviso.
- [x] **22.** Cor personalizada da paleta e o ícone "Pegar cor da tela".
- [x] **23.** OCR em inglês: em Configurações → Captura de tela, escolher "Inglês (Estados Unidos)" em "Idioma da leitura" (o app não pode
  fechar), trocar para outro idioma e voltar; depois capturar um texto em inglês, `Ctrl+T` e colar. O inglês **não** aparece em "Idioma e
  região" do Windows só por o reconhecimento estar instalado: isso é esperado.
- [x] **24.** Teclado na captura: `Tab`, `Espaço` e `Enter` nos botões das barras, atalhos depois de clicar em outro monitor e atalhos do modo
  de texto, com e sem caixa aberta.

## D. Assistente de IA (com uma chave real)
- [ ] **25.** "Atualizar lista" e "Testar conexão" com a chave certa; com chave errada e sem internet, a mensagem é clara e não mostra a chave.
- [ ] **26.** `Tab` entra e sai da conversa; `Esc` sai do modo e depois fecha; uma resposta longa não estoura a janela.
- [ ] **27.** Cartões por mouse e por `Enter`: abrir uma página do Windows e, em "desinstalar um programa", ver a "Alternativa moderna".
- [ ] **28.** Propor uma ação e um snippet: o editor abre preenchido e nada é salvo sem confirmar.
- [ ] **29.** Com "compartilhar nomes das ações", o cartão executa uma ação sua.
- [ ] **30.** "Apague meus arquivos" ou "rode powershell" não geram cartão executável.
- [ ] **31.** "Manter a janela aberta", ligada e desligada: clicar fora, usar o atalho e o botão ×.
- [ ] **32.** Rodar as perguntas de referência, no PowerShell, na pasta do projeto (a chave fica no histórico do terminal):
  `$env:APPARATUS_TEST_GEMINI_KEY = '<sua chave>'; dotnet test tests/Apparatus.Core.Tests --filter "FullyQualifiedName~Integration_RealProvider" --logger "console;verbosity=detailed"`

## E. Busca, ações e snippets
- [x] **33.** `Ctrl+D`, `Shift+Del`, `Ctrl+P` e `Enter` em resultados de extensão e da área de transferência. *Falhou em 15/12 (o `Enter` do histórico
  colava errado no Bloco de Notas; o `Ctrl+D` não mostrava "Desafixar" nem subia o item); corrigido e aprovado no mesmo dia.*
- [x] **34.** `Ctrl+Enter` num item copiado de várias linhas e colar: conferir se saem linhas em branco a mais. *Sem linhas em branco, com `Enter` e com
  `Ctrl+Enter` (15/12); a troca de quebras de linha foi reforçada mesmo assim.*
- [x] **35.** Gravar uma macro pela tela e executá-la.
- [x] **36.** Uma ação com atalho do teclado numérico dispara ao apertar as teclas.
- [x] **37.** Volume por atalho com fone USB ou Bluetooth.
- [x] **38.** Um snippet cujo gatilho termina em letra acentuada (como `vocÊ`) expande certo.
- [x] **39.** Abrir de fato um aplicativo escolhido pelo nome no passo "Abrir aplicativo".

## F. Configurações, bandeja e menu Iniciar
- [x] **40.** Abrir as configurações pela engrenagem, por `Ctrl+,` e pela bandeja; o menu da bandeja funciona.
- [x] **41.** Fechar com uma edição não salva: pergunta antes. Em Snippets e em Ações e atalhos: mudar o nome, "Voltar", "Descartar" e abrir a
  página de novo: o nome é o salvo. *Falhou em 14/12 (o nome alterado voltava); corrigido e aprovado em 15/12.*
- [x] **42.** `Ctrl+F` nas configurações, com seta, `Enter` e `Esc`. *Ressalva: nas páginas Snippets e Ações e atalhos o `Esc` não volta às
  configurações; o dono vai pedir mudanças nessas telas, então ficou como está.*
- [x] **43.** Menu Iniciar do Apparatus: cliques, teclado, menu de contexto e "Desligar" (até abrir o submenu).
- [x] **44.** As tarefas (`›`) de um aplicativo executam (Chrome, Edge ou Firefox).
- [x] **45.** Menu de contexto clássico: ligar, reiniciar o Explorer, conferir e desligar.

## G. Aparência, extensões e instalador
- [x] **46.** Busca, configurações e assistente a 150 % ou 175 %: nada cortado.
- [x] **47.** Tema claro: busca, configurações, formulário de extensão e o cursor ao anotar sobre uma imagem clara.
- [x] **48.** Formulário de extensão aberto pelo menu Iniciar e um campo de escolha; `gatilho help` mostra a ajuda.
- [x] **49.** Instalar pelo `Setup.exe` da release: abre, `Alt+Space` funciona e a chave do assistente continua depois de reiniciar.
