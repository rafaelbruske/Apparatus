# Sincronização

Levar snippets e ações entre computadores, e copiar ajustes de um para outro. Começou na Fase 6 ([FASE6.md](FASE6.md)) como uma
pasta com um arquivo importado à mão; desde 13/12/2026 é uma **mesclagem automática** de snippets e ações, por uma pasta ou direto
pelo Google Drive, com **ajustes por computador**. Este documento acompanha a evolução.

## O que o usuário vê

Configurações → Backup e sincronização → **Sincronização entre computadores**.

- **Onde:** o mesmo lugar em todos os computadores. **"Google Drive…"** (direto, ver abaixo) ou **"Escolher pasta…"**, uma pasta
  que o OneDrive, o Dropbox, o Google Drive para computador ou similar já sincronize. Um de cada vez. As alterações passam de um
  computador para o outro sozinhas; "Sincronizar agora" só adianta.
- **Primeira vez:** se o lugar escolhido já tem dados de outro computador, nada é aplicado nem gravado até você confirmar
  **"Combinar"**. Snippets e ações dos dois lados são juntados; itens iguais (ou de mesmo nome) viram um só. Desmarcando
  **"Compartilhar o que já está neste computador"** (num computador de trabalho, por exemplo), o que só existe nele fica
  "Só neste computador".

### O que vale onde

| Dado | Regra |
|---|---|
| Snippets e ações | Cada item tem um **"Disponível em"** no editor |
| Ajustes e menu Iniciar | De cada computador; copiados só quando você pede |

**"Disponível em":**

- **Todos os computadores** (padrão).
- **Computadores escolhidos:** o item só existe nos marcados. Desmarcando o computador atual, ele sai dele ao salvar. Os que não
  estão aqui aparecem em "Itens que não estão neste computador", com **"Trazer para cá"**.
- **Só neste computador:** nunca é enviado. Se já tinha sido compartilhado, é retirado dos outros; o que saiu antes continua na
  nuvem até o outro computador sincronizar, e nas versões antigas que o serviço guardar.

O mesmo gatilho pode ter um texto em cada computador, se cada snippet for só daquele.

**Copiar ajustes:** "Copiar ajustes de outro computador…" → escolha o computador, marque os grupos (captura de tela, menu Iniciar,
expansão de snippets, pesquisa, área de transferência, assistente), veja o que muda e copie. É uma cópia única, com cópia de
segurança antes; atalhos e o ligar da captura passam pela mesma rotina da tela. Não são copiados: pastas (indexadas, de capturas,
de sincronização), atalho do launcher, iniciar com o Windows, verificação automática de atualizações, histórico da área de transferência ligado,
menu Iniciar ligado, extensões ligadas e o assistente ligado (e o endereço dele). Cada computador pode deixar de oferecer os seus
("Oferecer os ajustes e o menu Iniciar deste computador aos outros").

- **Alterado nos dois:** o mesmo item mudado em dois computadores sem um ver o outro vira uma pergunta: "Manter o daqui",
  "Usar o de X" ou "Manter os dois". Até você escolher, cada um continua com a sua versão. A escolha vale para os dois.
- **Ações recebidas** que abrem, executam ou digitam algo chegam **desligadas** até "Aprovar neste computador". A aprovação é de
  cada computador e vale para os passos que foram aprovados: se o que a ação faz mudar, ela volta a pedir. Cada computador guarda
  (só localmente) os passos que aceitou: os de uma ação ligada nele e os escritos nele. Desligar e religar a ação em outro
  computador, ou editá-la aqui enquanto espera, não conta como aprovação.
- **Muitos itens sumiram** (ao menos 5 e mais da metade dos snippets ou das ações): a sincronização para e pergunta se é para
  "Apagar em todos" ou "Trazer de volta", para um banco perdido não apagar os outros.
- **Criptografia (opcional, desligada por padrão):** a mesma senha em todos. Com ela ligada, arquivos sem criptografia na pasta
  são ignorados. Esquecer a senha impede de abrir os arquivos da sincronização; os dados de cada computador continuam intactos.
- **Cópias de segurança:** antes de uma alteração recebida mudar ou apagar algo, um backup é gravado em
  `%LocalAppData%\Apparatus\sync-backups` (os 10 últimos). Abra com "Importar backup…".

## Google Drive direto

O Apparatus guarda os arquivos na **pasta de dados do aplicativo** (`appDataFolder`): oculta na interface do Drive, sem acesso a
nenhum outro arquivo seu. Não precisa do programa do Google instalado. O programa consulta o Drive a cada 2 minutos.

"Conectar" abre o seu navegador; você entra no Google e permite o acesso. "Desligar" esquece o acesso **neste** computador e não
apaga nada. Para retirar o acesso de todos, use a página de permissões da sua conta Google (o programa não revoga sozinho, porque
isso desconectaria todos os computadores que usam a mesma credencial).

### Criar a credencial (uma vez, pelo dono)

O Google exige que o programa tenha uma identidade própria. Ela não vai no repositório: você a cria e escolhe o arquivo na tela.
Os nomes dos menus do Google Cloud Console mudam com o tempo.

1. Em [console.cloud.google.com](https://console.cloud.google.com/), crie um projeto.
2. Em "APIs e serviços", ative a **Google Drive API**.
3. Configure a tela de consentimento (Google Auth Platform): público **externo** e o escopo `.../auth/drive.appdata`.
4. Em "Clientes"/"Credenciais", crie um **ID do cliente OAuth** do tipo **App para computador** e baixe o JSON na hora.
5. **Publique o app** ("Em produção"). Em "Testing", o Google encerra o acesso a cada 7 dias. Esse escopo é classificado como não
   sensível; pelo que a documentação diz, não exige verificação (não testado).
6. No Apparatus: "Google Drive…" → "Escolher arquivo…" → o `client_secret_….json`. Nos outros computadores, use o mesmo arquivo.

### Como é feito

- OAuth de aplicativo para computador: navegador do sistema, resposta em `127.0.0.1` numa porta aleatória, **PKCE** (S256) e
  `state`. Pede só o escopo `drive.appdata` e confere se foi concedido.
- Guardado em `google.key` (pasta local), protegido pelo DPAPI: a identidade do aplicativo e o token de atualização. Nada disso
  entra nas configurações, no backup, no que é sincronizado nem no log. Os endereços escritos no JSON escolhido são ignorados.
- API REST v3 direta, sem SDK: listar, baixar (só o que mudou), criar e atualizar o próprio arquivo.

## Quem vinha do formato anterior

O arquivo único `Apparatus.apparatus` **não é mais lido nem gravado**. Atualize todos os computadores: um atualizado e um antigo
não trocam dados. Cada computador publica o que ele tem ao atualizar, e a mesclagem junta. Se o que você quer só está no arquivo
antigo, use "Importar backup…" nele (a tela lembra enquanto não houver outro computador no formato novo).

## Como funciona

Cada computador grava **só o próprio arquivo**, `<identificador>.apsync` (na pasta, dentro de `ApparatusSync/`), com tudo o que
sabe (inclusive o que foi apagado), e lê os dos outros. Ninguém sobrescreve ninguém, e nenhuma decisão usa data ou relógio.

- **Item:** cada snippet e cada ação, com a lista de computadores para os quais existe.
- **Perfil:** o arquivo de cada computador leva também os ajustes copiáveis e o menu Iniciar dele. Ninguém os aplica sozinho.
  Fixados de ações "Só neste computador" não vão.
- **Versão:** um contador por computador (vetor de versões). Ele diz se uma versão já viu a outra ou se foram feitas em paralelo.
- **Exclusões** ficam registradas para sempre; um computador que passou tempo desligado não ressuscita o que foi apagado.
- **Alterações daqui** são percebidas comparando os dados com o que foi aplicado por último, não por eventos: vale para o que foi
  feito com o programa fechado, por importação de backup etc.
- **Mesmo nome, identificadores diferentes** (os exemplos de cada instalação): se cada lado tem exatamente um com aquele nome que
  o outro não conhece, são o mesmo item; fica o menor identificador, registrado como apelido para todos convergirem.
- **O que não cabe aqui** (gatilho ou atalho já usado neste computador, ação esperando aprovação): a cópia local fica sem aquele
  campo, a tela avisa, e o valor publicado é preservado para os outros.
- **Sem novidade, nada é gravado**, para o programa de nuvem não ficar trocando arquivos.

Chaves de API, tokens e o histórico da área de transferência nunca entram. Se o arquivo local que lembra o que é particular
(`sync-merge.json`) não puder ser lido, nada é enviado até você confirmar a combinação de novo.

## Formato criptografado (`BackupCipher`)

`"APPENC" | versão | derivação | iterações | sal (16) | nonce (12) | conteúdo cifrado | selo (16)`

- AES-256-GCM; chave derivada da senha com PBKDF2-SHA256, 600.000 iterações (o número vai no arquivo, para poder aumentar).
- O cabeçalho é autenticado junto: alterar qualquer byte é percebido. Nonce novo a cada gravação. Mínimo de 8 caracteres.
- A senha fica em `sync.key` (pasta local), protegida pelo DPAPI do usuário do Windows. Não entra em `settings.json`, no backup
  nem na pasta. Isso protege contra outro usuário e cópia dos arquivos, não contra um programa rodando como você.
- Protege o **conteúdo**: não esconde que os arquivos existem, seu tamanho ou a hora, nem impede apagá-los. Recolocar uma versão
  antiga de um arquivo não desfaz nada (os vetores de versão mostram que é antiga). O serviço de nuvem pode guardar versões
  legíveis gravadas antes de a senha existir.
- O backup exportado à mão e as cópias de segurança locais **não** são criptografados.

## Arquitetura

```
Core    Sync/SyncModel.cs        itens, vetor de versões, conflitos, relatório
        Sync/SyncPayload.cs      comparar conteúdos
        Sync/SyncLocalData.cs    os dados deste computador como itens, e de volta (aprovação, gatilhos)
        Sync/SyncMerge.cs        as regras: o que mudou aqui, o que veio, conflitos e escolhas
        Sync/SyncState.cs        o que este computador lembra (sync-merge.json, local)
        Sync/SyncStorage.cs      onde os arquivos ficam (interface) e a pasta
        Sync/Google/*.cs         login, conta protegida e o armazenamento no Drive
        Sync/SyncProfile.cs      grupos de ajustes copiáveis (lista fechada)
        Sync/SyncEngine.cs       ler e gravar, criptografia, ordem das etapas
        Backup/BackupCipher.cs   formato criptografado
        Backup/SyncPasswordStore.cs  a senha neste computador
App     SyncService.cs           escolha do lugar, temporizadores, observador da pasta, cópias de segurança e avisos
        SettingsView.Backup.cs   o cartão e as janelas
        AvailabilityPicker.cs    o "Disponível em" dos editores
```

O programa sincroniza 8 s depois de abrir, 5 s depois de uma alteração, quando um arquivo da pasta muda (só no modo pasta) e a
cada 2 minutos.

## Verificação (13/12/2026)

- **Unitários** (`SyncEngineTests`, dois e três computadores simulados numa pasta temporária): combinar (compartilhando ou não),
  alterações e exclusões, conflitos e as três escolhas, apagar contra alterar, ajustes que ficam em cada computador, cópia por
  grupo, "Disponível em" (só aqui, escolhidos, trazer, tirar), o mesmo gatilho em computadores diferentes, gatilho ocupado,
  aprovação, fixados com numeração diferente, sumiço em massa, item que não dá para aplicar, arquivo antigo recolocado ou
  danificado e a criptografia.
- **Google, contra um servidor simulado em memória** (`GoogleSyncTests`): o login completo pelo loopback com o PKCE conferido,
  recusa e permissão não marcada, dois computadores trocando dados, nada reenviado sem novidade, paginação, token vencido e
  revogado, sem rede, download que falha, arquivo apagado ou duplicado no Drive, criptografia e troca de conta.
- **Na tela, dois perfis isolados no mesmo computador, por automação de interface:** pela pasta, combinar sem compartilhar, "Só
  neste computador" e "Computadores escolhidos" (snippet e ação), retirada do outro, tirar um item do próprio computador, duplicar um item particular, "Trazer para cá", copiar ajustes (formato e
  cor da captura, resultados da pesquisa), aprovação de ação e conflito; a senha definida num e digitada no outro. Do Google, os
  diálogos de conexão, e uma conta inventada recusada pelo Google de verdade, que leva a "Reconectar" e a "Desligar".
- **Não verificado:** **nenhuma conexão real com o Google Drive** (falta a credencial); o botão "Entrar com o Google", a espera e o
  "Cancelar" dela na tela; escolher o arquivo de credenciais; dois computadores de verdade e uma pasta real do
  Drive/OneDrive/Dropbox; copiar o **ligar da captura** e os
  atalhos dela, e os fixados do menu Iniciar, na tela (mexeriam no Windows de verdade); os botões "Manter o daqui", "Manter os
  dois", "Trazer de volta" e "Apagar em todos" na tela; escolher a
  pasta pela janela; os avisos na área de notificação; "Trocar" e "Desligar" a senha na tela; `Apparatus.E2E.Start --sync`
  (exige fechar o Apparatus instalado).

## Limitações conhecidas

- Se o programa de nuvem ainda não tiver baixado os arquivos quando a pasta for escolhida, ela parece vazia e a combinação
  acontece depois sem perguntar (com conflitos e cópia de segurança valendo do mesmo jeito).
- Computadores em lugares diferentes (um pela pasta, outro direto pelo Drive) não se enxergam.
- Cada usuário precisa de uma credencial do Google. Embutir uma no instalador oficial é uma decisão do dono, ainda não tomada.
- Copiar o menu Iniciar substitui o menu inteiro; fixados de ações que não estão neste computador ficam de fora.
- Um computador reinstalado conta como novo: traga os itens com "Trazer para cá" e os ajustes com a cópia, enquanto o arquivo
  antigo estiver no lugar.
- Mudar o "Disponível em" num computador e o texto em outro, sem um ver o outro, vira conflito.
- Ligar o menu Iniciar, extensões e o assistente não é copiado: liga-se em cada computador.
- Um computador que sai do grupo deixa o arquivo na pasta; pode apagá-lo à mão.

## O que falta

1. Criar a credencial e testar com o Google Drive de verdade, em dois computadores.
2. Testar a pasta com computadores e nuvem de verdade.
3. **WebDAV ou OneDrive** direto, se fizer falta (a interface `ISyncStorage` já separa o motor do lugar).
